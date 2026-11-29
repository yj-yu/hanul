namespace Hanul.Sim.Content;

/// <summary>
/// A landmass or ocean of the world, loaded from <c>content/&lt;pack&gt;/continents/</c>. Regions name the continent
/// they lie on; scenarios pick continents to play on; the map painter and the client read its colours and names.
/// </summary>
public sealed record Continent
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    /// <summary>True for an ocean: its regions are sea.</summary>
    public bool Ocean { get; init; }
}
