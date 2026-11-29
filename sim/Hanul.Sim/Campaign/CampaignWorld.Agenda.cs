using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>Where a person stands on the ladder a hero climbs, from a nobody on the road to the head of a court.</summary>
public enum HeroStanding : byte
{
    /// <summary>재야: free, sworn to nobody, leading nobody.</summary>
    Drifter,

    /// <summary>산채 두령: at the head of an outlaw band.</summary>
    Chief,

    /// <summary>용병대장: at the head of a free band, hired or not.</summary>
    Captain,

    /// <summary>사관: sworn to a court with little merit yet.</summary>
    Retainer,

    /// <summary>장수: sworn and trusted, leading the court's men or of rank two and up.</summary>
    Officer,

    /// <summary>영주: holds a fief of the court.</summary>
    Lord,

    /// <summary>태수: governs a region for the court.</summary>
    Governor,

    /// <summary>군주: heads a court.</summary>
    Ruler,
}

/// <summary>
/// The hero's month (장수제): the year falls into twelve months of a third of a season each, a played hero keeps a plan
/// of three parts of the day that the world carries out on its own (activities, attending court, calling on people,
/// rest), and when a month ends the world closes the hero's ledger: what was done and skipped, and how purse, renown,
/// merit, abilities and fret moved. The client stops at each new month to show the hero's screen and take new orders.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Parts of the day a plan has: morning, afternoon, evening.</summary>
    public const int AgendaSlots = 3;

    /// <summary>Hours of the day the parts begin.</summary>
    public static readonly int[] AgendaHours = { 8, 13, 18 };

    public const int ServeHours = 6;

    public const int VisitHours = 3;

    public const int RestHours = 4;

    private static readonly string[] SkipCodes =
    {
        "self", "state", "jailed", "travel", "place", "encounter", "busy", "army", "weary", "court", "post", "nobody",
        "fame", "heat", "skill", "ability", "cache", "trait", "married", "silver", "development", "building", "terrain",
        "culture", "port", "land", "crime", "late", "other",
    };

    private readonly SortedDictionary<int, HeroAgenda> _agendas = new();

    /// <summary>The obstacle code a skip index stands for (see <see cref="HeroAgenda.LastSkip"/>), or null.</summary>
    public static string? SkipCode(int index) => index >= 0 && index < SkipCodes.Length ? SkipCodes[index] : null;

    /// <summary>Days in a month: a twelfth of the year, a third of a season on the Hanul calendar.</summary>
    public int MonthDays => Math.Max(1, DaysPerYear / 12);

    /// <summary>Months of the calendar up to the one that holds <paramref name="day"/>, counted from the start of the calendar's first year.</summary>
    public int MonthIndex(int day) => (_daysBeforeStart + Math.Max(0, day)) / MonthDays;

    /// <summary>The month of the year, 0 to 11 (0 is the early part of the first season).</summary>
    public int MonthOfYear(int day) => (_daysBeforeStart + Math.Max(0, day)) % DaysPerYear / MonthDays % 12;

    /// <summary>The year of the calendar that holds the day, from 1.</summary>
    public int YearOf(int day) => (_daysBeforeStart + Math.Max(0, day)) / DaysPerYear + 1;

    /// <summary>The first day of the war's clock in the month that holds <paramref name="day"/> (never before day 0).</summary>
    public int MonthStart(int day) => Math.Max(0, MonthIndex(day) * MonthDays - _daysBeforeStart);

    /// <summary>The plan and ledger of a played hero, or null when they have none yet.</summary>
    public HeroAgenda? AgendaOf(int person) => _agendas.TryGetValue(person, out HeroAgenda? agenda) ? agenda : null;

    /// <summary>The rung of the ladder the person stands on now.</summary>
    public HeroStanding StandingOf(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        if (person.Post == CharacterPost.Ruler)
        {
            return HeroStanding.Ruler;
        }

        if (person.Post == CharacterPost.Governor || person.Governs >= 0)
        {
            return HeroStanding.Governor;
        }

        if (person.Faction >= 0 && person.Fief >= 0)
        {
            return HeroStanding.Lord;
        }

        if (person.Faction >= 0)
        {
            return person.Post == CharacterPost.General || person.Rank >= 2 ? HeroStanding.Officer : HeroStanding.Retainer;
        }

        return person.Post switch
        {
            CharacterPost.Chief => HeroStanding.Chief,
            CharacterPost.Captain => HeroStanding.Captain,
            _ => HeroStanding.Drifter,
        };
    }

    /// <summary>
    /// Why the slot cannot be carried out by the person now: a town-life obstacle code, "army" (leading men), "weary",
    /// "court" (sworn to nobody), "post" (a ruler does not attend), "place" (not in the court's land), "nobody" (no one
    /// to call on), or null when it can. A free slot has nothing to do and returns null.
    /// </summary>
    public string? AgendaObstacle(Character person, AgendaSlot slot)
    {
        ArgumentNullException.ThrowIfNull(person);
        if (slot.Kind == AgendaKind.None)
        {
            return null;
        }

        string? state = LifeStateObstacle(person);
        if (state is not null)
        {
            return state;
        }

        if (person.Army >= 0)
        {
            return "army";
        }

        if (slot.Kind != AgendaKind.Rest && DailyOf(person.Id) is { } daily && daily.Fatigue >= WearyFatigue)
        {
            return "weary";
        }

        if (slot.Kind != AgendaKind.Rest && SlotHours(slot) is var hours && hours < LongJobHours && NextHour + hours > BedHour + 1)
        {
            // Not something to start this late: it would keep the hero from their bed.
            return "late";
        }

        switch (slot.Kind)
        {
            case AgendaKind.Activity:
                return slot.Activity is { } id && _content.TryGetActivity(id, out ActivityDef? def) ? ActivityObstacle(person, def!) : "other";
            case AgendaKind.Serve:
                if (person.Faction < 0)
                {
                    return "court";
                }

                if (person.Post == CharacterPost.Ruler)
                {
                    return "post";
                }

                return _regions[LocationOf(person)].Owner == person.Faction ? null : "place";
            case AgendaKind.Visit:
                return FirstCallable(person) >= 0 ? null : "nobody";
            default:
                return null;
        }
    }

    /// <summary>Jobs at least this long take a whole day and night and may start at any hour.</summary>
    public const int LongJobHours = 16;

    /// <summary>The hour of the day the next tick falls in (the plan is taken up at the turn of the hour).</summary>
    private int NextHour => (Tick + 1) % TicksPerDay / TicksPerHour;

    /// <summary>How many hours a part of the day keeps the hero busy.</summary>
    public int SlotHours(AgendaSlot slot) => slot.Kind switch
    {
        AgendaKind.Activity => slot.Activity is { } id && _content.TryGetActivity(id, out ActivityDef? def) ? def!.Hours : 0,
        AgendaKind.Serve => ServeHours,
        AgendaKind.Visit => VisitHours,
        AgendaKind.Rest => RestHours,
        _ => 0,
    };

    /// <summary>The people the person could call on where they stand, in id order: grown, free, awake to visitors.</summary>
    public List<Character> CallablePeople(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        var found = new List<Character>();
        int where = LocationOf(person);
        for (int i = 0; i < _people.Count; i++)
        {
            Character other = _people[i];
            if (Callable(person, other, where))
            {
                found.Add(other);
            }
        }

        return found;
    }

    private int FirstCallable(Character person)
    {
        int where = LocationOf(person);
        for (int i = 0; i < _people.Count; i++)
        {
            if (Callable(person, _people[i], where))
            {
                return i;
            }
        }

        return -1;
    }

    private bool Callable(Character person, Character other, int where) =>
        other.Id != person.Id && other.IsAlive && other.HeldBy < 0 && other.TravelTo < 0
        && other.Post is not (CharacterPost.Child or CharacterPost.Prisoner) && other.IsAdultAt(Day, DaysPerYear)
        && LocationOf(other) == where;

    // ---------------------------------------------------------------- commands

    private void SetAgenda(SetAgendaCommand command)
    {
        Character? hero = CharacterById(HeroOf(command.PlayerId));
        if (hero is null || !hero.IsAlive || !IsHero(hero.Id) || command.Slots is null)
        {
            return;
        }

        HeroAgenda agenda = Agenda(hero);
        for (int i = 0; i < AgendaSlots; i++)
        {
            AgendaSlot slot = i < command.Slots.Count ? command.Slots[i] : AgendaSlot.Free;
            if (slot.Kind == AgendaKind.Activity && (slot.Activity is not { } id || !_content.TryGetActivity(id, out _)))
            {
                slot = AgendaSlot.Free;
            }

            agenda.Slots[i] = slot.Kind == AgendaKind.Activity ? slot : new AgendaSlot(slot.Kind);
        }
    }

    private HeroAgenda Agenda(Character hero)
    {
        if (!_agendas.TryGetValue(hero.Id, out HeroAgenda? agenda))
        {
            agenda = new HeroAgenda(hero.Id, MonthIndex(Day));
            agenda.Snapshot(hero, SkillTotal(hero.Id));
            _agendas.Add(hero.Id, agenda);
        }

        return agenda;
    }

    private int SkillTotal(int person)
    {
        int total = 0;
        for (int s = 0; s < SkillList.Count; s++)
        {
            total += SkillLevel(person, s);
        }

        return total;
    }

    // ---------------------------------------------------------------- the days

    /// <summary>The hour a part of the day's window closes: the next part's start, or bedtime for the evening.</summary>
    public static int AgendaWindowEnd(int part) => part + 1 < AgendaHours.Length ? AgendaHours[part + 1] : BedHour;

    /// <summary>
    /// Every hour, a played hero with a plan takes up the part of the day whose window the hour falls in, unless it was
    /// settled today: done as soon as nothing stands in the way, or skipped (with the last reason) when the window
    /// closes on it. A part still busy with the one before simply starts later.
    /// </summary>
    private void AgendaHourly()
    {
        if (_agendas.Count == 0)
        {
            return;
        }

        int hourNext = (Tick + 1) % TicksPerDay / TicksPerHour;
        int part = -1;
        for (int p = 0; p < AgendaHours.Length; p++)
        {
            if (hourNext >= AgendaHours[p] && hourNext < AgendaWindowEnd(p))
            {
                part = p;
            }
        }

        if (part < 0)
        {
            return;
        }

        int day = (Tick + 1) / TicksPerDay;
        bool closing = hourNext == AgendaWindowEnd(part) - 1;
        foreach (KeyValuePair<int, HeroAgenda> pair in _agendas)
        {
            Character? hero = CharacterById(pair.Key);
            HeroAgenda agenda = pair.Value;
            AgendaSlot slot = agenda.Slots[part];
            if (hero is null || !hero.IsAlive || slot.Kind == AgendaKind.None || agenda.SettledDay[part] == day)
            {
                continue;
            }

            string? why = AgendaObstacle(hero, slot);
            if (why is not null)
            {
                int code = Array.IndexOf(SkipCodes, why);
                agenda.PartWhy[part] = code >= 0 ? code : SkipCodes.Length - 1;
                if (closing)
                {
                    agenda.Skipped++;
                    agenda.LastSkip = agenda.PartWhy[part];
                    agenda.SettledDay[part] = day;
                }

                continue;
            }

            agenda.Done++;
            agenda.DoneByPart[part]++;
            agenda.SettledDay[part] = day;
            switch (slot.Kind)
            {
                case AgendaKind.Activity:
                    _content.TryGetActivity(slot.Activity!.Value, out ActivityDef? def);
                    PerformActivity(hero, def!);
                    break;
                case AgendaKind.Serve:
                    AttendCourt(hero, agenda);
                    break;
                case AgendaKind.Visit:
                    CallOnSomebody(hero, agenda);
                    break;
                case AgendaKind.Rest:
                    TakeRest(hero);
                    break;
            }
        }
    }

    /// <summary>A morning at court: merit, a governance check for a little more, a stipend by rank from the treasury, the ruler's eye.</summary>
    private void AttendCourt(Character hero, HeroAgenda agenda)
    {
        LifeOrNew(hero).BusyUntil = Tick + ServeHours * TicksPerHour;
        int court = hero.Faction;
        int chance = Math.Clamp(50 + (EffectiveAbility(hero, Ability.Governance) - 40 - hero.Rank * 8) * 3 / 2, 10, 90);
        bool well = Random.NextInt(100) < chance;
        AddMerit(hero, well ? 2 : 1);
        int stipend = Math.Min(Math.Max(0, _factions[court].Silver), 1 + hero.Rank);
        _factions[court].Silver -= stipend;
        hero.Silver += stipend;
        if (well && RulerOf(court) is { } ruler)
        {
            hero.ChangeRelation(ruler.Id, 1);
            ruler.ChangeRelation(hero.Id, 1);
        }

        agenda.Served++;
    }

    /// <summary>An afternoon calling on somebody in town: a charm check grows the acquaintance on both sides, by more when it goes well.</summary>
    private void CallOnSomebody(Character hero, HeroAgenda agenda)
    {
        List<Character> callable = CallablePeople(hero);
        LifeOrNew(hero).BusyUntil = Tick + VisitHours * TicksPerHour;
        if (callable.Count == 0)
        {
            return;
        }

        Character other = callable[Random.NextInt(callable.Count)];
        int warmth = hero.RelationWith(other.Id);
        int chance = Math.Clamp(40 + (EffectiveAbility(hero, Ability.Charm) - 50) + warmth / 4, 10, 90);
        bool well = Random.NextInt(100) < chance;
        int gain = well ? 4 : 1;
        hero.ChangeRelation(other.Id, gain);
        other.ChangeRelation(hero.Id, gain);
        agenda.Met(other.Id);
    }

    private void TakeRest(Character hero)
    {
        // An evening's rest ends at bedtime.
        int hours = Math.Max(1, Math.Min(RestHours, BedHour - NextHour));
        LifeOrNew(hero).BusyUntil = Tick + hours * TicksPerHour;
        AddStress(hero, -3);
        if (DailyOf(hero.Id) is { } daily)
        {
            daily.Fatigue = Math.Max(0, daily.Fatigue - 15);
        }
    }

    /// <summary>
    /// When a month ends, every played hero living the daily life gets the ledger of the month closed and a fresh one
    /// opened; the event tells the client a new month has begun.
    /// </summary>
    private void AgendaDaily()
    {
        if ((_daysBeforeStart + Day + 1) % MonthDays != 0)
        {
            return;
        }

        int month = MonthIndex(Day + 1);
        foreach (KeyValuePair<int, DailyRecord> pair in _daily)
        {
            Character? hero = CharacterById(pair.Key);
            if (hero is null || !hero.IsAlive || !IsHero(hero.Id))
            {
                continue;
            }

            HeroAgenda agenda = Agenda(hero);
            agenda.Close(hero, SkillTotal(hero.Id), month);
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.MonthBegan, LocationOf(hero), -1, -1, hero.Faction, hero.Id, Value: month, Amount: agenda.Last!.Done));
        }
    }

    // ---------------------------------------------------------------- hash and save

    private void WriteAgendaHash(StateHasher hasher)
    {
        hasher.Add(_agendas.Count);
        foreach (KeyValuePair<int, HeroAgenda> pair in _agendas)
        {
            pair.Value.WriteHash(hasher);
        }
    }

    private void SaveAgendas(SimWriter writer)
    {
        writer.WriteInt32(_agendas.Count);
        foreach (KeyValuePair<int, HeroAgenda> pair in _agendas)
        {
            pair.Value.Save(writer);
        }
    }

    private void LoadAgendas(SimReader reader)
    {
        _agendas.Clear();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            HeroAgenda agenda = HeroAgenda.Load(reader);
            _agendas.Add(agenda.Person, agenda);
        }
    }
}

/// <summary>What a month did to a hero: the plan's tally and how the hero's numbers moved from its first day to its last.</summary>
public sealed record MonthReport(
    int Month,
    int Done,
    int Skipped,
    int Served,
    int Silver,
    int Fame,
    int Merit,
    int Stress,
    int Skills,
    int Victories,
    IReadOnlyList<int> Abilities,
    IReadOnlyList<int> Met);

/// <summary>A played hero's plan of the day and the open ledger of the month, closed into <see cref="Last"/> when it ends.</summary>
public sealed class HeroAgenda
{
    public const int MaxMet = 6;

    private readonly int[] _startAbilities = new int[Character.AbilityCount];
    private readonly List<int> _met = new();
    private int _startSilver;
    private int _startFame;
    private int _startMerit;
    private int _startStress;
    private int _startSkills;
    private int _startVictories;

    public HeroAgenda(int person, int month)
    {
        Person = person;
        Month = month;
    }

    public int Person { get; }

    /// <summary>The month the open ledger belongs to.</summary>
    public int Month { get; private set; }

    public AgendaSlot[] Slots { get; } = { AgendaSlot.Free, AgendaSlot.Free, AgendaSlot.Free };

    public int Done { get; set; }

    public int Skipped { get; set; }

    public int Served { get; set; }

    /// <summary>Index of the last reason a part of the day was skipped, into the world's skip codes.</summary>
    public int LastSkip { get; set; } = -1;

    public int[] DoneByPart { get; } = new int[CampaignWorld.AgendaSlots];

    /// <summary>The day each part of the day was last settled (done or given up), so it is taken up once a day.</summary>
    public int[] SettledDay { get; } = { -1, -1, -1 };

    /// <summary>The last reason each part of the day had to wait, into the world's skip codes.</summary>
    public int[] PartWhy { get; } = { -1, -1, -1 };

    /// <summary>People called on this month, first meetings first, at most <see cref="MaxMet"/>.</summary>
    public IReadOnlyList<int> MetThisMonth => _met;

    /// <summary>The ledger of the month that ended last, or null before the first month ends.</summary>
    public MonthReport? Last { get; private set; }

    internal void Met(int other)
    {
        if (!_met.Contains(other) && _met.Count < MaxMet)
        {
            _met.Add(other);
        }
    }

    internal void Snapshot(Character hero, int skills)
    {
        for (int a = 0; a < Character.AbilityCount; a++)
        {
            _startAbilities[a] = hero.Get((Ability)a);
        }

        _startSilver = hero.Silver;
        _startFame = hero.Fame;
        _startMerit = hero.Merit;
        _startStress = hero.Stress;
        _startSkills = skills;
        _startVictories = hero.Victories;
    }

    internal void Close(Character hero, int skills, int month)
    {
        var abilities = new int[Character.AbilityCount];
        for (int a = 0; a < Character.AbilityCount; a++)
        {
            abilities[a] = hero.Get((Ability)a) - _startAbilities[a];
        }

        Last = new MonthReport(Month, Done, Skipped, Served, hero.Silver - _startSilver, hero.Fame - _startFame, hero.Merit - _startMerit,
            hero.Stress - _startStress, skills - _startSkills, hero.Victories - _startVictories, abilities, _met.ToArray());
        Month = month;
        Done = 0;
        Skipped = 0;
        Served = 0;
        LastSkip = -1;
        Array.Clear(DoneByPart);
        _met.Clear();
        Snapshot(hero, skills);
    }

    internal void WriteHash(StateHasher hasher)
    {
        hasher.Add(Person);
        hasher.Add(Month);
        foreach (AgendaSlot slot in Slots)
        {
            hasher.Add((int)slot.Kind);
            hasher.Add(slot.Activity?.ToString() ?? string.Empty);
        }

        hasher.Add(Done);
        hasher.Add(Skipped);
        hasher.Add(Served);
        hasher.Add(LastSkip);
        foreach (int done in DoneByPart)
        {
            hasher.Add(done);
        }

        for (int p = 0; p < SettledDay.Length; p++)
        {
            hasher.Add(SettledDay[p]);
            hasher.Add(PartWhy[p]);
        }

        hasher.Add(_met.Count);
        foreach (int met in _met)
        {
            hasher.Add(met);
        }

        foreach (int value in Start())
        {
            hasher.Add(value);
        }

        hasher.Add(Last is null);
        if (Last is { } last)
        {
            foreach (int value in Flatten(last))
            {
                hasher.Add(value);
            }
        }
    }

    internal void Save(SimWriter writer)
    {
        writer.WriteInt32(Person);
        writer.WriteInt32(Month);
        foreach (AgendaSlot slot in Slots)
        {
            writer.WriteInt32((int)slot.Kind);
            writer.WriteString(slot.Activity?.ToString() ?? string.Empty);
        }

        writer.WriteInt32(Done);
        writer.WriteInt32(Skipped);
        writer.WriteInt32(Served);
        writer.WriteInt32(LastSkip);
        foreach (int done in DoneByPart)
        {
            writer.WriteInt32(done);
        }

        for (int p = 0; p < SettledDay.Length; p++)
        {
            writer.WriteInt32(SettledDay[p]);
            writer.WriteInt32(PartWhy[p]);
        }

        writer.WriteInt32(_met.Count);
        foreach (int met in _met)
        {
            writer.WriteInt32(met);
        }

        foreach (int value in Start())
        {
            writer.WriteInt32(value);
        }

        writer.WriteBool(Last is not null);
        if (Last is { } last)
        {
            int[] flat = Flatten(last);
            writer.WriteInt32(flat.Length);
            foreach (int value in flat)
            {
                writer.WriteInt32(value);
            }
        }
    }

    internal static HeroAgenda Load(SimReader reader)
    {
        var agenda = new HeroAgenda(reader.ReadInt32(), reader.ReadInt32());
        for (int i = 0; i < agenda.Slots.Length; i++)
        {
            var kind = (AgendaKind)reader.ReadInt32();
            string id = reader.ReadString();
            agenda.Slots[i] = id.Length > 0 ? new AgendaSlot(kind, ContentId.Parse(id)) : new AgendaSlot(kind);
        }

        agenda.Done = reader.ReadInt32();
        agenda.Skipped = reader.ReadInt32();
        agenda.Served = reader.ReadInt32();
        agenda.LastSkip = reader.ReadInt32();
        for (int i = 0; i < agenda.DoneByPart.Length; i++)
        {
            agenda.DoneByPart[i] = reader.ReadInt32();
        }

        for (int p = 0; p < agenda.SettledDay.Length; p++)
        {
            agenda.SettledDay[p] = reader.ReadInt32();
            agenda.PartWhy[p] = reader.ReadInt32();
        }

        int met = reader.ReadInt32();
        for (int i = 0; i < met; i++)
        {
            agenda._met.Add(reader.ReadInt32());
        }

        for (int a = 0; a < Character.AbilityCount; a++)
        {
            agenda._startAbilities[a] = reader.ReadInt32();
        }

        agenda._startSilver = reader.ReadInt32();
        agenda._startFame = reader.ReadInt32();
        agenda._startMerit = reader.ReadInt32();
        agenda._startStress = reader.ReadInt32();
        agenda._startSkills = reader.ReadInt32();
        agenda._startVictories = reader.ReadInt32();
        if (reader.ReadBool())
        {
            int length = reader.ReadInt32();
            var flat = new int[length];
            for (int i = 0; i < length; i++)
            {
                flat[i] = reader.ReadInt32();
            }

            agenda.Last = Unflatten(flat);
        }

        return agenda;
    }

    private IEnumerable<int> Start()
    {
        foreach (int value in _startAbilities)
        {
            yield return value;
        }

        yield return _startSilver;
        yield return _startFame;
        yield return _startMerit;
        yield return _startStress;
        yield return _startSkills;
        yield return _startVictories;
    }

    private static int[] Flatten(MonthReport r)
    {
        var flat = new List<int> { r.Month, r.Done, r.Skipped, r.Served, r.Silver, r.Fame, r.Merit, r.Stress, r.Skills, r.Victories };
        flat.AddRange(r.Abilities);
        flat.Add(r.Met.Count);
        flat.AddRange(r.Met);
        return flat.ToArray();
    }

    private static MonthReport Unflatten(int[] f)
    {
        int a = 10;
        int[] abilities = f[a..(a + Character.AbilityCount)];
        int metAt = a + Character.AbilityCount;
        int[] met = f[(metAt + 1)..(metAt + 1 + f[metAt])];
        return new MonthReport(f[0], f[1], f[2], f[3], f[4], f[5], f[6], f[7], f[8], f[9], abilities, met);
    }
}
