using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign.People;

/// <summary>
/// The patron orders a work from an artisan: the played hero from their own purse, or a ruler (PlayerId the faction)
/// from the court's treasury. Craft indexes the world's crafts; Artisan is a grown member of the patron's court, or -1 to
/// hire a town master; Funds is 0 plain, 1 generous or 2 lavish.
/// </summary>
public sealed record CommissionArtifactCommand : SimCommand
{
    public int Craft { get; init; }

    public int Artisan { get; init; } = -1;

    public int Funds { get; init; }
}

/// <summary>The holder (the played hero, or a ruler for PlayerId the faction) holds a naming feast for one of their artifacts that has no title yet.</summary>
public sealed record NameArtifactCommand : SimCommand
{
    public int ItemId { get; init; }
}
