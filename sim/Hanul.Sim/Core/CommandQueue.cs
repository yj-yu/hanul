namespace Hanul.Sim.Core;

/// <summary>
/// Holds scheduled commands and hands them out per tick in a total order (Tick, PlayerId, Sequence).
/// The insertion order never matters, so network arrival order cannot change the outcome.
/// </summary>
public sealed class CommandQueue
{
    private static readonly Comparer<SimCommand> Order = Comparer<SimCommand>.Create(static (a, b) =>
    {
        int c = a.Tick.CompareTo(b.Tick);
        if (c != 0)
        {
            return c;
        }

        c = a.PlayerId.CompareTo(b.PlayerId);
        return c != 0 ? c : a.Sequence.CompareTo(b.Sequence);
    });

    private readonly SortedSet<SimCommand> _pending = new(Order);

    public int Count => _pending.Count;

    /// <summary>Tick of the earliest pending command, or null when the queue is empty.</summary>
    public int? NextTick => _pending.Count == 0 ? null : _pending.Min!.Tick;

    public void Enqueue(SimCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!_pending.Add(command))
        {
            throw new InvalidOperationException(
                $"Duplicate command key (tick {command.Tick}, player {command.PlayerId}, sequence {command.Sequence}).");
        }
    }

    /// <summary>
    /// Removes and returns every command scheduled for <paramref name="tick"/>, in execution order.
    /// A command left over from an earlier tick is a scheduling bug and throws.
    /// </summary>
    public List<SimCommand> Drain(int tick)
    {
        var due = new List<SimCommand>();
        while (_pending.Count > 0)
        {
            SimCommand first = _pending.Min!;
            if (first.Tick > tick)
            {
                break;
            }

            _pending.Remove(first);
            if (first.Tick < tick)
            {
                throw new InvalidOperationException(
                    $"Command for tick {first.Tick} was still queued at tick {tick}; late commands must be rescheduled before enqueueing.");
            }

            due.Add(first);
        }

        return due;
    }

    /// <summary>Copies the scheduled commands in execution order without removing them.</summary>
    public IReadOnlyList<SimCommand> Snapshot() => _pending.ToArray();

    /// <summary>Withdraws a scheduled command before its tick is drained.</summary>
    public bool Remove(SimCommand command) => _pending.Remove(command);

    public void Clear() => _pending.Clear();
}
