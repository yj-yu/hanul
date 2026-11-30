using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign.People;

/// <summary>The hero on the road stops (<see cref="Halt"/> true) to look about, hunt or gather, or walks on again; the journey waits while they stand.</summary>
public sealed record HaltOnWayCommand : SimCommand
{
    public bool Halt { get; init; } = true;
}

/// <summary>
/// The hero hunts a beast of the way they are on (or of a way that starts where they stand). With <see cref="Spare"/>
/// they try to approach a spirit beast and let it go instead of bringing it down.
/// </summary>
public sealed record HuntWildCommand : SimCommand
{
    public required int Way { get; init; }

    /// <summary>Index of the beast in the way kind's creatures.</summary>
    public required int Beast { get; init; }

    public bool Spare { get; init; }
}

/// <summary>The hero gathers on the way (herbs, wood, salt, shellfish ...); <see cref="Gather"/> -1 picks over a battle's leavings.</summary>
public sealed record GatherWildCommand : SimCommand
{
    public required int Way { get; init; }

    /// <summary>Index in the way kind's gathers, or -1 for the remains of a battle.</summary>
    public required int Gather { get; init; }
}

/// <summary>The hero sells the catch of their satchel at the market of the town they stand in; the market's stock grows by it.</summary>
public sealed record SellCatchCommand : SimCommand;
