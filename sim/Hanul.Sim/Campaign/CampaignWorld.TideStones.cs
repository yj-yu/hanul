using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

public sealed partial class CampaignWorld
{
    private const int TideWaitLimit = TicksPerHour / 2;

    private bool TidalFlats(RoadLeg leg) =>
        !leg.CliffPath && !leg.FoxRoad && leg.RetreatLeadTicks == 0 && HasTown(leg.From) && HasTown(leg.To)
        && IsCliffRoute(leg.From, leg.To);

    private RoadLeg? CrossingOf(Character hero) =>
        _roadDepartures.TryGetValue(hero.Id, out RoadLeg leg) && OnRecordedLeg(hero, leg)
        && CharacterById(hero.Id) == hero && IsHero(hero.Id) && TidalFlats(leg) ? leg : null;

    /// <summary>A recorded personal crossing between two towns, never an open-sea voyage.</summary>
    public bool IsTidalCrossing(Character hero) => CrossingOf(hero).HasValue;

    public int? TidalDepartureTick(Character hero) => CrossingOf(hero)?.Departure;

    public bool OnTideStones(Character hero) => CrossingOf(hero) is { TideStones: true };

    public bool WaitingForTide(Character hero) => CrossingOf(hero) is { } leg && leg.TideWaitUntil > Tick;

    /// <summary>The turn must be made before the two paths separate.</summary>
    public bool CanTakeTideStones(Character hero) =>
        CrossingOf(hero) is { TideStones: false, TideWaitUntil: 0 } leg
        && RecordedRoadProgress(hero) is >= 260 and <= 450 && hero.ArriveTick > Tick
        && MayTravel(hero) && !IsHalted(hero) && !IsBusy(hero) && !IsAsleep(hero);

    public bool FloodAhead(Character hero) =>
        CrossingOf(hero) is { } leg && (IsHighTide(Tick)
            || FloodOvertakes(_ways[WayBetween(leg.From, leg.To)], Tick, hero.ArriveTick));

    private void TakeTideStones(TakeTideStonesCommand command)
    {
        if (CharacterById(HeroOf(command.PlayerId)) is { } hero && hero.Region == command.From
            && hero.TravelTo == command.Region && _roadDepartures.TryGetValue(hero.Id, out RoadLeg leg)
            && leg.Departure == command.Departure && CanTakeTideStones(hero))
        {
            _roadDepartures[hero.Id] = leg with { TideStones = true };
        }
    }

    // Only the lower branch floods. Charge the delay one tick at a time through
    // the usual halt accounting so progress remains fixed as other walkers pass.
    // A past deadline marks this crossing as already delayed, even after a load.
    private bool TideHoldsTraveller(Character hero)
    {
        if (_roadDepartures.Count == 0 || !_roadDepartures.TryGetValue(hero.Id, out RoadLeg leg) || leg.TideStones)
        {
            return false;
        }
        if (leg.TideWaitUntil > 0)
        {
            return leg.TideWaitUntil > Tick;
        }
        if (!IsHighTide(Tick) || RecordedRoadProgress(hero) is not (>= 540 and <= 720)
            || !IsHero(hero.Id) || !TidalFlats(leg))
        {
            return false;
        }
        int release = Math.Min(Tick + TideWaitLimit, NextTideChange(Tick, low: false));
        _roadDepartures[hero.Id] = leg with { TideWaitUntil = release };
        return true;
    }
}
