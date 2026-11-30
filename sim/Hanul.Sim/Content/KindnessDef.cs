namespace Hanul.Sim.Content;

/// <summary>
/// A good turn a hero does for a town (mending roofs, digging a well, sharing medicine ...): the cultures whose towns
/// know it, its words, what it costs and how much the townsfolk remember it, which is what later brings them out as
/// volunteers (의병) when the hero's war comes to their gates.
/// </summary>
public sealed record KindnessDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public required LocalizedText Text { get; init; }

    /// <summary>Cultures whose towns know it; empty for every town.</summary>
    public IReadOnlyList<ContentId> Cultures { get; init; } = Array.Empty<ContentId>();

    /// <summary>Silver it costs.</summary>
    public int Cost { get; init; } = 20;

    /// <summary>Gratitude it earns in the town (2 to 20).</summary>
    public int Gratitude { get; init; } = 6;
}
