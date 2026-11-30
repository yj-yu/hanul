using Hanul.Sim.Battle;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Shared.Command;

/// <summary>What one queued step asks of a squad.</summary>
public enum QueuedStepKind : byte
{
    /// <summary>March to <see cref="QueuedStep.Target"/>; the step ends on arrival.</summary>
    Move = 0,

    /// <summary>Turn to <see cref="QueuedStep.Facing"/>; ends at once.</summary>
    Face = 1,

    /// <summary>Attack <see cref="QueuedStep.TargetSquadId"/> (or the nearest enemy); the last step of a queue.</summary>
    Attack = 2,
}

/// <summary>One step of a squad's queued orders.</summary>
public readonly record struct QueuedStep(QueuedStepKind Kind, FixVec2 Target, Fix64 Facing, int TargetSquadId = -1)
{
    public static QueuedStep MoveTo(FixVec2 target) => new(QueuedStepKind.Move, target, Fix64.Zero);

    public static QueuedStep FaceTo(Fix64 facing) => new(QueuedStepKind.Face, FixVec2.Zero, facing);

    public static QueuedStep AttackSquad(int squadId) => new(QueuedStepKind.Attack, FixVec2.Zero, Fix64.Zero, squadId);
}

/// <summary>
/// The player's orders that wait their turn: march here, then there, then turn to face the enemy, then charge.
/// It lives beside the battle (on the client) and turns the steps into ordinary squad commands one at a time as
/// each squad finishes the last, so lockstep peers and replays see only the commands, never the queue.
/// </summary>
public sealed class OrderQueue
{
    private readonly SortedDictionary<int, Queue<QueuedStep>> _steps = new();
    private readonly Dictionary<int, (QueuedStep Step, int Tick)> _running = new();

    /// <summary>True when the squad has steps still waiting or running.</summary>
    public bool Has(int squadId) => _steps.ContainsKey(squadId) || _running.ContainsKey(squadId);

    /// <summary>The steps still waiting for a squad, after the one it is carrying out.</summary>
    public IEnumerable<QueuedStep> Waiting(int squadId) =>
        _steps.TryGetValue(squadId, out Queue<QueuedStep>? steps) ? steps : Enumerable.Empty<QueuedStep>();

    /// <summary>The step a squad is carrying out, if it came from the queue.</summary>
    public QueuedStep? Running(int squadId) => _running.TryGetValue(squadId, out var running) ? running.Step : null;

    /// <summary>Forgets a squad's queue, as a fresh order does.</summary>
    public void Clear(int squadId)
    {
        _steps.Remove(squadId);
        _running.Remove(squadId);
    }

    /// <summary>Replaces a squad's orders with these steps.</summary>
    public void Set(int squadId, IEnumerable<QueuedStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        Clear(squadId);
        Append(squadId, steps);
    }

    /// <summary>Adds steps after whatever the squad has queued.</summary>
    public void Append(int squadId, IEnumerable<QueuedStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        if (!_steps.TryGetValue(squadId, out Queue<QueuedStep>? queue))
        {
            queue = new Queue<QueuedStep>();
            _steps[squadId] = queue;
        }

        foreach (QueuedStep step in steps)
        {
            queue.Enqueue(step);
        }

        if (queue.Count == 0)
        {
            _steps.Remove(squadId);
        }
    }

    /// <summary>
    /// The commands to send this tick: the next step of every squad that finished its last one. Squads that broke or
    /// died lose their queue. Tick, player and sequence are left for the session to stamp.
    /// </summary>
    public List<SimCommand> Pump(BattleWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        var commands = new List<SimCommand>();
        foreach (int squadId in _steps.Keys.Concat(_running.Keys).Distinct().OrderBy(id => id).ToList())
        {
            if (squadId < 0 || squadId >= world.Squads.Count || !world.Squads[squadId].IsFighting)
            {
                Clear(squadId);
                continue;
            }

            Squad squad = world.Squads[squadId];
            if (_running.TryGetValue(squadId, out var running))
            {
                // A command sent this tick is applied at the next: give the squad a tick to take it up before judging.
                bool taken = world.Tick > running.Tick + 1;
                bool done = running.Step.Kind switch
                {
                    QueuedStepKind.Move => taken && squad.Order != SquadOrderKind.MoveTo,
                    _ => true,
                };
                if (!done)
                {
                    continue;
                }

                _running.Remove(squadId);
            }

            while (_steps.TryGetValue(squadId, out Queue<QueuedStep>? queue) && queue.Count > 0)
            {
                QueuedStep step = queue.Dequeue();
                if (queue.Count == 0)
                {
                    _steps.Remove(squadId);
                }

                commands.Add(ToCommand(squadId, step));
                if (step.Kind == QueuedStepKind.Face)
                {
                    // Turning takes no time: carry straight on to the next step in the same tick.
                    continue;
                }

                if (step.Kind == QueuedStepKind.Move)
                {
                    _running[squadId] = (step, world.Tick);
                }
                else
                {
                    // An attack is the end of the plan; whatever was after it is dropped.
                    _steps.Remove(squadId);
                }

                break;
            }
        }

        return commands;
    }

    /// <summary>The command one step stands for, unstamped.</summary>
    public static SimCommand ToCommand(int squadId, QueuedStep step) => step.Kind switch
    {
        QueuedStepKind.Move => new SquadOrderCommand { Tick = 0, PlayerId = 0, Sequence = 0, SquadId = squadId, Order = SquadOrderKind.MoveTo, TargetPosition = step.Target },
        QueuedStepKind.Face => new SquadFaceCommand { Tick = 0, PlayerId = 0, Sequence = 0, SquadId = squadId, Facing = step.Facing },
        _ => new SquadOrderCommand { Tick = 0, PlayerId = 0, Sequence = 0, SquadId = squadId, Order = SquadOrderKind.Attack, TargetSquadId = step.TargetSquadId },
    };
}
