using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Battle;

/// <summary>
/// A field battle: squads of content-defined units take orders, hold formation, close, shoot, strike,
/// lose heart and run. Everything here is integer or <see cref="Fix64"/> math in a fixed order, so the
/// server, every client and every replay compute the same state hash tick after tick.
/// </summary>
public sealed class BattleWorld : SimWorld
{
    public const int MeleeCooldownTicks = SimClock.BattleTicksPerSecond;
    public const int RangedCooldownTicks = SimClock.BattleTicksPerSecond * 3;
    public const int MoraleCheckInterval = 10;
    public const int RetargetInterval = 10;
    public const int ChargeTicks = 10;
    private const int GridCellSize = 4;
    private const int DrawWinner = 2;

    private static readonly Fix64 EngageRadius = Fix64.FromInt(3);
    private static readonly Fix64 EngageRadiusSquared = EngageRadius * EngageRadius;
    private static readonly Fix64 MeleeReach = Fix64.FromFraction(6, 5);
    private static readonly Fix64 PointBlank = Fix64.FromInt(2);
    private static readonly Fix64 PointBlankSquared = PointBlank * PointBlank;
    private static readonly Fix64 SeparationRadius = Fix64.FromFraction(3, 5);
    private static readonly Fix64 SeparationRadiusSquared = SeparationRadius * SeparationRadius;
    private static readonly Fix64 SeparationStrength = Fix64.FromFraction(1, 2);
    private static readonly Fix64 ProjectileSpeedPerTick = Fix64.FromFraction(3, 4);
    private static readonly Fix64 ImpactRadius = Fix64.FromFraction(4, 5);
    private static readonly Fix64 ImpactRadiusSquared = ImpactRadius * ImpactRadius;
    private static readonly Fix64 HitChance = Fix64.FromFraction(3, 5);
    private static readonly Fix64 ArrivalTolerance = Fix64.FromFraction(1, 4);
    private static readonly Fix64 SlotTolerance = Fix64.FromFraction(1, 10);
    private static readonly Fix64 RoutMorale = Fix64.FromInt(20);
    private static readonly Fix64 WaverMorale = Fix64.FromInt(40);
    private static readonly Fix64 RoutSpeedMultiplier = Fix64.FromFraction(3, 2);
    private static readonly Fix64 FleeSearchRadius = Fix64.FromInt(12);
    private static readonly Fix64 PanicRadius = Fix64.FromInt(12);
    private static readonly Fix64 PanicRadiusSquared = PanicRadius * PanicRadius;
    private static readonly Fix64 PanicPenalty = Fix64.FromInt(8);
    private static readonly Fix64 PressurePenalty = Fix64.FromInt(2);
    private static readonly Fix64 GeneralAuraRadiusSquared = Fix64.FromInt(64);
    private static readonly Fix64 GeneralDeathRadiusSquared = Fix64.FromInt(400);
    private static readonly Fix64 GeneralDeathPenalty = Fix64.FromInt(25);
    private static readonly Fix64 GeneralReachSlack = Fix64.FromFraction(1, 5);
    private static readonly Fix64 SwingCone = Fix64.FromFraction(7, 10);
    private static readonly Fix64 BlockDamageFactor = Fix64.FromFraction(3, 10);
    private static readonly Fix64 StaminaRegenPerTick = Fix64.FromFraction(1, 2);
    private static readonly Fix64 BlockDrainPerTick = Fix64.FromFraction(1, 2);
    private static readonly Fix64 DashCost = Fix64.FromInt(20);
    private static readonly Fix64 SwingCost = Fix64.FromInt(5);

    private const long CasualtyMoraleScale = 160;

    public const int SwingCooldownTicks = 12;
    public const int DashDurationTicks = 6;
    public const int DashCooldownTicks = 40;
    public const int MaxSwingTargets = 6;

    private readonly ContentDatabase _content;
    private readonly UnitType[] _unitTypes;
    private readonly int _fieldSize;
    private readonly Fix64 _fieldMax;
    private readonly SpatialGrid _grid;
    private readonly List<int> _queryBuffer = new(256);
    private Soldier[] _soldiers;
    private Squad[] _squads;
    private General[] _generals;
    private List<Projectile> _projectiles = new();
    private int _winner = -1;

    private BattleWorld(BattleSetup setup, UnitType[] unitTypes, Soldier[] soldiers, Squad[] squads, General[] generals)
        : base(setup.Seed)
    {
        _content = setup.Content;
        _unitTypes = unitTypes;
        _fieldSize = setup.FieldSize;
        _fieldMax = Fix64.FromInt(setup.FieldSize);
        _soldiers = soldiers;
        _squads = squads;
        _generals = generals;
        _grid = new SpatialGrid(setup.FieldSize, GridCellSize, soldiers.Length);
    }

    public ContentDatabase Content => _content;

    public int FieldSize => _fieldSize;

    public ReadOnlySpan<Soldier> Soldiers => _soldiers;

    public IReadOnlyList<Squad> Squads => _squads;

    public IReadOnlyList<General> Generals => _generals;

    public ReadOnlySpan<Projectile> Projectiles => _projectiles.ToArray();

    public int ProjectileCount => _projectiles.Count;

    /// <summary>Winner side (0 or 1), 2 for a draw, -1 while the battle runs.</summary>
    public int Winner => _winner;

    public bool IsOver => _winner >= 0;

    public UnitType UnitTypeAt(int unitIndex) => _unitTypes[unitIndex];

    public UnitType UnitTypeOf(in Soldier soldier) => _unitTypes[soldier.UnitIndex];

    public UnitType UnitTypeOf(Squad squad)
    {
        ArgumentNullException.ThrowIfNull(squad);
        return _unitTypes[squad.UnitIndex];
    }

    public int AliveCount(int side)
    {
        int count = 0;
        for (int i = 0; i < _squads.Length; i++)
        {
            if (_squads[i].Side == side)
            {
                count += _squads[i].Alive;
            }
        }

        return count;
    }

    public int FightingSquadCount(int side)
    {
        int count = 0;
        for (int i = 0; i < _squads.Length; i++)
        {
            if (_squads[i].Side == side && _squads[i].IsFighting)
            {
                count++;
            }
        }

        return count;
    }

    public static BattleWorld Create(BattleSetup setup)
    {
        ArgumentNullException.ThrowIfNull(setup);

        var unitTypes = new List<UnitType>();
        var unitIndexById = new Dictionary<ContentId, int>();
        int soldierTotal = 0;
        int squadTotal = 0;
        foreach (ArmySetup army in setup.Armies)
        {
            foreach (SquadSetup squad in army.Squads)
            {
                if (squad.Soldiers <= 0)
                {
                    throw new ArgumentException($"Squad of {squad.UnitType} has no soldiers.", nameof(setup));
                }

                if (!unitIndexById.ContainsKey(squad.UnitType))
                {
                    unitIndexById[squad.UnitType] = unitTypes.Count;
                    unitTypes.Add(setup.Content.GetUnit(squad.UnitType));
                }

                soldierTotal += squad.Soldiers;
                squadTotal++;
            }
        }

        var soldiers = new Soldier[soldierTotal];
        var squads = new Squad[squadTotal];
        var generals = new General[setup.Generals.Count];
        var world = new BattleWorld(setup, unitTypes.ToArray(), soldiers, squads, generals);

        for (int i = 0; i < generals.Length; i++)
        {
            GeneralSetup g = setup.Generals[i];
            GeneralStats stats = g.Stats ?? GeneralStats.Default;
            generals[i] = new General
            {
                Id = i,
                Side = (byte)g.Side,
                PlayerId = g.PlayerId,
                Stats = stats,
                Position = world.ClampToField(g.Position),
                Facing = g.Facing,
                Hp = stats.Hp,
                Stamina = Fix64.FromInt(stats.MaxStamina),
                State = GeneralState.Alive,
            };
        }

        int soldierId = 0;
        int squadId = 0;
        foreach (ArmySetup army in setup.Armies)
        {
            foreach (SquadSetup squadSetup in army.Squads)
            {
                int unitIndex = unitIndexById[squadSetup.UnitType];
                UnitType unit = unitTypes[unitIndex];
                var squad = new Squad
                {
                    Id = squadId,
                    Side = (byte)army.Side,
                    UnitIndex = unitIndex,
                    FirstSoldier = soldierId,
                    SoldierCount = squadSetup.Soldiers,
                    Alive = squadSetup.Soldiers,
                    AliveAtLastCheck = squadSetup.Soldiers,
                    Order = SquadOrderKind.Hold,
                    Formation = squadSetup.Formation,
                    Width = FormationLayout.WidthFor(squadSetup.Formation, squadSetup.Soldiers),
                    Anchor = world.ClampToField(squadSetup.Position),
                    Facing = squadSetup.Facing,
                    Morale = Fix64.FromInt(unit.Stats.Morale),
                    State = SquadState.Steady,
                };
                squad.RefreshFacing();
                squads[squadId] = squad;

                for (int slot = 0; slot < squadSetup.Soldiers; slot++)
                {
                    soldiers[soldierId] = new Soldier
                    {
                        Id = soldierId,
                        SquadId = squadId,
                        Side = (byte)army.Side,
                        UnitIndex = unitIndex,
                        SlotIndex = slot,
                        Position = world.ClampToField(squad.SlotPosition(slot)),
                        Hp = unit.Stats.Hp,
                        Cooldown = world.Random.NextInt(0, MeleeCooldownTicks),
                        TargetId = -1,
                        Ammo = unit.Stats.Ammo,
                        MovingTicks = 0,
                        State = SoldierState.Fighting,
                    };
                    soldierId++;
                }

                squadId++;
            }
        }

        return world;
    }

    public override void WriteHash(StateHasher hasher)
    {
        ArgumentNullException.ThrowIfNull(hasher);
        hasher.Add(_content.Fingerprint);
        hasher.Add(_fieldSize);
        hasher.Add(_unitTypes.Length);
        for (int i = 0; i < _unitTypes.Length; i++)
        {
            hasher.Add(_unitTypes[i].Id.Value);
        }

        hasher.Add(_squads.Length);
        for (int i = 0; i < _squads.Length; i++)
        {
            Squad q = _squads[i];
            hasher.Add(q.Id);
            hasher.Add(q.Side);
            hasher.Add(q.UnitIndex);
            hasher.Add(q.FirstSoldier);
            hasher.Add(q.SoldierCount);
            hasher.Add(q.Alive);
            hasher.Add(q.AliveAtLastCheck);
            hasher.Add((byte)q.Order);
            hasher.Add(q.TargetPosition);
            hasher.Add(q.TargetSquadId);
            hasher.Add((byte)q.Formation);
            hasher.Add(q.Width);
            hasher.Add(q.Anchor);
            hasher.Add(q.Facing);
            hasher.Add(q.Morale);
            hasher.Add((byte)q.State);
        }

        hasher.Add(_generals.Length);
        for (int i = 0; i < _generals.Length; i++)
        {
            General g = _generals[i];
            hasher.Add(g.Id);
            hasher.Add(g.Side);
            hasher.Add(g.PlayerId);
            hasher.Add(g.Stats.Hp);
            hasher.Add(g.Stats.Attack);
            hasher.Add(g.Stats.Defense);
            hasher.Add(g.Stats.Speed);
            hasher.Add(g.Stats.Reach);
            hasher.Add(g.Stats.MaxStamina);
            hasher.Add(g.Position);
            hasher.Add(g.Facing);
            hasher.Add(g.Hp);
            hasher.Add(g.Stamina);
            hasher.Add(g.AttackCooldown);
            hasher.Add(g.DashTicks);
            hasher.Add(g.DashCooldown);
            hasher.Add(g.Blocking);
            hasher.Add((byte)g.State);
            hasher.Add(g.Kills);
            hasher.Add(g.PendingMove);
            hasher.Add(g.PendingAim);
            hasher.Add((byte)g.PendingButtons);
        }

        hasher.Add(_soldiers.Length);
        for (int i = 0; i < _soldiers.Length; i++)
        {
            ref readonly Soldier s = ref _soldiers[i];
            hasher.Add(s.Id);
            hasher.Add(s.SquadId);
            hasher.Add(s.Side);
            hasher.Add(s.UnitIndex);
            hasher.Add(s.SlotIndex);
            hasher.Add(s.Position);
            hasher.Add(s.Hp);
            hasher.Add(s.Cooldown);
            hasher.Add(s.TargetId);
            hasher.Add(s.Ammo);
            hasher.Add(s.MovingTicks);
            hasher.Add((byte)s.State);
        }

        hasher.Add(_projectiles.Count);
        for (int i = 0; i < _projectiles.Count; i++)
        {
            Projectile p = _projectiles[i];
            hasher.Add(p.ShooterId);
            hasher.Add(p.Side);
            hasher.Add(p.Origin);
            hasher.Add(p.Target);
            hasher.Add(p.TotalTicks);
            hasher.Add(p.TicksLeft);
            hasher.Add(p.Attack);
        }

        hasher.Add(_winner);
    }

    public override void Save(SimWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        SaveHeader(writer);
        writer.WriteUInt64(_content.Fingerprint);
        writer.WriteInt32(_fieldSize);
        writer.WriteInt32(_unitTypes.Length);
        for (int i = 0; i < _unitTypes.Length; i++)
        {
            writer.WriteString(_unitTypes[i].Id.Value);
        }

        writer.WriteInt32(_squads.Length);
        for (int i = 0; i < _squads.Length; i++)
        {
            Squad q = _squads[i];
            writer.WriteInt32(q.Id);
            writer.WriteByte(q.Side);
            writer.WriteInt32(q.UnitIndex);
            writer.WriteInt32(q.FirstSoldier);
            writer.WriteInt32(q.SoldierCount);
            writer.WriteInt32(q.Alive);
            writer.WriteInt32(q.AliveAtLastCheck);
            writer.WriteByte((byte)q.Order);
            writer.WriteFixVec2(q.TargetPosition);
            writer.WriteInt32(q.TargetSquadId);
            writer.WriteByte((byte)q.Formation);
            writer.WriteInt32(q.Width);
            writer.WriteFixVec2(q.Anchor);
            writer.WriteFix64(q.Facing);
            writer.WriteFix64(q.Morale);
            writer.WriteByte((byte)q.State);
        }

        writer.WriteInt32(_generals.Length);
        for (int i = 0; i < _generals.Length; i++)
        {
            General g = _generals[i];
            writer.WriteInt32(g.Id);
            writer.WriteByte(g.Side);
            writer.WriteInt32(g.PlayerId);
            writer.WriteInt32(g.Stats.Hp);
            writer.WriteInt32(g.Stats.Attack);
            writer.WriteInt32(g.Stats.Defense);
            writer.WriteFix64(g.Stats.Speed);
            writer.WriteFix64(g.Stats.Reach);
            writer.WriteInt32(g.Stats.MaxStamina);
            writer.WriteFixVec2(g.Position);
            writer.WriteFix64(g.Facing);
            writer.WriteInt32(g.Hp);
            writer.WriteFix64(g.Stamina);
            writer.WriteInt32(g.AttackCooldown);
            writer.WriteInt32(g.DashTicks);
            writer.WriteInt32(g.DashCooldown);
            writer.WriteBool(g.Blocking);
            writer.WriteByte((byte)g.State);
            writer.WriteInt32(g.Kills);
            writer.WriteFixVec2(g.PendingMove);
            writer.WriteFixVec2(g.PendingAim);
            writer.WriteByte((byte)g.PendingButtons);
        }

        writer.WriteInt32(_soldiers.Length);
        for (int i = 0; i < _soldiers.Length; i++)
        {
            ref readonly Soldier s = ref _soldiers[i];
            writer.WriteInt32(s.Id);
            writer.WriteInt32(s.SquadId);
            writer.WriteByte(s.Side);
            writer.WriteInt32(s.UnitIndex);
            writer.WriteInt32(s.SlotIndex);
            writer.WriteFixVec2(s.Position);
            writer.WriteInt32(s.Hp);
            writer.WriteInt32(s.Cooldown);
            writer.WriteInt32(s.TargetId);
            writer.WriteInt32(s.Ammo);
            writer.WriteInt32(s.MovingTicks);
            writer.WriteByte((byte)s.State);
        }

        writer.WriteInt32(_projectiles.Count);
        for (int i = 0; i < _projectiles.Count; i++)
        {
            Projectile p = _projectiles[i];
            writer.WriteInt32(p.ShooterId);
            writer.WriteByte(p.Side);
            writer.WriteFixVec2(p.Origin);
            writer.WriteFixVec2(p.Target);
            writer.WriteInt32(p.TotalTicks);
            writer.WriteInt32(p.TicksLeft);
            writer.WriteInt32(p.Attack);
        }

        writer.WriteInt32(_winner);
    }

    public override void Load(SimReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        LoadHeader(reader);
        ulong fingerprint = reader.ReadUInt64();
        if (fingerprint != _content.Fingerprint)
        {
            throw new InvalidDataException("Snapshot was recorded with different content.");
        }

        int fieldSize = reader.ReadInt32();
        if (fieldSize != _fieldSize)
        {
            throw new InvalidDataException($"Snapshot field size {fieldSize} does not match {_fieldSize}.");
        }

        int unitCount = reader.ReadInt32();
        if (unitCount != _unitTypes.Length)
        {
            throw new InvalidDataException("Snapshot unit type table does not match this battle.");
        }

        for (int i = 0; i < unitCount; i++)
        {
            string id = reader.ReadString();
            if (id != _unitTypes[i].Id.Value)
            {
                throw new InvalidDataException($"Snapshot unit type {id} does not match {_unitTypes[i].Id}.");
            }
        }

        int squadCount = reader.ReadInt32();
        var squads = new Squad[squadCount];
        for (int i = 0; i < squadCount; i++)
        {
            var q = new Squad
            {
                Id = reader.ReadInt32(),
                Side = reader.ReadByte(),
                UnitIndex = reader.ReadInt32(),
                FirstSoldier = reader.ReadInt32(),
                SoldierCount = reader.ReadInt32(),
            };
            q.Alive = reader.ReadInt32();
            q.AliveAtLastCheck = reader.ReadInt32();
            q.Order = (SquadOrderKind)reader.ReadByte();
            q.TargetPosition = reader.ReadFixVec2();
            q.TargetSquadId = reader.ReadInt32();
            q.Formation = (FormationKind)reader.ReadByte();
            q.Width = reader.ReadInt32();
            q.Anchor = reader.ReadFixVec2();
            q.Facing = reader.ReadFix64();
            q.Morale = reader.ReadFix64();
            q.State = (SquadState)reader.ReadByte();
            q.RefreshFacing();
            squads[i] = q;
        }

        int generalCount = reader.ReadInt32();
        var generals = new General[generalCount];
        for (int i = 0; i < generalCount; i++)
        {
            int id = reader.ReadInt32();
            byte side = reader.ReadByte();
            int playerId = reader.ReadInt32();
            var stats = new GeneralStats
            {
                Hp = reader.ReadInt32(),
                Attack = reader.ReadInt32(),
                Defense = reader.ReadInt32(),
                Speed = reader.ReadFix64(),
                Reach = reader.ReadFix64(),
                MaxStamina = reader.ReadInt32(),
            };
            var g = new General { Id = id, Side = side, PlayerId = playerId, Stats = stats };
            g.Position = reader.ReadFixVec2();
            g.Facing = reader.ReadFix64();
            g.Hp = reader.ReadInt32();
            g.Stamina = reader.ReadFix64();
            g.AttackCooldown = reader.ReadInt32();
            g.DashTicks = reader.ReadInt32();
            g.DashCooldown = reader.ReadInt32();
            g.Blocking = reader.ReadBool();
            g.State = (GeneralState)reader.ReadByte();
            g.Kills = reader.ReadInt32();
            g.PendingMove = reader.ReadFixVec2();
            g.PendingAim = reader.ReadFixVec2();
            g.PendingButtons = (GeneralButtons)reader.ReadByte();
            generals[i] = g;
        }

        int soldierCount = reader.ReadInt32();
        var soldiers = new Soldier[soldierCount];
        for (int i = 0; i < soldierCount; i++)
        {
            soldiers[i] = new Soldier
            {
                Id = reader.ReadInt32(),
                SquadId = reader.ReadInt32(),
                Side = reader.ReadByte(),
                UnitIndex = reader.ReadInt32(),
                SlotIndex = reader.ReadInt32(),
                Position = reader.ReadFixVec2(),
                Hp = reader.ReadInt32(),
                Cooldown = reader.ReadInt32(),
                TargetId = reader.ReadInt32(),
                Ammo = reader.ReadInt32(),
                MovingTicks = reader.ReadInt32(),
                State = (SoldierState)reader.ReadByte(),
            };
        }

        int projectileCount = reader.ReadInt32();
        var projectiles = new List<Projectile>(projectileCount);
        for (int i = 0; i < projectileCount; i++)
        {
            projectiles.Add(new Projectile
            {
                ShooterId = reader.ReadInt32(),
                Side = reader.ReadByte(),
                Origin = reader.ReadFixVec2(),
                Target = reader.ReadFixVec2(),
                TotalTicks = reader.ReadInt32(),
                TicksLeft = reader.ReadInt32(),
                Attack = reader.ReadInt32(),
            });
        }

        _squads = squads;
        _generals = generals;
        _soldiers = soldiers;
        _projectiles = projectiles;
        _winner = reader.ReadInt32();
    }

    protected override void Apply(SimCommand command)
    {
        switch (command)
        {
            case SquadOrderCommand order:
            {
                Squad squad = RequireSquad(order.SquadId);
                squad.Order = order.Order;
                squad.TargetPosition = ClampToField(order.TargetPosition);
                squad.TargetSquadId = order.TargetSquadId >= 0 && order.TargetSquadId < _squads.Length ? order.TargetSquadId : -1;
                break;
            }

            case SquadFormationCommand formation:
            {
                Squad squad = RequireSquad(formation.SquadId);
                squad.Formation = formation.Formation;
                squad.Width = FormationLayout.WidthFor(formation.Formation, squad.SoldierCount);
                break;
            }

            case SquadFaceCommand face:
            {
                Squad squad = RequireSquad(face.SquadId);
                squad.Facing = face.Facing;
                break;
            }

            case GeneralInputCommand input:
            {
                General general = RequireGeneral(input.GeneralId);
                general.PendingMove = input.Move;
                general.PendingAim = input.Aim;
                general.PendingButtons = input.Buttons;
                break;
            }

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

        _grid.Rebuild(_soldiers);

        for (int i = 0; i < _squads.Length; i++)
        {
            UpdateSquad(_squads[i]);
        }

        for (int i = 0; i < _generals.Length; i++)
        {
            UpdateGeneral(_generals[i]);
        }

        for (int i = 0; i < _soldiers.Length; i++)
        {
            UpdateSoldier(i);
        }

        UpdateProjectiles();

        if ((Tick + 1) % MoraleCheckInterval == 0)
        {
            UpdateMorale();
        }

        CheckWinner();
    }

    private Squad RequireSquad(int squadId)
    {
        if (squadId < 0 || squadId >= _squads.Length)
        {
            throw new InvalidOperationException($"Unknown squad {squadId}.");
        }

        return _squads[squadId];
    }

    private General RequireGeneral(int generalId)
    {
        if (generalId < 0 || generalId >= _generals.Length)
        {
            throw new InvalidOperationException($"Unknown general {generalId}.");
        }

        return _generals[generalId];
    }

    private void UpdateSquad(Squad squad)
    {
        if (!squad.IsFighting)
        {
            return;
        }

        UnitType unit = _unitTypes[squad.UnitIndex];
        Fix64 speed = unit.Stats.SpeedPerTick;

        switch (squad.Order)
        {
            case SquadOrderKind.MoveTo:
            {
                FixVec2 delta = squad.TargetPosition - squad.Anchor;
                Fix64 distance = delta.Length;
                if (distance <= ArrivalTolerance)
                {
                    squad.Anchor = squad.TargetPosition;
                    squad.Order = SquadOrderKind.Hold;
                }
                else
                {
                    Fix64 step = Fix64.Min(speed, distance);
                    squad.Anchor = ClampToField(squad.Anchor + delta * (step / distance));
                    squad.Facing = delta.Angle();
                }

                break;
            }

            case SquadOrderKind.Attack:
            {
                Squad? target = ResolveAttackTarget(squad);
                if (target is null)
                {
                    squad.Order = SquadOrderKind.Hold;
                    break;
                }

                FixVec2 delta = target.Anchor - squad.Anchor;
                Fix64 distance = delta.Length;
                Fix64 standOff = unit.Stats.IsRanged ? unit.Stats.Range * Fix64.FromFraction(4, 5) : MeleeReach;
                if (distance > standOff)
                {
                    Fix64 step = Fix64.Min(speed, distance - standOff);
                    squad.Anchor = ClampToField(squad.Anchor + delta * (step / distance));
                }

                if (distance.Raw > 0)
                {
                    squad.Facing = delta.Angle();
                }

                break;
            }

            case SquadOrderKind.Retreat:
            {
                Squad? threat = NearestEnemySquad(squad);
                if (threat is not null)
                {
                    FixVec2 away = squad.Anchor - threat.Anchor;
                    if (away.IsZero)
                    {
                        away = squad.Side == 0 ? -FixVec2.UnitX : FixVec2.UnitX;
                    }

                    squad.Anchor = ClampToField(squad.Anchor + away.Normalized() * speed);
                }

                break;
            }

            case SquadOrderKind.Hold:
            default:
                break;
        }

        squad.RefreshFacing();
    }

    private Squad? ResolveAttackTarget(Squad squad)
    {
        if (squad.TargetSquadId >= 0)
        {
            Squad explicitTarget = _squads[squad.TargetSquadId];
            if (explicitTarget.Side != squad.Side && explicitTarget.Alive > 0)
            {
                return explicitTarget;
            }

            squad.TargetSquadId = -1;
        }

        return NearestEnemySquad(squad);
    }

    private Squad? NearestEnemySquad(Squad squad)
    {
        Squad? best = null;
        Fix64 bestDistance = Fix64.MaxValue;
        for (int i = 0; i < _squads.Length; i++)
        {
            Squad other = _squads[i];
            if (other.Side == squad.Side || other.Alive == 0)
            {
                continue;
            }

            Fix64 d = FixVec2.DistanceSquared(squad.Anchor, other.Anchor);
            if (d < bestDistance)
            {
                bestDistance = d;
                best = other;
            }
        }

        return best;
    }

    private void UpdateSoldier(int index)
    {
        ref Soldier s = ref _soldiers[index];
        if (!s.IsAlive)
        {
            return;
        }

        Squad squad = _squads[s.SquadId];
        UnitType unit = _unitTypes[s.UnitIndex];
        if (s.Cooldown > 0)
        {
            s.Cooldown--;
        }

        if (squad.State == SquadState.Routing || s.State == SoldierState.Routing)
        {
            Flee(ref s, squad, unit);
            return;
        }

        Fix64 searchRadius = Fix64.Max(EngageRadius, unit.Stats.Range + Fix64.One);
        bool targetInvalid = s.TargetId < 0 || !_soldiers[s.TargetId].IsAlive;
        if (targetInvalid || (Tick + s.Id) % RetargetInterval == 0)
        {
            s.TargetId = NearestEnemySoldier(s.Position, s.Side, searchRadius);
        }

        FixVec2 slot = squad.SlotPosition(s.SlotIndex);
        FixVec2 before = s.Position;
        bool acted = false;
        Fix64 reach = unit.Stats.IsRanged ? MeleeReach : unit.Stats.Range;

        General? generalInReach = NearestEnemyGeneral(s.Position, s.Side, reach + GeneralReachSlack);
        if (generalInReach is not null)
        {
            if (s.Cooldown == 0)
            {
                StrikeGeneral(ref s, generalInReach, unit);
            }

            acted = true;
        }
        else if (s.TargetId >= 0)
        {
            ref Soldier target = ref _soldiers[s.TargetId];
            FixVec2 delta = target.Position - s.Position;
            Fix64 distanceSquared = delta.LengthSquared;
            Fix64 reachSquared = reach * reach;

            if (unit.Stats.IsRanged && s.Ammo > 0 && distanceSquared > PointBlankSquared && distanceSquared <= unit.Stats.Range * unit.Stats.Range)
            {
                if (s.Cooldown == 0)
                {
                    Fire(ref s, in target, unit);
                }

                acted = true;
                MoveTowards(ref s, slot, unit.Stats.SpeedPerTick);
            }
            else if (distanceSquared <= reachSquared)
            {
                if (s.Cooldown == 0)
                {
                    Strike(ref s, ref target, unit);
                }

                acted = true;
            }
            else if (squad.Order == SquadOrderKind.Attack || distanceSquared <= EngageRadiusSquared)
            {
                MoveTowards(ref s, target.Position, unit.Stats.SpeedPerTick);
                acted = true;
            }
        }

        if (!acted)
        {
            MoveTowards(ref s, slot, unit.Stats.SpeedPerTick);
        }

        Separate(ref s);
        s.Position = ClampToField(s.Position);

        Fix64 moved = FixVec2.DistanceSquared(before, s.Position);
        Fix64 half = unit.Stats.SpeedPerTick / 2;
        s.MovingTicks = moved >= half * half ? s.MovingTicks + 1 : 0;
    }

    private static void MoveTowards(ref Soldier s, FixVec2 destination, Fix64 speed)
    {
        FixVec2 delta = destination - s.Position;
        Fix64 distance = delta.Length;
        if (distance <= SlotTolerance)
        {
            return;
        }

        Fix64 step = Fix64.Min(speed, distance);
        s.Position += delta * (step / distance);
    }

    private void Separate(ref Soldier s)
    {
        _queryBuffer.Clear();
        _grid.Query(s.Position, SeparationRadius, _queryBuffer);
        FixVec2 push = FixVec2.Zero;
        for (int k = 0; k < _queryBuffer.Count; k++)
        {
            int j = _queryBuffer[k];
            if (j == s.Id)
            {
                continue;
            }

            ref readonly Soldier other = ref _soldiers[j];
            if (!other.IsAlive)
            {
                continue;
            }

            FixVec2 diff = s.Position - other.Position;
            Fix64 d2 = diff.LengthSquared;
            if (d2.Raw == 0)
            {
                // Perfect overlap: nudge by id so both do not stay glued together.
                diff = s.Id < j ? FixVec2.UnitY : -FixVec2.UnitY;
                d2 = Fix64.One;
            }

            if (d2 < SeparationRadiusSquared)
            {
                Fix64 d = Fix64.Sqrt(d2);
                push += diff * ((SeparationRadius - d) * SeparationStrength / d);
            }
        }

        s.Position += push;
    }

    private void Strike(ref Soldier attacker, ref Soldier target, UnitType unit)
    {
        UnitType targetUnit = _unitTypes[target.UnitIndex];
        int damage = unit.Stats.Attack - targetUnit.Stats.Defense / 2 + Random.NextInt(0, 4);
        if (unit.Stats.Charge > 0 && attacker.MovingTicks >= ChargeTicks)
        {
            damage += unit.Stats.Charge;
        }

        damage = System.Math.Max(1, damage);
        target.Hp -= damage;
        attacker.Cooldown = MeleeCooldownTicks;
        attacker.MovingTicks = 0;
        if (target.Hp <= 0)
        {
            Kill(ref target);
        }
    }

    private void Fire(ref Soldier shooter, in Soldier target, UnitType unit)
    {
        Fix64 distance = FixVec2.Distance(shooter.Position, target.Position);
        int ticks = System.Math.Max(1, Fix64.Ceiling(distance / ProjectileSpeedPerTick).FloorToInt());
        _projectiles.Add(new Projectile
        {
            ShooterId = shooter.Id,
            Side = shooter.Side,
            Origin = shooter.Position,
            Target = target.Position,
            TotalTicks = ticks,
            TicksLeft = ticks,
            Attack = unit.Stats.Attack,
        });
        shooter.Ammo--;
        shooter.Cooldown = RangedCooldownTicks;
    }

    private void UpdateProjectiles()
    {
        if (_projectiles.Count == 0)
        {
            return;
        }

        for (int i = 0; i < _projectiles.Count; i++)
        {
            Projectile p = _projectiles[i];
            p.TicksLeft--;
            _projectiles[i] = p;
            if (p.TicksLeft > 0)
            {
                continue;
            }

            int victim = NearestEnemySoldier(p.Target, p.Side, ImpactRadius);
            if (victim >= 0 && FixVec2.DistanceSquared(_soldiers[victim].Position, p.Target) <= ImpactRadiusSquared && Random.Chance(HitChance))
            {
                ref Soldier target = ref _soldiers[victim];
                int damage = System.Math.Max(1, p.Attack - _unitTypes[target.UnitIndex].Stats.Defense / 2 + Random.NextInt(0, 4));
                target.Hp -= damage;
                if (target.Hp <= 0)
                {
                    Kill(ref target);
                }
            }
        }

        _projectiles.RemoveAll(static p => p.TicksLeft <= 0);
    }

    private void Flee(ref Soldier s, Squad squad, UnitType unit)
    {
        int enemy = NearestEnemySoldier(s.Position, s.Side, FleeSearchRadius);
        FixVec2 away = enemy < 0 ? FixVec2.Zero : s.Position - _soldiers[enemy].Position;
        if (away.IsZero)
        {
            away = s.Side == 0 ? -FixVec2.UnitX : FixVec2.UnitX;
        }

        s.Position += away.Normalized() * (unit.Stats.SpeedPerTick * RoutSpeedMultiplier);
        if (s.Position.X <= Fix64.Zero || s.Position.X >= _fieldMax || s.Position.Y <= Fix64.Zero || s.Position.Y >= _fieldMax)
        {
            s.Position = ClampToField(s.Position);
            s.State = SoldierState.Fled;
            squad.Alive--;
            if (squad.Alive == 0)
            {
                squad.State = SquadState.Destroyed;
            }
        }
    }

    private void Kill(ref Soldier target)
    {
        target.State = SoldierState.Dead;
        target.Hp = 0;
        Squad squad = _squads[target.SquadId];
        squad.Alive--;
        if (squad.Alive == 0)
        {
            squad.State = SquadState.Destroyed;
        }
    }

    private void UpdateMorale()
    {
        for (int i = 0; i < _squads.Length; i++)
        {
            Squad squad = _squads[i];
            if (!squad.IsFighting)
            {
                continue;
            }

            UnitType unit = _unitTypes[squad.UnitIndex];
            int lost = squad.AliveAtLastCheck - squad.Alive;
            squad.AliveAtLastCheck = squad.Alive;
            if (lost > 0)
            {
                // Losing a quarter of the squad costs roughly 40 morale: units break long before they are wiped out.
                squad.Morale -= Fix64.FromFraction(CasualtyMoraleScale * lost, squad.SoldierCount);
            }
            else
            {
                squad.Morale = Fix64.Min(squad.Morale + Fix64.One, Fix64.FromInt(unit.Stats.Morale));
            }

            if (HasOwnGeneralNear(squad))
            {
                squad.Morale = Fix64.Min(squad.Morale + Fix64.One, Fix64.FromInt(unit.Stats.Morale));
            }

            if (squad.Alive * 4 < squad.SoldierCount)
            {
                squad.Morale -= PressurePenalty;
            }

            if (squad.Morale < RoutMorale)
            {
                Rout(squad);
            }
            else
            {
                squad.State = squad.Morale < WaverMorale ? SquadState.Wavering : SquadState.Steady;
            }
        }
    }

    private void Rout(Squad squad)
    {
        squad.State = SquadState.Routing;
        squad.Morale = Fix64.Zero;
        int end = squad.FirstSoldier + squad.SoldierCount;
        for (int i = squad.FirstSoldier; i < end; i++)
        {
            if (_soldiers[i].State == SoldierState.Fighting)
            {
                _soldiers[i].State = SoldierState.Routing;
            }
        }

        for (int i = 0; i < _squads.Length; i++)
        {
            Squad friend = _squads[i];
            if (friend.Side == squad.Side && friend.Id != squad.Id && friend.IsFighting
                && FixVec2.DistanceSquared(friend.Anchor, squad.Anchor) <= PanicRadiusSquared)
            {
                friend.Morale = Fix64.Max(Fix64.Zero, friend.Morale - PanicPenalty);
            }
        }
    }

    private void CheckWinner()
    {
        int left = FightingSquadCount(0);
        int right = FightingSquadCount(1);
        if (left == 0 || right == 0)
        {
            _winner = left == 0 && right == 0 ? DrawWinner : left == 0 ? 1 : 0;
        }
    }

    private int NearestEnemySoldier(FixVec2 position, int side, Fix64 radius)
    {
        _queryBuffer.Clear();
        _grid.Query(position, radius, _queryBuffer);
        int best = -1;
        Fix64 bestDistance = radius * radius;
        for (int k = 0; k < _queryBuffer.Count; k++)
        {
            int j = _queryBuffer[k];
            ref readonly Soldier other = ref _soldiers[j];
            if (other.Side == side || !other.IsAlive)
            {
                continue;
            }

            Fix64 d = FixVec2.DistanceSquared(position, other.Position);
            if (d <= bestDistance && (best < 0 || d < bestDistance))
            {
                bestDistance = d;
                best = j;
            }
        }

        return best;
    }

    private void UpdateGeneral(General g)
    {
        if (!g.IsAlive)
        {
            return;
        }

        if (g.AttackCooldown > 0)
        {
            g.AttackCooldown--;
        }

        if (g.DashCooldown > 0)
        {
            g.DashCooldown--;
        }

        GeneralButtons buttons = g.PendingButtons;
        FixVec2 move = g.PendingMove;
        FixVec2 aim = g.PendingAim;
        g.PendingButtons = GeneralButtons.None;
        g.PendingMove = FixVec2.Zero;
        g.PendingAim = FixVec2.Zero;

        if (!aim.IsZero)
        {
            g.Facing = aim.Angle();
        }
        else if (!move.IsZero)
        {
            g.Facing = move.Angle();
        }

        g.Blocking = (buttons & GeneralButtons.Block) != 0 && g.Stamina.Sign > 0;

        if ((buttons & GeneralButtons.Dash) != 0 && g.DashTicks == 0 && g.DashCooldown == 0 && g.Stamina >= DashCost && !move.IsZero)
        {
            g.DashTicks = DashDurationTicks;
            g.DashCooldown = DashCooldownTicks;
            g.Stamina -= DashCost;
        }

        Fix64 speed = g.SpeedPerTick;
        if (g.DashTicks > 0)
        {
            speed *= 3;
            g.DashTicks--;
        }
        else if (g.Blocking)
        {
            speed /= 2;
        }

        if (!move.IsZero)
        {
            FixVec2 direction = move.LengthSquared > Fix64.One ? move.Normalized() : move;
            g.Position = ClampToField(g.Position + direction * speed);
        }

        if (g.Blocking)
        {
            g.Stamina = Fix64.Max(Fix64.Zero, g.Stamina - BlockDrainPerTick);
        }
        else
        {
            g.Stamina = Fix64.Min(Fix64.FromInt(g.Stats.MaxStamina), g.Stamina + StaminaRegenPerTick);
        }

        if ((buttons & GeneralButtons.Attack) != 0 && g.AttackCooldown == 0 && !g.Blocking && g.Stamina >= SwingCost)
        {
            Swing(g);
            g.AttackCooldown = SwingCooldownTicks;
            g.Stamina -= SwingCost;
        }
    }

    private void Swing(General g)
    {
        FixVec2 facing = FixVec2.FromAngle(g.Facing);
        Fix64 reachSquared = g.Stats.Reach * g.Stats.Reach;
        _queryBuffer.Clear();
        _grid.Query(g.Position, g.Stats.Reach, _queryBuffer);
        int hits = 0;
        for (int k = 0; k < _queryBuffer.Count && hits < MaxSwingTargets; k++)
        {
            ref Soldier target = ref _soldiers[_queryBuffer[k]];
            if (target.Side == g.Side || !target.IsAlive)
            {
                continue;
            }

            FixVec2 delta = target.Position - g.Position;
            Fix64 distanceSquared = delta.LengthSquared;
            if (distanceSquared > reachSquared)
            {
                continue;
            }

            if (distanceSquared.Raw > 0 && FixVec2.Dot(facing, delta.Normalized()) < SwingCone)
            {
                continue;
            }

            int damage = System.Math.Max(1, g.Stats.Attack - _unitTypes[target.UnitIndex].Stats.Defense / 2 + Random.NextInt(0, 6));
            target.Hp -= damage;
            hits++;
            if (target.Hp <= 0)
            {
                Kill(ref target);
                g.Kills++;
            }
        }
    }

    private void StrikeGeneral(ref Soldier attacker, General target, UnitType unit)
    {
        int damage = unit.Stats.Attack - target.Stats.Defense / 2 + Random.NextInt(0, 4);
        if (unit.Stats.Charge > 0 && attacker.MovingTicks >= ChargeTicks)
        {
            damage += unit.Stats.Charge;
        }

        if (target.Blocking)
        {
            damage = (Fix64.FromInt(damage) * BlockDamageFactor).FloorToInt();
        }

        damage = System.Math.Max(1, damage);
        target.Hp -= damage;
        attacker.Cooldown = MeleeCooldownTicks;
        attacker.MovingTicks = 0;
        if (target.Hp <= 0)
        {
            KillGeneral(target);
        }
    }

    private void KillGeneral(General g)
    {
        g.State = GeneralState.Down;
        g.Hp = 0;
        g.Blocking = false;
        g.DashTicks = 0;
        for (int i = 0; i < _squads.Length; i++)
        {
            Squad squad = _squads[i];
            if (squad.Side == g.Side && squad.IsFighting
                && FixVec2.DistanceSquared(squad.Anchor, g.Position) <= GeneralDeathRadiusSquared)
            {
                squad.Morale = Fix64.Max(Fix64.Zero, squad.Morale - GeneralDeathPenalty);
            }
        }
    }

    private General? NearestEnemyGeneral(FixVec2 position, int side, Fix64 radius)
    {
        General? best = null;
        Fix64 bestDistance = radius * radius;
        for (int i = 0; i < _generals.Length; i++)
        {
            General g = _generals[i];
            if (g.Side == side || !g.IsAlive)
            {
                continue;
            }

            Fix64 d = FixVec2.DistanceSquared(position, g.Position);
            if (d <= bestDistance && (best is null || d < bestDistance))
            {
                bestDistance = d;
                best = g;
            }
        }

        return best;
    }

    private bool HasOwnGeneralNear(Squad squad)
    {
        for (int i = 0; i < _generals.Length; i++)
        {
            General g = _generals[i];
            if (g.Side == squad.Side && g.IsAlive && FixVec2.DistanceSquared(squad.Anchor, g.Position) <= GeneralAuraRadiusSquared)
            {
                return true;
            }
        }

        return false;
    }

    private FixVec2 ClampToField(FixVec2 position) =>
        new(Fix64.Clamp(position.X, Fix64.Zero, _fieldMax), Fix64.Clamp(position.Y, Fix64.Zero, _fieldMax));
}
