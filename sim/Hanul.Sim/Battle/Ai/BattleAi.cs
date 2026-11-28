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

    private readonly int _side;
    private readonly int _playerId;
    private readonly DeterministicRandom _random;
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

                if (squad.Order != SquadOrderKind.Attack)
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

        var buttons = GeneralButtons.None;
        bool threatened = !aim.IsZero;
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
}
