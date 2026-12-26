using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>A chance to tell the same guide what the traveller found at the recorded destination.</summary>
public readonly record struct RoadDirectionsReunion(int Guide, int Town, int Destination, int NoteDay)
{
    public int LastDay => NoteDay + CampaignWorld.RoadMemoryAccountDays;
}

/// <summary>A traveller ready to talk about the meal they were given.</summary>
public readonly record struct RoadFoodReunion(int Recipient, int Town, int GiftDay, int GiftOrigin);

/// <summary>
/// Life on the road: the events that befall people outside every court. They use the court-event content with the
/// subject "road"; a hero's player answers them, captains and chiefs answer by their nature, and the other person
/// in them is one of the subject's companions or a fellow traveller standing in the same place.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Odds in one that something befalls a given person of the road on a given day.</summary>
    public const int RoadEventOdds = 12;

    private const int DisplacementAccountDays = 45;
    internal const int RoadMemoryAccountDays = 24;
    private const int RoadAccountPairCooldownDays = 30;
    private List<CourtEventDef>? _roadEventDefs;
    private List<CourtEventDef>? _displacementEventDefs;
    private List<CourtEventDef>? _ordinaryRoadEventDefs;
    private List<CourtEventDef>? _shiftRoadEventDefs;
    private List<CourtEventDef>? _foodRoadEventDefs;
    private List<CourtEventDef>? _greetingRoadEventDefs;
    private List<CourtEventDef>? _directionsRoadEventDefs;
    private List<CourtEventDef>? _courtOnlyEventDefs;

    private IReadOnlyList<CourtEventDef> DirectionsRoadEvents =>
        _directionsRoadEventDefs ??= RoadEventDefs.Where(def => def.Other == "road_directions").ToList();

    private IReadOnlyList<CourtEventDef> FoodRoadEvents =>
        _foodRoadEventDefs ??= RoadEventDefs.Where(def => def.Other == "road_food").ToList();

    /// <summary>The events of the road, in content order.</summary>
    public IReadOnlyList<CourtEventDef> RoadEventDefs => _roadEventDefs ??= CourtEventDefs.Where(d => d.Subject == CourtEventSubject.Road && !d.ChainOnly && !d.Artifact).ToList();

    /// <summary>The events that happen at court, in content order.</summary>
    public IReadOnlyList<CourtEventDef> CourtOnlyEventDefs => _courtOnlyEventDefs ??= CourtEventDefs.Where(d => d.Subject != CourtEventSubject.Road && !d.ChainOnly && !d.Dilemma && !d.Artifact && !IsHouseMatter(d)).ToList();

    /// <summary>Whose road has events of its own: a hero outside every court, and anyone leading a band or a gang there.</summary>
    private bool RoadSubject(Character person) => RoadStoryParticipant(person) && (IsHero(person.Id) || person.Post != CharacterPost.Drifter);

    private bool RoadStoryParticipant(Character person) => person.IsAlive && person.Faction < 0
        && person.Post is (CharacterPost.Drifter or CharacterPost.Captain or CharacterPost.Chief)
        && person.IsAdultAt(Day, DaysPerYear);

    private void RoadEventsDaily()
    {
        IReadOnlyList<CourtEventDef> ordinary = _ordinaryRoadEventDefs ??= RoadEventDefs
            .Where(def => def.Other is not ("displaced" or "shared_shift" or "road_food" or "road_greeting" or "road_directions")).ToList();
        IReadOnlyList<CourtEventDef> displaced = _displacementEventDefs ??= RoadEventDefs.Where(def => def.Other == "displaced").ToList();
        IReadOnlyList<CourtEventDef> shifts = _shiftRoadEventDefs ??= RoadEventDefs.Where(def => def.Other == "shared_shift").ToList();
        IReadOnlyList<CourtEventDef> gifts = FoodRoadEvents;
        IReadOnlyList<CourtEventDef> greetings = _greetingRoadEventDefs ??= RoadEventDefs.Where(def => def.Other == "road_greeting").ToList();
        Dictionary<int, (Character Person, Memory Flight)>? residents = null;
        Dictionary<(int Town, int Giver), List<(Character Person, Memory Gift)>>? recipients = null;
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (!RoadSubject(person) || Awaiting(person.Id))
            {
                continue;
            }

            int region = LocationOf(person);
            if (AtRestForSaga(person) && !IsBusy(person) && CityAt(region) is not null)
            {
                if (displaced.Count > 0)
                {
                    residents ??= DisplacedResidents();
                    if (residents.TryGetValue(region, out var resident) && FireRoadEvent(person, displaced, resident.Person.Id))
                    {
                        SoulOf(resident.Person.Id)!.Remember(new Memory(Day, MemoryKind.DisplacementDiscussed,
                            person.Id, resident.Flight.Region, resident.Flight.Day));
                        residents.Remove(region);
                        continue;
                    }
                }

                if (shifts.Count > 0 && TryTellShiftStory(person, region, shifts, autonomous: false))
                {
                    continue;
                }

                if (gifts.Count > 0)
                {
                    recipients ??= RoadFoodRecipients();
                    if (recipients.TryGetValue((region, person.Id), out var meetings)
                        && (!IsHero(person.Id) || meetings.Count == 1)
                        && !IsAsleep(person) && TellRoadFoodStory(person, meetings[0].Person, meetings[0].Gift))
                        continue;
                }

                if (ResolveRoadDirectionsAtDaybreak(person))
                    continue;

                if (greetings.Count > 0 && TryTellGreetingStory(person, region, greetings))
                {
                    continue;
                }
            }

            if (ordinary.Count > 0 && Random.NextInt(RoadEventOdds) == 0)
            {
                FireRoadEvent(person, ordinary);
            }
        }

        if (shifts.Count > 0)
        {
            TellLocalWorkStories(shifts);
        }
    }

    private void TellLocalWorkStories(IReadOnlyList<CourtEventDef> shifts)
    {
        // Work crews have their own stories even when neither worker is played.
        foreach (Character person in _people)
        {
            if (person.Post != CharacterPost.Drifter || IsHero(person.Id) || !RoadStoryParticipant(person)
                || Awaiting(person.Id) || CityAt(person.Region) is null || !AtRestForSaga(person) || IsBusy(person))
            {
                continue;
            }

            TryTellShiftStory(person, person.Region, shifts, autonomous: true);
        }
    }

    private bool TryTellShiftStory(Character person, int region, IReadOnlyList<CourtEventDef> shifts, bool autonomous)
    {
        if (RecentCoworker(person, region, autonomous) is not { } shift || !FireRoadEvent(person, shifts, shift.Other))
        {
            return false;
        }

        RememberRoadAccount(person.Id, shift.Other, shift, MemoryKind.SharedShiftDiscussed);
        RememberRoadAccount(shift.Other, person.Id, shift, MemoryKind.SharedShiftDiscussed);
        return true;
    }

    /// <summary>The home named in this displacement account, as it was recorded when the scene opened.</summary>
    public int DisplacementOriginOf(PendingCourtEvent pending)
    {
        if (SoulOf(pending.Other) is not { } soul)
        {
            return -1;
        }

        for (int i = soul.Memories.Count - 1; i >= 0 && soul.Memories[i].Day >= pending.Day; i--)
        {
            Memory memory = soul.Memories[i];
            if (memory.Day == pending.Day && memory.Kind == MemoryKind.DisplacementDiscussed && memory.Other == pending.Subject)
            {
                return memory.Region;
            }
        }

        return -1;
    }

    private Dictionary<int, (Character Person, Memory Flight)> DisplacedResidents()
    {
        var residents = new Dictionary<int, (Character, Memory)>();
        foreach (Character person in _people)
        {
            if (person.Post != CharacterPost.Drifter || person.Follows >= 0 || person.Army >= 0
                || !person.IsAdultAt(Day, DaysPerYear) || IsHero(person.Id) || !AtRestForSaga(person) || CityAt(person.Region) is null
                || SoulOf(person.Id) is not { } soul || residents.ContainsKey(person.Region))
            {
                continue;
            }

            for (int i = soul.Memories.Count - 1; i >= 0; i--)
            {
                Memory memory = soul.Memories[i];
                if (Day - memory.Day > DisplacementAccountDays)
                {
                    break;
                }

                if (memory.Kind is MemoryKind.DisplacedByHardship or MemoryKind.DisplacedByMarketHunger)
                {
                    MemoryKind returnKind = memory.Kind == MemoryKind.DisplacedByHardship
                        ? MemoryKind.ReturnedAfterRelief : MemoryKind.ReturnedAfterMarketRecovery;
                    if (memory.Region != person.Region && !soul.Memories.Skip(i + 1).Any(later => later.Region == memory.Region
                        && (later.Kind == returnKind || (later.Kind == MemoryKind.DisplacementDiscussed && later.Value == memory.Day))))
                    {
                        residents.Add(person.Region, (person, memory));
                    }

                    break;
                }
            }
        }

        return residents;
    }

    private Memory? RecentCoworker(Character subject, int region, bool autonomous)
    {
        if (SoulOf(subject.Id) is not { } soul)
        {
            return null;
        }

        foreach (Memory work in RecentRoadAccounts(soul, MemoryKind.SharedMarketShift, MemoryKind.SharedShiftDiscussed))
        {
            if (work.Other != subject.Id && CharacterById(work.Other) is { } other && !IsBusy(other)
                && (!autonomous || !IsHero(other.Id)) && SagaSubjectIsHere(other.Id, region)
                && SoulOf(other.Id)?.Memories.Any(item => item.Kind == MemoryKind.SharedMarketShift && item.Day == work.Day
                    && item.Other == subject.Id && item.Region == work.Region) == true)
            {
                return work;
            }
        }

        return null;
    }

    private bool ResolveRoadDirectionsAtDaybreak(Character hero)
    {
        using var choices = RoadDirectionsReunions(hero).GetEnumerator();
        if (!choices.MoveNext())
            return false;

        RoadDirectionsReunion only = choices.Current;
        return !choices.MoveNext() && TellDirectionsStory(hero, only);
    }

    /// <summary>Guides available here to hear about the places they recommended, newest advice first.</summary>
    public IEnumerable<RoadDirectionsReunion> RoadDirectionsReunions(Character hero, int guideId = -1)
    {
        if (!AtRestForSaga(hero) || IsBusy(hero) || Awaiting(hero.Id) || CityAt(LocationOf(hero)) is null)
            yield break;

        int town = LocationOf(hero);
        foreach (JournalEntry note in UnfinishedRoadDirections(hero))
        {
            if ((guideId < 0 || note.Site == guideId) && CharacterById(note.Site) is { } guide && !IsBusy(guide)
                && SagaSubjectIsHere(guide.Id, town)
                && DirectionsRoadEvents.Any(def => RoadEventFits(def, hero, guide.Id)))
                yield return new RoadDirectionsReunion(guide.Id, town, note.Region, note.Day);
        }
    }

    /// <summary>Visited places the player can still tell their original guide about, newest first.</summary>
    public IEnumerable<JournalEntry> UnfinishedRoadDirections(Character hero, int guideId = -1)
    {
        if (!IsHero(hero.Id) || !RoadStoryParticipant(hero) || DirectionsRoadEvents.Count == 0
            || ExplorerOf(hero.Id) is not { } explorer)
            yield break;

        var latest = new Dictionary<(int Guide, int Destination), int>();
        for (int i = explorer.Journal.Count - 1; i >= 0; i--)
        {
            JournalEntry note = explorer.Journal[i];
            if (guideId >= 0 && note.Site != guideId)
                continue;
            var key = (note.Site, note.Region);
            if (note.Kind == JournalKind.RoadDirectionsDiscussed)
            {
                if (!latest.TryGetValue(key, out int sourceDay) || sourceDay < note.Value)
                    latest[key] = note.Value;
                continue;
            }

            if (note.Kind != JournalKind.RoadFoodDirections || Day - note.Day is < 1 or > RoadMemoryAccountDays
                || (uint)note.Region >= (uint)RegionCount || explorer.Regions[note.Region] != RegionKnowledge.Visited
                || (latest.TryGetValue(key, out int newerDay) && newerDay >= note.Day)
                || note.Site == hero.Id || CharacterById(note.Site) is not { IsAlive: true })
                continue;

            latest[key] = note.Day;
            yield return note;
        }
    }

    private bool TellDirectionsStory(Character hero, RoadDirectionsReunion reunion)
    {
        if (ExplorerOf(hero.Id) is not { } explorer || !FireRoadEvent(hero, DirectionsRoadEvents, reunion.Guide))
            return false;

        RememberDirectionsReunion(hero, explorer, reunion.Guide, reunion.Destination, reunion.NoteDay, reunion.Town);
        return true;
    }

    private void RememberDirectionsReunion(Character hero, Explorer explorer, int guide, int destination, int noteDay, int where)
    {
        AddJournal(explorer, JournalKind.RoadDirectionsDiscussed, destination, guide, noteDay);
        SoulOf(hero.Id)?.Remember(new Memory(Day, MemoryKind.RoadDirectionsReunionHeld, guide, where, destination));
    }

    private void TellRoadDirectionsReunion(TellRoadDirectionsReunionCommand command)
    {
        if (CharacterById(HeroOf(command.PlayerId)) is { } hero && RoadDirectionsReunions(hero).Contains(command.Reunion))
            TellDirectionsStory(hero, command.Reunion);
    }

    /// <summary>The destination someone discussed with the named guide during that day’s reunion.</summary>
    public int? RoadDirectionsReunionDestination(int hero, int guide, int day)
    {
        if (ExplorerOf(hero) is not { } explorer)
            return null;

        for (int i = explorer.Journal.Count - 1; i >= 0; i--)
        {
            JournalEntry note = explorer.Journal[i];
            if (note.Kind == JournalKind.RoadDirectionsDiscussed && note.Site == guide && note.Day == day
                && (uint)note.Region < (uint)RegionCount)
                return note.Region;
        }
        return null;
    }

    private bool TryTellGreetingStory(Character subject, int region, IReadOnlyList<CourtEventDef> greetings)
    {
        if (SoulOf(subject.Id) is not { } soul)
        {
            return false;
        }

        foreach (Memory meeting in RecentRoadAccounts(soul, MemoryKind.MetOnRoad, MemoryKind.RoadGreetingDiscussed))
        {
            if (meeting.Other == subject.Id || CharacterById(meeting.Other) is not { } other
                || IsBusy(other) || !SagaSubjectIsHere(other.Id, region) || SoulOf(other.Id) is not { } witness)
            {
                continue;
            }

            if (witness.LastWith(subject.Id, MemoryKind.RoadGreetingDiscussed) > Day - RoadAccountPairCooldownDays
                || witness.LastWith(subject.Id, MemoryKind.ReceivedRoadFood) >= meeting.Day
                || !witness.Memories.Any(item => item.Kind == MemoryKind.MetOnRoad && item.Day == meeting.Day
                    && item.Other == subject.Id && item.Value == meeting.Value)
                || !FireRoadEvent(subject, greetings, other.Id))
            {
                continue;
            }

            RememberRoadAccount(subject.Id, other.Id, meeting, MemoryKind.RoadGreetingDiscussed);
            RememberRoadAccount(other.Id, subject.Id, meeting, MemoryKind.RoadGreetingDiscussed);
            return true;
        }

        return false;
    }

    private Dictionary<(int Town, int Giver), List<(Character Person, Memory Gift)>> RoadFoodRecipients()
    {
        var recipients = new Dictionary<(int, int), List<(Character, Memory)>>();
        foreach (Character person in _people)
        {
            HashSet<int>? givers = null;
            foreach (Memory gift in RoadFoodGiftsInTown(person))
            {
                if (!(givers ??= []).Add(gift.Other))
                    continue;

                var key = (person.Region, gift.Other);
                if (!recipients.TryGetValue(key, out var meetings))
                    recipients[key] = meetings = [];
                meetings.Add((person, gift));
            }
        }
        return recipients;
    }

    private IEnumerable<Memory> RoadFoodGiftsInTown(Character person) =>
        CityAt(person.Region) is not null && AtRestForSaga(person) && !IsBusy(person) && !IsAsleep(person)
        && person.Follows < 0 && person.Army < 0 && SoulOf(person.Id) is { } soul
            ? RecentRoadAccounts(soul, MemoryKind.ReceivedRoadFood, MemoryKind.RoadFoodDiscussed)
                .Where(gift => gift.Other >= 0 && gift.Other != person.Id)
            : [];

    private bool CanStartRoadFoodReunion(Character hero) =>
        IsHero(hero.Id) && RoadSubject(hero) && AtRestForSaga(hero) && !IsBusy(hero) && !IsAsleep(hero)
        && !Awaiting(hero.Id) && CityAt(LocationOf(hero)) is not null
        && FoodRoadEvents.Any(def => RoadEventFits(def, hero, hero.Id));

    /// <summary>The latest meal this person can talk about with the hero in the current town.</summary>
    public RoadFoodReunion? RoadFoodReunionWith(Character hero, Character recipient) =>
        RoadFoodMeetingWith(hero, recipient)?.Reunion;

    private (RoadFoodReunion Reunion, Memory Gift)? RoadFoodMeetingWith(Character hero, Character recipient)
    {
        if (!CanStartRoadFoodReunion(hero) || LocationOf(hero) != recipient.Region)
            return null;

        foreach (Memory gift in RoadFoodGiftsInTown(recipient))
        {
            if (gift.Other == hero.Id)
                return (new RoadFoodReunion(recipient.Id, recipient.Region, gift.Day, gift.Region), gift);
        }
        return null;
    }

    private void TellRoadFoodReunion(TellRoadFoodReunionCommand command)
    {
        if (CharacterById(HeroOf(command.PlayerId)) is not { } hero
            || CharacterById(command.Reunion.Recipient) is not { } recipient
            || RoadFoodMeetingWith(hero, recipient) is not { } meeting || meeting.Reunion != command.Reunion)
            return;

        TellRoadFoodStory(hero, recipient, meeting.Gift);
    }

    private bool TellRoadFoodStory(Character giver, Character recipient, Memory gift)
    {
        if (!FireRoadEvent(giver, FoodRoadEvents, recipient.Id))
            return false;

        RememberRoadAccount(recipient.Id, giver.Id, gift, MemoryKind.RoadFoodDiscussed);
        return true;
    }

    private IEnumerable<Memory> RecentRoadAccounts(Soul soul, MemoryKind sourceKind, MemoryKind discussedKind)
    {
        for (int i = soul.Memories.Count - 1; i >= 0 && Day - soul.Memories[i].Day <= RoadMemoryAccountDays; i--)
        {
            Memory source = soul.Memories[i];
            if (source.Kind == sourceKind && source.Day < Day
                && !soul.Memories.Skip(i + 1).Any(later => later.Kind == discussedKind
                    && (later.Kind != MemoryKind.RoadFoodDiscussed || later.Value >= 0) // A giver's directions do not repay a meal.
                    && later.Other == source.Other
                    && (Day - later.Day < RoadAccountPairCooldownDays || (later.Value == source.Day && later.Region == source.Region))))
            {
                yield return source;
            }
        }
    }

    private void RememberRoadAccount(int person, int other, Memory source, MemoryKind discussed) =>
        SoulOf(person)?.Remember(new Memory(Day, discussed, other, source.Region, source.Day));

    private bool FireRoadEvent(Character subject, IReadOnlyList<CourtEventDef> defs, int forcedOther = -1)
    {
        int total = 0;
        for (int d = 0; d < defs.Count; d++)
        {
            if (RoadEventFits(defs[d], subject, forcedOther))
            {
                total += defs[d].Weight;
            }
        }

        if (total == 0)
        {
            return false;
        }

        int roll = forcedOther >= 0 && defs.Count == 1 ? 0 : Random.NextInt(total);
        CourtEventDef? def = null;
        for (int d = 0; d < defs.Count && def is null; d++)
        {
            if (!RoadEventFits(defs[d], subject, forcedOther))
            {
                continue;
            }

            if (roll < defs[d].Weight)
            {
                def = defs[d];
            }

            roll -= defs[d].Weight;
        }

        def ??= defs[0];
        int other = forcedOther >= 0 ? forcedOther : def.Other is null ? -1 : RoadOther(subject, def.Other == "rival");
        var pending = new PendingCourtEvent(_nextCourtEventId++, def.Id, subject.Id, other, -1, Day, Day + CourtEventDays);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.CourtEventFired, LocationOf(subject), -1, -1, -1, subject.Id, other, Value: IndexOfEvent(def.Id), Amount: pending.Id));
        if (IsHero(subject.Id))
        {
            _pendingCourtEvents.Add(pending);
        }
        else
        {
            Resolve(pending, NaturalChoice(def, subject));
        }

        return true;
    }

    private bool RoadEventFits(CourtEventDef def, Character subject, int forcedOther) =>
        subject.Stress >= def.MinStress && (!def.Married || subject.Spouse >= 0) && HasAnyTrait(subject, def.RequiresTraits)
        && (forcedOther >= 0 || def.Other is null || RoadOther(subject, def.Other == "rival") >= 0);

    /// <summary>
    /// The other person of a road event: the companion the subject likes least or best, or failing a company, a grown
    /// drifter standing in the same place. Ties go to the lower id.
    /// </summary>
    private int RoadOther(Character subject, bool rival)
    {
        int pick = -1;
        int best = int.MinValue;
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (person.IsAlive && person.Post == CharacterPost.Companion && person.Follows == subject.Id)
            {
                int score = rival ? -subject.RelationWith(person.Id) : subject.RelationWith(person.Id);
                if (score > best)
                {
                    best = score;
                    pick = person.Id;
                }
            }
        }

        if (pick >= 0)
        {
            return pick;
        }

        int where = LocationOf(subject);
        if (where < 0)
        {
            return -1;
        }

        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (person.Id == subject.Id || !person.IsAlive || person.Post != CharacterPost.Drifter || person.Region != where || !person.IsAdultAt(Day, DaysPerYear))
            {
                continue;
            }

            int score = rival ? -subject.RelationWith(person.Id) : subject.RelationWith(person.Id);
            if (score > best)
            {
                best = score;
                pick = person.Id;
            }
        }

        return pick;
    }
}
