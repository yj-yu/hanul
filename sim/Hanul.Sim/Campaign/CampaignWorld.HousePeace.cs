using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

public readonly record struct HousePeace(int HouseA, int HouseB, int WitnessA, int WitnessB,
    int DelegateA, int DelegateB, int Region, int Day);

public readonly record struct HousePeaceRecord(HousePeace Peace, int OtherHouse, HouseTieBranch Branch, bool FeudReturned);

public readonly record struct HousePeaceMeal(HousePeace Peace, int Guest, int Town);

public readonly record struct HouseMealSupport(Memory Meal, int Kin = -1);

public readonly record struct HouseWeddingRecollection(Memory Wedding, int? FeudDay);

public readonly record struct HouseWeddingSupport(int First, int Second);

public sealed record ShareHousePeaceMealCommand : SimCommand
{
    public required HousePeaceMeal Meal { get; init; }
}

public sealed partial class CampaignWorld
{
    private const uint HousePeaceTag = 0x43414550; // PEAC
    private const int RememberedHousePeaceTrust = 6;
    private const int PersonalPeaceReconciliationTrust = 6;
    private const int MinimumPeaceWitnessTrust = 12;
    private const int SharedMealMarriageBonus = 10;
    public const int HousePeaceMealSilver = 4;
    public const int HousePeaceMealHours = 2;
    public const int HousePeaceMealRegard = 5;
    private readonly SortedDictionary<(int A, int B), HousePeace> _housePeace = new();

    private void RememberHousePeace(HouseConnection source, Character first, Character second, int region) =>
        _housePeace[(source.HouseA, source.HouseB)] = new HousePeace(source.HouseA, source.HouseB,
            source.WitnessA, source.WitnessB, first.Id, second.Id, region, Day);

    /// <summary>The last reconciliation for each pair of houses, including a person's inherited lines.</summary>
    public IReadOnlyList<HousePeaceRecord> HousePeaceOf(Character person)
    {
        if (_housePeace.Count == 0)
            return [];

        Span<HouseLineEntry> line = stackalloc HouseLineEntry[HouseLineSize];
        line = line[..DescribeHouseLine(person, line)];
        var records = new List<HousePeaceRecord>();
        foreach (var (pair, peace) in _housePeace)
        {
            int first = FindHouseBranch(line, pair.A);
            int second = FindHouseBranch(line, pair.B);
            if (first < 0 && second < 0)
                continue;

            bool fromFirst = first >= 0 && (second < 0 || first <= second);
            bool renewed = _houseConnections.TryGetValue(pair, out HouseConnection tie) && HouseRegard(tie) < 0;
            records.Add(new HousePeaceRecord(peace, fromFirst ? pair.B : pair.A,
                line[fromFirst ? first : second].Branch, renewed));
        }

        return records;
    }

    /// <summary>The latest peace that two people remember from opposite sides of their family lines.</summary>
    public (HousePeace Peace, int? FeudDay)? HousePeaceBetween(Character first, Character second)
    {
        if (_housePeace.Count == 0 || first.Id == second.Id || !first.IsAlive || !second.IsAlive)
            return null;

        Span<HouseLineEntry> firstLine = stackalloc HouseLineEntry[HouseLineSize];
        Span<HouseLineEntry> secondLine = stackalloc HouseLineEntry[HouseLineSize];
        firstLine = firstLine[..DescribeHouseLine(first, firstLine)];
        secondLine = secondLine[..DescribeHouseLine(second, secondLine)];
        HousePeace? latest = null;
        foreach (HouseLineEntry home in firstLine)
        {
            foreach (HouseLineEntry guest in secondLine)
            {
                var pair = HousePair(home.House, guest.House);
                if (home.House == guest.House || !_housePeace.TryGetValue(pair, out HousePeace peace)
                    || FindHouseBranch(firstLine, guest.House) >= 0 && FindHouseBranch(secondLine, home.House) >= 0)
                    continue;

                if (latest is not { } prior || peace.Day > prior.Day
                    || peace.Day == prior.Day && pair.CompareTo((prior.HouseA, prior.HouseB)) < 0)
                    latest = peace;
            }
        }

        if (latest is not { } agreement)
            return null;

        int? feudDay = _houseConnections.TryGetValue((agreement.HouseA, agreement.HouseB), out HouseConnection tie)
            && HouseRegard(tie) < 0 ? tie.Day : null;
        return (agreement, feudDay);
    }

    public HousePeace? HousePeacePrecedent(PendingCourtEvent pending) =>
        CharacterById(pending.Subject) is { } subject && CharacterById(pending.Other) is { } other
        && _content.TryGetCourtEvent(pending.EventId, out var def) && def is not null && IsHouseMatter(def)
        && ActiveHouseMatter(pending, def, subject, other) is { } matter
        && _housePeace.TryGetValue((matter.Tie.HouseA, matter.Tie.HouseB), out HousePeace peace) ? peace : null;

    /// <summary>A meal that gives the listener a reason to trust the proposal.</summary>
    public HouseMealSupport? HouseMealPrecedent(PendingCourtEvent pending) =>
        HousePeacePrecedent(pending) is { } peace && CharacterById(pending.Subject) is { } subject
        && CharacterById(pending.Other) is { } other ? PeaceMealSupport(subject, other, peace) : null;

    public ChildhoodEpisode? HouseLessonPrecedent(PendingCourtEvent pending, CourtEffectKind kind) =>
        HousePeacePrecedent(pending) is { } peace && CharacterById(pending.Subject) is { } subject
        && CharacterById(pending.Other) is { } other ? PeaceLessonSupport(subject, other, peace, kind) : null;

    private ChildhoodEpisode? PeaceLessonSupport(Character subject, Character other, HousePeace peace, CourtEffectKind kind)
    {
        if (kind is not (CourtEffectKind.HouseReconciliation or CourtEffectKind.HouseTruce))
            return null;

        ChildhoodResponse response = kind == CourtEffectKind.HouseReconciliation
            ? ChildhoodResponse.HearThem : ChildhoodResponse.GiveResponsibility;
        return ChildhoodPeaceAccount(subject, peace, response) ?? ChildhoodPeaceAccount(other, peace, response);
    }

    private ChildhoodEpisode? ChildhoodPeaceAccount(Character person, HousePeace peace, ChildhoodResponse response)
    {
        if (CharacterById(person.Father) is not { } father || CharacterById(person.Mother) is not { } mother
            || WeddingMemory(father, mother.Id) is not { } wedding || WeddingMemory(mother, father.Id) is not { } counterpart
            || wedding.Day != counterpart.Day || wedding.Value != counterpart.Value || wedding.Region != counterpart.Region
            || wedding.Value > peace.Day || !WeddingJoinsHouses(father, mother, peace))
            return null;

        foreach (ChildhoodEpisode episode in ChildhoodOf(person.Id))
            if (episode.Example == ChildhoodExample.HousePeace && episode.Response == response
                && episode.Day >= wedding.Day && (episode.Teacher == father.Id || episode.Teacher == mother.Id))
                return episode;

        return null;
    }

    public HouseWeddingSupport? HouseWeddingPrecedent(PendingCourtEvent pending) =>
        HousePeacePrecedent(pending) is { } peace && CharacterById(pending.Subject) is { } subject
        && CharacterById(pending.Other) is { } other ? PeaceWeddingSupport(subject, other, peace) : null;

    private HouseWeddingSupport? PeaceWeddingSupport(Character subject, Character other, HousePeace peace)
    {
        int where = LocationOf(subject);
        if (LocationOf(other) != where || !HasTown(where))
            return null;

        foreach (Character first in _people)
        {
            if (first.Spouse < 0 || !TrustedRepresentative(subject, first) || CharacterById(first.Spouse) is not { } second
                || second.Spouse != first.Id || !TrustedRepresentative(other, second)
                || first.RelationWith(second.Id) < MinimumPeaceWitnessTrust
                || second.RelationWith(first.Id) < MinimumPeaceWitnessTrust
                || WeddingMemory(first, second.Id) is not { } wedding || WeddingMemory(second, first.Id) is not { } counterpart
                || wedding.Day != counterpart.Day || wedding.Value != peace.Day || counterpart.Value != peace.Day
                || wedding.Region != peace.Region || counterpart.Region != peace.Region || !WeddingJoinsHouses(first, second, peace))
                continue;

            return new HouseWeddingSupport(first.Id, second.Id);
        }
        return null;

        bool TrustedRepresentative(Character delegatePerson, Character relative) => relative.Id == delegatePerson.Id
            || AreKin(delegatePerson, relative) && !IsHero(relative.Id)
                && delegatePerson.RelationWith(relative.Id) >= MinimumPeaceWitnessTrust
                && LocationOf(relative) == where && CanDiscussHouseMatter(relative) && !IsAsleep(relative);
    }

    private bool WeddingJoinsHouses(Character first, Character second, HousePeace peace)
    {
        Span<HouseLineEntry> firstLine = stackalloc HouseLineEntry[HouseLineSize];
        Span<HouseLineEntry> secondLine = stackalloc HouseLineEntry[HouseLineSize];
        firstLine = firstLine[..DescribeHouseLine(first, firstLine)];
        secondLine = secondLine[..DescribeHouseLine(second, secondLine)];
        bool firstA = FindHouseBranch(firstLine, peace.HouseA) >= 0;
        bool firstB = FindHouseBranch(firstLine, peace.HouseB) >= 0;
        bool secondA = FindHouseBranch(secondLine, peace.HouseA) >= 0;
        bool secondB = FindHouseBranch(secondLine, peace.HouseB) >= 0;
        return (firstA && secondB || firstB && secondA) && !(firstA && firstB && secondA && secondB);
    }

    private HouseMealSupport? PeaceMealSupport(Character subject, Character other, HousePeace peace)
    {
        if (SharedPeaceMeal(subject, other, peace) is { } shared)
            return new HouseMealSupport(shared);

        int where = LocationOf(other);
        if (LocationOf(subject) != where || !HasTown(where) || SoulOf(subject.Id) is not { } soul)
            return null;

        HouseMealSupport? best = null;
        int bestTrust = MinimumPeaceWitnessTrust;
        foreach (Memory meal in soul.Memories)
        {
            if (meal.Kind != MemoryKind.SharedHousePeaceMeal || meal.Value != peace.Day || meal.Day <= peace.Day
                || meal.Other == other.Id || CharacterById(meal.Other) is not { } kin || !AreKin(kin, other)
                || IsHero(kin.Id) || LocationOf(kin) != where || !CanDiscussHouseMatter(kin) || IsAsleep(kin)
                || kin.RelationWith(subject.Id) < 0)
                continue;

            int trust = other.RelationWith(kin.Id);
            if (trust < bestTrust || trust == bestTrust && best is { } prior && kin.Id >= prior.Kin
                || HousePeaceBetween(subject, kin)?.Peace != peace
                || SharedPeaceMeal(subject, kin, peace) is not { } sharedWithKin)
                continue;

            best = new HouseMealSupport(sharedWithKin, kin.Id);
            bestTrust = trust;
        }
        return best;
    }

    private Memory? SharedPeaceMeal(Character first, Character second, HousePeace peace)
    {
        if (PeaceMealMemory(first, second.Id, peace) is not { } meal
            || PeaceMealMemory(second, first.Id, peace) is not { } response
            || meal.Day != response.Day || meal.Region != response.Region)
            return null;

        return meal;
    }

    /// <summary>A town invitation under a peace both households still recognise.</summary>
    public HousePeaceMeal? QuoteHousePeaceMeal(Character host, Character guest)
    {
        if (_housePeace.Count == 0 || host.Id == guest.Id || host.Silver < HousePeaceMealSilver
            || guest.RelationWith(host.Id) < -10
            || !CanDiscussHouseMatter(host) || !CanDiscussHouseMatter(guest) || IsAsleep(host) || IsAsleep(guest)
            || LocationOf(host) != LocationOf(guest) || CityAt(LocationOf(host)) is null)
            return null;

        if (HousePeaceBetween(host, guest) is not { FeudDay: null, Peace: var peace }
            || Day <= peace.Day || HouseConnectionOf(host, guest) is { Regard: < 0 }
            || IsPeaceDelegate(peace, host.Id) && IsPeaceDelegate(peace, guest.Id)
            || SoulOf(host.Id) is null || SoulOf(guest.Id) is null || RemembersPeaceMeal(host, guest, peace))
            return null;

        return new HousePeaceMeal(peace, guest.Id, LocationOf(host));
    }

    private bool RemembersPeaceMeal(Character first, Character second, HousePeace peace) =>
        PeaceMealMemory(first, second.Id, peace).HasValue || PeaceMealMemory(second, first.Id, peace).HasValue;

    private Memory? PeaceMealMemory(Character person, int guest, HousePeace peace)
    {
        if (SoulOf(person.Id) is not { } soul)
            return null;

        foreach (Memory memory in soul.Memories)
            if (memory.Kind == MemoryKind.SharedHousePeaceMeal && memory.Other == guest && memory.Value == peace.Day
                && memory.Day > peace.Day)
                return memory;
        return null;
    }

    /// <summary>An inherited peace that can support a match the two people would consider.</summary>
    public (HousePeace Agreement, bool SharedMeal)? HouseMarriagePeace(Character first, Character second)
    {
        if (_housePeace.Count == 0 || first.RelationWith(second.Id) < 0 || second.RelationWith(first.Id) < 0
            || HousePeaceBetween(first, second) is not { FeudDay: null, Peace: var peace }
            || IsPeaceDelegate(peace, first.Id) && IsPeaceDelegate(peace, second.Id) && !SharedRefusalBeforePeace(first, second, peace)
            || HouseConnectionOf(first, second) is { Regard: < 0 })
            return null;

        return (peace, RemembersPeaceMeal(first, second, peace));
    }

    private int HouseMarriagePeaceBonus(Character first, Character second)
    {
        if (HouseMarriagePeace(first, second) is not { Agreement: var agreement, SharedMeal: var meal })
            return 0;

        int peace = meal ? SharedMealMarriageBonus : 6;
        return peace + (SharedRefusalBeforePeace(first, second, agreement) ? 4 : 0);
    }

    /// <summary>Both people remember a match refused before their houses reached the current peace.</summary>
    public bool ReopenedHouseMatch(Character first, Character second) =>
        first.Spouse < 0 && second.Spouse < 0 && HouseMarriagePeace(first, second) is { Agreement: var peace }
        && SharedRefusalBeforePeace(first, second, peace);

    private bool SharedRefusalBeforePeace(Character first, Character second, HousePeace peace) =>
        SoulOf(first.Id)?.LastWith(second.Id, MemoryKind.HouseMatchRemembered) is >= 0 and var firstDay && firstDay <= peace.Day
        && SoulOf(second.Id)?.LastWith(first.Id, MemoryKind.HouseMatchRemembered) is >= 0 and var secondDay && secondDay == firstDay;

    private void RememberMarriageUnderHousePeace(Character first, Character second, int region)
    {
        if (HouseMarriagePeace(first, second) is { Agreement: var peace })
        {
            EnsureSouls();
            SoulOf(first.Id)!.Remember(new Memory(Day, MemoryKind.MarriedUnderHousePeace, second.Id, peace.Region, peace.Day));
            SoulOf(second.Id)!.Remember(new Memory(Day, MemoryKind.MarriedUnderHousePeace, first.Id, peace.Region, peace.Day));
            int venue = region >= 0 ? region : Math.Max(0, LocationOf(second));
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.HousePeaceHonoredAtMarriage, venue, -1, -1,
                first.Faction, first.Id, second.Id, Value: peace.Region));
        }
    }

    /// <summary>A spouse's account of the accord behind the wedding, even if the houses later fall out.</summary>
    public HouseWeddingRecollection? RememberedHouseWedding(Character speaker, Character spouse)
    {
        if (!speaker.IsAlive || !spouse.IsAlive || speaker.Spouse != spouse.Id || spouse.Spouse != speaker.Id
            || WeddingMemory(speaker, spouse.Id) is not { } wedding)
            return null;

        int? feud = HouseConnectionOf(speaker, spouse) is { Regard: < 0 } current && current.Day >= wedding.Day
            ? current.Day : null;
        return new HouseWeddingRecollection(wedding, feud);
    }

    private Memory? WeddingMemory(Character person, int spouse) =>
        SoulOf(person.Id)?.Memories.FindLast(memory => memory.Kind == MemoryKind.MarriedUnderHousePeace && memory.Other == spouse)
            is { Kind: MemoryKind.MarriedUnderHousePeace } wedding ? wedding : null;

    private readonly record struct HouseFaithProtection(HousePeace Peace, int Teacher = -1, bool Inherited = false)
    {
        public bool HasWrittenAccount => Teacher >= 0 || Inherited;
    }

    private HouseFaithProtection? HousePeaceInFaith(
        Character believer, Character ruler, int faith, int proposedFaith)
    {
        if (_housePeace.Count == 0 || faith < 0 || proposedFaith < 0 || faith == proposedFaith
            || _faithDefs[faith].Secret || _faithDefs[proposedFaith].Secret || HostilityOf(faith, proposedFaith) < 2
            || believer.RelationWith(ruler.Id) < 0 || ruler.RelationWith(believer.Id) < 0
            || HousePeaceBetween(believer, ruler) is not { FeudDay: null, Peace: var peace }
            || HouseConnectionOf(believer, ruler) is { Regard: < 0 or >= HouseConnectionThreshold })
            return null;

        if (PietyFacet(ruler) < ZealousFacet || RemembersPeaceMeal(believer, ruler, peace))
            return new HouseFaithProtection(peace);

        // A ruler who would not make a personal concession can still hear a trusted member of court
        // read both households' accounts of the accord.
        if (ruler.RelationWith(believer.Id) >= MinimumPeaceWitnessTrust
            && ChildhoodPeaceAccount(believer, peace, ChildhoodResponse.GiveResponsibility) is { } account)
            return new HouseFaithProtection(peace, account.Teacher);

        return HasInheritedFaithAccord(believer, ruler, faith, peace) ? new HouseFaithProtection(peace, Inherited: true) : null;
    }

    private bool HasInheritedFaithAccord(Character believer, Character ruler, int faith, HousePeace peace)
    {
        if (believer.Faction != ruler.Faction || SoulOf(believer.Id) is not { } soul)
            return false;

        return soul.Memories.Any(memory => memory.Value == faith && memory.Region == peace.Region && memory.Day >= peace.Day
            && (memory.Kind == MemoryKind.FaithKeptByInheritedAccord && memory.Other == ruler.Id
                || (memory.Kind is MemoryKind.FaithKeptByWrittenAccord or MemoryKind.FaithKeptByInheritedAccord)
                    && (memory.Other == ruler.Father || memory.Other == ruler.Mother)
                    && CharacterById(memory.Other) is { IsAlive: false } former
                    && former.Faction == ruler.Faction && former.DeathDay >= memory.Day));
    }

    private bool KeepFaithUnderHousePeace(Character believer, Character ruler, int faith, int proposedFaith)
    {
        if (HousePeaceInFaith(believer, ruler, faith, proposedFaith) is not { } protection)
            return false;

        HousePeace peace = protection.Peace;
        MemoryKind kind = protection.Inherited ? MemoryKind.FaithKeptByInheritedAccord
            : protection.HasWrittenAccount ? MemoryKind.FaithKeptByWrittenAccord : MemoryKind.FaithKeptUnderHousePeace;
        if (SoulOf(believer.Id) is { } soul && !soul.Memories.Any(memory =>
            (memory.Kind == kind || kind == MemoryKind.FaithKeptUnderHousePeace
                && memory.Kind is MemoryKind.FaithKeptByWrittenAccord or MemoryKind.FaithKeptByInheritedAccord)
            && memory.Other == ruler.Id && memory.Value == faith && memory.Region == peace.Region
            && memory.Day >= peace.Day && Day - memory.Day <= DaysPerYear))
        {
            soul.Remember(new Memory(Day, kind, ruler.Id, peace.Region, faith));
            CampaignEventKind eventKind = protection.Inherited ? CampaignEventKind.InheritedFaithAccordHonored : CampaignEventKind.HousePeaceHonoredInFaith;
            _events.Add(new CampaignEvent(Tick, eventKind, LocationOf(believer), -1, -1,
                believer.Faction, believer.Id, ruler.Id, People: protection.Teacher, Value: faith, Amount: peace.Region));
        }

        return true;
    }

    private void RememberPeaceAtInheritance(Character heir, IReadOnlyList<Character> witnesses, HashSet<int> represented, int region)
    {
        if (_housePeace.Count == 0)
            return;

        var supporters = new List<(Character Witness, HousePeace Peace, int Support, int Teacher)>();
        foreach (Character witness in witnesses)
        {
            if (represented.Contains(witness.House) || witness.RelationWith(heir.Id) < -10
                || HousePeaceBetween(witness, heir) is not { FeudDay: null, Peace: var peace }
                || HouseConnectionOf(witness, heir) is { Regard: < 0 })
                continue;

            ChildhoodEpisode? lesson = witness.RelationWith(heir.Id) >= MinimumPeaceWitnessTrust && heir.RelationWith(witness.Id) >= 0
                ? ChildhoodPeaceAccount(heir, peace, ChildhoodResponse.HearThem) : null;
            int support = lesson.HasValue ? 6 : RemembersPeaceMeal(witness, heir, peace) ? 5 : 3;
            supporters.Add((witness, peace, support, lesson?.Teacher ?? -1));
        }

        var honored = new HashSet<(int, int)>();
        foreach (var (witness, peace, response, teacher) in supporters.OrderByDescending(item => item.Support))
        {
            if (represented.Contains(witness.House) || !honored.Add((peace.HouseA, peace.HouseB)))
                continue;

            represented.Add(witness.House);
            witness.ChangeRelation(heir.Id, response);
            if (heir.Post == CharacterPost.Ruler)
                witness.Loyalty = Math.Min(Character.MaxLoyalty, witness.Loyalty + response);

            MemoryKind memory = teacher >= 0 ? MemoryKind.BackedHeirWhoHeardBothHouses : MemoryKind.BackedHeirUnderHousePeace;
            SoulOf(witness.Id)?.Remember(new Memory(Day, memory, heir.Id, region, peace.Day));
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.HousePeaceHonoredAtInheritance, region, -1, -1,
                witness.Faction, witness.Id, heir.Id, People: teacher, Value: peace.Region, Amount: response));
        }
    }

    private static bool IsPeaceDelegate(HousePeace peace, int person) =>
        peace.DelegateA == person || peace.DelegateB == person;

    private void ShareHousePeaceMeal(ShareHousePeaceMealCommand command)
    {
        Character? host = CharacterById(HeroOf(command.PlayerId)) ?? RulerOf(command.PlayerId);
        if (host is null || CharacterById(command.Meal.Guest) is not { } guest
            || QuoteHousePeaceMeal(host, guest) != command.Meal)
            return;

        HoldHousePeaceMeal(host, guest, command.Meal);
    }

    private void TryNpcHousePeaceMeal(Character first, Character second)
    {
        if (_housePeace.Count == 0 || first.RelationWith(second.Id) < 12 || second.RelationWith(first.Id) < 12)
            return;

        if (CanHost(first) && QuoteHousePeaceMeal(first, second) is { } fromFirst)
            HoldHousePeaceMeal(first, second, fromFirst);
        else if (CanHost(second) && QuoteHousePeaceMeal(second, first) is { } fromSecond)
            HoldHousePeaceMeal(second, first, fromSecond);

        bool CanHost(Character person) => person.Silver >= 2 * HousePeaceMealSilver
            && SoulOf(person.Id)?.FacetOf(Facet.Compassion) >= 30;
    }

    private void HoldHousePeaceMeal(Character host, Character guest, HousePeaceMeal meal)
    {
        host.Silver -= HousePeaceMealSilver;
        host.ChangeRelation(guest.Id, HousePeaceMealRegard);
        guest.ChangeRelation(host.Id, HousePeaceMealRegard);
        Life(host).BusyUntil = Life(guest).BusyUntil = Tick + HousePeaceMealHours * TicksPerHour;
        SoulOf(host.Id)!.Remember(new Memory(Day, MemoryKind.SharedHousePeaceMeal, guest.Id, meal.Town, meal.Peace.Day));
        SoulOf(guest.Id)!.Remember(new Memory(Day, MemoryKind.SharedHousePeaceMeal, host.Id, meal.Town, meal.Peace.Day));
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.SharedHousePeaceMeal, meal.Town,
            -1, -1, host.Faction, host.Id, guest.Id, Value: meal.Peace.Region, Amount: HousePeaceMealSilver));
    }

    private SimWriter? HousePeaceBlock()
    {
        if (_housePeace.Count == 0)
            return null;

        var block = new SimWriter();
        block.WriteInt32(_housePeace.Count);
        foreach (HousePeace peace in _housePeace.Values)
        {
            block.WriteInt32(peace.HouseA);
            block.WriteInt32(peace.HouseB);
            block.WriteInt32(peace.WitnessA);
            block.WriteInt32(peace.WitnessB);
            block.WriteInt32(peace.DelegateA);
            block.WriteInt32(peace.DelegateB);
            block.WriteInt32(peace.Region);
            block.WriteInt32(peace.Day);
        }
        return block;
    }

    private void LoadHousePeace(SimReader reader)
    {
        _housePeace.Clear();
        if (!reader.TryReadTag(HousePeaceTag))
            return;

        var block = new SimReader(reader.ReadBytes());
        int count = block.ReadInt32();
        if (count < 1 || count > (long)_houses.Count * (_houses.Count - 1) / 2 || count > block.Remaining / (8 * sizeof(int)))
            throw new InvalidDataException("Invalid house peace count.");

        for (int i = 0; i < count; i++)
        {
            var peace = new HousePeace(block.ReadInt32(), block.ReadInt32(), block.ReadInt32(), block.ReadInt32(),
                block.ReadInt32(), block.ReadInt32(), block.ReadInt32(), block.ReadInt32());
            if (peace.HouseA < 0 || peace.HouseA >= peace.HouseB || peace.HouseB >= _houses.Count
                || peace.Day < 0 || peace.Day > Day || !HasTown(peace.Region)
                || peace.WitnessA == peace.WitnessB || peace.DelegateA == peace.DelegateB
                || CharacterById(peace.WitnessA) is null || CharacterById(peace.WitnessB) is null
                || CharacterById(peace.DelegateA) is null || CharacterById(peace.DelegateB) is null
                || !_housePeace.TryAdd((peace.HouseA, peace.HouseB), peace))
                throw new InvalidDataException("Invalid house peace entry.");
        }

        if (!block.EndOfData)
            throw new InvalidDataException("Unexpected house peace data.");
    }
}
