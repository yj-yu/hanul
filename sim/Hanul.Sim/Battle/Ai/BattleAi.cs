using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle.Ai;

/// <summary>
/// Deterministic commander for one side. It reads the world at the start of a tick and emits ordinary
/// commands for that tick, so the host that runs it (server, headless runner, single-player client) logs
/// them like any player's input and replays stay exact. Behaviour is deliberately plain: squads attack
/// the nearest enemy, the general follows the infantry line, fights what reaches it and blocks when hurt.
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
    private const int SweepWorthwhileTargets = 3;

    /// <summary>Longest wait before a squad's first attack order, so the flanks do not all clash in the same second.</summary>
    public const int StaggerTicks = SimClock.BattleTicksPerSecond * 6;

    private readonly int _side;
    private readonly int _playerId;
    private readonly DeterministicRandom _random;
    private readonly Dictionary<int, int> _firstOrderTick = new();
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

                if (squad.Order != SquadOrderKind.Attack && tick >= firstOrderTick)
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

    private GeneralInputCommand GeneralInput(BattleWorld world, General general, int tick)
    {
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
