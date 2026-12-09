using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    private const int PersonMeetingClueDays = 40;
    private readonly Dictionary<int, LocalizedText> _sagaGreetings = new();
    private (int Region, int Hero, int Entries)? _sagaGreetingSource;

    internal IReadOnlyDictionary<int, LocalizedText> SagaGreetingsAt(int region)
    {
        var source = (region, HeroId, World.SagaLog.Count);
        if (_sagaGreetingSource == source)
        {
            return _sagaGreetings;
        }

        _sagaGreetingSource = source;
        _sagaGreetings.Clear();
        for (int i = World.SagaLog.Count - 1; i >= 0; i--)
        {
            SagaEntry entry = World.SagaLog[i];
            if (entry.Hero == HeroId && entry.Region == region && entry.Subject >= 0
                && World.SagaBeats[entry.Beat].SubjectGreeting is { } greeting)
            {
                _sagaGreetings.TryAdd(entry.Subject, greeting);
            }
        }

        return _sagaGreetings;
    }

    internal enum PersonTrailSource { MetInTown, RoadGreeting, Rumour, HouseMediation }

    internal readonly record struct PersonTrailClue(int Region, int Day, PersonTrailSource Source, int HeardIn = -1);

    internal enum PersonContact { Away, Town, Companion, Road }

    internal PersonContact ContactWith(Character actor, Character other)
    {
        if (actor.Id == other.Id || !actor.IsAlive || !other.IsAlive
            || !other.IsAdultAt(World.Day, World.DaysPerYear) || other.HeldBy >= 0
            || World.IsJailed(other))
        {
            return PersonContact.Away;
        }

        if (InFields?.Invoke() != true && StationaryTownOf(actor) is >= 0 and var here && StationaryTownOf(other) == here)
        {
            return PersonContact.Town;
        }

        if ((other.Follows == actor.Id || actor.Follows == other.Id) && World.LocationOf(actor) == World.LocationOf(other))
        {
            return PersonContact.Companion;
        }

        return World.CanTalkOnRoad(actor, other) ? PersonContact.Road : PersonContact.Away;
    }

    internal int StationaryTownOf(Character person)
    {
        if (!person.IsAlive || person.TravelTo >= 0 || person.HeldBy >= 0 || World.IsJailed(person))
        {
            return -1;
        }

        if (person.Follows >= 0 && World.CharacterById(person.Follows) is { IsAlive: true, Follows: < 0 } leader)
        {
            return StationaryTownOf(leader);
        }

        Army? army = World.ArmyById(person.Army) ?? World.OfficerArmyOf(person);
        int where = army is { IsAlive: true }
            ? army.State == ArmyState.Idle ? army.Node : -1
            : person.Region;
        return World.HasTown(where) ? where : -1;
    }

    internal readonly record struct HouseVisitLead(HouseConnection Tie, int Person, string Topic, PersonTrailClue Trail, int TravelTicks, int Reopens = 0);

    internal IReadOnlyList<HouseVisitLead> HouseVisitLeads(Character person)
    {
        int here = StationaryTownOf(person);
        if (Hero?.Id != person.Id || here < 0 || InFields?.Invoke() == true || !World.MayTravel(person))
            return Array.Empty<HouseVisitLead>();

        var travel = new Dictionary<int, int>();
        var found = new List<HouseVisitLead>();
        foreach ((int id, PersonTrailClue trail) in PersonTrailClues(person, here))
        {
            if (trail.Region == here || World.CharacterById(id) is not { } other || StationaryTownOf(other) == here)
                continue;

            var prospect = World.HouseMeetingProspect(person, other);
            var followUp = prospect is null ? World.HouseMediationFollowUp(person, other) : null;
            if (prospect is null && followUp is null)
                continue;

            if (!travel.TryGetValue(trail.Region, out int ticks))
            {
                ticks = World.RoadItineraries(person, trail.Region).Select(route => route.TravelTicks).DefaultIfEmpty(int.MaxValue).Min();
                travel.Add(trail.Region, ticks);
            }
            if (ticks == int.MaxValue)
                continue;
            if (followUp is { } revisit)
            {
                found.Add(new HouseVisitLead(revisit.Tie, id, "house_feud", trail, ticks, revisit.Reopens));
                continue;
            }

            if (prospect is not { } meeting || meeting.Kind == "house_pact_review"
                && (long)World.Tick + ticks >= (long)World.HousePactEndOf(person, other) * CampaignWorld.TicksPerDay)
                continue;
            found.Add(new HouseVisitLead(meeting.Tie, id, meeting.Kind, trail, ticks));
        }

        return found.OrderByDescending(item => item.Trail.Day).ThenBy(item => item.TravelTicks).ThenBy(item => item.Person).ToArray();
    }

    internal PersonTrailClue? PersonTrailFor(Character actor, int person, int here) =>
        PersonTrailClues(actor, here).TryGetValue(person, out PersonTrailClue clue) ? clue : null;

    private Dictionary<int, PersonTrailClue> PersonTrailClues(Character actor, int here)
    {
        var trails = new Dictionary<int, PersonTrailClue>();
        int day = World.Day;
        if (World.SoulOf(actor.Id) is { } soul)
        {
            foreach (Memory memory in soul.Memories)
            {
                if (memory.Kind is (MemoryKind.Met or MemoryKind.HouseAccountsHeard) && memory.Other >= 0 && memory.Day >= 0 && memory.Day <= day
                    && day - memory.Day <= PersonMeetingClueDays && World.HasTown(memory.Region)
                    && (!trails.TryGetValue(memory.Other, out PersonTrailClue old) || memory.Day > old.Day
                        || memory.Day == old.Day && old.Source != PersonTrailSource.HouseMediation))
                {
                    PersonTrailSource source = memory.Kind == MemoryKind.HouseAccountsHeard ? PersonTrailSource.HouseMediation : PersonTrailSource.MetInTown;
                    trails[memory.Other] = new PersonTrailClue(memory.Region, memory.Day, source);
                }
            }
        }

        if (World.ExplorerOf(actor.Id) is { } explorer)
        {
            foreach (JournalEntry entry in explorer.Journal)
            {
                if (entry.Kind == JournalKind.NamedRoadGreeting && entry.Site >= 0 && entry.Day >= 0 && entry.Day <= day &&
                    day - entry.Day <= PersonMeetingClueDays && World.HasTown(entry.Region) &&
                    (!trails.TryGetValue(entry.Site, out PersonTrailClue old) || entry.Day > old.Day ||
                        (entry.Day == old.Day && old.Source == PersonTrailSource.RoadGreeting)))
                {
                    trails[entry.Site] = new PersonTrailClue(entry.Region, entry.Day, PersonTrailSource.RoadGreeting);
                }
            }
        }

        if (!World.HasTown(here))
        {
            return trails;
        }

        foreach (Rumour rumour in World.Rumours)
        {
            if (rumour.Subject < 0 || rumour.Planted || rumour.Debunked || rumour.Day < 0 || rumour.Day > day
                || day - rumour.Day > CampaignWorld.RumourDays
                || rumour.Kind is not (RumourKind.Homecoming or RumourKind.Learned or RumourKind.Wandered)
                || !World.HasTown(rumour.Region) || !World.RumourKnownAt(rumour, here))
            {
                continue;
            }

            if (!trails.TryGetValue(rumour.Subject, out PersonTrailClue old) || rumour.Day > old.Day
                || (rumour.Day == old.Day && old.Source is not (PersonTrailSource.MetInTown or PersonTrailSource.HouseMediation)))
            {
                trails[rumour.Subject] = new PersonTrailClue(rumour.Region, rumour.Day, PersonTrailSource.Rumour, here);
            }
        }

        return trails;
    }
}
