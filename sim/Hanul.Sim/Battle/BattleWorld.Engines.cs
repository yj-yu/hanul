using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Battle;

/// <summary>The siege engines of an assault: placing them, pushing them to the wall, what they do there and how they die.</summary>
public sealed partial class BattleWorld
{
    private static readonly Fix64 HackRadiusSquared = SiegeRules.HackRadius * SiegeRules.HackRadius;

    private readonly List<SiegeEngine> _engines;

    /// <summary>The besiegers' engines, in id order; empty in a field battle or an assault without a kit.</summary>
    public IReadOnlyList<SiegeEngine> Engines => _engines;

    /// <summary>Engines the defenders destroyed.</summary>
    public int EnginesDestroyed
    {
        get
        {
            int count = 0;
            foreach (SiegeEngine engine in _engines)
            {
                count += engine.Stands ? 0 : 1;
            }

            return count;
        }
    }

    /// <summary>The column of the wall's outer face on a row, or -1 when the row has no wall.</summary>
    public int WallFaceX(int row)
    {
        if (!IsSiege)
        {
            return -1;
        }

        for (int x = 0; x < _fieldSize; x++)
        {
            if (_field.At(x, row) is Ground.Wall or Ground.Gate)
            {
                return x;
            }
        }

        return -1;
    }

    private List<SiegeEngine> PlaceEngines(SiegeKit kit)
    {
        var engines = new List<SiegeEngine>();
        if (!IsSiege || kit.IsEmpty)
        {
            return engines;
        }

        int gateRow = GateCentre.Y.FloorToInt();
        void Add(SiegeEngineKind kind, int row)
        {
            row = System.Math.Clamp(row, 2, _fieldSize - 3);
            int face = WallFaceX(row);
            if (face < 1)
            {
                return;
            }

            // Rams and towers stop a tile short of the face; a ladder's foot stands right against it.
            int dockX = kind == SiegeEngineKind.Ladder ? face - 1 : face - 2;
            FixVec2 dock = FixVec2.FromInts(dockX, row);
            FixVec2 start = kind == SiegeEngineKind.Ladder ? dock : FixVec2.FromInts(System.Math.Max(1, face - SiegeRules.StartDistance), row);
            engines.Add(new SiegeEngine(engines.Count, kind, start, dock));
        }

        for (int i = 0; i < kit.Rams && i < 1; i++)
        {
            Add(SiegeEngineKind.Ram, gateRow);
        }

        for (int i = 0; i < kit.Towers && i < SiegeRules.TowerOffsets.Length; i++)
        {
            Add(SiegeEngineKind.Tower, gateRow + SiegeRules.TowerOffsets[i]);
        }

        for (int i = 0; i < kit.Ladders && i < SiegeRules.LadderOffsets.Length; i++)
        {
            Add(SiegeEngineKind.Ladder, gateRow + SiegeRules.LadderOffsets[i]);
        }

        return engines;
    }

    /// <summary>
    /// Every tick the engines roll on towards their docks, pushed by their own crews, unless a defender's blade is on
    /// them; once a second the defenders' blades and arrows bite into the engines in reach and a ram at the gate swings.
    /// </summary>
    private void UpdateEngines()
    {
        if (_engines.Count == 0)
        {
            return;
        }

        bool second = Tick % SimClock.BattleTicksPerSecond == 0;
        bool burns = FireRules.Burns(_weather);
        foreach (SiegeEngine engine in _engines)
        {
            if (!engine.Stands)
            {
                continue;
            }

            bool blocked = Blocked(engine.Position);
            if (engine.State == SiegeEngineState.Moving && !blocked)
            {
                // Engines rolling up are an assault under way, not a stalemate.
                _lastHurtTick = Tick;
                FixVec2 delta = engine.Dock - engine.Position;
                Fix64 distance = delta.Length;
                if (distance <= SiegeRules.SpeedPerTick)
                {
                    engine.Position = engine.Dock;
                    engine.State = SiegeEngineState.Docked;
                }
                else
                {
                    engine.Position += delta * (SiegeRules.SpeedPerTick / distance);
                }
            }

            if (!second)
            {
                continue;
            }

            int damage = DamageToEngine(engine, burns);
            if (damage > 0)
            {
                engine.Hp -= damage;
                _lastHurtTick = Tick;
                if (engine.Hp <= 0)
                {
                    engine.Hp = 0;
                    engine.State = SiegeEngineState.Destroyed;
                    continue;
                }
            }

            if (engine.Kind == SiegeEngineKind.Ram && engine.State == SiegeEngineState.Docked && !blocked && _gateHp > 0)
            {
                _pendingGateDamage += SiegeRules.RamBlow;
                engine.GateDamage += SiegeRules.RamBlow;
            }
        }
    }

    /// <summary>True when a defender's blade is on the engine: its crew stops pushing or swinging to fight.</summary>
    private bool Blocked(FixVec2 at)
    {
        for (int i = 0; i < _soldiers.Length; i++)
        {
            ref readonly Soldier s = ref _soldiers[i];
            if (s.Side == 1 && s.State == SoldierState.Fighting && !_unitTypes[s.UnitIndex].Stats.IsRanged
                && FixVec2.DistanceSquared(s.Position, at) <= HackRadiusSquared)
            {
                return true;
            }
        }

        return false;
    }

    private int DamageToEngine(SiegeEngine engine, bool burns)
    {
        int damage = 0;
        for (int i = 0; i < _soldiers.Length; i++)
        {
            ref readonly Soldier s = ref _soldiers[i];
            if (s.Side != 1 || s.State != SoldierState.Fighting)
            {
                continue;
            }

            UnitType unit = _unitTypes[s.UnitIndex];
            Fix64 d2 = FixVec2.DistanceSquared(s.Position, engine.Position);
            if (!unit.Stats.IsRanged)
            {
                damage += d2 <= HackRadiusSquared ? SiegeRules.HackDamage : 0;
                continue;
            }

            // A ladder is thrown down by hand, not shot down.
            if (engine.Kind == SiegeEngineKind.Ladder || s.Ammo <= 0)
            {
                continue;
            }

            Fix64 range = unit.Stats.Range * Battlefield.RangeFactor(GroundAt(s.Position)) * WeatherRules.RangeFactor(_weather);
            if (d2 <= range * range)
            {
                damage += burns && _squads[s.SquadId].FireArrows ? SiegeRules.FireArrowDamage : SiegeRules.ArrowDamage;
            }
        }

        return damage;
    }

    /// <summary>
    /// How much faster than the bare wall a besieger climbs at a point: by a standing ladder twice, over a docked tower's
    /// bridge four times; one everywhere else and for the defenders.
    /// </summary>
    private Fix64 ClimbFactor(int side, FixVec2 at, Ground footing)
    {
        if (side != 0 || footing != Ground.Wall || _engines.Count == 0)
        {
            return Fix64.One;
        }

        return Fix64.FromInt(ClimbAt(at));
    }

    private int ClimbAt(FixVec2 at)
    {
        int row = at.Y.FloorToInt();
        int best = 1;
        foreach (SiegeEngine engine in _engines)
        {
            if (engine.State != SiegeEngineState.Docked)
            {
                continue;
            }

            int distance = System.Math.Abs(engine.Dock.Y.FloorToInt() - row);
            if (engine.Kind == SiegeEngineKind.Tower && distance <= SiegeRules.TowerReach)
            {
                best = System.Math.Max(best, SiegeRules.TowerClimb);
            }
            else if (engine.Kind == SiegeEngineKind.Ladder && distance <= SiegeRules.LadderReach)
            {
                best = System.Math.Max(best, SiegeRules.LadderClimb);
            }
        }

        return best;
    }

    /// <summary>
    /// True when a besieging squad marches over the wall on a row where a ladder stands or a tower's bridge is down,
    /// heading for a point on much the same row.
    /// </summary>
    private bool OverTheEngines(Squad squad, FixVec2 goal)
    {
        if (squad.Side != 0 || _engines.Count == 0 || Fix64.Abs(goal.Y - squad.Anchor.Y) > Fix64.FromInt(4))
        {
            return false;
        }

        int row = squad.Anchor.Y.FloorToInt();
        int face = WallFaceX(row);
        bool across = face >= 0 && squad.Anchor.X.FloorToInt() < _wallInnerX && goal.X.FloorToInt() >= face;
        return across && ClimbAt(squad.Anchor) > 1;
    }

    /// <summary>
    /// The footing malus of a blow struck up onto the battlements, cancelled for giants, who stand as tall as the
    /// wall, and for besiegers crossing a docked tower's bridge.
    /// </summary>
    private int WallReachRelief(UnitType unit, int side, FixVec2 at, Ground footing, Ground target)
    {
        bool upOntoWall = target is Ground.Wall or Ground.Gate && footing is not (Ground.Wall or Ground.Gate);
        if (!upOntoWall)
        {
            return 0;
        }

        if ((unit.Traits & UnitTraits.Giant) != 0 || (side == 0 && ClimbAt(at) >= SiegeRules.TowerClimb))
        {
            return Battlefield.WallReachMalus;
        }

        return 0;
    }

    private void HashEngines(StateHasher hasher)
    {
        hasher.Add(_engines.Count);
        foreach (SiegeEngine engine in _engines)
        {
            hasher.Add((byte)engine.Kind);
            hasher.Add((byte)engine.State);
            hasher.Add(engine.Position);
            hasher.Add(engine.Dock);
            hasher.Add(engine.Hp);
            hasher.Add(engine.GateDamage);
        }
    }

    private void WriteEngines(SimWriter writer)
    {
        writer.WriteInt32(_engines.Count);
        foreach (SiegeEngine engine in _engines)
        {
            writer.WriteByte((byte)engine.Kind);
            writer.WriteByte((byte)engine.State);
            writer.WriteFixVec2(engine.Position);
            writer.WriteFixVec2(engine.Dock);
            writer.WriteInt32(engine.Hp);
            writer.WriteInt32(engine.GateDamage);
        }
    }

    private void ReadEngines(SimReader reader)
    {
        int count = reader.ReadInt32();
        _engines.Clear();
        for (int i = 0; i < count; i++)
        {
            var kind = (SiegeEngineKind)reader.ReadByte();
            var state = (SiegeEngineState)reader.ReadByte();
            FixVec2 position = reader.ReadFixVec2();
            FixVec2 dock = reader.ReadFixVec2();
            _engines.Add(new SiegeEngine(i, kind, position, dock)
            {
                State = state,
                Hp = reader.ReadInt32(),
                GateDamage = reader.ReadInt32(),
            });
        }
    }
}
