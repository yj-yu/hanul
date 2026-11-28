namespace Hanul.Sim.Core;

/// <summary>
/// A player intent scheduled for a specific tick. Commands are the only way state enters the simulation,
/// which is what makes a replay (seed + content version + command log) reproduce a whole session.
/// The triple (Tick, PlayerId, Sequence) must be unique and is the deterministic execution order.
/// </summary>
public abstract record SimCommand
{
    /// <summary>Tick at which the command executes. The server assigns this; clients only request.</summary>
    public required int Tick { get; init; }

    /// <summary>Issuing player (or a negative id for server/AI issued commands).</summary>
    public required int PlayerId { get; init; }

    /// <summary>Per-player counter that orders commands issued for the same tick.</summary>
    public required int Sequence { get; init; }
}
