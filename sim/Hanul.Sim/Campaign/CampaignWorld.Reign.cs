using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>A dilemma a ruler has faced, so the same one waits its cooldown before it comes again.</summary>
public readonly record struct DilemmaMark(int Person, int Event, int Day);

/// <summary>
/// The reign: rulers change over a lifetime and their realms change with them, as in Crusader Kings. A ruler meets
/// dilemmas fitted to their age, their nature and the state of the realm, and how they answer reshapes them. People
/// mellow or harden as they age. Each realm keeps a character of its own (기풍), which slowly takes on the nature of
/// whoever rules it, gives small bonuses where it is marked, and chafes against a new ruler of another temper. The
/// estates of the realm like or dislike the ruler's nature, so the court's politics shift with each succession.
/// Dilemmas are drawn from each ruler's own daily stream, so they shift no other system's draws.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Every this many days (staggered by person) a ruler may meet a dilemma.</summary>
    public const int DilemmaEvery = 24;

    /// <summary>The odds in a hundred that a ruler meets a dilemma on their day.</summary>
    public const int DilemmaOdds = 50;

    /// <summary>How far, summed over the facets past 50 points apart, a ruler and their realm's character must differ to chafe.</summary>
    public const int EthosClashLine = 60;

    /// <summary>The most an estate's approval moves for the ruler's nature, either way.</summary>
    public const int MaxNatureApproval = 10;

    private const ulong DilemmaSalt = 0x44_49_4C;

    private int[] _reignRuler = Array.Empty<int>();
    private int[] _reignStart = Array.Empty<int>();
    private sbyte[] _ethos = Array.Empty<sbyte>();
    private bool[] _ethosSet = Array.Empty<bool>();
    private readonly List<DilemmaMark> _dilemmaMarks = new();
    private List<CourtEventDef>? _dilemmaDefs;

    /// <summary>The loaded dilemmas, in id order.</summary>
    public IReadOnlyList<CourtEventDef> DilemmaDefs => _dilemmaDefs ??= CourtEventDefs.Where(d => d.Dilemma).ToList();

    /// <summary>The dilemmas rulers have faced, for cooldowns and the chronicle.</summary>
    public IReadOnlyList<DilemmaMark> DilemmaMarks => _dilemmaMarks;

    /// <summary>The season of life a person is in.</summary>
    public LifeStage LifeStageOf(Character person)
    {
        ArgumentNullException.ThrowIfNull(person);
        int age = person.AgeAt(Day, DaysPerYear);
        return age < 25 ? LifeStage.Youth : age < 50 ? LifeStage.Prime : age < 65 ? LifeStage.Elder : LifeStage.Twilight;
    }

    /// <summary>The day the court's present ruler took the seat, or -1.</summary>
    public int ReignStartOf(int faction) => faction >= 0 && faction < _reignStart.Length ? _reignStart[faction] : -1;

    /// <summary>Whole years the court's present ruler has reigned.</summary>
    public int ReignYearsOf(int faction) => ReignStartOf(faction) is var start and >= 0 ? Math.Max(0, Day - start) / DaysPerYear : 0;

    /// <summary>The realm's character on one facet, -100 to 100 (0 before it has formed).</summary>
    public int EthosOf(int faction, Facet facet) =>
        faction >= 0 && faction * Soul.FacetCount + (int)facet < _ethos.Length ? _ethos[faction * Soul.FacetCount + (int)facet] : 0;

    /// <summary>How far the ruler's nature stands from the realm's character: the points past 50 apart, summed over the facets.</summary>
    public int EthosClashOf(int faction)
    {
        if (RulerOf(faction) is not { } ruler || SoulOf(ruler.Id) is not { Tempered: true } soul || faction >= _ethosSet.Length || !_ethosSet[faction])
        {
            return 0;
        }

        int clash = 0;
        for (int k = 0; k < Soul.FacetCount; k++)
        {
            clash += Math.Max(0, Math.Abs(soul.Facets[k] - EthosOf(faction, (Facet)k)) - 50);
        }

        return clash;
    }

    /// <summary>Whether the realm and its ruler fit one condition a dilemma can ask for.</summary>
    public bool ReignHolds(int faction, Character ruler, ReignState state)
    {
        ArgumentNullException.ThrowIfNull(ruler);
        return state switch
        {
            ReignState.AtWar => AtWarWithAnyone(faction),
            ReignState.AtPeace => !AtWarWithAnyone(faction),
            ReignState.Poor => _factions[faction].Silver < 80,
            ReignState.Rich => _factions[faction].Silver >= 1200,
            ReignState.Unrest => RegionsHeld(faction) > 0 && AverageOrder(faction) < 40,
            ReignState.Calm => RegionsHeld(faction) > 0 && AverageOrder(faction) >= 70,
            ReignState.HeirGrown => GrownChildAtCourt(faction, ruler),
            ReignState.NoHeir => !HasLivingChild(ruler),
            ReignState.NewReign => ReignStartOf(faction) >= 0 && Day - ReignStartOf(faction) < DaysPerYear,
            ReignState.LongReign => ReignYearsOf(faction) >= 20,
            ReignState.EthosClash => EthosClashOf(faction) >= EthosClashLine,
            ReignState.BlocAngry => AnyBloc(faction, angry: true),
            ReignState.BlocPleased => AnyBloc(faction, angry: false),
            ReignState.Strong => RegionsHeld(faction) >= 8,
            ReignState.Weak => RegionsHeld(faction) <= 2,
            ReignState.Rival => HasRivalRuler(ruler),
            _ => false,
        };
    }

    /// <summary>Whether a dilemma fits this ruler now: their season of life, their nature, their realm, and its cooldown.</summary>
    public bool DilemmaFits(int faction, Character ruler, CourtEventDef def)
    {
        ArgumentNullException.ThrowIfNull(ruler);
        ArgumentNullException.ThrowIfNull(def);
        if (!def.Dilemma || ruler.Stress < def.MinStress || (def.Married && ruler.Spouse < 0) || !HasAnyTrait(ruler, def.RequiresTraits))
        {
            return false;
        }

        if (def.Stages.Count > 0 && !def.Stages.Contains(LifeStageOf(ruler)))
        {
            return false;
        }

        if (def.Facets.Count > 0)
        {
            if (SoulOf(ruler.Id) is not { Tempered: true } soul)
            {
                return false;
            }

            for (int k = 0; k < def.Facets.Count; k++)
            {
                if (!def.Facets[k].Holds(soul.FacetOf(def.Facets[k].Facet)))
                {
                    return false;
                }
            }
        }

        for (int k = 0; k < def.Realm.Count; k++)
        {
            if (!ReignHolds(faction, ruler, def.Realm[k]))
            {
                return false;
            }
        }

        int index = IndexOfEvent(def.Id);
        for (int i = _dilemmaMarks.Count - 1; i >= 0; i--)
        {
            DilemmaMark mark = _dilemmaMarks[i];
            if (mark.Person == ruler.Id && mark.Event == index && Day - mark.Day < def.Cooldown)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>What the realm's character adds to one of its numbers: a little for each facet it is plainly one way on.</summary>
    internal int EthosStat(int faction, RealmStat stat)
    {
        if (faction < 0 || faction >= _ethosSet.Length || !_ethosSet[faction])
        {
            return 0;
        }

        int sum = 0;
        for (int k = 0; k < Soul.FacetCount; k++)
        {
            int value = _ethos[faction * Soul.FacetCount + k];
            if (Math.Abs(value) < MarkedFacet)
            {
                continue;
            }

            (RealmStat High, int HighBy, RealmStat Low, int LowBy) mark = EthosMarks[k];
            if (value > 0 && mark.High == stat)
            {
                sum += mark.HighBy;
            }
            else if (value < 0 && mark.Low == stat)
            {
                sum += mark.LowBy;
            }
        }

        return sum;
    }

    /// <summary>What each facet of a realm's character gives when it is marked high or low (half a doctrine at most).</summary>
    public static readonly (RealmStat High, int HighBy, RealmStat Low, int LowBy)[] EthosMarks =
    {
        (RealmStat.Recruits, 10, RealmStat.Walls, 1),   // courage: the young take up arms / the walls are kept
        (RealmStat.Order, 2, RealmStat.Silver, 2),      // compassion: the people trust the crown / the dues are squeezed
        (RealmStat.Growth, 1, RealmStat.Rest, 2),       // ambition: towns spread / soldiers are spared
        (RealmStat.Order, 1, RealmStat.Income, 5),      // honour: oaths hold / bargains are sharp
        (RealmStat.Learning, 2, RealmStat.Food, 10),    // curiosity: new learning / the old ways of the field
        (RealmStat.Income, 5, RealmStat.Recruits, 5),   // temperance: thrift / a hot-blooded people
        (RealmStat.Income, 5, RealmStat.Walls, 1),      // sociability: trade and guests / a closed country
        (RealmStat.Order, 2, RealmStat.Learning, 1),    // piety: the shrines steady folk / free thought
    };

    /// <summary>How much an estate's approval moves for the ruler's nature, within ten either way, less for a ruler who chafes against the realm's ways.</summary>
    internal int NatureApproval(int faction, int bloc)
    {
        if (RulerOf(faction) is not { } ruler || SoulOf(ruler.Id) is not { Tempered: true } soul)
        {
            return 0;
        }

        IReadOnlyList<FacetValue> likes = _blocDefs[bloc].Facets;
        int sum = 0;
        for (int k = 0; k < likes.Count; k++)
        {
            sum += likes[k].Value * soul.FacetOf(likes[k].Facet) / 50;
        }

        int clash = EthosClashOf(faction);
        if (clash >= EthosClashLine)
        {
            sum -= Math.Min(5, clash / EthosClashLine * 2);
        }

        return Math.Clamp(sum, -MaxNatureApproval, MaxNatureApproval);
    }

    private void EnsureReign()
    {
        int n = _factions.Length;
        if (_reignRuler.Length == n)
        {
            return;
        }

        int old = _reignRuler.Length;
        Array.Resize(ref _reignRuler, n);
        Array.Resize(ref _reignStart, n);
        Array.Resize(ref _ethosSet, n);
        Array.Resize(ref _ethos, n * Soul.FacetCount);
        for (int f = old; f < n; f++)
        {
            _reignRuler[f] = -1;
            _reignStart[f] = -1;
        }
    }

    private void ReignDaily()
    {
        EnsureReign();
        for (int f = 0; f < _factions.Length; f++)
        {
            Character? ruler = RulerOf(f);
            if (ruler is null || !ruler.IsAlive)
            {
                continue;
            }

            if (_reignRuler[f] != ruler.Id)
            {
                // The first ruler a game opens on has reigned some years already; a new one starts their reign today.
                _reignStart[f] = _reignRuler[f] < 0 && Day < DaysPerYear ? Day - 5 * DaysPerYear : Day;
                _reignRuler[f] = ruler.Id;
            }

            if (SoulOf(ruler.Id) is not { Tempered: true } soul)
            {
                continue;
            }

            if (!_ethosSet[f])
            {
                // A realm's character forms from its first ruler, at half their strength.
                for (int k = 0; k < Soul.FacetCount; k++)
                {
                    _ethos[f * Soul.FacetCount + k] = (sbyte)(soul.Facets[k] / 2);
                }

                _ethosSet[f] = true;
            }

            if ((Day + f) % 30 == 0)
            {
                EthosMonthly(f, ruler, soul);
            }

            if ((Day + ruler.Id * 7) % DilemmaEvery == 0 && !Awaiting(ruler.Id) && DilemmaDefs.Count > 0)
            {
                MeetDilemma(f, ruler);
            }
        }

        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (person.IsAlive && (Day + person.Id * 37) % DaysPerYear == 0 && person.IsAdultAt(Day, DaysPerYear) && SoulOf(person.Id) is { Tempered: true } aging)
            {
                AgeDrift(person, aging);
            }
        }
    }

    /// <summary>The realm leans a point toward its ruler on each facet where they differ; a ruler at odds with its ways feels it.</summary>
    private void EthosMonthly(int f, Character ruler, Soul soul)
    {
        for (int k = 0; k < Soul.FacetCount; k++)
        {
            int at = f * Soul.FacetCount + k;
            int gap = soul.Facets[k] - _ethos[at];
            if (Math.Abs(gap) > 10)
            {
                _ethos[at] = (sbyte)Math.Clamp(_ethos[at] + Math.Sign(gap), -100, 100);
            }
        }

        if (EthosClashOf(f) >= EthosClashLine && soul.FacetOf(Facet.Temperance) < 60)
        {
            AddStress(ruler, 2);
        }
    }

    /// <summary>A year older: the young grow hungry and hot, the grown steady, the old soften, turn to the shrines and let ambition go.</summary>
    private static void AgeDrift(Character person, Soul soul, LifeStage stage)
    {
        switch (stage)
        {
            case LifeStage.Youth:
                Drift(soul, Facet.Ambition, 1);
                Drift(soul, Facet.Temperance, -1);
                break;
            case LifeStage.Prime:
                Drift(soul, Facet.Temperance, 1);
                break;
            case LifeStage.Elder:
                Drift(soul, Facet.Temperance, 1);
                Drift(soul, Facet.Courage, -1);
                Drift(soul, Facet.Piety, 1);
                break;
            default:
                Drift(soul, Facet.Piety, 2);
                Drift(soul, Facet.Ambition, -2);
                Drift(soul, Facet.Curiosity, -1);
                break;
        }

        _ = person;
    }

    private void AgeDrift(Character person, Soul soul) => AgeDrift(person, soul, LifeStageOf(person));

    /// <summary>The ruler may meet one of the dilemmas that fit them, drawn by weight from their own stream.</summary>
    private void MeetDilemma(int f, Character ruler)
    {
        DeterministicRandom random = DayRandom(ruler.Id, DilemmaSalt);
        if (random.NextInt(100) >= DilemmaOdds)
        {
            return;
        }

        IReadOnlyList<CourtEventDef> defs = DilemmaDefs;
        var fits = new List<CourtEventDef>();
        int total = 0;
        for (int d = 0; d < defs.Count; d++)
        {
            if (DilemmaFits(f, ruler, defs[d]))
            {
                fits.Add(defs[d]);
                total += defs[d].Weight;
            }
        }

        if (total == 0)
        {
            return;
        }

        int roll = random.NextInt(total);
        CourtEventDef def = fits[0];
        for (int d = 0; d < fits.Count; d++)
        {
            if (roll < fits[d].Weight)
            {
                def = fits[d];
                break;
            }

            roll -= fits[d].Weight;
        }

        int other = -1;
        if (def.Other is not null)
        {
            other = PickOther(def, ruler, f);
            if (other < 0)
            {
                return;
            }
        }

        _dilemmaMarks.Add(new DilemmaMark(ruler.Id, IndexOfEvent(def.Id), Day));
        if (_dilemmaMarks.Count > 400)
        {
            _dilemmaMarks.RemoveAt(0);
        }

        var pending = new PendingCourtEvent(_nextCourtEventId++, def.Id, ruler.Id, other, f, Day, Day + CourtEventDays);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.CourtEventFired, LocationOf(ruler), -1, -1, f, ruler.Id, other, Value: IndexOfEvent(def.Id), Amount: pending.Id));
        _pendingCourtEvents.Add(pending);
    }

    /// <summary>A dilemma's answer reshapes the one who gives it and the character of their realm.</summary>
    private void ApplyReignAnswer(Character subject, int f, CourtEventOption chosen)
    {
        if (SoulOf(subject.Id) is { Tempered: true } soul)
        {
            for (int k = 0; k < chosen.Drift.Count; k++)
            {
                Drift(soul, chosen.Drift[k].Facet, chosen.Drift[k].Value);
            }

            for (int k = 0; k < chosen.AgainstNature.Count; k++)
            {
                if (chosen.AgainstNature[k].Holds(soul.FacetOf(chosen.AgainstNature[k].Facet)))
                {
                    AddStress(subject, AgainstNatureStress);
                    break;
                }
            }
        }

        EnsureReign();
        if (f >= 0 && f < _ethosSet.Length && _ethosSet[f])
        {
            for (int k = 0; k < chosen.Ethos.Count; k++)
            {
                int at = f * Soul.FacetCount + (int)chosen.Ethos[k].Facet;
                _ethos[at] = (sbyte)Math.Clamp(_ethos[at] + chosen.Ethos[k].Value, -100, 100);
            }
        }
    }

    /// <summary>How much a person's facets incline them to an answer (the dilemma's leans and the facets it goes against).</summary>
    private int FacetLean(Character subject, CourtEventOption option)
    {
        if ((option.Leans.Count == 0 && option.AgainstNature.Count == 0) || SoulOf(subject.Id) is not { Tempered: true } soul)
        {
            return 0;
        }

        int score = 0;
        for (int k = 0; k < option.Leans.Count; k++)
        {
            score += option.Leans[k].Value * soul.FacetOf(option.Leans[k].Facet) / 50;
        }

        for (int k = 0; k < option.AgainstNature.Count; k++)
        {
            if (option.AgainstNature[k].Holds(soul.FacetOf(option.AgainstNature[k].Facet)))
            {
                score -= 6;
                break;
            }
        }

        return score;
    }

    private bool GrownChildAtCourt(int f, Character ruler)
    {
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if ((person.Father == ruler.Id || person.Mother == ruler.Id) && Eligible(person, f))
            {
                return true;
            }
        }

        return false;
    }

    private bool HasLivingChild(Character ruler)
    {
        for (int i = 0; i < _people.Count; i++)
        {
            Character person = _people[i];
            if (person.IsAlive && (person.Father == ruler.Id || person.Mother == ruler.Id))
            {
                return true;
            }
        }

        return false;
    }

    private bool AnyBloc(int f, bool angry)
    {
        if (f >= _factionState.Length)
        {
            return false;
        }

        int[] approval = _factionState[f].Approval;
        for (int b = 0; b < approval.Length; b++)
        {
            if (angry ? approval[b] < AngryApproval : approval[b] >= PleasedApproval)
            {
                return true;
            }
        }

        return false;
    }

    private bool HasRivalRuler(Character ruler)
    {
        for (int f = 0; f < _factions.Length; f++)
        {
            if (RulerOf(f) is { IsAlive: true } other && other.Id != ruler.Id && ruler.RelationWith(other.Id) <= -50)
            {
                return true;
            }
        }

        return false;
    }

    private void WriteReignHash(StateHasher hasher)
    {
        hasher.Add(_reignRuler.Length);
        for (int f = 0; f < _reignRuler.Length; f++)
        {
            hasher.Add(_reignRuler[f]);
            hasher.Add(_reignStart[f]);
            hasher.Add(_ethosSet[f] ? 1 : 0);
        }

        for (int i = 0; i < _ethos.Length; i++)
        {
            hasher.Add((int)_ethos[i]);
        }

        hasher.Add(_dilemmaMarks.Count);
        for (int i = 0; i < _dilemmaMarks.Count; i++)
        {
            hasher.Add(_dilemmaMarks[i].Person);
            hasher.Add(_dilemmaMarks[i].Event);
            hasher.Add(_dilemmaMarks[i].Day);
        }
    }

    private void SaveReign(SimWriter writer)
    {
        writer.WriteInt32(_reignRuler.Length);
        for (int f = 0; f < _reignRuler.Length; f++)
        {
            writer.WriteInt32(_reignRuler[f]);
            writer.WriteInt32(_reignStart[f]);
            writer.WriteBool(_ethosSet[f]);
            for (int k = 0; k < Soul.FacetCount; k++)
            {
                writer.WriteInt32(_ethos[f * Soul.FacetCount + k]);
            }
        }

        writer.WriteInt32(_dilemmaMarks.Count);
        for (int i = 0; i < _dilemmaMarks.Count; i++)
        {
            writer.WriteInt32(_dilemmaMarks[i].Person);
            writer.WriteInt32(_dilemmaMarks[i].Event);
            writer.WriteInt32(_dilemmaMarks[i].Day);
        }
    }

    private void LoadReign(SimReader reader)
    {
        int n = reader.ReadInt32();
        _reignRuler = new int[n];
        _reignStart = new int[n];
        _ethosSet = new bool[n];
        _ethos = new sbyte[n * Soul.FacetCount];
        for (int f = 0; f < n; f++)
        {
            _reignRuler[f] = reader.ReadInt32();
            _reignStart[f] = reader.ReadInt32();
            _ethosSet[f] = reader.ReadBool();
            for (int k = 0; k < Soul.FacetCount; k++)
            {
                _ethos[f * Soul.FacetCount + k] = (sbyte)reader.ReadInt32();
            }
        }

        _dilemmaMarks.Clear();
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            _dilemmaMarks.Add(new DilemmaMark(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32()));
        }
    }
}
