namespace Hanul.Sim.Content;

/// <summary>
/// A beast of the wild lands (a mountain lord, a drowning spirit, a dune worm) that settles in a region of the right
/// ground, eats its granary day by day and waits for an army or a hero to put it down for the bounty and a trophy.
/// </summary>
public sealed record MonsterDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    /// <summary>Ground it settles on (terrain names, lowercase); empty for any land.</summary>
    public IReadOnlyList<string> Terrains { get; init; } = Array.Empty<string>();

    /// <summary>How hard it is to kill: a hunter needs valour and help adding up to this, an army this many men.</summary>
    public int Might { get; init; } = 60;

    /// <summary>Food it takes from its region each day.</summary>
    public int Ravage { get; init; } = 2;

    /// <summary>Silver the region's lord pays whoever kills it.</summary>
    public int Bounty { get; init; } = 60;

    public int Fame { get; init; } = 8;

    /// <summary>Item forged for a hero who kills it, if any.</summary>
    public ContentId? Trophy { get; init; }

    /// <summary>Days it stays before moving on of its own accord.</summary>
    public int Days { get; init; } = 90;
}
