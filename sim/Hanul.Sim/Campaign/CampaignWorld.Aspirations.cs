using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>A life's work fulfilled: who, which and on what day; the book of lives keeps them in the order they came.</summary>
public readonly record struct LifeWork(int Person, int Aspiration, int Day);

/// <summary>Where one goal of a stage stands.</summary>
public readonly record struct AspirationGoalState(AspirationGoal Goal, int Now, int Needed)
{
    public bool Met => Now >= Needed;
}

/// <summary>
/// Life's works (숙원): the goals people carry for a lifetime, far beyond a ruler's vow or a wanderer's aim. Conquest is
/// one road among many; others are to become the merchant prince of the realms, a sword saint, the sage of the age, a
/// living saint, to walk every land, to raise a great house, to keep a long peace, to make a golden age. Each climbs
/// stages; each stage asks for things the world already measures (silver, ventures, duels, piety, descendants, the
/// realm's order...) or deeds tallied since it was taken up, and rewards the climb. The last stage writes the person
/// into the book of lives with an epilogue.
/// The player's hero and ruler choose theirs; everyone else of age takes the one their nature and gifts draw them to,
/// and the aims they pick on the road and a ruling holder's appetite for war lean toward it. Choices come from each
/// person's own day stream, so no other system's draws move.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Days between two looks at where a person's life's work stands.</summary>
    public const int AspirationCheckDays = 8;

    /// <summary>Days someone rests after fulfilling or setting aside a life's work before the AI takes up another.</summary>
    public const int AspirationRest = 180;

    /// <summary>Stress laid on someone who sets aside a life's work they had climbed.</summary>
    public const int ForsakeStress = 15;

    /// <summary>Lives the book keeps; the oldest are let go past this.</summary>
    public const int MaxLifeWorks = 512;

    /// <summary>Aim weight added for an aim of the road that serves the person's life's work.</summary>
    public const int AspirationAimLean = 4;

    private const ulong AspirationSalt = 0x41_53_50_49;
    private const uint AspirationTag = 0x5053_4148; // HASP
    private const int TallyCount = AspirationMeasure.Peace - AspirationMeasure.Tournaments + 1;

    private int[] _aspiration = Array.Empty<int>();
    private int[] _aspirationStage = Array.Empty<int>();
    private int[] _aspirationSince = Array.Empty<int>();
    private int[] _aspirationRest = Array.Empty<int>();
    private int[] _aspirationTally = Array.Empty<int>();
    private readonly List<LifeWork> _lifeWorks = new();
    private AspirationDef[]? _aspirationDefs;
    private uint[]? _aspirationAims;

    /// <summary>The loaded life's works, in id order.</summary>
    public IReadOnlyList<AspirationDef> AspirationDefs => _aspirationDefs ??= _content.Aspirations.ToArray();

    /// <summary>The book of lives: every life's work fulfilled, oldest first.</summary>
    public IReadOnlyList<LifeWork> LifeWorks => _lifeWorks;

    /// <summary>The life's work the person carries (index into <see cref="AspirationDefs"/>), or -1.</summary>
    public int AspirationOf(int person) => person >= 0 && person < _aspiration.Length ? _aspiration[person] : -1;

    /// <summary>Stages of their life's work the person has climbed (0 at the start).</summary>
    public int AspirationStageOf(int person) => person >= 0 && person < _aspirationStage.Length ? _aspirationStage[person] : 0;

    /// <summary>The day the person took up their life's work.</summary>
    public int AspirationSinceOf(int person) => AspirationOf(person) >= 0 ? _aspirationSince[person] : 0;

    /// <summary>The newest life's work the person fulfilled, or -1: it names the title they are known by.</summary>
    public int HonourOf(int person)
    {
        for (int i = _lifeWorks.Count - 1; i >= 0; i--)
        {
            if (_lifeWorks[i].Person == person)
            {
                return _lifeWorks[i].Aspiration;
            }
        }

        return -1;
    }

    /// <summary>Whether the person may take up the life's work now; null when they may, else why not ("age", "ruler", "subject", "held", "dead").</summary>
    public string? AspirationObstacle(Character person, int aspiration)
    {
        ArgumentNullException.ThrowIfNull(person);
        if (aspiration < 0 || aspiration >= AspirationDefs.Count)
        {
            return "unknown";
        }

        if (!person.IsAlive || person.Post == CharacterPost.Prisoner)
        {
            return "dead";
        }

        if (!person.IsAdultAt(Day, DaysPerYear))
        {
            return "age";
        }

        if (AspirationOf(person.Id) == aspiration)
        {
            return "held";
        }

        return AspirationDefs[aspiration].For switch
        {
            AspirationFor.Ruler when !Rules(person) => "ruler",
            AspirationFor.Subject when Rules(person) => "subject",
            _ => null,
        };
    }

    /// <summary>Where each goal of the stage the person is climbing stands; empty when they carry none or have climbed it all.</summary>
    public List<AspirationGoalState> AspirationGoals(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        var goals = new List<AspirationGoalState>();
        int a = AspirationOf(person.Id);
        if (a < 0)
        {
            return goals;
        }

        AspirationDef def = AspirationDefs[a];
        int stage = AspirationStageOf(person.Id);
        if (stage >= def.Stages.Count)
        {
            return goals;
        }

        foreach (AspirationGoal goal in def.Stages[stage].Goals)
        {
            goals.Add(new AspirationGoalState(goal, MeasureFor(person, goal), AspirationNeed(goal)));
        }

        return goals;
    }

    /// <summary>How the court's ruler's life's work bends their will to make war: -2 .. 2.</summary>
    public int AspirationWarOf(int faction)
    {
        if (RulerOf(faction) is not { } ruler || AspirationOf(ruler.Id) is var a && a < 0)
        {
            return 0;
        }

        return Math.Clamp(AspirationDefs[a].War, -2, 2);
    }

    /// <summary>Aim weight the person's life's work adds to an aim of the road. Pure; read while minds think in parallel.</summary>
    private int AspirationAimBias(int person, AimKind kind)
    {
        int a = AspirationOf(person);
        if (a < 0)
        {
            return 0;
        }

        uint[] masks = AspirationAimMasks();
        return a < masks.Length && (masks[a] & (1u << (int)kind)) != 0 ? AspirationAimLean : 0;
    }

    private uint[] AspirationAimMasks()
    {
        if (_aspirationAims is { } ready)
        {
            return ready;
        }

        var masks = new uint[AspirationDefs.Count];
        for (int a = 0; a < masks.Length; a++)
        {
            foreach (string name in AspirationDefs[a].Aims)
            {
                if (Enum.TryParse(name.Replace("_", string.Empty, StringComparison.Ordinal), ignoreCase: true, out AimKind kind))
                {
                    masks[a] |= 1u << (int)kind;
                }
            }
        }

        _aspirationAims = masks;
        return masks;
    }

    private bool Rules(Character person) =>
        person.Post == CharacterPost.Ruler && ValidFaction(person.Faction) && _factions[person.Faction].Ruler == person.Id;

    private void EnsureAspirations()
    {
        int n = _people.Count;
        if (_aspiration.Length >= n)
        {
            return;
        }

        int old = _aspiration.Length;
        Array.Resize(ref _aspiration, n);
        Array.Resize(ref _aspirationStage, n);
        Array.Resize(ref _aspirationSince, n);
        Array.Resize(ref _aspirationRest, n);
        Array.Resize(ref _aspirationTally, n * TallyCount);
        for (int i = old; i < n; i++)
        {
            _aspiration[i] = -1;
        }
    }

    private void AspirationsDaily()
    {
        if (AspirationDefs.Count == 0)
        {
            return;
        }

        EnsureAspirations();
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (!person.IsAlive)
            {
                continue;
            }

            int a = _aspiration[i];
            if (a < 0)
            {
                if ((Day + i * 7) % 45 == 0 && Day >= _aspirationRest[i] && !IsHero(i) && person.Post != CharacterPost.Prisoner
                    && person.IsAdultAt(Day, DaysPerYear))
                {
                    ChooseAspiration(person);
                }

                continue;
            }

            AspirationDef def = AspirationDefs[a];
            bool rules = Rules(person);
            if (def.For == AspirationFor.Ruler && !rules)
            {
                SetAside(person, lostSeat: true);
                continue;
            }

            ObserveAspirationJourney(person, LocationOf(person));

            if (rules)
            {
                int peace = i * TallyCount + (AspirationMeasure.Peace - AspirationMeasure.Tournaments);
                _aspirationTally[peace] = AtWarWithAnyone(person.Faction) ? 0
                    : _aspirationTally[peace] + (Day > _aspirationSince[i] ? 1 : 0);
            }

            if ((Day + i) % AspirationCheckDays != 0)
            {
                continue;
            }

            int stage = _aspirationStage[i];
            if (stage < def.Stages.Count && StageMet(person, def.Stages[stage]))
            {
                Climb(person, a, stage);
            }
        }
    }

    private bool StageMet(Character person, AspirationStage stage)
    {
        foreach (AspirationGoal goal in stage.Goals)
        {
            if (MeasureFor(person, goal) < AspirationNeed(goal))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The amount a goal really needs in this world: the land a world has caps how far one can walk.</summary>
    /// <summary>The amount a goal asks for on this campaign map.</summary>
    public int AspirationNeed(AspirationGoal goal) => goal.Measure switch
    {
        AspirationMeasure.Continents => Math.Min(goal.Amount, _landfallContinentCount),
        AspirationMeasure.Landmarks => Math.Min(goal.Amount, _namedLandmarkSites.Length),
        AspirationMeasure.Visited => Math.Min(goal.Amount, Math.Max(1, _regions.Length * 3 / 4)),
        AspirationMeasure.Regions => Math.Min(goal.Amount, Math.Max(1, _regions.Length * 2 / 3)),
        _ => goal.Amount,
    };

    private void Climb(Character person, int a, int stage)
    {
        AspirationDef def = AspirationDefs[a];
        AspirationStage reached = def.Stages[stage];
        person.Fame = Math.Max(0, person.Fame + reached.Fame);
        person.Silver += reached.Silver;
        if (reached.Prestige != 0)
        {
            AddPrestige(HouseOf(person), reached.Prestige);
        }

        if (reached.Piety != 0)
        {
            AddPiety(person, reached.Piety);
        }

        if (reached.Calm > 0)
        {
            AddStress(person, -reached.Calm);
        }

        if (reached.Authority != 0 && Rules(person) && person.Faction < _factionState.Length)
        {
            _factionState[person.Faction].Authority = Math.Clamp(_factionState[person.Faction].Authority + reached.Authority, 0, MaxAuthority);
        }

        if (reached.Raise is { } raise && Enum.TryParse(raise.Ability, ignoreCase: true, out Ability ability))
        {
            person.Raise(ability, raise.Amount);
        }

        int i = person.Id;
        _aspirationStage[i] = stage + 1;
        if (stage + 1 < def.Stages.Count)
        {
            _events.Add(new CampaignEvent(Tick, CampaignEventKind.AspirationRose, LocationOf(person), -1, -1, person.Faction, person.Id, Value: a, Amount: stage + 1));
            return;
        }

        _lifeWorks.Add(new LifeWork(person.Id, a, Day));
        if (_lifeWorks.Count > MaxLifeWorks)
        {
            _lifeWorks.RemoveAt(0);
        }

        _aspiration[i] = -1;
        _aspirationStage[i] = 0;
        _aspirationRest[i] = Day + AspirationRest;
        ClearTally(i);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.AspirationFulfilled, LocationOf(person), -1, -1, person.Faction, person.Id, Value: a, Amount: stage + 1));
    }

    /// <summary>The AI's pick: the life's work its nature, gifts and place in the world draw it to, from its own day stream.</summary>
    private void ChooseAspiration(Character person)
    {
        DeterministicRandom random = DayRandom(person.Id, AspirationSalt);
        if (random.NextInt(3) != 0)
        {
            return;
        }

        Soul? soul = SoulOf(person.Id) is { Tempered: true } s ? s : null;
        IReadOnlyList<AspirationDef> defs = AspirationDefs;
        var weights = new int[defs.Count];
        bool canJourney = MayTravel(person);
        int total = 0;
        for (int d = 0; d < defs.Count; d++)
        {
            AspirationDef def = defs[d];
            if (AspirationObstacle(person, d) is not null || HonourOf(person.Id) == d
                || (RequiresJourney(def) && !canJourney))
            {
                continue;
            }

            int w = def.Weight * 10 + person.Get(def.DrawAbility) / 5;
            if (soul is not null)
            {
                for (int k = 0; k < def.Leans.Count; k++)
                {
                    w += def.Leans[k].Weight * soul.FacetOf(def.Leans[k].Facet) / 5;
                }
            }

            weights[d] = Math.Max(0, w);
            total += weights[d];
        }

        if (total == 0)
        {
            return;
        }

        int roll = random.NextInt(total);
        int pick = 0;
        while (pick < defs.Count - 1 && roll >= weights[pick])
        {
            roll -= weights[pick];
            pick++;
        }

        TakeUp(person, pick);
    }

    private void TakeUp(Character person, int a)
    {
        EnsureAspirations();
        int i = person.Id;
        _aspiration[i] = a;
        _aspirationStage[i] = 0;
        _aspirationSince[i] = Day;
        ClearTally(i);
        int where = LocationOf(person);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.AspirationTaken, where, -1, -1, person.Faction, person.Id, Value: a));
        ObserveAspirationJourney(person, where);
    }

    private void SetAside(Character person, bool lostSeat)
    {
        int i = person.Id;
        int a = _aspiration[i];
        if (a < 0)
        {
            return;
        }

        if (!lostSeat && _aspirationStage[i] > 0)
        {
            AddStress(person, ForsakeStress);
        }

        _events.Add(new CampaignEvent(Tick, CampaignEventKind.AspirationForsaken, LocationOf(person), -1, -1, person.Faction, person.Id, Value: a, Amount: lostSeat ? 1 : 0));
        _aspiration[i] = -1;
        _aspirationStage[i] = 0;
        _aspirationRest[i] = Day + AspirationRest;
        ClearTally(i);
    }

    private void ClearTally(int person) => Array.Clear(_aspirationTally, person * TallyCount, TallyCount);

    /// <summary>Has the person take up a life's work at once (tests and scripted openings).</summary>
    internal void TakeAspirationNow(int person, int aspiration)
    {
        EnsureAspirations();
        if (CharacterById(person) is { } who && aspiration >= 0 && aspiration < AspirationDefs.Count)
        {
            TakeUp(who, aspiration);
        }
    }

    /// <summary>A deed counts toward the life's work its doer carries.</summary>
    private void AspirationDeed(Character person, DeedKind kind)
    {
        int i = person.Id;
        if (i < 0 || i >= _aspiration.Length || _aspiration[i] < 0)
        {
            return;
        }

        AspirationMeasure? measure = kind switch
        {
            DeedKind.WonTournament => AspirationMeasure.Tournaments,
            DeedKind.WonDuel => AspirationMeasure.Duels,
            DeedKind.FoundLandmark => AspirationMeasure.Landmarks,
            DeedKind.ClearedSite => AspirationMeasure.Delves,
            DeedKind.ScatteredOutlaws => AspirationMeasure.Outlaws,
            DeedKind.DidMission => AspirationMeasure.Errands,
            DeedKind.Victory => AspirationMeasure.Battles,
            DeedKind.TookRegion => AspirationMeasure.Conquests,
            DeedKind.SchemeDone => AspirationMeasure.Schemes,
            _ => null,
        };
        if (measure is { } m)
        {
            _aspirationTally[i * TallyCount + (m - AspirationMeasure.Tournaments)]++;
        }
    }

    private void TakeAspiration(TakeAspirationCommand command)
    {
        if (CharacterById(command.CharacterId) is not { } person || !ActsAs(command.PlayerId, person))
        {
            return;
        }

        EnsureAspirations();
        if (command.Aspiration < 0)
        {
            SetAside(person, lostSeat: false);
            return;
        }

        if (AspirationObstacle(person, command.Aspiration) is not null)
        {
            return;
        }

        SetAside(person, lostSeat: false);
        TakeUp(person, command.Aspiration);
    }

    /// <summary>Where the person stands on what a goal counts.</summary>
    private int MeasureFor(Character person, AspirationGoal goal)
    {
        int f = Rules(person) ? person.Faction : -1;
        int i = person.Id;
        switch (goal.Measure)
        {
            case AspirationMeasure.Silver:
                return person.Silver;
            case AspirationMeasure.Treasury:
                return f >= 0 ? _factions[f].Silver : 0;
            case AspirationMeasure.Ventures:
            {
                int owned = 0;
                for (int v = 0; v < _ventures.Count; v++)
                {
                    owned += _ventures[v].Owner == i ? 1 : 0;
                }

                return owned;
            }

            case AspirationMeasure.Fame:
                return person.Fame;
            case AspirationMeasure.Piety:
                return PietyOf(person);
            case AspirationMeasure.Prestige:
                return HouseOf(person)?.Prestige ?? 0;
            case AspirationMeasure.Descendants:
                return DescendantsOf(i);
            case AspirationMeasure.BestSkill:
            {
                int best = 0;
                for (int s = 0; s < SkillList.Count; s++)
                {
                    best = Math.Max(best, SkillLevel(i, s));
                }

                return best;
            }

            case AspirationMeasure.Skilled:
            {
                int skilled = 0;
                for (int s = 0; s < SkillList.Count; s++)
                {
                    skilled += SkillLevel(i, s) >= 5 ? 1 : 0;
                }

                return skilled;
            }

            case AspirationMeasure.Perks:
            {
                int perks = 0;
                for (int l = 0; l < LifestyleDefs.Count; l++)
                {
                    perks += PerksWon(i, l);
                }

                return perks;
            }

            case AspirationMeasure.Relics:
            {
                int relics = 0;
                for (int k = 0; k < _items.Count; k++)
                {
                    relics += _items[k].Owner == i && StageFor(RenownOf(_items[k])) >= 1 ? 1 : 0;
                }

                return relics;
            }

            case AspirationMeasure.Visited:
            {
                if (ExplorerOf(i) is not { } explorer)
                {
                    return 0;
                }

                int visited = 0;
                for (int r = 0; r < explorer.Regions.Length; r++)
                {
                    visited += explorer.Regions[r] == RegionKnowledge.Visited ? 1 : 0;
                }

                return visited;
            }

            case AspirationMeasure.Continents:
                return ExplorerOf(i)?.Continents.Count ?? 0;
            case AspirationMeasure.Landmarks when ExplorerOf(i) is { } exploration:
                return DiscoveredLandmarks(exploration);
            case AspirationMeasure.Feats:
                return ExplorerOf(i)?.Feats.Count ?? 0;
            case AspirationMeasure.Repute:
            {
                int best = 0;
                for (int r = 0; r < _regions.Length; r++)
                {
                    best = Math.Max(best, ReputeIn(i, r));
                }

                return best;
            }

            case AspirationMeasure.Regions:
                return f >= 0 ? RegionsHeld(f) : 0;
            case AspirationMeasure.Doctrines:
            {
                if (f < 0 || f >= _factionRealm.Length)
                {
                    return 0;
                }

                int known = 0;
                bool[] doctrines = _factionRealm[f].Known;
                for (int d = 0; d < doctrines.Length; d++)
                {
                    known += doctrines[d] ? 1 : 0;
                }

                return known;
            }

            case AspirationMeasure.Prosperity:
                return f >= 0 ? ProsperityOf(f) : 0;
            case AspirationMeasure.Order:
                return f >= 0 && RegionsHeld(f) > 0 ? AverageOrder(f) : 0;
            case AspirationMeasure.Allies:
            {
                if (f < 0)
                {
                    return 0;
                }

                int allies = 0;
                for (int g = 0; g < _factions.Length; g++)
                {
                    allies += Allied(f, g) && RulerOf(g) is not null ? 1 : 0;
                }

                return allies;
            }

            case AspirationMeasure.Disciples:
                return DisciplesOf(i).Count;
            case AspirationMeasure.Sworn:
            {
                int sworn = 0;
                for (int k = 0; k < person.Sworn.Count; k++)
                {
                    sworn += CharacterById(person.Sworn[k]) is { IsAlive: true } ? 1 : 0;
                }

                return sworn;
            }

            case AspirationMeasure.Rank:
                return person.Rank;
            case AspirationMeasure.Ability:
                return Enum.TryParse(goal.Ability, ignoreCase: true, out Ability ability) ? person.Get(ability) : 0;
            default:
                int tally = i < _aspiration.Length
                    ? _aspirationTally[i * TallyCount + (goal.Measure - AspirationMeasure.Tournaments)] : 0;
                return goal.Measure == AspirationMeasure.Duels ? tally + MartialSignboardsOf(i) : tally;
        }
    }

    /// <summary>Living children and grandchildren.</summary>
    public int DescendantsOf(int person)
    {
        int count = 0;
        for (int k = 0; k < _people.Count; k++)
        {
            Character p = _people[k];
            if (p.Father == person || p.Mother == person)
            {
                count += p.IsAlive ? 1 : 0;
                for (int g = 0; g < _people.Count; g++)
                {
                    Character c = _people[g];
                    count += c.IsAlive && (c.Father == p.Id || c.Mother == p.Id) ? 1 : 0;
                }
            }
        }

        return count;
    }

    private bool HasAspirationState(int person) => _aspiration[person] >= 0 || _aspirationRest[person] > 0;

    private void WriteAspirationHash(StateHasher hasher)
    {
        int count = AspirationStateCount();
        if (count == 0 && _lifeWorks.Count == 0)
        {
            return;
        }

        hasher.Add(AspirationTag);
        hasher.Add(count);
        for (int i = 0; i < _aspiration.Length; i++)
        {
            if (!HasAspirationState(i))
            {
                continue;
            }

            hasher.Add(i);
            hasher.Add(_aspirationRest[i]);
            hasher.Add(_aspiration[i]);
            if (_aspiration[i] >= 0)
            {
                hasher.Add(_aspirationStage[i]);
                hasher.Add(_aspirationSince[i]);
                for (int t = 0; t < TallyCount; t++)
                {
                    hasher.Add(_aspirationTally[i * TallyCount + t]);
                }
            }
        }

        hasher.Add(_lifeWorks.Count);
        foreach (LifeWork work in _lifeWorks)
        {
            hasher.Add(work.Person);
            hasher.Add(work.Aspiration);
            hasher.Add(work.Day);
        }
    }

    private int AspirationStateCount()
    {
        int count = 0;
        for (int i = 0; i < _aspiration.Length; i++)
        {
            if (HasAspirationState(i))
            {
                count++;
            }
        }

        return count;
    }

    private void SaveAspirations(SimWriter writer)
    {
        int count = AspirationStateCount();
        if (count == 0 && _lifeWorks.Count == 0)
        {
            return;
        }

        writer.WriteUInt32(AspirationTag);
        writer.WriteInt32(count);
        for (int i = 0; i < _aspiration.Length; i++)
        {
            if (!HasAspirationState(i))
            {
                continue;
            }

            writer.WriteInt32(i);
            writer.WriteInt32(_aspirationRest[i]);
            int aspiration = _aspiration[i];
            writer.WriteBool(aspiration >= 0);
            if (aspiration >= 0)
            {
                writer.WriteString(AspirationDefs[aspiration].Id.Value);
                writer.WriteInt32(_aspirationStage[i]);
                writer.WriteInt32(_aspirationSince[i]);
                for (int t = 0; t < TallyCount; t++)
                {
                    writer.WriteInt32(_aspirationTally[i * TallyCount + t]);
                }
            }
        }

        writer.WriteInt32(_lifeWorks.Count);
        foreach (LifeWork work in _lifeWorks)
        {
            writer.WriteInt32(work.Person);
            writer.WriteString(AspirationDefs[work.Aspiration].Id.Value);
            writer.WriteInt32(work.Day);
        }
    }

    private void LoadAspirations(SimReader reader)
    {
        Array.Fill(_aspiration, -1);
        Array.Clear(_aspirationStage);
        Array.Clear(_aspirationSince);
        Array.Clear(_aspirationRest);
        Array.Clear(_aspirationTally);
        _lifeWorks.Clear();
        if (!reader.TryReadTag(AspirationTag))
        {
            return;
        }

        int count = reader.ReadInt32();
        if (count < 0 || count > _people.Count)
        {
            throw new InvalidDataException("Invalid number of life goal records.");
        }

        EnsureAspirations();
        int previous = -1;
        for (int record = 0; record < count; record++)
        {
            int person = reader.ReadInt32();
            int rest = reader.ReadInt32();
            if (person <= previous || CharacterById(person) is null || rest < 0)
            {
                throw new InvalidDataException("Invalid life goal holder.");
            }

            previous = person;
            _aspirationRest[person] = rest;
            if (!reader.ReadBool())
            {
                continue;
            }

            int aspiration = ReadAspirationId(reader);
            int stage = reader.ReadInt32();
            int since = reader.ReadInt32();
            if ((uint)stage >= (uint)AspirationDefs[aspiration].Stages.Count || since < 0 || since > Day)
            {
                throw new InvalidDataException("Invalid life goal progress.");
            }

            _aspiration[person] = aspiration;
            _aspirationStage[person] = stage;
            _aspirationSince[person] = since;
            for (int t = 0; t < TallyCount; t++)
            {
                int tally = reader.ReadInt32();
                if (tally < 0)
                {
                    throw new InvalidDataException("Invalid life goal tally.");
                }

                _aspirationTally[person * TallyCount + t] = tally;
            }
        }

        int works = reader.ReadInt32();
        if (works < 0 || works > MaxLifeWorks)
        {
            throw new InvalidDataException("Invalid number of completed life goals.");
        }

        for (int w = 0; w < works; w++)
        {
            int person = reader.ReadInt32();
            int aspiration = ReadAspirationId(reader);
            int day = reader.ReadInt32();
            if (CharacterById(person) is null || day < 0 || day > Day)
            {
                throw new InvalidDataException("Invalid completed life goal.");
            }

            _lifeWorks.Add(new LifeWork(person, aspiration, day));
        }
    }

    private int ReadAspirationId(SimReader reader)
    {
        string id = reader.ReadString();
        for (int i = 0; i < AspirationDefs.Count; i++)
        {
            if (AspirationDefs[i].Id.Value == id)
            {
                return i;
            }
        }

        throw new InvalidDataException($"Unknown life goal {id}.");
    }
}

/// <summary>The hero's player, or a court for its ruler, takes up a life's work; -1 sets the one carried aside.</summary>
public sealed record TakeAspirationCommand : SimCommand
{
    public required int CharacterId { get; init; }

    /// <summary>The life's work's index in id order, or -1 to set it aside.</summary>
    public required int Aspiration { get; init; }
}
