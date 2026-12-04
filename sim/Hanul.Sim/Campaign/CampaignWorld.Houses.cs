using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>
/// Houses and the peace between courts: who belongs to which house, how prestige is earned and lost, which law passes
/// a seat on, and the truces that marriages between courts buy.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Percent chance a newcomer to a court joins one of its houses instead of founding their own.</summary>
    public const int JoinHouseOdds = 40;

    /// <summary>Days of peace a marriage between two courts brings: two years.</summary>
    public const int MarriageTruceDays = 192;

    public const int VictoryPrestige = 4;
    public const int CapturePrestige = 3;
    public const int SeatPrestige = 40;
    public const int RoyalMarriagePrestige = 15;

    private readonly List<House> _houses = new();

    /// <summary>[a * factions + b]: the campaign day a truce between the two ends, 0 when there is none.</summary>
    private int[] _truceUntil = Array.Empty<int>();

    public IReadOnlyList<House> Houses => _houses;

    public House? HouseById(int id) => id >= 0 && id < _houses.Count ? _houses[id] : null;

    public House? HouseOf(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        return HouseById(person.House);
    }

    /// <summary>The court's enacted or attested succession law, defaulting to the law of its culture.</summary>
    public SuccessionLaw SuccessionLawOf(int faction)
    {
        if (!ValidFaction(faction))
        {
            return SuccessionLaw.Eldest;
        }

        ContentId culture = _factions[faction].Culture;
        if (!_factions[faction].Minor)
        {
            for (int i = _sagaLog.Count - 1; i >= 0; i--)
            {
                SagaEntry entry = _sagaLog[i];
                int option = _sagaChosen[i];
                if (entry.Court == faction && CourtSuccessionOf(entry.Beat, option) is { } law)
                {
                    return law;
                }
            }

            if (InheritedSuccession(culture) is { } inherited)
            {
                return inherited;
            }
        }

        return ParseSuccession(_content.GetCulture(culture).Succession);
    }

    private SuccessionLaw? CourtSuccessionOf(int beat, int option) =>
        (uint)option < (uint)_beatDefs[beat].Options.Count ? _beatDefs[beat].Options[option].CourtSuccession : null;

    private SuccessionLaw? InheritedSuccession(ContentId culture)
    {
        if (_legacy is null)
        {
            return null;
        }

        int oldest = Math.Max(0, _legacy.Ages.Count - AgesThatMarkTheLand);
        for (int age = _legacy.Ages.Count - 1; age >= oldest; age--)
        {
            IReadOnlyList<AgeDecision> decisions = _legacy.Ages[age].Decisions;
            for (int i = decisions.Count - 1; i >= 0; i--)
            {
                AgeDecision decision = decisions[i];
                if (decision.EchoBeat is not { } outcome || !_regionIndex.TryGetValue(decision.Region, out int site)
                    || !_regionData[site].Capital || _regionData[site].Culture != culture)
                {
                    continue;
                }

                int echo = BeatIndex(outcome);
                int source = BeatIndex(decision.Beat);
                if (source >= 0 && echo >= 0 && _beatDefs[echo].AnnalsEcho is { PreservesSuccession: true } record
                    && record.Beat == decision.Beat && _beatDefs[source].Cultures.Contains(culture))
                {
                    return CourtSuccessionOf(source, _beatDefs[echo].When.Chose[0].Option);
                }
            }
        }

        return null;
    }

    public static SuccessionLaw ParseSuccession(string? law) => law switch
    {
        "elective" => SuccessionLaw.Elective,
        "chosen" => SuccessionLaw.Chosen,
        "strongest" => SuccessionLaw.Strongest,
        "open_bow" => SuccessionLaw.OpenBow,
        "landed_bow" => SuccessionLaw.LandedBow,
        "ducal_joust" => SuccessionLaw.DucalJoust,
        "church_joust" => SuccessionLaw.ChurchJoust,
        _ => SuccessionLaw.Eldest,
    };

    public int LivingMembers(House house)
    {
        ArgumentNullException.ThrowIfNull(house);
        int count = 0;
        for (int i = 0; i < _people.Count; i++)
        {
            if (_people[i].IsAlive && _people[i].House == house.Id)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Living members old enough to hold a post.</summary>
    public int GrownMembers(House house)
    {
        ArgumentNullException.ThrowIfNull(house);
        int count = 0;
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (person.IsAlive && person.House == house.Id && person.IsAdultAt(Day, DaysPerYear))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>True while a ruler belongs to the house.</summary>
    public bool IsRulingHouse(House house)
    {
        ArgumentNullException.ThrowIfNull(house);
        for (int f = 0; f < _factions.Length; f++)
        {
            Character? ruler = RegencyOf(f) is { } regency ? CharacterById(regency.Heir) : RulerOf(f);
            if (ruler is not null && ruler.IsAlive && ruler.House == house.Id)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Campaign day a truce between two factions ends, or 0 when they have none.</summary>
    public int TruceUntil(int a, int b)
    {
        if (!ValidFaction(a) || !ValidFaction(b) || a == b)
        {
            return 0;
        }

        EnsureTruceTable();
        return _truceUntil[a * _factions.Length + b];
    }

    public bool AtTruce(int a, int b) => TruceUntil(a, b) > Day;

    /// <summary>Whether two sides fight on sight: different factions at war; the wild (-1) is hostile to all.</summary>
    public bool Hostile(int a, int b) => a != b && (!ValidFaction(a) || !ValidFaction(b) || AtWar(a, b));

    /// <summary>Binds two factions to peace until the day given, ending any war between them; an earlier truce is only ever lengthened.</summary>
    public void SignTruce(int a, int b, int untilDay)
    {
        if (!ValidFaction(a) || !ValidFaction(b) || a == b)
        {
            return;
        }

        EnsureTruceTable();
        int n = _factions.Length;
        int until = Math.Max(untilDay, _truceUntil[a * n + b]);
        _truceUntil[a * n + b] = until;
        _truceUntil[b * n + a] = until;
        if (AtWar(a, b))
        {
            SetStance(a, b, Stance.Peace);
        }
    }

    private void EnsureTruceTable()
    {
        int n = _factions.Length;
        if (_truceUntil.Length != n * n)
        {
            _truceUntil = new int[n * n];
        }
    }

    // ---------------------------------------------------------------- membership

    /// <summary>
    /// The house a newcomer of the culture belongs to: at a court, one of its houses two times in five, otherwise a
    /// house of their own under a name nobody of the culture bears yet (three draws, then the name's house takes them).
    /// </summary>
    private House? PickHouse(Culture culture, int faction, out string family)
    {
        if (faction >= 0)
        {
            var candidates = new List<House>();
            for (int h = 0; h < _houses.Count; h++)
            {
                if (_houses[h].Culture == culture.Id && HasGrownMemberIn(_houses[h], faction))
                {
                    candidates.Add(_houses[h]);
                }
            }

            if (candidates.Count > 0 && Random.NextInt(100) < JoinHouseOdds)
            {
                House chosen = candidates[Random.NextInt(candidates.Count)];
                family = chosen.Name;
                return chosen;
            }
        }

        family = PersonNames.Family(culture, Random);
        House? taken = FindHouse(culture.Id, family);
        for (int attempt = 0; taken is not null && attempt < 2; attempt++)
        {
            family = PersonNames.Family(culture, Random);
            taken = FindHouse(culture.Id, family);
        }

        if (taken is not null)
        {
            family = taken.Name;
        }

        return taken;
    }

    private House? FindHouse(ContentId culture, string family)
    {
        for (int h = 0; h < _houses.Count; h++)
        {
            if (_houses[h].Culture == culture && _houses[h].Name == family)
            {
                return _houses[h];
            }
        }

        return null;
    }

    private bool HasGrownMemberIn(House house, int faction)
    {
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (person.IsAlive && person.House == house.Id && person.Faction == faction && AdultPost(person.Post))
            {
                return true;
            }
        }

        return false;
    }

    private House FoundHouse(string family, ContentId culture, Character founder)
    {
        var house = new House(_houses.Count, family, culture, founder.Id, Day);
        _houses.Add(house);
        founder.House = house.Id;
        if (Tick > 0)
        {
            Record(founder, DeedKind.FoundedHouse, house.Id);
        }

        return house;
    }

    private void JoinHouse(Character person, House house)
    {
        person.House = house.Id;
        Character? head = CharacterById(house.Head);
        if (head is null || !head.IsAlive)
        {
            house.Head = person.Id;
        }
    }

    /// <summary>Moves a house's prestige; a rise in rank is an event.</summary>
    private void AddPrestige(House? house, int delta)
    {
        if (house is null || delta == 0)
        {
            return;
        }

        HouseRank before = house.Rank;
        house.Prestige = Math.Max(0, house.Prestige + delta);
        if (delta > 0)
        {
            house.Renown += delta;
        }

        if (house.Rank > before)
        {
            Character? head = CharacterById(house.Head);
            int where = head is null ? -1 : LocationOf(head);
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.HouseRose, where, -1, -1, head?.Faction ?? -1, house.Head, -1, -1, (int)house.Rank));
        }
    }

    /// <summary>When a member leaves or dies, clear their nomination or pass their headship to the next member.</summary>
    private void PassHeadship(Character late)
    {
        House? house = HouseOf(late);
        if (house is null)
        {
            return;
        }

        if (house.Heir == late.Id)
        {
            house.Heir = -1;
        }

        if (house.Head != late.Id)
        {
            return;
        }

        Character? next = CharacterById(house.Heir);
        if (next is null || !next.IsAlive || next.House != house.Id)
        {
            next = null;
            Character? eldestChild = null;
            for (int i = 0; i < _people.Count; i++)
            {
                Character person = _people[i];
                if (!person.IsAlive || person.House != house.Id || person.Id == late.Id)
                {
                    continue;
                }

                if (person.Post != CharacterPost.Child)
                {
                    if (next is null || person.BirthDay < next.BirthDay)
                    {
                        next = person;
                    }
                }
                else if (eldestChild is null || person.BirthDay < eldestChild.BirthDay)
                {
                    eldestChild = person;
                }
            }

            next ??= eldestChild;
        }

        house.Head = next?.Id ?? -1;
        if (next is not null && (next.Father == late.Id || next.Mother == late.Id
            || (house.Heir == next.Id && EnteredAsHouseHeir(next.Id, late.Id))))
        {
            house.Generations++;
        }
    }

    private bool EnteredAsHouseHeir(int heir, int head)
    {
        for (int i = _sagaLog.Count - 1; i >= 0; i--)
        {
            SagaEntry entry = _sagaLog[i];
            if (entry.Hero != heir || entry.Subject != head)
            {
                continue;
            }

            IReadOnlyList<SagaOption> options = _beatDefs[entry.Beat].Options;
            int choice = SagaChosen(i);
            if ((uint)choice < (uint)options.Count && options[choice].JoinSubjectHouse)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Once a year every house gathers prestige from its grown members and its seat, and loses a twentieth to time.</summary>
    private void HousesYearly()
    {
        for (int h = 0; h < _houses.Count; h++)
        {
            House house = _houses[h];
            int grown = GrownMembers(house);
            if (grown == 0 && house.Prestige == 0)
            {
                continue;
            }

            int gain = grown + (IsRulingHouse(house) ? 10 : 0) + ItemPrestigeOf(house);
            AddPrestige(house, gain - house.Prestige / 20);
        }
    }

    /// <summary>The ruler names an heir: one of their own blood or house, grown, in their service and not the ruler.</summary>
    private void NameHeir(NameHeirCommand command)
    {
        int f = command.PlayerId;
        Character? ruler = RulerOf(f);
        Character? heir = CharacterById(command.CharacterId);
        if (!ValidFaction(f) || RegencyOf(f) is not null || ruler is null || heir is null
            || !heir.IsAlive || heir.Faction != f || heir.Id == ruler.Id || heir.Post == CharacterPost.Prisoner)
        {
            return;
        }

        bool blood = heir.Father == ruler.Id || heir.Mother == ruler.Id;
        House? house = HouseOf(ruler);
        if (house is null || (!blood && heir.House != house.Id))
        {
            return;
        }

        SetHouseHeir(house, ruler, heir);
    }

    private void SetHouseHeir(House house, Character head, Character heir)
    {
        house.Heir = heir.Id;
        Record(heir, DeedKind.NamedHeir, head.Id);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.HeirNamed, LocationOf(head), -1, -1, head.Faction, heir.Id, head.Id));
    }

    private bool CanJoinSubjectHouse(Character heir, Character head, int region)
    {
        return heir.Id != head.Id && heir.IsAlive && heir.Post != CharacterPost.Ruler && heir.IsAdultAt(Day, DaysPerYear)
            && head.IsAlive && head.Culture == heir.Culture && head.IsAdultAt(Day, DaysPerYear)
            && LocationOf(head) == region && AtRestForSaga(head)
            && HouseOf(head) is { Heir: < 0 } house && house.Head == head.Id && house.Id != heir.House && !IsRulingHouse(house);
    }

    private void JoinAsHouseHeir(Character heir, Character head)
    {
        House house = HouseOf(head)!;
        PassHeadship(heir);
        JoinHouse(heir, house);
        heir.FamilyName = house.Name;
        SetHouseHeir(house, head, heir);
        heir.ChangeRelation(head.Id, 12);
        head.ChangeRelation(heir.Id, 12);
    }

    // ---------------------------------------------------------------- hash, save, load

    private void WriteHouseHash(StateHasher hasher)
    {
        hasher.Add(_houses.Count);
        for (int h = 0; h < _houses.Count; h++)
        {
            House house = _houses[h];
            hasher.Add(house.Id);
            hasher.Add(house.Name);
            hasher.Add(house.Culture.Value);
            hasher.Add(house.Founder);
            hasher.Add(house.FoundedDay);
            hasher.Add(house.Head);
            hasher.Add(house.Heir);
            hasher.Add(house.Prestige);
            hasher.Add(house.Seat);
            hasher.Add(house.Generations);
        }

        EnsureTruceTable();
        hasher.Add(_truceUntil.Length);
        for (int i = 0; i < _truceUntil.Length; i++)
        {
            hasher.Add(_truceUntil[i]);
        }
    }

    private void SaveHouses(SimWriter writer)
    {
        writer.WriteInt32(_houses.Count);
        for (int h = 0; h < _houses.Count; h++)
        {
            House house = _houses[h];
            writer.WriteInt32(house.Id);
            writer.WriteString(house.Name);
            writer.WriteString(house.Culture.Value);
            writer.WriteInt32(house.Founder);
            writer.WriteInt32(house.FoundedDay);
            writer.WriteInt32(house.Head);
            writer.WriteInt32(house.Heir);
            writer.WriteInt32(house.Prestige);
            writer.WriteInt32(house.Seat);
            writer.WriteInt32(house.Generations);
        }

        EnsureTruceTable();
        writer.WriteInt32(_truceUntil.Length);
        for (int i = 0; i < _truceUntil.Length; i++)
        {
            writer.WriteInt32(_truceUntil[i]);
        }
    }

    private void LoadHouses(SimReader reader)
    {
        _houses.Clear();
        int count = reader.ReadInt32();
        for (int h = 0; h < count; h++)
        {
            int id = reader.ReadInt32();
            if (id != h)
            {
                throw new InvalidDataException($"Snapshot house {id} is out of order at {h}.");
            }

            string name = reader.ReadString();
            ContentId culture = ContentId.Parse(reader.ReadString());
            int founder = reader.ReadInt32();
            int foundedDay = reader.ReadInt32();
            _houses.Add(new House(id, name, culture, founder, foundedDay)
            {
                Head = reader.ReadInt32(),
                Heir = reader.ReadInt32(),
                Prestige = reader.ReadInt32(),
                Seat = reader.ReadInt32(),
                Generations = reader.ReadInt32(),
            });
        }

        int truces = reader.ReadInt32();
        _truceUntil = new int[truces];
        for (int i = 0; i < truces; i++)
        {
            _truceUntil[i] = reader.ReadInt32();
        }
    }
}
