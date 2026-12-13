using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>A remembered deed between households. A child can carry a tie through either parent.</summary>
public readonly record struct HouseConnection(int HouseA, int HouseB, int WitnessA, int WitnessB, int Day, int Regard,
    HouseMemorial? Memorial = null)
{
    public bool IsParentOf(Character person) =>
        person.Father == WitnessA || person.Mother == WitnessA || person.Father == WitnessB || person.Mother == WitnessB;
}

public readonly record struct HouseMemorial(int Mourner, int Fallen, int Region, bool Included);

public enum HouseTieBranch : byte { Own, Mother, Father, BothParents, Grandparent }

public readonly record struct HouseTieRecord(HouseConnection Connection, int OtherHouse, HouseTieBranch Branch,
    int PactEnd, int TruceEnd);

public enum HouseEcho : byte
{
    Marriage, MarriageRefused, Inheritance, Faith, Pact, PactRefused, Repayment, Aid, AidDeferred,
    Reconciliation, ReconciliationRefused, RetaliationWon, RetaliationLost, Reproach, AidRefused,
    Truce, TruceRefused, TruceBroken, TruceRenewed, TruceRenewalRefused, TruceReconciliationRefused,
    MemorialRestored, MemorialRefused, PactRenewed, PactRenewalRefused, Mediated,
}

public readonly record struct HouseEchoDetails(HouseEcho Kind, HouseConnection Connection, bool ReachedAChild, int Silver = 0,
    int CourtEvent = -1, bool SupportDecidedPact = false, bool TruceDecidedReconciliation = false, int Mediator = -1, int LessonSpeaker = -1);

public sealed partial class CampaignWorld
{
    private const uint HouseConnectionsTag = 0x53454954; // TIES
    private const int HouseConnectionLimit = 24;
    private const int HouseConnectionThreshold = 6;
    private const int HouseLineSize = 7;
    private readonly record struct HouseLineEntry(int House, HouseTieBranch Branch);
    private readonly SortedDictionary<(int A, int B), HouseConnection> _houseConnections = new();
    private readonly SortedDictionary<(HouseEcho Kind, int Person, int Other), int> _recentHouseEchoes = new();

    private bool NewHouseEcho(HouseEcho kind, int person, int other)
    {
        var key = (kind, person, other);
        if (_recentHouseEchoes.TryGetValue(key, out int last) && Day - last <= DaysPerYear)
        {
            return false;
        }

        _recentHouseEchoes[key] = Day;
        return true;
    }

    private void HouseConnectionsYearly()
    {
        foreach (var entry in _recentHouseEchoes.Where(entry => Day - entry.Value > DaysPerYear).ToArray())
        {
            _recentHouseEchoes.Remove(entry.Key);
        }

        foreach (var entry in _houseConnections.Where(entry => HouseRegard(entry.Value) == 0).ToArray())
        {
            _houseConnections.Remove(entry.Key);
        }
    }

    /// <summary>The strongest surviving tie between today's people or their parents' and grandparents' houses.</summary>
    public HouseConnection? HouseConnectionOf(Character a, Character b)
    {
        if (_houseConnections.Count == 0 || a.Id == b.Id)
            return null;

        Span<HouseLineEntry> first = stackalloc HouseLineEntry[HouseLineSize];
        Span<HouseLineEntry> second = stackalloc HouseLineEntry[HouseLineSize];
        first = first[..DescribeHouseLine(a, first)];
        second = second[..DescribeHouseLine(b, second)];
        HouseConnection? best = null;
        foreach (HouseLineEntry mine in first)
        {
            foreach (HouseLineEntry theirs in second)
            {
                if (mine.House == theirs.House
                    || !_houseConnections.TryGetValue(HousePair(mine.House, theirs.House), out HouseConnection tie))
                    continue;

                int depth = Math.Max(HouseBranchDepth(mine.Branch), HouseBranchDepth(theirs.Branch));
                int crossedFirst = FindHouseBranch(first, theirs.House);
                int crossedSecond = FindHouseBranch(second, mine.House);
                // A distant branch does not make an otherwise clear match between two houses ambiguous.
                int overlapDepth = Math.Max(1, depth);
                if (crossedFirst >= 0 && crossedSecond >= 0
                    && HouseBranchDepth(first[crossedFirst].Branch) <= overlapDepth
                    && HouseBranchDepth(second[crossedSecond].Branch) <= overlapDepth)
                    continue;

                int regard = InheritedHouseRegard(HouseRegard(tie), depth);
                if (Math.Abs(regard) > Math.Abs(best?.Regard ?? 0))
                    best = tie with { Regard = regard };
            }
        }

        return best;
    }

    /// <summary>Living records of the houses a person belongs to through their own or inherited lines.</summary>
    public IEnumerable<HouseTieRecord> HouseTiesOf(Character person)
    {
        if (_houseConnections.Count == 0)
            return [];

        Span<HouseLineEntry> line = stackalloc HouseLineEntry[HouseLineSize];
        line = line[..DescribeHouseLine(person, line)];
        var records = new List<HouseTieRecord>();
        foreach (HouseConnection tie in _houseConnections.Values)
        {
            // A tie can connect two of this person's branches. Show it from the closest branch.
            foreach (HouseLineEntry home in line)
            {
                if (home.House != tie.HouseA && home.House != tie.HouseB)
                    continue;

                int regard = InheritedHouseRegard(HouseRegard(tie), HouseBranchDepth(home.Branch));
                if (regard != 0)
                {
                    int other = home.House == tie.HouseA ? tie.HouseB : tie.HouseA;
                    int pact = _houseSettlements.GetValueOrDefault((tie.HouseA, tie.HouseB)).PactUntil;
                    records.Add(new HouseTieRecord(tie with { Regard = regard }, other, home.Branch,
                        regard > 0 && pact > Day ? pact : 0, regard < 0 ? HouseTruceEnd(tie) : 0));
                }
                break;
            }
        }

        return records;
    }

    private int DescribeHouseLine(Character person, Span<HouseLineEntry> line)
    {
        Character? mother = CharacterById(person.Mother);
        Character? father = CharacterById(person.Father);
        int count = 0;
        AddHouseBranch(line, ref count, person.House, HouseTieBranch.Own);
        if (mother?.House == father?.House)
            AddHouseBranch(line, ref count, mother?.House, HouseTieBranch.BothParents);
        else
        {
            AddHouseBranch(line, ref count, mother?.House, HouseTieBranch.Mother);
            AddHouseBranch(line, ref count, father?.House, HouseTieBranch.Father);
        }

        if (mother is not null)
        {
            AddHouseBranch(line, ref count, CharacterById(mother.Mother)?.House, HouseTieBranch.Grandparent);
            AddHouseBranch(line, ref count, CharacterById(mother.Father)?.House, HouseTieBranch.Grandparent);
        }
        if (father is not null)
        {
            AddHouseBranch(line, ref count, CharacterById(father.Mother)?.House, HouseTieBranch.Grandparent);
            AddHouseBranch(line, ref count, CharacterById(father.Father)?.House, HouseTieBranch.Grandparent);
        }

        return count;
    }

    private static void AddHouseBranch(Span<HouseLineEntry> line, ref int count, int? house, HouseTieBranch branch)
    {
        if (house is >= 0 and var id && FindHouseBranch(line[..count], id) < 0)
            line[count++] = new HouseLineEntry(id, branch);
    }

    private static int FindHouseBranch(ReadOnlySpan<HouseLineEntry> line, int house)
    {
        for (int i = 0; i < line.Length; i++)
        {
            if (line[i].House == house)
                return i;
        }

        return -1;
    }

    private static int HouseBranchDepth(HouseTieBranch branch) => branch switch
    {
        HouseTieBranch.Own => 0,
        HouseTieBranch.Grandparent => 2,
        _ => 1,
    };

    private static int InheritedHouseRegard(int regard, int depth) => depth switch
    {
        2 => regard / 2,
        1 => regard * 3 / 4,
        _ => regard,
    };

    private static (int A, int B) HousePair(int a, int b) => a < b ? (a, b) : (b, a);

    private int HouseRegard(HouseConnection tie) => Math.Sign(tie.Regard)
        * Math.Max(0, Math.Abs(tie.Regard) - Math.Max(0, Day - tie.Day) / (4 * DaysPerYear));

    private void RememberHouseDeed(Character a, Character b, int regard) => ApplyHouseDeed(a, b, regard, memorial: null);

    private void ApplyHouseDeed(Character a, Character b, int regard, HouseMemorial? memorial)
    {
        if (a.Id == b.Id || a.House == b.House || HouseOf(a) is null || HouseOf(b) is null)
        {
            return;
        }

        var pair = HousePair(a.House, b.House);
        bool recorded = _houseConnections.TryGetValue(pair, out HouseConnection prior);
        int before = recorded ? HouseRegard(prior) : 0;
        HouseSettlement settlement = _houseSettlements.GetValueOrDefault(pair);
        if (!recorded && regard is < 0 and > -14 && settlement.PactUntil == 0
            && settlement.Pending == -1 && Day < settlement.ReviewDay)
        {
            return;
        }
        if (recorded && memorial is { } newMemorial && prior.Memorial is { } lastMemorial
            && newMemorial.Fallen == lastMemorial.Fallen && newMemorial.Included == lastMemorial.Included)
            return;

        bool repairsOmission = memorial is { Included: true } named && prior.Memorial is { Included: false } omitted
            && named.Fallen == omitted.Fallen && named.Region == omitted.Region;
        if (recorded && !repairsOmission && Math.Sign(before) == Math.Sign(regard)
            && (memorial is null || prior.Memorial is not null) && Day - prior.Day < Math.Max(1, DaysPerYear / 8))
        {
            return;
        }

        int after = Math.Clamp(before + regard, -HouseConnectionLimit, HouseConnectionLimit);
        if (after <= 0 && settlement.PactUntil > Day)
        {
            _houseSettlements[pair] = settlement with { PactUntil = 0 };
        }

        if (after >= 0 && settlement.TruceUntil > Day)
        {
            _houseSettlements[pair] = settlement with { TruceUntil = 0, ReviewDay = Day };
        }

        if (after == 0)
        {
            _houseConnections.Remove(pair);
            return;
        }

        // A later deed can keep a tie alive without displacing the people who began it.
        _houseConnections[pair] = Math.Sign(before) == Math.Sign(after)
            ? prior with { Regard = after, Day = Day, Memorial = memorial ?? prior.Memorial }
            : new HouseConnection(pair.A, pair.B, a.House == pair.A ? a.Id : b.Id,
                a.House == pair.A ? b.Id : a.Id, Day, after, memorial);
    }

    internal bool FeudBarsMarriage(Character a, Character b, HouseConnection tie) =>
        tie.Regard <= -9 && Math.Min(a.RelationWith(b.Id), b.RelationWith(a.Id)) < 25 && HouseTruceEnd(tie) == 0;

    private HouseConnection? MarriageFeud(Character first, Character second) =>
        HouseConnectionOf(first, second) is { } tie && FeudBarsMarriage(first, second, tie) ? tie : null;

    private bool RememberMarriageRefusal(Character a, Character b, HouseConnection tie, int region)
    {
        if (!NewHouseEcho(HouseEcho.MarriageRefused, Math.Min(a.Id, b.Id), Math.Max(a.Id, b.Id)))
            return false;

        EnsureSouls();
        SoulOf(a.Id)?.Remember(new Memory(Day, MemoryKind.HouseMatchRemembered, b.Id, region, tie.Regard));
        SoulOf(b.Id)?.Remember(new Memory(Day, MemoryKind.HouseMatchRemembered, a.Id, region, tie.Regard));
        NoteHouseEcho(a, b, tie, HouseEcho.MarriageRefused, region);
        return true;
    }

    private void HouseMarriage(Character a, Character b)
    {
        if (HouseConnectionOf(a, b) is not { } tie || Math.Abs(tie.Regard) < HouseConnectionThreshold)
        {
            return;
        }

        NoteHouseEcho(a, b, tie, HouseEcho.Marriage, LocationOf(a));
        if (tie.Regard < 0)
        {
            // A real wedding eases the remembered quarrel of the houses whose histories it joins.
            int regard = HouseRegard(_houseConnections[(tie.HouseA, tie.HouseB)]) + 4;
            _houseConnections[(tie.HouseA, tie.HouseB)] = _houseConnections[(tie.HouseA, tie.HouseB)]
                with { Regard = regard, Day = Day };
        }
    }

    private void HouseInheritance(Character heir, int faction, int region)
    {
        if (_houseConnections.Count == 0 && _housePeace.Count == 0)
            return;

        var witnesses = _people.Where(witness => witness.IsAlive && witness.Id != heir.Id && witness.Faction == faction
            && witness.House >= 0 && AdultPost(witness.Post) && !IsHero(witness.Id)).ToArray();
        var represented = new HashSet<int>();
        foreach (Character witness in witnesses)
        {
            if (represented.Contains(witness.House) || HouseConnectionOf(witness, heir) is not { } tie
                || Math.Abs(tie.Regard) < HouseConnectionThreshold)
            {
                continue;
            }

            represented.Add(witness.House);
            int response = Math.Sign(tie.Regard) * Math.Clamp(Math.Abs(tie.Regard) / 2, 3, 10);
            witness.ChangeRelation(heir.Id, response);
            if (heir.Post == CharacterPost.Ruler)
            {
                witness.Loyalty = Math.Clamp(witness.Loyalty + response, 0, Character.MaxLoyalty);
            }

            NoteHouseEcho(witness, heir, tie, HouseEcho.Inheritance, region);
        }

        RememberPeaceAtInheritance(heir, witnesses, represented, region);
    }

    /// <summary>Returns true when a remembered favor keeps a difference of belief from eroding allegiance.</summary>
    private bool HouseFaithResponse(Character person, Character lord, int faith, int lordFaith, int zeal)
    {
        if (faith < 0 || lordFaith < 0 || _faithDefs[faith].Secret || _faithDefs[lordFaith].Secret
            || HostilityOf(faith, lordFaith) < 2 || HouseConnectionOf(person, lord) is not { } tie
            || Math.Abs(tie.Regard) < HouseConnectionThreshold || tie.Regard < 0 && HouseTruceEnd(tie) > 0
            || SoulOf(person.Id) is not { } soul)
        {
            return false;
        }

        bool accommodation = tie.Regard > 0 && (zeal < ZealousFacet || soul.FacetOf(Facet.Compassion) >= 0 || tie.Regard >= 14);
        if (!accommodation && (tie.Regard > 0 || zeal < PliantFacet))
        {
            return false;
        }

        if (NewHouseEcho(HouseEcho.Faith, person.Id, lord.Id))
        {
            int loyalty = accommodation ? 3 : -5;
            person.Loyalty = Math.Clamp(person.Loyalty + loyalty, 0, Character.MaxLoyalty);
            person.ChangeRelation(lord.Id, accommodation ? 4 : -6);
            soul.Remember(new Memory(Day, MemoryKind.HouseFaithRemembered, lord.Id, LocationOf(person), loyalty));
            NoteHouseEcho(person, lord, tie, HouseEcho.Faith, LocationOf(person));
        }

        return accommodation;
    }

    private void NoteHouseEcho(Character person, Character other, HouseConnection tie, HouseEcho echo, int region, int silver = 0,
        int courtEvent = -1, bool supportDecidedPact = false, bool truceDecidedReconciliation = false, int mediator = -1, int lessonSpeaker = -1)
    {
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.HouseTieEchoed, region, -1, -1,
            person.Faction, person.Id, other.Id,
            HouseEcho: new HouseEchoDetails(echo, tie,
                DescendedFromHouseWitness(person, tie) || DescendedFromHouseWitness(other, tie), silver, courtEvent,
                supportDecidedPact, truceDecidedReconciliation, mediator, lessonSpeaker)));
    }

    private void HashHouseConnections(StateHasher hasher)
    {
        if (_houseConnections.Count == 0 && _recentHouseEchoes.Count == 0)
        {
            return;
        }

        hasher.Add(HouseConnectionsTag);
        hasher.Add(_houseConnections.Count);
        foreach (HouseConnection tie in _houseConnections.Values)
        {
            hasher.Add(tie.HouseA);
            hasher.Add(tie.HouseB);
            hasher.Add(tie.WitnessA);
            hasher.Add(tie.WitnessB);
            hasher.Add(tie.Day);
            hasher.Add(tie.Regard);
        }

        hasher.Add(_recentHouseEchoes.Count);
        foreach (var (key, day) in _recentHouseEchoes)
        {
            hasher.Add((int)key.Kind);
            hasher.Add(key.Person);
            hasher.Add(key.Other);
            hasher.Add(day);
        }

        foreach (HouseConnection tie in _houseConnections.Values)
        {
            if (tie.Memorial is not { } memorial)
                continue;
            hasher.Add(tie.HouseA);
            hasher.Add(tie.HouseB);
            hasher.Add(memorial.Mourner);
            hasher.Add(memorial.Fallen);
            hasher.Add(memorial.Region);
            hasher.Add(memorial.Included);
        }
    }

    private void SaveHouseConnections(SimWriter writer)
    {
        if (_houseConnections.Count == 0 && _recentHouseEchoes.Count == 0)
        {
            return;
        }

        var block = new SimWriter();
        block.WriteInt32(_houseConnections.Count);
        foreach (HouseConnection tie in _houseConnections.Values)
        {
            block.WriteInt32(tie.HouseA);
            block.WriteInt32(tie.HouseB);
            block.WriteInt32(tie.WitnessA);
            block.WriteInt32(tie.WitnessB);
            block.WriteInt32(tie.Day);
            block.WriteInt32(tie.Regard);
        }

        block.WriteInt32(_recentHouseEchoes.Count);
        foreach (var (key, day) in _recentHouseEchoes)
        {
            block.WriteByte((byte)key.Kind);
            block.WriteInt32(key.Person);
            block.WriteInt32(key.Other);
            block.WriteInt32(day);
        }

        HouseConnection[] memorials = _houseConnections.Values.Where(tie => tie.Memorial.HasValue).ToArray();
        if (memorials.Length > 0)
        {
            block.WriteInt32(memorials.Length);
            foreach (HouseConnection tie in memorials)
            {
                HouseMemorial memorial = tie.Memorial!.Value;
                block.WriteInt32(tie.HouseA);
                block.WriteInt32(tie.HouseB);
                block.WriteInt32(memorial.Mourner);
                block.WriteInt32(memorial.Fallen);
                block.WriteInt32(memorial.Region);
                block.WriteBool(memorial.Included);
            }
        }

        writer.WriteUInt32(HouseConnectionsTag);
        writer.WriteBytes(block.WrittenMemory.Span);
    }

    private void LoadHouseConnections(SimReader reader)
    {
        _houseConnections.Clear();
        _recentHouseEchoes.Clear();
        if (!reader.TryReadTag(HouseConnectionsTag))
        {
            return;
        }

        var block = new SimReader(reader.ReadBytes());
        int count = block.ReadInt32();
        if (count < 0 || count > (long)_houses.Count * (_houses.Count - 1) / 2)
        {
            throw new InvalidDataException("Invalid house connections count.");
        }

        for (int i = 0; i < count; i++)
        {
            var tie = new HouseConnection(block.ReadInt32(), block.ReadInt32(), block.ReadInt32(),
                block.ReadInt32(), block.ReadInt32(), block.ReadInt32());
            if (tie.HouseA < 0 || tie.HouseB >= _houses.Count || tie.HouseA >= tie.HouseB
                || tie.Day < 0 || tie.Day > Day || tie.Regard is < -HouseConnectionLimit or 0 or > HouseConnectionLimit
                || tie.WitnessA == tie.WitnessB || CharacterById(tie.WitnessA) is null || CharacterById(tie.WitnessB) is null
                || !_houseConnections.TryAdd((tie.HouseA, tie.HouseB), tie))
            {
                throw new InvalidDataException("Invalid house connection.");
            }
        }

        int echoes = block.ReadInt32();
        if (echoes < 0 || echoes > (long)_people.Count * _people.Count * 2)
        {
            throw new InvalidDataException("Invalid recent house echoes count.");
        }

        for (int i = 0; i < echoes; i++)
        {
            var kind = (HouseEcho)block.ReadByte();
            int person = block.ReadInt32();
            int other = block.ReadInt32();
            int day = block.ReadInt32();
            if (kind is not (HouseEcho.Faith or HouseEcho.MarriageRefused) || CharacterById(person) is null
                || CharacterById(other) is null || person == other || day < 0 || day > Day
                || !_recentHouseEchoes.TryAdd((kind, person, other), day))
            {
                throw new InvalidDataException("Invalid recent house echo.");
            }
        }

        if (!block.EndOfData)
        {
            int memorials = block.ReadInt32();
            if (memorials <= 0 || memorials > count)
                throw new InvalidDataException("Invalid house memorial count.");
            for (int i = 0; i < memorials; i++)
            {
                var pair = (block.ReadInt32(), block.ReadInt32());
                var memorial = new HouseMemorial(block.ReadInt32(), block.ReadInt32(), block.ReadInt32(), block.ReadBool());
                if (!_houseConnections.TryGetValue(pair, out HouseConnection tie) || tie.Memorial is not null
                    || CharacterById(memorial.Mourner) is null || CharacterById(memorial.Fallen) is not { IsAlive: false } || (uint)memorial.Region >= (uint)RegionCount
                    || IsSea(memorial.Region))
                    throw new InvalidDataException("Invalid house memorial.");

                _houseConnections[pair] = tie with { Memorial = memorial };
            }
        }

        if (!block.EndOfData)
            throw new InvalidDataException("Unexpected house connections data.");
    }
}
