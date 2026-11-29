using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle.Ai;

/// <summary>
/// Deterministic commander for one side. It reads the world at the start of a tick and emits ordinary
/// commands for that tick, so the host that runs it (server, headless runner, single-player client) logs
/// them like any player's input and replays stay exact. Behaviour is deliberately plain: squads attack
/// the nearest enemy (riders swing round a pinned enemy's open side first), the general follows the infantry line, fights what reaches it and blocks when hurt.
/// </summary>
public sealed class BattleAi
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
    private static readonly Fix64 GarrisonSallySquared = Fix64.FromInt(12 * 12);
    private static readonly Fix64 GarrisonInsideSquared = Fix64.FromInt(24 * 24);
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

    public BattleAi(int side, int playerId, ulong seed)
    {
        _side = side;
        _playerId = playerId;
        _random = new DeterministicRandom(seed);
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

                if (world.IsSiege && _side == 1 && !GarrisonEngages(world, squad))
                {
                    // The garrison keeps to its wall and gate until the enemy is through or over them.
                    continue;
                }

                if (EscortTarget(world, squad) is { } escortTarget)
                {
                    // Already marching there: keep at it rather than falling through to a general attack.
                    if (MoveOrder(squad, escortTarget, tick) is { } escort)
                    {
                        commands.Add(escort);
                    }

                    continue;
                }

                if (RamTarget(world, squad) is { } ramTarget)
                {
                    if (MoveOrder(squad, ramTarget, tick) is { } ram)
                    {
                        commands.Add(ram);
                    }

                    continue;
                }

                if (FlankOrder(world, squad, tick) is { } flank)
                {
                    commands.Add(flank);
                    continue;
                }

                if (squad.Order != SquadOrderKind.Attack || (squad.TargetSquadId >= 0 && !Flanking(world, squad)))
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

    /// <summary>
    /// At a town wall the besiegers send one squad against the gate while the rest go over the wall on ladders: war
    /// beasts or giants if they have any, otherwise their strongest foot. It marches on a point just inside the gate,
    /// so its front stops at the shut leaves and hacks at them. Returns null for every other squad, or once the gate is down.
    /// </summary>
    private FixVec2? RamTarget(BattleWorld world, Squad squad)
    {
        if (!world.IsSiege || _side != 0 || !world.GateStands || RamSquad(world) != squad.Id)
        {
            return null;
        }

        return world.GateCentre + new FixVec2(Fix64.FromInt(6), Fix64.Zero);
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

    /// <summary>
    /// Once a siege tower's bridge is down, the besiegers' foot squads by id, one to each tower and leaving out the gate
    /// squad, cross it into the town. Returns where the squad should march, or null for every other squad and once
    /// the squad is over the wall.
    /// </summary>
    private FixVec2? EscortTarget(BattleWorld world, Squad squad)
    {
        if (!world.IsSiege || _side != 0 || world.Engines.Count == 0 || world.InsideWalls(squad.Anchor) || !IsFootMelee(world, squad))
        {
            return null;
        }

        int ramSquad = RamSquad(world);
        if (squad.Id == ramSquad)
        {
            return null;
        }

        int index = 0;
        foreach (Squad other in world.Squads)
        {
            if (other.Id == squad.Id)
            {
                break;
            }

            if (other.Id != ramSquad && other.Side == _side && other.IsFighting && IsFootMelee(world, other))
            {
                index++;
            }
        }

        int tower = 0;
        foreach (SiegeEngine engine in world.Engines)
        {
            if (engine.Kind != SiegeEngineKind.Tower || !engine.Stands)
            {
                continue;
            }

            if (tower++ == index)
            {
                int row = engine.Dock.Y.FloorToInt();
                return engine.State == SiegeEngineState.Docked ? FixVec2.FromInts(world.WallFaceX(row) + 10, row) : null;
            }
        }

        return null;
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

    /// <summary>The squad this side sends at the gate, or -1: rams first, then the foot melee squad that came with the most men (lowest id on ties).</summary>
    private int RamSquad(BattleWorld world)
    {
        int best = -1;
        int bestScore = 0;
        foreach (Squad squad in world.Squads)
        {
            if (squad.Side != _side || squad.Alive == 0 || squad.State == SquadState.Routing)
            {
                continue;
            }

            UnitType unit = world.UnitTypeOf(squad);
            if (unit.Stats.IsRanged)
            {
                continue;
            }

            bool ram = (unit.Traits & (UnitTraits.Elephant | UnitTraits.Giant)) != 0;
            if ((unit.Traits & UnitTraits.Mounted) != 0 && !ram)
            {
                continue;
            }

            // Full strength, not the living, so the choice holds steady as the squads bleed.
            int score = squad.SoldierCount + (ram ? 100000 : 0);
            if (score > bestScore)
            {
                best = squad.Id;
                bestScore = score;
            }
        }

        return best;
    }

    /// <summary>
    /// Riders do not spend themselves on a shield wall's face. A mounted melee squad that is not yet locked in a fight
    /// and has no enemy horse near looks for an enemy squad pinned by friendly foot, rides wide round its open side to a
    /// point behind its line, and only then charges it, so the blow lands on its flank or back. Returns null when the
    /// squad should fight as usual or already has the order it needs.
    /// </summary>
    private SimCommand? FlankOrder(BattleWorld world, Squad squad, int tick)
    {
        UnitType unit = world.UnitTypeOf(squad);
        // War beasts and giants are rams for the enemy's face, too slow to ride round anything.
        if ((unit.Traits & UnitTraits.Mounted) == 0 || (unit.Traits & (UnitTraits.Elephant | UnitTraits.Giant)) != 0 || unit.Stats.IsRanged)
        {
            return null;
        }

        if (EnemyWithin(world, squad.Anchor, MeleeLockRadiusSquared) || EnemyHorseWithin(world, squad.Anchor))
        {
            return null;
        }

        Squad? pinned = PinnedEnemy(world, squad);
        if (pinned is null)
        {
            return null;
        }

        FixVec2 facing = FixVec2.FromAngle(pinned.Facing);
        FixVec2 from = squad.Anchor - pinned.Anchor;
        Fix64 along = FixVec2.Dot(from, facing);
        if (along < -FlankBehind || (along.Sign < 0 && from.LengthSquared <= FlankStrikeSquared))
        {
            if (squad.Order == SquadOrderKind.Attack && squad.TargetSquadId == pinned.Id)
            {
                return null;
            }

            return new SquadOrderCommand
            {
                Tick = tick,
                PlayerId = _playerId,
                Sequence = _sequence++,
                SquadId = squad.Id,
                Order = SquadOrderKind.Attack,
                TargetSquadId = pinned.Id,
            };
        }

        // Swing round the side the riders are already on, wide of the pinned squad's line.
        FixVec2 right = new(-facing.Y, facing.X);
        Fix64 across = FixVec2.Dot(from, right);
        int halfWidth = (pinned.Width + 1) / 2;
        Fix64 wide = Fix64.FromInt(halfWidth) + FlankClearance;
        FixVec2 wing = pinned.Anchor + right * (across.Sign >= 0 ? wide : -wide) - facing * FlankBehind;
        wing = new FixVec2(
            Fix64.Clamp(wing.X, Fix64.One, Fix64.FromInt(world.FieldSize - 1)),
            Fix64.Clamp(wing.Y, Fix64.One, Fix64.FromInt(world.FieldSize - 1)));
        if (squad.Order == SquadOrderKind.MoveTo && FixVec2.DistanceSquared(squad.TargetPosition, wing) <= WingDriftSquared)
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
            TargetPosition = wing,
        };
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
    /// Fire attack: archers light their arrows when the enemy they would shoot at stands in woods that can burn, and
    /// put them out again otherwise, since a fire arrow costs two from the quiver.
    /// </summary>
    private SimCommand? FireOrder(BattleWorld world, Squad squad, int tick)
    {
        if (!world.UnitTypeOf(squad).Stats.IsRanged)
        {
            return null;
        }

        Squad? target = NearestEnemyAnchor(world, squad);
        bool wanted = target is not null && FireRules.Burns(world.Weather)
            && (world.GroundAt(target.Anchor) == Ground.Forest || EngineInReach(world, squad));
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

    /// <summary>
    /// Whether a squad of the town's garrison leaves its post: archers hold the wall and shoot from it while the gate
    /// stands; foot and horse go for enemies who are on the wall or inside the town near them, or for any close enemy
    /// once the gate is down.
    /// </summary>
    private static bool GarrisonEngages(BattleWorld world, Squad squad)
    {
        if (world.UnitTypeOf(squad).Stats.IsRanged && world.GateStands)
        {
            return false;
        }

        foreach (Soldier soldier in world.Soldiers)
        {
            if (soldier.Side == squad.Side || !soldier.IsAlive)
            {
                continue;
            }

            Fix64 d = FixVec2.DistanceSquared(soldier.Position, squad.Anchor);
            bool overTheWall = world.InsideWalls(soldier.Position) || world.GroundAt(soldier.Position) == Ground.Wall;
            if ((overTheWall && d <= GarrisonInsideSquared) || (!world.GateStands && d <= GarrisonSallySquared))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True while the squad's explicit target is still a squad worth flanking; otherwise it goes back to the nearest enemy.</summary>
    private static bool Flanking(BattleWorld world, Squad squad)
    {
        Squad target = world.Squads[squad.TargetSquadId];
        return target.IsFighting;
    }

    /// <summary>The nearest enemy squad still fighting with a friendly foot squad on its face, within riding range.</summary>
    private Squad? PinnedEnemy(BattleWorld world, Squad riders)
    {
        Squad? best = null;
        Fix64 bestDistance = FlankSearchSquared;
        foreach (Squad enemy in world.Squads)
        {
            if (enemy.Side == _side || !enemy.IsFighting || enemy.Hidden)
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
                if (friend.Side != _side || !friend.IsFighting || (world.UnitTypeOf(friend).Traits & UnitTraits.Mounted) != 0)
                {
                    continue;
                }

                if (FixVec2.DistanceSquared(friend.Anchor, enemy.Anchor) <= PinRadiusSquared)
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
            if (squad.Side == _side && squad.IsFighting && (follow is null || squad.Alive > follow.Alive))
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
        for (int k = 0; k < general.Stats.Skills.Count && k < General.MaxSkills; k++)
        {
            GeneralSkill skill = general.Stats.Skills[k];
            if (general.SkillCooldowns[k] > 0 || general.Stamina < Fix64.FromInt(skill.Stamina + SkillStaminaReserve))
            {
                continue;
            }

            Fix64 radiusSquared = skill.Radius * skill.Radius;
            bool worthIt = skill.Kind switch
            {
                GeneralSkillKind.Bind => FriendlySquadsWithin(world, general, radiusSquared, shakenOnly: true) >= 1,
                GeneralSkillKind.Fervour => FriendlySquadsWithin(world, general, radiusSquared, shakenOnly: false) >= 2 && EnemyWithin(world, general.Position, radiusSquared),
                GeneralSkillKind.Terror => EnemySquadsWithin(world, general, radiusSquared, rangedOnly: false) >= 2,
                GeneralSkillKind.Fog => EnemySquadsWithin(world, general, radiusSquared, rangedOnly: true) >= 1,
                GeneralSkillKind.Sweep => EnemySoldiersWithin(world, general.Position, radiusSquared) >= SweepWorthwhileTargets,
                _ => false,
            };

            if (worthIt)
            {
                buttons |= k == 0 ? GeneralButtons.Skill1 : GeneralButtons.Skill2;
            }
        }

        return buttons;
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
