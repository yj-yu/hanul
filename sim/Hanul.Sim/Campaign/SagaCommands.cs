using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

/// <summary>A court (player id the faction) or a hero (their hero player id) answers a beat of the saga that waits for them.</summary>
public sealed record ChooseSagaCommand : SimCommand
{
    /// <summary>The entry of the saga log.</summary>
    public required int Entry { get; init; }

    public required int Option { get; init; }
}
