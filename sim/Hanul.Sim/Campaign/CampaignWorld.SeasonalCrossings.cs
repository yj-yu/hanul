using Hanul.Sim.Campaign.People;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Campaign;

public sealed partial class CampaignWorld
{
    public const int SeasonalEbbDays = 6;

    // Ordinary roads retain their original indices in wilds, trade, and saves.
    private readonly Dictionary<(int From, int To), (string Season, Fix64 Length, bool IceRoad)> _seasonalCrossings = new();
    private readonly Dictionary<int, int[]> _travelLinks = new();
    private readonly List<(int From, int To)> _seasonalCrossingEdges = new();

    public IReadOnlyList<(int From, int To)> SeasonalCrossingEdges => _seasonalCrossingEdges;

    private void InitSeasonalCrossings()
    {
        if (_calendar is null)
        {
            return;
        }

        for (int from = 0; from < RegionCount; from++)
        {
            foreach (var crossing in _regionData[from].SeasonalLinks)
            {
                if (!_regionIndex.TryGetValue(crossing.Region, out int to))
                {
                    continue;
                }

                if (from == to || _sea[from] || _sea[to] || Array.IndexOf(_links[from], to) >= 0
                    || !_calendar.Seasons.Any(season => season.Id == crossing.Season)
                    || _seasonalCrossings.ContainsKey((from, to)))
                {
                    throw new ArgumentException($"Invalid seasonal crossing: {_regionData[from].Id} - {crossing.Region} ({crossing.Season}).");
                }

                Fix64 length = FixVec2.Distance(_regionData[from].Position.ToFixVec2(), _regionData[to].Position.ToFixVec2());
                _seasonalCrossings.Add((from, to), (crossing.Season, length, crossing.IceRoad));
                _seasonalCrossings.Add((to, from), (crossing.Season, length, crossing.IceRoad));
                _seasonalCrossingEdges.Add((from, to));
            }
        }

        foreach (var group in _seasonalCrossings.Keys.GroupBy(pair => pair.From))
        {
            _travelLinks.Add(group.Key, _links[group.Key].Concat(group.Select(pair => pair.To).Order()).ToArray());
        }
    }

    /// <summary>Structural travel destinations, including crossings whose current window may be closed.</summary>
    public IReadOnlyList<int> TravelLinksOf(int region) => _travelLinks.GetValueOrDefault(region) ?? _links[region];

    public string? SeasonalCrossingSeason(int from, int to) =>
        _seasonalCrossings.TryGetValue((from, to), out var crossing) ? crossing.Season : null;

    public bool IsIceRoad(int from, int to) =>
        _seasonalCrossings.TryGetValue((from, to), out var crossing) && crossing.IceRoad;

    public int? SeasonalCrossingDaysUntilOpen(int from, int to)
    {
        if (SeasonalCrossingSeason(from, to) is not { } season)
        {
            return null;
        }

        for (int days = 0; days < DaysPerYear; days++)
        {
            var (candidate, dayOfSeason) = SeasonOf(Day + days);
            if (candidate?.Id == season && dayOfSeason < SeasonalEbbDays)
            {
                return days;
            }
        }

        return null;
    }

    /// <summary>Earliest safe departure from this shore, estimated with the rider's current mount and guides.</summary>
    public int? ForecastSeasonalDeparture(Character hero, int destination)
    {
        int from = hero.Region;
        if (hero.TravelTo >= 0 || !MayTravel(hero) || SeasonalCrossingSeason(from, destination) is null
            || ExplorerOf(hero.Id) is not { } explorer || explorer.Regions[destination] == RegionKnowledge.Unknown)
        {
            return null;
        }

        return EstimateRoadLegTicks(hero, from, destination, Tick).HasValue ? Tick
            : NextSeasonalLeg(hero, from, destination, Tick)?.Departure;
    }

    /// <summary>The last safe departure in the window that contains this viable crossing.</summary>
    public int? ForecastSeasonalLastDeparture(Character hero, int from, int to, int departure)
    {
        if (departure < 0 || SeasonalCrossingSeason(from, to) is not { } season)
            return null;

        var (current, dayOfSeason) = SeasonAt(departure);
        int openDays = Math.Min(SeasonalEbbDays, current?.Days ?? 0);
        if (current?.Id != season || dayOfSeason >= openDays || EstimateRoadLegTicks(hero, from, to, departure) is null)
            return null;

        int firstDay = departure / TicksPerDay;
        long closes = ((long)firstDay - dayOfSeason + openDays) * TicksPerDay;
        // Guidance and route markings can expire on a different day within the same opening.
        for (long start = closes - TicksPerDay; start >= (long)firstDay * TicksPerDay; start -= TicksPerDay)
        {
            if (start > int.MaxValue)
                continue;
            int ticks = RideTicksAt(hero, from, to, (int)start);
            long latest = Math.Min(int.MaxValue, Math.Min(start + TicksPerDay - 1, closes - ticks));
            if (latest >= Math.Max(start, departure))
                return (int)latest;
        }
        return null;
    }

    /// <summary>Updates a planned crossing wait, allowing the rider to finish sleep within that same opening.</summary>
    public int? ForecastSeasonalWaitEnd(Character hero, int destination, int plannedDeparture)
    {
        if (plannedDeparture < Tick || TravelObstacle(hero, destination) is not (null or "seasonal_crossing" or "asleep")
            || ForecastSeasonalDeparture(hero, destination) is not int departure || departure > plannedDeparture)
            return null;

        if (DailyOf(hero.Id) is not { } needs || needs.SleepUntil <= departure)
            return departure;

        int wake = needs.SleepUntil;
        if (EstimateRoadLegTicks(hero, hero.Region, destination, wake) is null)
            return null;

        // If sleep outlasts this window, let the player choose again instead of waiting for another season.
        int openingDay = departure / TicksPerDay - SeasonAt(departure).Day;
        return wake / TicksPerDay - SeasonAt(wake).Day == openingDay ? wake : null;
    }

    // Called after an immediate crossing has been ruled out at the projected arrival.
    private (int Departure, int Ticks)? NextSeasonalLeg(Character hero, int from, int to, int arrival)
    {
        if (SeasonalCrossingSeason(from, to) is not { } season)
            return null;

        int day = arrival / TicksPerDay;
        int lastDay = day + DaysPerYear;
        while (day < lastDay)
        {
            var (current, dayOfSeason) = SeasonOf(day);
            if (current is null)
            {
                return null;
            }

            day += current.Days - dayOfSeason;
            if (day > lastDay || day > int.MaxValue / TicksPerDay)
            {
                return null;
            }

            int departure = day * TicksPerDay;
            if (SeasonAt(departure).Season?.Id == season
                && EstimateRoadLegTicks(hero, from, to, departure) is int ticks)
            {
                return (departure, ticks);
            }
        }

        return null;
    }

    public bool CanMarchSeasonalCrossing(Army army, int from, int to)
    {
        if (SeasonalCrossingSeason(from, to) is null)
        {
            return true;
        }

        Fix64 perDay = MarchUnitsPerDay * SlowestSpeed(army) / ReferenceUnitSpeed;
        Fix64 length = LinkLength(from, to);
        // A retreat speed bonus may expire while the army is crossing.
        int duration = (length / MarchPerTick(army, perDay, from, to, Tick)).FloorToInt() + 1;
        return CanEnterTerrain(army, from, to) && CanCompleteSeasonalCrossing(from, to, Tick, duration);
    }

    public bool CanCompleteSeasonalCrossing(int from, int to, int departureTick, int travelTicks)
    {
        if (SeasonalCrossingSeason(from, to) is not { } season)
        {
            return true;
        }

        var (current, dayOfSeason) = SeasonAt(departureTick);
        if (current?.Id != season || dayOfSeason >= SeasonalEbbDays)
        {
            return false;
        }

        int ticksLeft = (Math.Min(SeasonalEbbDays, current.Days) - dayOfSeason) * TicksPerDay - departureTick % TicksPerDay;
        return travelTicks <= ticksLeft;
    }
}
