using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Battle;

/// <summary>Standing order for one side of a skirmish.</summary>
public enum SideOrder : byte
{
    Advance = 0,
    Hold = 1,
}

public enum SoldierState : byte
{
    Fighting = 0,
    Routing = 1,
    Dead = 2,
    Fled = 3,
}

/// <summary>Sets the standing order of a whole side. Issued by that side's commander.</summary>
public sealed record SideOrderCommand : SimCommand
{
    public required int Side { get; init; }

    public required SideOrder Order { get; init; }
}

/// <summary>One soldier. A plain struct so the whole army sits in one array and hashes cheaply.</summary>
public struct Soldier
{
    public int Id { get; set; }

    public byte Side { get; set; }

    public FixVec2 Position { get; set; }

    public int Hp { get; set; }

    public int Attack { get; set; }

    public int Defense { get; set; }

    public Fix64 Speed { get; set; }

    public int Cooldown { get; set; }

    public int TargetId { get; set; }

    public SoldierState State { get; set; }

    public bool IsAlive => State is SoldierState.Fighting or SoldierState.Routing;
}

/// <summary>
/// First battle world: two blocks of soldiers on a 200×200 tile field. Soldiers pick the nearest enemy,
/// close in, strike once a second, and a side routs when it has lost three quarters of its men.
/// This is the sprint-0 skeleton that squads, formations, generals and content-driven stats grow from;
/// its job today is to prove the deterministic loop end to end (server headless run, CI hash check).
/// </summary>
public sealed class BattleWorld : SimWorld
{
    public const int FieldSize = 200;
    public const int AttackCooldownTicks = SimClock.BattleTicksPerSecond;
    private const int RetargetInterval = 10;
    private const int DrawWinner = 2;

    private static readonly Fix64 FieldMax = Fix64.FromInt(FieldSize);
    private static readonly Fix64 Reach = Fix64.FromFraction(6, 5);
    private static readonly Fix64 ReachSquared = Reach * Reach;
    private static readonly Fix64 RoutSpeedMultiplier = Fix64.FromFraction(3, 2);
    private static readonly Fix64 SpawnJitter = Fix64.FromFraction(3, 10);
    private static readonly Fix64 BaseSpeed = Fix64.FromFraction(8, 100);

    private Soldier[] _soldiers;
    private readonly SideOrder[] _orders = new SideOrder[2];
    private readonly int[] _startCounts = new int[2];
    private readonly int[] _aliveCounts = new int[2];
    private readonly int[] _fightingCounts = new int[2];
    private readonly bool[] _routed = new bool[2];
    private int _winner = -1;

    private BattleWorld(ulong seed, Soldier[] soldiers)
        : base(seed)
    {
        _soldiers = soldiers;
    }

    /// <summary>Winner side (0 or 1), 2 for a draw, -1 while the battle is still running.</summary>
    public int Winner => _winner;

    public bool IsOver => _winner >= 0;

    public ReadOnlySpan<Soldier> Soldiers => _soldiers;

    public int AliveCount(int side) => _aliveCounts[side];

    public int FightingCount(int side) => _fightingCounts[side];

    public SideOrder OrderOf(int side) => _orders[side];

    public static BattleWorld CreateSkirmish(ulong seed, int soldiersPerSide)
    {
        if (soldiersPerSide <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(soldiersPerSide), "Each side needs at least one soldier.");
        }

        var world = new BattleWorld(seed, new Soldier[soldiersPerSide * 2]);
        const int columns = 20;
        int id = 0;
        for (int side = 0; side < 2; side++)
        {
            int frontX = side == 0 ? 60 : 140;
            int facing = side == 0 ? 1 : -1;
            for (int n = 0; n < soldiersPerSide; n++)
            {
                int row = n / columns;
                int column = n % columns;
                var basePosition = FixVec2.FromInts(frontX - facing * row, FieldSize / 2 - columns / 2 + column);
                var jitter = new FixVec2(
                    world.Random.NextFix64(-SpawnJitter, SpawnJitter),
                    world.Random.NextFix64(-SpawnJitter, SpawnJitter));

                world._soldiers[id] = new Soldier
                {
                    Id = id,
                    Side = (byte)side,
                    Position = world.ClampToField(basePosition + jitter),
                    Hp = 100,
                    Attack = 10 + world.Random.NextInt(0, 3),
                    Defense = 4 + world.Random.NextInt(0, 3),
                    Speed = BaseSpeed,
                    Cooldown = world.Random.NextInt(0, AttackCooldownTicks),
                    TargetId = -1,
                    State = SoldierState.Fighting,
                };
                id++;
            }

            world._startCounts[side] = soldiersPerSide;
            world._aliveCounts[side] = soldiersPerSide;
            world._fightingCounts[side] = soldiersPerSide;
        }

        return world;
    }

    public override void WriteHash(StateHasher hasher)
    {
        ArgumentNullException.ThrowIfNull(hasher);
        hasher.Add(_soldiers.Length);
        for (int i = 0; i < _soldiers.Length; i++)
        {
            ref readonly Soldier s = ref _soldiers[i];
            hasher.Add(s.Id);
            hasher.Add(s.Side);
            hasher.Add(s.Position);
            hasher.Add(s.Hp);
            hasher.Add(s.Attack);
            hasher.Add(s.Defense);
            hasher.Add(s.Speed);
            hasher.Add(s.Cooldown);
            hasher.Add(s.TargetId);
            hasher.Add((byte)s.State);
        }

        for (int side = 0; side < 2; side++)
        {
            hasher.Add((byte)_orders[side]);
            hasher.Add(_startCounts[side]);
            hasher.Add(_aliveCounts[side]);
            hasher.Add(_fightingCounts[side]);
            hasher.Add(_routed[side]);
        }

        hasher.Add(_winner);
    }

    public override void Save(SimWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        SaveHeader(writer);
        writer.WriteInt32(_soldiers.Length);
        for (int i = 0; i < _soldiers.Length; i++)
        {
            ref readonly Soldier s = ref _soldiers[i];
            writer.WriteInt32(s.Id);
            writer.WriteByte(s.Side);
            writer.WriteFixVec2(s.Position);
            writer.WriteInt32(s.Hp);
            writer.WriteInt32(s.Attack);
            writer.WriteInt32(s.Defense);
            writer.WriteFix64(s.Speed);
            writer.WriteInt32(s.Cooldown);
            writer.WriteInt32(s.TargetId);
            writer.WriteByte((byte)s.State);
        }

        for (int side = 0; side < 2; side++)
        {
            writer.WriteByte((byte)_orders[side]);
            writer.WriteInt32(_startCounts[side]);
            writer.WriteInt32(_aliveCounts[side]);
            writer.WriteInt32(_fightingCounts[side]);
            writer.WriteBool(_routed[side]);
        }

        writer.WriteInt32(_winner);
    }

    public override void Load(SimReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        LoadHeader(reader);
        int count = reader.ReadInt32();
        _soldiers = new Soldier[count];
        for (int i = 0; i < count; i++)
        {
            _soldiers[i] = new Soldier
            {
                Id = reader.ReadInt32(),
                Side = reader.ReadByte(),
                Position = reader.ReadFixVec2(),
                Hp = reader.ReadInt32(),
                Attack = reader.ReadInt32(),
                Defense = reader.ReadInt32(),
                Speed = reader.ReadFix64(),
                Cooldown = reader.ReadInt32(),
                TargetId = reader.ReadInt32(),
                State = (SoldierState)reader.ReadByte(),
            };
        }

        for (int side = 0; side < 2; side++)
        {
            _orders[side] = (SideOrder)reader.ReadByte();
            _startCounts[side] = reader.ReadInt32();
            _aliveCounts[side] = reader.ReadInt32();
            _fightingCounts[side] = reader.ReadInt32();
            _routed[side] = reader.ReadBool();
        }

        _winner = reader.ReadInt32();
    }

    protected override void Apply(SimCommand command)
    {
        switch (command)
        {
            case SideOrderCommand order when order.Side is 0 or 1:
                _orders[order.Side] = order.Order;
                break;
            case SideOrderCommand order:
                throw new InvalidOperationException($"SideOrderCommand for unknown side {order.Side}.");
            default:
                throw new InvalidOperationException($"BattleWorld cannot apply {command.GetType().Name}.");
        }
    }

    protected override void Step()
    {
        if (_winner >= 0)
        {
            return;
        }

        for (int i = 0; i < _soldiers.Length; i++)
        {
            switch (_soldiers[i].State)
            {
                case SoldierState.Fighting:
                    StepFighting(i);
                    break;
                case SoldierState.Routing:
                    StepRouting(i);
                    break;
                case SoldierState.Dead:
                case SoldierState.Fled:
                    break;
            }
        }

        for (int side = 0; side < 2; side++)
        {
            if (!_routed[side] && _aliveCounts[side] * 4 < _startCounts[side])
            {
                RoutSide(side);
            }
        }

        if (_fightingCounts[0] == 0 || _fightingCounts[1] == 0)
        {
            _winner = _fightingCounts[0] == 0 && _fightingCounts[1] == 0 ? DrawWinner : _fightingCounts[0] == 0 ? 1 : 0;
        }
    }

    private void StepFighting(int index)
    {
        ref Soldier s = ref _soldiers[index];
        if (s.Cooldown > 0)
        {
            s.Cooldown--;
        }

        bool targetInvalid = s.TargetId < 0 || !_soldiers[s.TargetId].IsAlive;
        if (targetInvalid || (Tick + s.Id) % RetargetInterval == 0)
        {
            s.TargetId = FindNearestEnemy(index);
        }

        if (s.TargetId < 0)
        {
            return;
        }

        ref Soldier target = ref _soldiers[s.TargetId];
        FixVec2 delta = target.Position - s.Position;
        Fix64 distanceSquared = delta.LengthSquared;

        if (distanceSquared <= ReachSquared)
        {
            if (s.Cooldown == 0)
            {
                int damage = System.Math.Max(1, s.Attack - target.Defense / 2 + Random.NextInt(0, 4));
                target.Hp -= damage;
                s.Cooldown = AttackCooldownTicks;
                if (target.Hp <= 0)
                {
                    Kill(ref target);
                }
            }
        }
        else if (_orders[s.Side] == SideOrder.Advance)
        {
            Fix64 distance = Fix64.Sqrt(distanceSquared);
            Fix64 step = Fix64.Min(s.Speed, distance);
            s.Position = ClampToField(s.Position + delta * (step / distance));
        }
    }

    private void StepRouting(int index)
    {
        ref Soldier s = ref _soldiers[index];
        int enemy = FindNearestEnemy(index);
        FixVec2 away = enemy < 0 ? FixVec2.Zero : s.Position - _soldiers[enemy].Position;
        if (away.IsZero)
        {
            away = s.Side == 0 ? -FixVec2.UnitX : FixVec2.UnitX;
        }

        s.Position += away.Normalized() * (s.Speed * RoutSpeedMultiplier);
        if (s.Position.X <= Fix64.Zero || s.Position.X >= FieldMax || s.Position.Y <= Fix64.Zero || s.Position.Y >= FieldMax)
        {
            s.Position = ClampToField(s.Position);
            s.State = SoldierState.Fled;
            _aliveCounts[s.Side]--;
        }
    }

    private void RoutSide(int side)
    {
        _routed[side] = true;
        for (int i = 0; i < _soldiers.Length; i++)
        {
            ref Soldier s = ref _soldiers[i];
            if (s.Side == side && s.State == SoldierState.Fighting)
            {
                s.State = SoldierState.Routing;
                _fightingCounts[side]--;
            }
        }
    }

    private void Kill(ref Soldier target)
    {
        if (target.State == SoldierState.Fighting)
        {
            _fightingCounts[target.Side]--;
        }

        _aliveCounts[target.Side]--;
        target.State = SoldierState.Dead;
        target.Hp = 0;
    }

    private int FindNearestEnemy(int index)
    {
        ref readonly Soldier s = ref _soldiers[index];
        int best = -1;
        Fix64 bestDistance = Fix64.MaxValue;
        for (int j = 0; j < _soldiers.Length; j++)
        {
            ref readonly Soldier other = ref _soldiers[j];
            if (other.Side == s.Side || !other.IsAlive)
            {
                continue;
            }

            Fix64 d = FixVec2.DistanceSquared(s.Position, other.Position);
            if (d < bestDistance)
            {
                bestDistance = d;
                best = j;
            }
        }

        return best;
    }

    private FixVec2 ClampToField(FixVec2 position) =>
        new(Fix64.Clamp(position.X, Fix64.Zero, FieldMax), Fix64.Clamp(position.Y, Fix64.Zero, FieldMax));
}
