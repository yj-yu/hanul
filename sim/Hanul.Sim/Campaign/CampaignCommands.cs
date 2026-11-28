using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

/// <summary>March an army to a region; the path is found on the map graph, preferring roads and easy ground.</summary>
public sealed record ArmyMoveCommand : SimCommand
{
    public required int ArmyId { get; init; }

    public required ContentId Target { get; init; }
}

/// <summary>Stop an army where it is, or at the next region if it is on a link.</summary>
public sealed record ArmyHaltCommand : SimCommand
{
    public required int ArmyId { get; init; }
}

/// <summary>
/// The result of a battle the host fought, fed back into the map as a command so that replays and every peer apply
/// the same survivors on the same tick. <see cref="Winner"/> is 0 for army A, 1 for army B, 2 for a draw.
/// </summary>
public sealed record BattleResultCommand : SimCommand
{
    public required int BattleId { get; init; }

    public required int Winner { get; init; }

    public required IReadOnlyList<int> SurvivorsA { get; init; }

    public required IReadOnlyList<int> SurvivorsB { get; init; }
}
