using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle.Ai;

/// <summary>
/// Deterministic commander for one side. It reads the world at the start of a tick and emits ordinary
/// commands for that tick, so the host that runs it (server, headless runner, single-player client) logs
/// them like any player's input and replays stay exact.
/// </summary>
public sealed partial class BattleAi
{
    private static readonly Fix64 GeneralFollowDistance = Fix64.FromInt(3);
    private static readonly Fix64 ThreatRadius = Fix64.FromInt(4);
    private static readonly Fix64 ThreatRadiusSquared = ThreatRadius * ThreatRadius;
    private static readonly Fix64 BlockHpFraction = Fix64.FromFraction(3, 10);
    private static readonly Fix64 RescueRadiusSquared = Fix64.FromInt(12 * 12);
    private static readonly Fix64 ShoutRadiusSquared = Fix64.FromInt(64);
    private static readonly Fix64 ShoutStamina = Fix64.FromInt(30);
    private static readonly Fix64 ShakenMorale = Fix64.FromInt(50);
    private const int SkillStaminaReserve = 10;
    private static readonly Fix64 MeleeLockRadiusSquared = Fix64.FromInt(9);
    private static readonly Fix64 HorseThreatSquared = Fix64.FromInt(15 * 15);
    private static readonly Fix64 PinRadiusSquared = Fix64.FromInt(7 * 7);
    private static readonly Fix64 FlankSearchSquared = Fix64.FromInt(70 * 70);
    private static readonly Fix64 FlankStrikeSquared = Fix64.FromInt(16 * 16);
    private static readonly Fix64 FlankBehind = Fix64.FromInt(4);
    private static readonly Fix64 FlankClearance = Fix64.FromInt(6);
    private static readonly Fix64 WingDriftSquared = Fix64.FromInt(9);
    private static readonly Fix64 DuelGuardFraction = Fix64.FromFraction(2, 5);
    private static readonly Fix64 DuelFreshFraction = Fix64.FromFraction(3, 5);
    private static readonly Fix64 SquareAlarmSquared = Fix64.FromInt(12 * 12);
    private static readonly Fix64 SquareAllClearSquared = Fix64.FromInt(18 * 18);
    private static readonly Fix64 SquareBusySquared = Fix64.FromInt(5 * 5);
    private const int SweepWorthwhileTargets = 3;
    private static readonly Fix64 CraneDeploySquared = Fix64.FromInt(10 * 10);

    /// <summary>How long riders fall back in a feigned retreat before they wheel about.</summary>
    public const int FeignTicks = SimClock.BattleTicksPerSecond * 3;

    /// <summary>How long after wheeling about a squad waits before it feigns again.</summary>
    public const int FeignCooldownTicks = SimClock.BattleTicksPerSecond * 25;

    /// <summary>Longest wait before a squad's first attack order, so the flanks do not all clash in the same second.</summary>
    public const int StaggerTicks = SimClock.BattleTicksPerSecond * 6;

    private readonly int _side;
    private readonly int _playerId;
    private readonly DeterministicRandom _random;
    private readonly Dictionary<int, int> _firstOrderTick = new();
    private readonly Dictionary<int, int> _feignUntil = new();
    private int _sequence;

    public BattleAi(int side, int playerId, ulong seed) : this(side, playerId, seed, keepReserve: true)
    {
    }

    public BattleAi(int side, int playerId, ulong seed, bool keepReserve)
    {
        _side = side;
        _playerId = playerId;
        _random = new DeterministicRandom(seed);
        _reserveId = keepReserve ? -2 : -1;
    }

    public int Side => _side;

    /// <summary>Produces this side's commands for the world's current tick.</summary>
    public List<SimCommand> Think(BattleWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        var commands = new List<SimCommand>();
        if (world.IsOver)
        {
            return commands;
        }

        int tick = world.Tick;
        if (tick % SimClock.BattleTicksPerSecond == 0)
        {
            _fieldFlanks.Clear();
            if (world.IsSiege)
            {
                if (_side == 0)
                {
                    PlanSiegeEquipment(world, tick, commands);
                }

                PlanSiege(world);
            }

            General? loneCommander = !world.IsSiege && !world.Squads.Any(s => s.Side != _side && s.IsFighting)
                ? world.Generals.FirstOrDefault(g => g.Side != _side && g.IsAlive) : null;
            foreach (Squad squad in world.Squads)
            {
                if (squad.Side != _side || !squad.IsFighting)
                {
                    continue;
                }

                if (!_firstOrderTick.TryGetValue(squad.Id, out int firstOrderTick))
                {
                    firstOrderTick = tick + _random.NextInt(StaggerTicks + 1);
                    _firstOrderTick[squad.Id] = firstOrderTick;
                }

                if (FormationOrder(world, squad, tick) is { } formation)
                {
                    commands.Add(formation);
                }

                if (FireOrder(world, squad, tick) is { } fire)
                {
                    commands.Add(fire);
                }

                if (tick < firstOrderTick)
                {
                    continue;
                }

                if (loneCommander is not null)
                {
                    if ((squad.Order != SquadOrderKind.MoveTo
                        || FixVec2.DistanceSquared(squad.TargetPosition, loneCommander.Position) > WingDriftSquared)
                        && MoveOrder(squad, loneCommander.Position, tick) is { } pursuit)
                    {
                        commands.Add(pursuit);
                    }

                    continue;
                }

                if (!world.IsSiege && TryFieldOrder(world, squad, tick, out SimCommand? fieldOrder))
                {
                    if (fieldOrder is not null)
                    {
                        commands.Add(fieldOrder);
                    }

                    continue;
                }

                if (world.IsSiege && TrySiegeOrder(world, squad, tick, out SimCommand? siegeOrder))
                {
                    if (siegeOrder is not null)
                    {
                        commands.Add(siegeOrder);
                    }

                    continue;
                }

                if (FeignOrder(world, squad, tick) is { } feign)
                {
                    commands.Add(feign);
                    continue;
                }

                if (_feignUntil.TryGetValue(squad.Id, out int feigning) && tick < feigning)
                {
                    // Still falling back on purpose: no other order until the wheel-about.
                    continue;
                }

                if (TryFlankOrder(world, squad, tick, out SimCommand? flank))
                {
                    if (flank is not null)
                    {
                        commands.Add(flank);
                    }
                    continue;
                }

                if (squad.Order != SquadOrderKind.Attack || (squad.TargetSquadId >= 0 && !HasLiveTarget(world, squad)))
                {
                    commands.Add(new SquadOrderCommand
                    {
                        Tick = tick,
                        PlayerId = _playerId,
                        Sequence = _sequence++,
                        SquadId = squad.Id,
                        Order = SquadOrderKind.Attack,
                    });
                }
            }
        }

        foreach (General general in world.Generals)
        {
            if (general.Side != _side || !general.IsAlive)
            {
                continue;
            }

            commands.Add(GeneralInput(world, general, tick));
        }

        return commands;
    }

    /// <summary>A march order to the point, or null when the squad is already marching there.</summary>
    private SimCommand? MoveOrder(Squad squad, FixVec2 target, int tick)
    {
        if (squad.Order == SquadOrderKind.MoveTo && squad.TargetPosition == target)
        {
            return null;
        }

        return new SquadOrderCommand
        {
            Tick = tick,
            PlayerId = _playerId,
            Sequence = _sequence++,
            SquadId = squad.Id,
            Order = SquadOrderKind.MoveTo,
            TargetPosition = target,
        };
    }

    private static bool IsFootMelee(BattleWorld world, Squad squad)
    {
        UnitType unit = world.UnitTypeOf(squad);
        return !unit.Stats.IsRanged && (unit.Traits & UnitTraits.Mounted) == 0;
    }

    /// <summary>True for a garrison's archers with a standing enemy ram or tower within bowshot and a little more.</summary>
    private bool EngineInReach(BattleWorld world, Squad squad)
    {
        if (!world.IsSiege || _side != 1)
        {
            return false;
        }

        Fix64 reach = world.UnitTypeOf(squad).Stats.Range + Fix64.FromInt(10);
        Fix64 reachSquared = reach * reach;
        foreach (SiegeEngine engine in world.Engines)
        {
            if (engine.Kind != SiegeEngineKind.Ladder && engine.Stands && FixVec2.DistanceSquared(engine.Position, squad.Anchor) <= reachSquared)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Riders and light infantry look for a line held in front by friendly foot and approach from an open flank.
    /// An existing valid flank order is retained without issuing a duplicate.
    /// </summary>
    private bool TryFlankOrder(BattleWorld world, Squad squad, int tick, out SimCommand? order)
    {
        order = null;
        UnitType unit = world.UnitTypeOf(squad);
        bool mounted = (unit.Traits & UnitTraits.Mounted) != 0;
        bool lightFoot = !mounted && (unit.Traits & (UnitTraits.ForestBorn | UnitTraits.Swift)) != 0;
        if ((!mounted && !lightFoot) || (unit.Traits & (UnitTraits.Elephant | UnitTraits.Giant | UnitTraits.AntiCavalry)) != 0 || unit.Stats.IsRanged)
        {
            return false;
        }

        if (EnemyWithin(world, squad.Anchor, MeleeLockRadiusSquared) || (mounted && EnemyHorseWithin(world, squad.Anchor)))
        {
            return false;
        }

        Squad? pinned = PinnedEnemy(world, squad);
        if (pinned is null)
        {
            return false;
        }

        FixVec2 facing = FixVec2.FromAngle(pinned.Facing);
        FixVec2 from = squad.Anchor - pinned.Anchor;
        Fix64 along = FixVec2.Dot(from, facing);
        if (along < -FlankBehind || (along.Sign < 0 && from.LengthSquared <= FlankStrikeSquared))
        {
            if (squad.Order != SquadOrderKind.Attack || squad.TargetSquadId != pinned.Id)
            {
                order = FieldAttack(squad, pinned, tick);
            }

            return true;
        }

        // Compare both sides. A mounted squad values room to charge and light infantry values cover.
        FixVec2 right = new(-facing.Y, facing.X);
        Fix64 across = FixVec2.Dot(from, right);
        int halfWidth = (pinned.Width + 1) / 2;
        Fix64 wide = Fix64.FromInt(halfWidth) + FlankClearance;
        FixVec2 rear = pinned.Anchor - facing * FlankBehind;
        FixVec2 nearWing = ClampFieldPoint(world, rear + right * (across.Sign >= 0 ? wide : -wide));
        FixVec2 farWing = ClampFieldPoint(world, rear - right * (across.Sign >= 0 ? wide : -wide));
        Fix64 nearCost = FlankCost(world, squad, pinned, unit, nearWing, mounted);
        Fix64 farCost = FlankCost(world, squad, pinned, unit, farWing, mounted);
        Fix64 bestCost = Fix64.Min(nearCost, farCost);
        if (bestCost == Fix64.MaxValue)
        {
            return false;
        }

        FixVec2 wing = nearCost <= farCost ? nearWing : farWing;
        if (!world.IsSiege)
        {
            _fieldFlanks.Add((pinned.Id, wing));
        }

        if (FixVec2.DistanceSquared(squad.Anchor, wing) <= WingDriftSquared)
        {
            order = FieldAttack(squad, pinned, tick);
        }
        else if (squad.Order != SquadOrderKind.MoveTo || FixVec2.DistanceSquared(squad.TargetPosition, wing) > WingDriftSquared)
        {
            order = MoveOrder(squad, wing, tick);
        }

        return true;
    }

    /// <summary>
    /// Foot that sees horsemen coming forms a square, which has no flank or rear and blunts the charge, and opens back
    /// into a line once no rider is near. Shooters and riders keep their order.
    /// </summary>
    private SimCommand? FormationOrder(BattleWorld world, Squad squad, int tick)
    {
        UnitType unit = world.UnitTypeOf(squad);
        if (unit.Stats.IsRanged)
        {
            return null;
        }

        FormationKind wanted = squad.Formation;
        if ((unit.Traits & UnitTraits.Mounted) != 0)
        {
            // Riders charge in a wedge; beasts and giants keep their own order.
            if ((unit.Traits & (UnitTraits.Elephant | UnitTraits.Giant)) != 0)
            {
                return null;
            }

            wanted = FormationKind.Wedge;
        }
        else if (squad.Formation != FormationKind.Square && ChargingHorse(world, squad, SquareAlarmSquared) && !EnemyFootWithin(world, squad.Anchor, SquareBusySquared))
        {
            wanted = FormationKind.Square;
        }
        else if (squad.Formation == FormationKind.Square && !ChargingHorse(world, squad, SquareAllClearSquared))
        {
            wanted = FormationKind.Line;
        }
        else if (squad.Formation is FormationKind.Line or FormationKind.Crane && (unit.Traits & UnitTraits.AntiCavalry) == 0)
        {
            // The stronger side throws its wings round the enemy before the lines meet; the weaker keeps a solid line.
            bool stronger = Outnumbers(world);
            bool clear = !EnemyFootWithin(world, squad.Anchor, CraneDeploySquared);
            if (squad.Formation == FormationKind.Line && stronger && clear)
            {
                wanted = FormationKind.Crane;
            }
            else if (squad.Formation == FormationKind.Crane && !stronger)
            {
                wanted = FormationKind.Line;
            }
        }

        if (wanted == squad.Formation)
        {
            return null;
        }

        return new SquadFormationCommand
        {
            Tick = tick,
            PlayerId = _playerId,
            Sequence = _sequence++,
            SquadId = squad.Id,
            Formation = wanted,
        };
    }

    /// <summary>
    /// Fire attack: archers light their arrows against troops in dry woods or siege engines in reach, and put them
    /// out again otherwise, since a fire arrow costs two from the quiver.
    /// </summary>
    private SimCommand? FireOrder(BattleWorld world, Squad squad, int tick)
    {
        if (!world.UnitTypeOf(squad).Stats.IsRanged)
        {
            return null;
        }

        Squad? target = NearestEnemyAnchor(world, squad);
        bool wanted = FireRules.Burns(world.Weather)
            && ((target is not null && world.GroundAt(target.Anchor) == Ground.Forest) || EngineInReach(world, squad));
        if (wanted == squad.FireArrows)
        {
            return null;
        }

        return new SquadFireCommand { Tick = tick, PlayerId = _playerId, Sequence = _sequence++, SquadId = squad.Id, Fire = wanted };
    }

    /// <summary>True when this side's fighting men outnumber the enemy's by a quarter or more.</summary>
    private bool Outnumbers(BattleWorld world)
    {
        int own = 0;
        int enemy = 0;
        foreach (Squad squad in world.Squads)
        {
            if (!squad.IsFighting)
            {
                continue;
            }

            if (squad.Side == _side)
            {
                own += squad.Alive;
            }
            else
            {
                enemy += squad.Alive;
            }
        }

        return own * 4 >= enemy * 5;
    }

    /// <summary>
    /// Feigned retreat: riders locked frontally with enemy foot turn and fall back for a few seconds, then wheel and
    /// charge the pursuers, who are strung out from the chase and still moving. Each squad tries it at most every
    /// <see cref="FeignCooldownTicks"/>; returns the retreat order, the wheel-about, or null.
    /// </summary>
    private SimCommand? FeignOrder(BattleWorld world, Squad squad, int tick)
    {
        UnitType unit = world.UnitTypeOf(squad);
        if ((unit.Traits & UnitTraits.Mounted) == 0 || (unit.Traits & (UnitTraits.Elephant | UnitTraits.Giant)) != 0 || unit.Stats.IsRanged)
        {
            return null;
        }

        if (_feignUntil.TryGetValue(squad.Id, out int until))
        {
            if (tick < until)
            {
                return null;
            }

            if (tick < until + FeignCooldownTicks)
            {
                if (squad.Order == SquadOrderKind.Retreat)
                {
                    return new SquadOrderCommand { Tick = tick, PlayerId = _playerId, Sequence = _sequence++, SquadId = squad.Id, Order = SquadOrderKind.Attack };
                }

                return null;
            }
        }

        if (squad.Order != SquadOrderKind.Attack || squad.Alive * 2 < squad.SoldierCount || squad.State != SquadState.Steady)
        {
            return null;
        }

        Squad? foe = squad.TargetSquadId >= 0 ? world.Squads[squad.TargetSquadId] : NearestEnemyAnchor(world, squad);
        if (foe is null || !foe.IsFighting || world.UnitTypeOf(foe).Stats.IsRanged || (world.UnitTypeOf(foe).Traits & UnitTraits.Mounted) != 0
            || FixVec2.DistanceSquared(squad.Anchor, foe.Anchor) > MeleeLockRadiusSquared * 4)
        {
            return null;
        }

        _feignUntil[squad.Id] = tick + FeignTicks;
        return new SquadOrderCommand { Tick = tick, PlayerId = _playerId, Sequence = _sequence++, SquadId = squad.Id, Order = SquadOrderKind.Retreat };
    }

    /// <summary>The fighting, visible enemy squad whose anchor is nearest this squad's, lowest id on ties.</summary>
    private Squad? NearestEnemyAnchor(BattleWorld world, Squad squad)
    {
        Squad? best = null;
        Fix64 bestDistance = Fix64.MaxValue;
        foreach (Squad enemy in world.Squads)
        {
            if (enemy.Side == _side || !enemy.IsFighting || enemy.Hidden)
            {
                continue;
            }

            Fix64 d = FixVec2.DistanceSquared(enemy.Anchor, squad.Anchor);
            if (d < bestDistance)
            {
                best = enemy;
                bestDistance = d;
            }
        }

        return best;
    }

    /// <summary>An enemy mounted melee squad within the radius that is heading this way.</summary>
    private bool ChargingHorse(BattleWorld world, Squad squad, Fix64 radiusSquared)
    {
        foreach (Squad enemy in world.Squads)
        {
            if (enemy.Side == _side || !enemy.IsFighting || enemy.Hidden)
            {
                continue;
            }

            UnitType unit = world.UnitTypeOf(enemy);
            if ((unit.Traits & UnitTraits.Mounted) == 0 || unit.Stats.IsRanged)
            {
                continue;
            }

            FixVec2 towards = squad.Anchor - enemy.Anchor;
            if (towards.LengthSquared <= radiusSquared && FixVec2.Dot(towards, FixVec2.FromAngle(enemy.Facing)).Sign > 0)
            {
                return true;
            }
        }

        return false;
    }

    private bool EnemyFootWithin(BattleWorld world, FixVec2 position, Fix64 radiusSquared)
    {
        foreach (Squad enemy in world.Squads)
        {
            if (enemy.Side != _side && enemy.IsFighting && !enemy.Hidden && (world.UnitTypeOf(enemy).Traits & UnitTraits.Mounted) == 0
                && FixVec2.DistanceSquared(enemy.Anchor, position) <= radiusSquared)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True while the squad's explicit target is still a squad worth flanking; otherwise it goes back to the nearest enemy.</summary>
    private static bool HasLiveTarget(BattleWorld world, Squad squad)
    {
        Squad target = world.Squads[squad.TargetSquadId];
        return target.IsFighting && !target.Hidden;
    }

    /// <summary>The nearest enemy squad still fighting with a friendly foot squad on its face, within riding range.</summary>
    private Squad? PinnedEnemy(BattleWorld world, Squad riders)
    {
        Squad? best = null;
        Fix64 bestDistance = FlankSearchSquared;
        foreach (Squad enemy in world.Squads)
        {
            if (enemy.Side == _side || !enemy.IsFighting || enemy.Hidden || enemy.Formation == FormationKind.Square)
            {
                continue;
            }

            Fix64 d = FixVec2.DistanceSquared(enemy.Anchor, riders.Anchor);
            if (d >= bestDistance)
            {
                continue;
            }

            bool pinned = false;
            foreach (Squad friend in world.Squads)
            {
                if (friend.Id == riders.Id || friend.Side != _side || !friend.IsFighting || !IsFootMelee(world, friend))
                {
                    continue;
                }

                if (FixVec2.DistanceSquared(friend.Anchor, enemy.Anchor) <= PinRadiusSquared
                    && FlankingAspect(friend, enemy) == StrikeAspect.Front)
                {
                    pinned = true;
                    break;
                }
            }

            if (pinned)
            {
                best = enemy;
                bestDistance = d;
            }
        }

        return best;
    }

    private bool EnemyHorseWithin(BattleWorld world, FixVec2 position)
    {
        foreach (Squad enemy in world.Squads)
        {
            if (enemy.Side != _side && enemy.IsFighting && !enemy.Hidden && (world.UnitTypeOf(enemy).Traits & UnitTraits.Mounted) != 0
                && FixVec2.DistanceSquared(enemy.Anchor, position) <= HorseThreatSquared)
            {
                return true;
            }
        }

        return false;
    }

    private GeneralInputCommand GeneralInput(BattleWorld world, General general, int tick)
    {
        if (general.InDuel)
        {
            return DuelInput(world, general, tick);
        }

        // Stay a few tiles behind the biggest fighting squad's anchor.
        Squad? follow = null;
        foreach (Squad squad in world.Squads)
        {
            if (squad.Side == _side && squad.IsFighting && (squad.Id != _reserveId || _reserveReleased)
                && !_regrouping.ContainsKey(squad.Id) && (follow is null || squad.Alive > follow.Alive))
            {
                follow = squad;
            }
        }

        var move = FixVec2.Zero;
        if (follow is not null)
        {
            FixVec2 behind = follow.Anchor - FixVec2.FromAngle(follow.Facing) * GeneralFollowDistance;
            FixVec2 delta = behind - general.Position;
            if (delta.LengthSquared > Fix64.One)
            {
                move = delta.Normalized();
            }
        }

        // Face and fight the nearest enemy soldier within reach of a threat.
        FixVec2 aim = FixVec2.Zero;
        Fix64 nearest = ThreatRadiusSquared;
        foreach (Soldier soldier in world.Soldiers)
        {
            if (soldier.Side == _side || !soldier.IsAlive)
            {
                continue;
            }

            Fix64 d = FixVec2.DistanceSquared(soldier.Position, general.Position);
            if (d < nearest)
            {
                nearest = d;
                aim = soldier.Position - general.Position;
            }
        }

        bool threatened = !aim.IsZero;
        var buttons = GeneralButtons.None;
        if (!threatened)
        {
            // A routing squad that can still rally pulls the general over, as long as nothing is chasing it;
            // within earshot the shout brings it back with room to breathe.
            Squad? rescue = null;
            Fix64 rescueDistance = RescueRadiusSquared;
            foreach (Squad squad in world.Squads)
            {
                if (squad.Side != _side || squad.State != SquadState.Routing || squad.Rallies >= Squad.MaxRallies || squad.Alive * 4 < squad.SoldierCount)
                {
                    continue;
                }

                Fix64 d = FixVec2.DistanceSquared(squad.Anchor, general.Position);
                if (d < rescueDistance)
                {
                    rescueDistance = d;
                    rescue = squad;
                }
            }

            if (rescue is not null && !EnemyWithin(world, rescue.Anchor, ShoutRadiusSquared))
            {
                if (rescueDistance <= ShoutRadiusSquared)
                {
                    if (general.RallyCooldown == 0 && general.Stamina >= ShoutStamina)
                    {
                        buttons |= GeneralButtons.Rally;
                    }
                }
                else
                {
                    move = (rescue.Anchor - general.Position).Normalized();
                }
            }
        }

        if (threatened)
        {
            bool hurt = Fix64.FromInt(general.Hp) < Fix64.FromInt(general.Stats.Hp) * BlockHpFraction;
            if (hurt && general.Stamina > Fix64.FromInt(10))
            {
                buttons |= GeneralButtons.Block;
            }
            else if (nearest <= general.Stats.Reach * general.Stats.Reach && _random.NextInt(4) != 0)
            {
                buttons |= GeneralButtons.Attack;
            }
        }

        buttons |= SkillButtons(world, general);
        if (WorthChallenging(world, general))
        {
            buttons |= GeneralButtons.Duel;
        }

        return new GeneralInputCommand
        {
            Tick = tick,
            PlayerId = _playerId,
            Sequence = _sequence++,
            GeneralId = general.Id,
            Move = move,
            Aim = aim,
            Buttons = buttons,
        };
    }

    /// <summary>In single combat: keep swinging, and raise the shield now and then once badly hurt.</summary>
    private GeneralInputCommand DuelInput(BattleWorld world, General general, int tick)
    {
        General foe = world.Generals[general.DuelWith];
        bool hurt = Fix64.FromInt(general.Hp) < Fix64.FromInt(general.Stats.Hp) * DuelGuardFraction;
        GeneralButtons buttons = hurt && general.Stamina > Fix64.FromInt(20) && _random.NextInt(3) == 0
            ? GeneralButtons.Block
            : GeneralButtons.Attack;
        return new GeneralInputCommand
        {
            Tick = tick,
            PlayerId = _playerId,
            Sequence = _sequence++,
            GeneralId = general.Id,
            Aim = foe.Position - general.Position,
            Buttons = buttons,
        };
    }

    /// <summary>
    /// A general calls out an enemy general in reach only when fresh and clearly the stronger: health times the damage
    /// each lands on the other, with a margin of a tenth.
    /// </summary>
    private bool WorthChallenging(BattleWorld world, General general)
    {
        if (general.DuelCooldown > 0 || Fix64.FromInt(general.Hp) < Fix64.FromInt(general.Stats.Hp) * DuelFreshFraction)
        {
            return false;
        }

        Fix64 radiusSquared = BattleWorld.DuelChallengeRadius * BattleWorld.DuelChallengeRadius;
        foreach (General foe in world.Generals)
        {
            if (foe.Side == _side || !foe.IsAlive || foe.InDuel || foe.DuelCooldown > 0
                || FixVec2.DistanceSquared(foe.Position, general.Position) > radiusSquared)
            {
                continue;
            }

            long ours = (long)general.Hp * System.Math.Max(1, general.Stats.Attack - foe.Stats.Defense / 2);
            long theirs = (long)foe.Hp * System.Math.Max(1, foe.Stats.Attack - general.Stats.Defense / 2);
            if (ours * 10 >= theirs * 11)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Uses a culture skill as soon as it is ready, affordable and has something worth reaching.</summary>
    private GeneralButtons SkillButtons(BattleWorld world, General general)
    {
        var buttons = GeneralButtons.None;
        int priority = 0;
        for (int k = 0; k < general.Stats.Skills.Count && k < General.MaxSkills; k++)
        {
            GeneralSkill skill = general.Stats.Skills[k];
            GeneralAbilityStatus status = general.SkillStatus(k);
            if (!status.Ready || general.Stamina < Fix64.FromInt(status.StaminaCost + SkillStaminaReserve))
            {
                continue;
            }

            Fix64 radiusSquared = skill.Radius * skill.Radius;
            int urgency = skill.Kind switch
            {
                GeneralSkillKind.Bind when FriendlySquadsWithin(world, general, radiusSquared, shakenOnly: true) >= 1 => 70,
                GeneralSkillKind.Fervour when FriendlySquadsWithin(world, general, radiusSquared, shakenOnly: false) >= 2
                    && EnemyWithin(world, general.Position, radiusSquared) => 30,
                GeneralSkillKind.Terror when EnemySquadsWithin(world, general, radiusSquared, rangedOnly: false) >= 2 => 40,
                GeneralSkillKind.Fog when EnemySquadsWithin(world, general, radiusSquared, rangedOnly: true) >= 1 => 65,
                GeneralSkillKind.Sweep when EnemySoldiersWithin(world, general.Position, radiusSquared) >= SweepWorthwhileTargets => 60,
                GeneralSkillKind.Bulwark when EnemyWithin(world, general.Position, radiusSquared * 2)
                    && world.Squads.Any(squad => world.PreviewFormationSkill(general, skill, squad).Primary) => 50,
                GeneralSkillKind.FieldAid when world.Squads.Any(squad => world.IsGeneralSkillSquadTarget(general, skill, squad)
                    && world.WoundsOf(squad) >= skill.Power * 3) => 55,
                GeneralSkillKind.BreakCharge when world.Squads.Any(squad => !squad.Hidden
                    && world.PreviewFormationSkill(general, skill, squad).Primary
                    && ChargeThreatensFriend(world, general, squad)) => 80,
                _ => 0,
            };

            if (urgency > priority)
            {
                priority = urgency;
                buttons = k == 0 ? GeneralButtons.Skill1 : GeneralButtons.Skill2;
            }
        }

        return buttons;
    }

    private static bool ChargeThreatensFriend(BattleWorld world, General general, Squad cavalry)
    {
        if (cavalry.Order is SquadOrderKind.Hold or SquadOrderKind.Retreat)
            return false;

        Fix64 approach = Fix64.FromInt(64);
        return FixVec2.DistanceSquared(cavalry.Anchor, general.Position) <= Fix64.FromInt(16)
            || world.Squads.Any(squad => squad.Side == general.Side && squad.IsFighting
                && FixVec2.DistanceSquared(cavalry.Anchor, squad.Anchor) <= approach);
    }

    private int FriendlySquadsWithin(BattleWorld world, General general, Fix64 radiusSquared, bool shakenOnly)
    {
        int count = 0;
        foreach (Squad squad in world.Squads)
        {
            if (squad.Side != _side || !squad.IsFighting || FixVec2.DistanceSquared(squad.Anchor, general.Position) > radiusSquared)
            {
                continue;
            }

            if (!shakenOnly || squad.Morale < ShakenMorale)
            {
                count++;
            }
        }

        return count;
    }

    private int EnemySquadsWithin(BattleWorld world, General general, Fix64 radiusSquared, bool rangedOnly)
    {
        int count = 0;
        foreach (Squad squad in world.Squads)
        {
            if (squad.Side == _side || !squad.IsFighting || FixVec2.DistanceSquared(squad.Anchor, general.Position) > radiusSquared)
            {
                continue;
            }

            if (!rangedOnly || world.UnitTypeOf(squad).Stats.IsRanged)
            {
                count++;
            }
        }

        return count;
    }

    private int EnemySoldiersWithin(BattleWorld world, FixVec2 position, Fix64 radiusSquared)
    {
        int count = 0;
        foreach (Soldier soldier in world.Soldiers)
        {
            if (soldier.Side != _side && soldier.IsAlive && FixVec2.DistanceSquared(soldier.Position, position) <= radiusSquared)
            {
                count++;
            }
        }

        return count;
    }

    private bool EnemyWithin(BattleWorld world, FixVec2 position, Fix64 radiusSquared)
    {
        foreach (Soldier soldier in world.Soldiers)
        {
            if (soldier.Side != _side && soldier.IsAlive && FixVec2.DistanceSquared(soldier.Position, position) <= radiusSquared)
            {
                return true;
            }
        }

        return false;
    }
}
