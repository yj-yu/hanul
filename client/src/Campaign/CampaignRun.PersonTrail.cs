using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    private const int PersonMeetingClueDays = 40;
    private readonly Dictionary<int, LocalizedText> _sagaGreetings = new();
    private readonly Dictionary<int, SagaBeatDef> _sagaGreetingTones = new();
    private (int Region, int Hero, int Entries)? _sagaGreetingSource;
    private SagaResidentGreeting? _residentSagaGreeting;
    private int _sagaGreetingTick = -1;
    private int _residentSagaSpeaker = -1;

    internal IReadOnlyDictionary<int, LocalizedText> SagaGreetingsAt(int region)
    {
        var source = (region, HeroId, World.SagaLog.Count);
        if (_sagaGreetingSource != source)
        {
            _sagaGreetingSource = source;
            _sagaGreetings.Clear();
            _sagaGreetingTones.Clear();
            _residentSagaGreeting = null;
            _sagaGreetingTick = -1;
            _residentSagaSpeaker = -1;
            for (int i = World.SagaLog.Count - 1; i >= 0; i--)
            {
                SagaEntry entry = World.SagaLog[i];
                if (entry.Hero != HeroId || entry.Region != region)
                    continue;

                SagaBeatDef beat = World.SagaBeats[entry.Beat];
                _residentSagaGreeting ??= beat.ResidentGreeting;
                if (entry.Subject >= 0 && beat.SubjectGreeting is { } greeting
                    && _sagaGreetings.TryAdd(entry.Subject, greeting) && beat.SubjectGreetingTone is not null)
                    _sagaGreetingTones.Add(entry.Subject, beat);
            }
        }

        if (_sagaGreetingTick == World.Tick)
            return _sagaGreetings;

        _sagaGreetingTick = World.Tick;
        foreach ((int subject, SagaBeatDef beat) in _sagaGreetingTones)
        {
            if (World.CharacterById(subject) is { } witness && beat.SubjectGreetingFor(witness.RelationWith(HeroId)) is { } greeting)
                _sagaGreetings[subject] = greeting;
        }
        if (_residentSagaGreeting is not { } local)
            return _sagaGreetings;

        if (_residentSagaSpeaker >= 0)
            _sagaGreetings.Remove(_residentSagaSpeaker);
        _residentSagaSpeaker = -1;

        // A resident can tell the town's version of what happened. Named witnesses keep their own accounts.
        foreach (Character person in World.People)
        {
            if (person.Region != region || person.Id == HeroId || World.IsHero(person.Id)
                || person.Follows >= 0 || person.Army >= 0 || person.Post is not (CharacterPost.Drifter or CharacterPost.Courtier)
                || !person.IsAdultAt(World.Day, World.DaysPerYear) || StationaryTownOf(person) != region
                || _sagaGreetings.ContainsKey(person.Id))
                continue;

            _residentSagaSpeaker = person.Id;
            _sagaGreetings.Add(person.Id, person.RelationWith(HeroId) <= -20 ? local.Guarded : local.Line);
            break;
        }

        return _sagaGreetings;
    }

    internal enum PersonTrailSource { MetInTown, RoadGreeting, Rumour, HouseMediation, RoadDirections }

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

    internal string RoadGuideTrailText(PersonTrailClue clue) =>
        Loc.F("안내를 들었을 때 {0}에서 나오는 길이었다 ({1}).", RegionName(clue.Region), DayOf(clue.Day * CampaignWorld.TicksPerDay));

    internal string PersonTrailText(PersonTrailClue trail)
    {
        string day = DayOf(trail.Day * CampaignWorld.TicksPerDay);
        string town = RegionName(trail.Region);
        return trail.Source switch
        {
            PersonTrailSource.MetInTown => Loc.F("{0}에 {1}에서 마지막으로 만났다.", day, town),
            PersonTrailSource.HouseMediation => Loc.F("{0}에 {1}에서 중재를 받았다.", day, town),
            PersonTrailSource.RoadGreeting => Loc.F("{0}에 {1}로 간다고 했다.", day, town),
            _ => Loc.F("{0}에 {1}에 들렀다는 소식.", day, town),
        };
    }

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
                if (entry.Kind is not (JournalKind.NamedRoadGreeting or JournalKind.RoadFoodDirections)
                    || entry.Site < 0 || entry.Day < 0 || entry.Day > day || day - entry.Day > PersonMeetingClueDays)
                    continue;

                bool directions = entry.Kind == JournalKind.RoadFoodDirections;
                int region = directions ? entry.Value : entry.Region;
                if (!World.HasTown(region) || directions && ((uint)entry.Region >= (uint)World.RegionCount
                    || World.WayBetween(region, entry.Region) < 0))
                    continue;

                if (!trails.TryGetValue(entry.Site, out PersonTrailClue old) || entry.Day > old.Day
                    || entry.Day == old.Day && old.Source is PersonTrailSource.RoadGreeting or PersonTrailSource.RoadDirections)
                {
                    trails[entry.Site] = new PersonTrailClue(region, entry.Day,
                        directions ? PersonTrailSource.RoadDirections : PersonTrailSource.RoadGreeting);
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
                || (rumour.Day == old.Day && old.Source is not (PersonTrailSource.MetInTown or PersonTrailSource.HouseMediation or PersonTrailSource.RoadDirections)))
            {
                trails[rumour.Subject] = new PersonTrailClue(rumour.Region, rumour.Day, PersonTrailSource.Rumour, here);
            }
        }

        return trails;
    }
}
