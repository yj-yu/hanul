using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

/// <summary>
/// The town's holder puts a new structure down on the plan with its top-left tile at (X, Y), its door looking
/// <see cref="Facing"/>; the silver is paid at once (the court's treasury for a court, the hero's purse for a hero).
/// </summary>
public sealed record BuildInTownCommand : SimCommand
{
    public required int Region { get; init; }

    public required ContentId Structure { get; init; }

    public required int X { get; init; }

    public required int Y { get; init; }

    public Facing Facing { get; init; }
}

/// <summary>The town's holder moves or turns a standing structure; labourers are paid a fifth of its price.</summary>
public sealed record MoveInTownCommand : SimCommand
{
    public required int Region { get; init; }

    public required int Lot { get; init; }

    public required int X { get; init; }

    public required int Y { get; init; }

    public Facing Facing { get; init; }
}

/// <summary>The town's holder pulls a structure down (never the venues or what stands for a raised realm building).</summary>
public sealed record ClearInTownCommand : SimCommand
{
    public required int Region { get; init; }

    public required int Lot { get; init; }
}

/// <summary>The town's holder lays a lane on open ground, or takes a street up again.</summary>
public sealed record PaveInTownCommand : SimCommand
{
    public required int Region { get; init; }

    public required int X { get; init; }

    public required int Y { get; init; }

    /// <summary>True to lay a lane, false to take the street up.</summary>
    public bool Lay { get; init; } = true;
}
