using Hanul.Sim.Campaign.People;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

/// <summary>The road the guide can show in person, and a further place they can point out on the map.</summary>
public readonly record struct GateGuide(int Guide, int Town, int Destination, int GiftDay, int GiftOrigin, int Beyond = -1);

/// <summary>The remembered branch at Destination. Alternative is another safe exit, never an order to travel.</summary>
public readonly record struct GateTrail(int Guide, int Origin, int Destination, int Beyond, int Alternative, bool Blocked);

public sealed record AcceptGateGuideCommand : SimCommand
{
    public required GateGuide Offer { get; init; }
}

public sealed partial class CampaignWorld
{
    /// <summary>Yesterday's guest may walk the giver to the fork this morning. Looking spends no memory.</summary>
    public GateGuide? GateGuideFor(Character hero)
    {
        int hour = Tick % TicksPerDay / TicksPerHour;
        int town = hero.Region;
        if (hour is < 6 or >= 12 || Day == 0 || !MayTravel(hero) || !CanStartRoadFoodReunion(hero)
            || CityAt(town) is not { Peril: < 2 } || ExplorerOf(hero.Id) is not { } map
            || map.Journal.Any(j => j.Day == Day && j.Kind == JournalKind.RoadFoodDirections && j.Value == town))
            return null;

        Character? guide = null;
        int best = int.MinValue;
        foreach (Character person in _people)
        {
            if (person.Region != town || SoulOf(person.Id)?.LastWith(hero.Id, MemoryKind.ReceivedRoadFood) != Day - 1
                || !HasOwnWill(person) || !AtFishSupper(person, town) || person.RelationWith(hero.Id) < -20
                || !RoadFoodGiftsInTown(person).Any(m => m.Other == hero.Id && m.Day == Day - 1 && m.Region == town))
                continue;

            // A parent with a child at home stays in the yard, even if the parent cooked.
            if (_people.Any(c => IsParent(person, c) && !c.IsAdultAt(Day, DaysPerYear) && ChildAtHearth(c, town)))
                continue;
            var nature = PersonalityOf(person);
            int will = nature.Compassion + nature.Honor + nature.Sociability + 2 * person.RelationWith(hero.Id);
            if (will < -35 || will <= best) continue;
            best = will;
            guide = person;
        }
        if (guide == null) return null;

        // Prefer an unvisited road which reveals another unknown place. Ties favour well-trodden paths.
        GateGuide? result = null;
        int bestRoad = -1;
        foreach (int way in _wayOf[town])
        {
            if (!SafeGuideRoad(guide, way, town, out int next) || map.Regions[next] == RegionKnowledge.Visited
                || TravelObstacle(hero, next) != null || RoadDirectionsFor(hero, next) != null)
                continue;
            int beyond = -1;
            foreach (int onward in _wayOf[next])
            {
                if (!SafeGuideRoad(guide, onward, next, out int far) || far == town || map.Regions[far] != RegionKnowledge.Unknown)
                    continue;
                beyond = far;
                break;
            }
            int score = _ways[way].Worn + (beyond >= 0 ? 1001 : 0);
            if (score <= bestRoad) continue;
            bestRoad = score;
            result = new GateGuide(guide.Id, town, next, Day - 1, town, beyond);
        }
        return result;
    }

    private bool SafeGuideRoad(Character guide, int way, int from, out int to)
    {
        to = way < 0 ? -1 : _ways[way].Other(from);
        if (way < 0 || _ways[way].Camp > 0 || _sea[to] || WildOf(_ways[way]).Sea
            || CityAt(to) is not { Peril: < 2 }) return false;
        int owner = _regions[to].Owner;
        return owner < 0 || guide.Faction < 0 || !AtWar(guide.Faction, owner);
    }

    // The giver remembers which branch the guest named. The recipient's ordinary account
    // stores a nonnegative meal day. A negative value on the giver's side keeps v37 intact,
    // including an explicit -1 when the guest only knew the first leg.
    private static void RememberGateBranch(Soul soul, int day, int guide, int junction, int beyond) =>
        soul.Remember(new Memory(day, MemoryKind.RoadFoodDiscussed, guide, junction, -2 - beyond));

    private static int? RememberedGateBranch(Soul soul, JournalEntry note)
    {
        foreach (Memory memory in soul.Memories)
            if (memory.Kind == MemoryKind.RoadFoodDiscussed && memory.Value < 0 && memory.Other == note.Site
                && memory.Day == note.Day && memory.Region == note.Region)
                return -2 - memory.Value;
        return null;
    }

    // Older saves charted the extra town but did not record its name in the meal account.
    // Only a first arrival straight from the host, before SeeAround reveals every road,
    // can supply evidence. Never guess between several previously charted neighbours.
    private void RecallOldGateBranch(Character hero, Explorer map, int from, int to)
    {
        if (from < 0 || map.Regions[to] != RegionKnowledge.Known || SoulOf(hero.Id) is not { } soul) return;
        for (int i = map.Journal.Count - 1; i >= 0; i--)
        {
            JournalEntry note = map.Journal[i];
            if (Day - note.Day > 1) break;
            if (note.Kind != JournalKind.RoadFoodDirections || note.Region != to || note.Value != from) continue;
            if (RememberedGateBranch(soul, note) != null || note.Day < 1 || note.Day > Day
                || SoulOf(note.Site) is not { } guide
                || !guide.Memories.Contains(new Memory(note.Day, MemoryKind.RoadFoodDiscussed, hero.Id, from, note.Day - 1))
                || !guide.Memories.Any(m => m.Kind == MemoryKind.ReceivedRoadFood && m.Day == note.Day - 1
                    && m.Other == hero.Id && m.Region == from)) return;

            int beyond = -1;
            foreach (int next in _links[to])
            {
                if (next == from || map.Regions[next] != RegionKnowledge.Known || _sea[next]
                    || CityAt(next) == null || Adjacent(from, next) || WayBetween(to, next) is not (>= 0 and var way)
                    || WildOf(_ways[way]).Sea) continue;
                if (beyond >= 0) return;
                beyond = next;
            }
            if (beyond >= 0) RememberGateBranch(soul, note.Day, note.Site, to, beyond);
            return;
        }
    }

    /// <summary>At the junction, compare the guest's remembered directions with current road conditions.</summary>
    public GateTrail? GateTrailFor(Character hero)
    {
        int here = hero.Region;
        if (hero.TravelTo >= 0 || !MayTravel(hero) || IsAsleep(hero) || IsWorkingMarketShift(hero)
            || (uint)here >= (uint)_wayOf.Length
            || ExplorerOf(hero.Id) is not { } map || map.Regions[here] != RegionKnowledge.Visited
            || SoulOf(hero.Id) is not { } soul) return null;

        for (int i = map.Journal.Count - 1; i >= 0; i--)
        {
            JournalEntry note = map.Journal[i];
            if (note.Kind != JournalKind.RoadFoodDirections || note.Region != here || note.Day > Day
                || RememberedGateBranch(soul, note) is not { } beyond || (uint)beyond >= (uint)RegionCount
                || beyond == note.Value || map.Regions[beyond] == RegionKnowledge.Unknown
                || WayBetween(here, note.Value) < 0 || WayBetween(here, beyond) is not (>= 0 and var branch)
                || CharacterById(note.Site) is not { } guide) continue;

            bool SafeExit(int way, out int next) => SafeGuideRoad(guide, way, here, out next)
                && map.Regions[next] != RegionKnowledge.Unknown && TravelObstacle(hero, next) == null
                && (hero.Faction < 0 || _regions[next].Owner < 0 || !AtWar(hero.Faction, _regions[next].Owner));

            bool blocked = !SafeExit(branch, out _);
            int alternative = -1;
            if (blocked)
            {
                foreach (int way in _wayOf[here])
                {
                    if (way == branch || !SafeExit(way, out int next)) continue;
                    alternative = next;
                    if (next != note.Value) break; // Going home is the last safe choice.
                }
            }
            return new GateTrail(note.Site, note.Value, here, beyond, alternative, blocked);
        }
        return null;
    }

    private void AcceptGateGuide(AcceptGateGuideCommand command)
    {
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero || GateGuideFor(hero) is not { } offer
            || offer != command.Offer || ExplorerOf(hero.Id) is not { } map) return;

        // Keep the nearby destination for the return conversation.
        See(map, offer.Destination, RegionKnowledge.Known);
        if (offer.Beyond >= 0) See(map, offer.Beyond, RegionKnowledge.Known);
        AddJournal(map, JournalKind.RoadFoodDirections, offer.Destination, offer.Guide, offer.Town);
        RememberGateBranch(SoulOf(hero.Id)!, Day, offer.Guide, offer.Destination, offer.Beyond);
        SoulOf(offer.Guide)!.Remember(new Memory(Day, MemoryKind.RoadFoodDiscussed, hero.Id, offer.GiftOrigin, offer.GiftDay));
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.RoadFoodDirectionsShared,
            offer.Beyond >= 0 ? offer.Beyond : offer.Destination, -1, -1, -1, hero.Id, offer.Guide,
            Value: WayBetween(offer.Town, offer.Destination), Amount: offer.Beyond >= 0 ? offer.Destination : offer.Town));
    }
}
