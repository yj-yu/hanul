using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Campaign;

/// <summary>A court's ruler's vow: which ambition, when it was sworn, where things stood then, and against whom.</summary>
public sealed record AmbitionState(int Ambition, int Ruler, int Day, int Baseline, int Target, int TargetBaseline);

/// <summary>
/// Rulers' ambitions: every ruler, sooner or later, vows a long goal fitted to their nature (to take land, to pay back a
/// rival, to fill the treasury, to bring order, to leave a name, to learn, to raise a family, to win the estates). The
/// vow is told to the world, the court's AI leans toward it, and when it is kept or its days run out the ruler gains or
/// loses by it. Vows are drawn from the ruler's own daily stream, so they shift no other system's draws.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Days a ruler waits after a vow ends before vowing again.</summary>
    public const int AmbitionRest = 60;

    private const ulong AmbitionSalt = 0x41_4D_42;

    private AmbitionState?[] _ambitionStates = Array.Empty<AmbitionState?>();
    private int[] _ambitionRestUntil = Array.Empty<int>();
    private AmbitionDef[]? _ambitionDefs;

    /// <summary>The loaded ambitions, in id order.</summary>
    public IReadOnlyList<AmbitionDef> AmbitionDefs => _ambitionDefs ??= _content.Ambitions.ToArray();

    /// <summary>The court's ruler's vow in force, or null.</summary>
    public AmbitionState? AmbitionOf(int faction) =>
        faction >= 0 && faction < _ambitionStates.Length ? _ambitionStates[faction] : null;

    /// <summary>The kind of the court's ruler's vow, or null.</summary>
    public AmbitionKind? AmbitionKindOf(int faction) => AmbitionOf(faction) is { } state ? AmbitionDefs[state.Ambition].Kind : null;

    /// <summary>Where the vow stands: how much is done of what it asks, both in its own units.</summary>
    public (int Done, int Goal) AmbitionProgress(int faction)
    {
        if (AmbitionOf(faction) is not { } state || RulerOf(faction) is not { } ruler)
        {
            return (0, 0);
        }

        AmbitionDef def = AmbitionDefs[state.Ambition];
        int now = Measure(faction, ruler, def.Kind, state.Target);
        return def.Kind switch
        {
            AmbitionKind.Vengeance => (Math.Max(0, state.TargetBaseline - now), 1),
            AmbitionKind.Order or AmbitionKind.Harmony => (now, def.Amount),
            _ => (Math.Max(0, now - state.Baseline), def.Amount),
        };
    }

    private void EnsureAmbitions()
    {
        int n = _factions.Length;
        if (_ambitionStates.Length != n)
        {
            Array.Resize(ref _ambitionStates, n);
            Array.Resize(ref _ambitionRestUntil, n);
        }
    }

    private void AmbitionsDaily()
    {
        EnsureAmbitions();
        if (AmbitionDefs.Count == 0)
        {
            return;
        }

        for (int f = 0; f < _factions.Length; f++)
        {
            Character? ruler = RulerOf(f);
            AmbitionState? state = _ambitionStates[f];
            if (ruler is null || !ruler.IsAlive)
            {
                _ambitionStates[f] = null;
                continue;
            }

            if (state is not null && state.Ruler != ruler.Id)
            {
                // A vow dies with the one who swore it.
                _ambitionStates[f] = null;
                state = null;
            }

            if (state is null)
            {
                if ((Day + f * 11) % 30 == 0 && Day >= _ambitionRestUntil[f])
                {
                    Vow(f, ruler);
                }

                continue;
            }

            if ((Day + f) % 8 != 0)
            {
                continue;
            }

            (int done, int goal) = AmbitionProgress(f);
            AmbitionDef def = AmbitionDefs[state.Ambition];
            if (done >= goal && goal > 0)
            {
                EndAmbition(f, ruler, state, kept: true);
            }
            else if (Day - state.Day >= def.Days || (def.Kind == AmbitionKind.Vengeance && (RulerOf(state.Target) is null || !ValidFaction(state.Target))))
            {
                EndAmbition(f, ruler, state, kept: def.Kind == AmbitionKind.Vengeance && RulerOf(state.Target) is null);
            }
        }
    }

    /// <summary>The ruler swears the ambition their nature draws them to, from their own stream.</summary>
    private void Vow(int f, Character ruler)
    {
        DeterministicRandom random = DayRandom(ruler.Id, AmbitionSalt);
        Soul? soul = SoulOf(ruler.Id) is { Tempered: true } s ? s : null;
        int rival = MostHatedRival(f, ruler);
        int held = RegionsHeld(f);
        IReadOnlyList<AmbitionDef> defs = AmbitionDefs;
        var weights = new int[defs.Count];
        int total = 0;
        for (int d = 0; d < defs.Count; d++)
        {
            AmbitionDef def = defs[d];
            if (held < def.MinRegions || (def.Kind == AmbitionKind.Vengeance && rival < 0) || (def.Kind == AmbitionKind.Dynasty && ruler.Spouse < 0))
            {
                continue;
            }

            int w = def.Weight * 10;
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
        for (int d = 0; d < defs.Count; d++)
        {
            if (roll < weights[d])
            {
                pick = d;
                break;
            }

            roll -= weights[d];
        }

        AmbitionDef chosen = defs[pick];
        int target = chosen.Kind == AmbitionKind.Vengeance ? rival : -1;
        int baseline = Measure(f, ruler, chosen.Kind, target);
        _ambitionStates[f] = new AmbitionState(pick, ruler.Id, Day, baseline, target, target >= 0 ? RegionsHeld(target) : 0);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.AmbitionVowed, CapitalOf(f), -1, -1, f, ruler.Id, Value: pick, Amount: target));
    }

    /// <summary>Has the court's ruler swear one ambition at once (for tests and scripted openings).</summary>
    internal void VowNow(int f, int ambition)
    {
        EnsureAmbitions();
        if (RulerOf(f) is not { } ruler || ambition < 0 || ambition >= AmbitionDefs.Count)
        {
            return;
        }

        AmbitionDef def = AmbitionDefs[ambition];
        int target = def.Kind == AmbitionKind.Vengeance ? MostHatedRival(f, ruler) : -1;
        _ambitionStates[f] = new AmbitionState(ambition, ruler.Id, Day, Measure(f, ruler, def.Kind, target), target, target >= 0 ? RegionsHeld(target) : 0);
        _events.Add(new CampaignEvent(Tick, CampaignEventKind.AmbitionVowed, CapitalOf(f), -1, -1, f, ruler.Id, Value: ambition, Amount: target));
    }

    private void EndAmbition(int f, Character ruler, AmbitionState state, bool kept)
    {
        AmbitionDef def = AmbitionDefs[state.Ambition];
        _ambitionStates[f] = null;
        _ambitionRestUntil[f] = Day + AmbitionRest;
        if (kept)
        {
            AddPrestige(HouseOf(ruler), def.Prestige);
            ruler.Fame = Math.Max(0, ruler.Fame + def.Fame);
            AddStress(ruler, -def.Stress);
            if (f < _factionState.Length)
            {
                _factionState[f].Authority = Math.Clamp(_factionState[f].Authority + def.Authority, 0, MaxAuthority);
            }
        }
        else
        {
            AddPrestige(HouseOf(ruler), -def.Prestige / 3);
            AddStress(ruler, def.Stress / 2);
        }

        _events.Add(new CampaignEvent(Tick, kept ? CampaignEventKind.AmbitionKept : CampaignEventKind.AmbitionFailed, CapitalOf(f), -1, -1, f, ruler.Id, Value: state.Ambition, Amount: state.Target));
    }

    /// <summary>Where the realm stands on what an ambition of this kind counts.</summary>
    private int Measure(int f, Character ruler, AmbitionKind kind, int target)
    {
        switch (kind)
        {
            case AmbitionKind.Conquest:
                return RegionsHeld(f);
            case AmbitionKind.Vengeance:
                return target >= 0 && ValidFaction(target) ? RegionsHeld(target) : 0;
            case AmbitionKind.Wealth:
                return _factions[f].Silver;
            case AmbitionKind.Order:
                return RegionsHeld(f) > 0 ? AverageOrder(f) : 0;
            case AmbitionKind.Glory:
                return HouseOf(ruler)?.Prestige ?? 0;
            case AmbitionKind.Learning:
            {
                int known = 0;
                if (f < _factionRealm.Length)
                {
                    bool[] doctrines = _factionRealm[f].Known;
                    for (int i = 0; i < doctrines.Length; i++)
                    {
                        known += doctrines[i] ? 1 : 0;
                    }
                }

                return known;
            }

            case AmbitionKind.Dynasty:
            {
                int children = 0;
                for (int i = 0; i < _people.Count; i++)
                {
                    Character person = _people[i];
                    children += person.IsAlive && (person.Father == ruler.Id || person.Mother == ruler.Id) ? 1 : 0;
                }

                return children;
            }

            default:
            {
                if (f >= _factionState.Length || _factionState[f].Approval.Length == 0)
                {
                    return 0;
                }

                int least = 100;
                int[] approval = _factionState[f].Approval;
                for (int b = 0; b < approval.Length; b++)
                {
                    least = Math.Min(least, approval[b]);
                }

                return least;
            }
        }
    }

    /// <summary>The neighbouring court whose ruler this ruler likes least, if the grudge is real (-40 or worse); -1 for none.</summary>
    private int MostHatedRival(int f, Character ruler)
    {
        int best = -1;
        int worst = -40;
        for (int g = 0; g < _factions.Length; g++)
        {
            if (g != f && RulerOf(g) is { IsAlive: true } other && Neighbours(f, g))
            {
                int relation = ruler.RelationWith(other.Id);
                if (relation <= worst)
                {
                    worst = relation;
                    best = g;
                }
            }
        }

        return best;
    }

    private void WriteAmbitionHash(StateHasher hasher)
    {
        hasher.Add(_ambitionStates.Length);
        for (int f = 0; f < _ambitionStates.Length; f++)
        {
            AmbitionState? s = _ambitionStates[f];
            hasher.Add(s is null ? -1 : s.Ambition);
            if (s is not null)
            {
                hasher.Add(s.Ruler);
                hasher.Add(s.Day);
                hasher.Add(s.Baseline);
                hasher.Add(s.Target);
                hasher.Add(s.TargetBaseline);
            }

            hasher.Add(_ambitionRestUntil[f]);
        }
    }

    private void SaveAmbitions(SimWriter writer)
    {
        writer.WriteInt32(_ambitionStates.Length);
        for (int f = 0; f < _ambitionStates.Length; f++)
        {
            AmbitionState? s = _ambitionStates[f];
            writer.WriteInt32(s is null ? -1 : s.Ambition);
            if (s is not null)
            {
                writer.WriteInt32(s.Ruler);
                writer.WriteInt32(s.Day);
                writer.WriteInt32(s.Baseline);
                writer.WriteInt32(s.Target);
                writer.WriteInt32(s.TargetBaseline);
            }

            writer.WriteInt32(_ambitionRestUntil[f]);
        }
    }

    private void LoadAmbitions(SimReader reader)
    {
        int n = reader.ReadInt32();
        _ambitionStates = new AmbitionState?[n];
        _ambitionRestUntil = new int[n];
        for (int f = 0; f < n; f++)
        {
            int ambition = reader.ReadInt32();
            if (ambition >= 0)
            {
                _ambitionStates[f] = new AmbitionState(ambition, reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
            }

            _ambitionRestUntil[f] = reader.ReadInt32();
        }
    }
}
