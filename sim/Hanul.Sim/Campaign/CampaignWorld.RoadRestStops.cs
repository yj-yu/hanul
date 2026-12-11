using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Campaign;

public enum RoadRestStopKind : byte { PublicWell, TeaHouse }

public readonly record struct RoadRestStop(int Region, RoadRestStopKind Kind)
{
    public int Hours => Kind == RoadRestStopKind.PublicWell ? 2 : 1;
}

public sealed partial class CampaignWorld
{
    private const int RoadRestStopReuseDays = 7;
    public const int TeaHouseRestComfort = 2;

    private void RecordDirectionsRestStop(Character hero, PendingCourtEvent pending, RoadRestStopKind kind)
    {
        if (ExplorerOf(hero.Id) is not { } map
            || RoadDirectionsReunionDestination(hero.Id, pending.Other, pending.Day) is not int destination)
            return;

        Memory? meeting = SoulOf(hero.Id)?.Memories.LastOrDefault(note => note.Kind == MemoryKind.RoadDirectionsReunionHeld
            && note.Other == pending.Other && note.Day == pending.Day && note.Value == destination);
        int region = kind == RoadRestStopKind.PublicWell ? destination
            : meeting is { Kind: MemoryKind.RoadDirectionsReunionHeld } record ? record.Region : LocationOf(hero);
        if ((uint)region >= (uint)RegionCount || _sea[region] || kind == RoadRestStopKind.TeaHouse && !HasTown(region)
            || KnownRoadRestStops(hero).Contains(new(region, kind)))
            return;

        AddJournal(map, JournalKind.RoadRestStopRecorded, region, pending.Other, (int)kind);
    }

    public IEnumerable<RoadRestStop> KnownRoadRestStops(Character hero)
    {
        if (!IsHero(hero.Id) || ExplorerOf(hero.Id) is not { } map)
            yield break;

        var seen = new HashSet<RoadRestStop>();
        for (int i = map.Journal.Count - 1; i >= 0; i--)
        {
            JournalEntry note = map.Journal[i];
            if (note.Kind != JournalKind.RoadRestStopRecorded || (uint)note.Region >= (uint)RegionCount
                || note.Value is not ((int)RoadRestStopKind.PublicWell or (int)RoadRestStopKind.TeaHouse))
                continue;

            var stop = new RoadRestStop(note.Region, (RoadRestStopKind)note.Value);
            if (seen.Add(stop))
                yield return stop;
        }
    }

    public bool CanRestAtRoadStop(Character hero, RoadRestStop stop)
    {
        if (!MayTravel(hero) || LocationOf(hero) != stop.Region || !KnownRoadRestStops(hero).Contains(stop)
            || DailyOf(hero.Id) is not { Fatigue: >= RoughRestPerHour } || Awaiting(hero.Id) || _sea[stop.Region] || WarIn(stop.Region))
            return false;

        string? obstacle = DailyObstacle(hero);
        if (obstacle is not null && !(obstacle == "place" && stop.Kind == RoadRestStopKind.PublicWell))
            return false;

        return ExplorerOf(hero.Id) is { } map && !map.Journal.Any(note => note.Kind == JournalKind.RoadRestStopUsed
            && note.Region == stop.Region && note.Value == (int)stop.Kind && Day - note.Day is >= 0 and < RoadRestStopReuseDays);
    }

    private void RestAtRoadStop(RestAtRoadStopCommand command)
    {
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero || !CanRestAtRoadStop(hero, command.Stop))
            return;

        RoadRestStop stop = command.Stop;
        BeginDailySleep(hero, Daily(hero), stop.Hours, rough: false);
        if (stop.Kind == RoadRestStopKind.TeaHouse)
            AddStress(hero, -TeaHouseRestComfort);
        AddJournal(ExplorerFor(hero), JournalKind.RoadRestStopUsed, stop.Region, value: (int)stop.Kind);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.RestedAtRoadStop, stop.Region, -1, -1, hero.Faction,
            hero.Id, Value: (int)stop.Kind, Amount: stop.Hours));
    }
}
