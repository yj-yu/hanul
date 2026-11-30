namespace Hanul.Sim.Content;

/// <summary>
/// A hidden treasure whose map is torn into pieces: the tale on the map, the cultures whose lands hold its pieces and
/// its hiding place, how many pieces make the whole map, and the silver and item dug up at the spot.
/// </summary>
public sealed record TreasureDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    /// <summary>What the pieced-together map tells.</summary>
    public required LocalizedText Text { get; init; }

    /// <summary>Cultures whose lands hold the map's pieces and hiding place; empty for anywhere.</summary>
    public IReadOnlyList<ContentId> Cultures { get; init; } = Array.Empty<ContentId>();

    /// <summary>Pieces that make the whole map (2 to 5).</summary>
    public int Pieces { get; init; } = 3;

    /// <summary>Silver dug up at the spot.</summary>
    public int Silver { get; init; } = 100;

    /// <summary>An item dug up with the silver, if any; a unique item already in the world is left out.</summary>
    public ContentId? Item { get; init; }
}
