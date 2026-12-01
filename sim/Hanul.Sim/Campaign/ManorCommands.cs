using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

/// <summary>
/// Found a manor in a region: a hero buys a holding where they stand (silver from their purse), or a court lays out
/// crown land in one of its regions (silver from the treasury).
/// </summary>
public sealed record FoundManorCommand : SimCommand
{
    public required int Region { get; init; }
}

/// <summary>Place a building on the manor's grid with its top-left tile at (X, Y); the silver and wares are paid at once.</summary>
public sealed record PlaceEstateCommand : SimCommand
{
    public required int Manor { get; init; }

    public required ContentId Estate { get; init; }

    public required int X { get; init; }

    public required int Y { get; init; }
}

/// <summary>Pull a building down; half its wares come back and those who worked or lived there are freed.</summary>
public sealed record DemolishEstateCommand : SimCommand
{
    public required int Manor { get; init; }

    public required int Building { get; init; }
}

/// <summary>
/// Give a commoner a job: idle, a worker at a building with a free place, or a soldier carrying a weapon from the
/// armoury (the best in store when <see cref="Arms"/> is not named; armour too when there is some).
/// </summary>
public sealed record AssignCommonerCommand : SimCommand
{
    public required int Manor { get; init; }

    public required int Commoner { get; init; }

    public required CommonerJob Job { get; init; }

    public int Building { get; init; } = -1;

    public ContentId? Arms { get; init; }
}

/// <summary>
/// Send the manor's soldiers to war: into the lord's own army when it stands idle in the region, otherwise to the
/// region's levy, where any army resting there draws them in.
/// </summary>
public sealed record MusterCommand : SimCommand
{
    public required int Manor { get; init; }
}

/// <summary>Raise a talented commoner into the court as an officer, or into a hero's company.</summary>
public sealed record PromoteCommonerCommand : SimCommand
{
    public required int Manor { get; init; }

    public required int Commoner { get; init; }
}

/// <summary>Set how the manor's people are fed and taxed, and whether the steward runs it.</summary>
public sealed record ManorPolicyCommand : SimCommand
{
    public required int Manor { get; init; }

    public Ration? Ration { get; init; }

    public Levy? Levy { get; init; }

    public bool? Steward { get; init; }
}

/// <summary>Buy (positive amount) or sell (negative) a ware at the manor's market.</summary>
public sealed record TradeWareCommand : SimCommand
{
    public required int Manor { get; init; }

    public required ContentId Ware { get; init; }

    public required int Amount { get; init; }
}


/// <summary>Send an escorted lot from the manor's market to an adjacent town.</summary>
public sealed record DispatchManorConsignmentCommand : SimCommand
{
    public required int Manor { get; init; }
    public required ContentId Ware { get; init; }
    public required int Destination { get; init; }
    public required int Quantity { get; init; }
    public required int MinimumUnitPrice { get; init; }
}

/// <summary>Move a returned lot from the carrier back into the original manor's stores.</summary>
public sealed record CollectManorConsignmentCommand : SimCommand
{
    public required int Manor { get; init; }
}
