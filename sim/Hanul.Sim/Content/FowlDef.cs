namespace Hanul.Sim.Content;

/// <summary>
/// A fighting-cock line sold at town cockpits: the cultures whose markets breed it, the strength a bird is bought at,
/// how far feeding can raise it, and the price.
/// </summary>
public sealed record FowlDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public required LocalizedText Description { get; init; }

    /// <summary>Cultures whose markets sell this line; empty for every market.</summary>
    public IReadOnlyList<ContentId> Cultures { get; init; } = Array.Empty<ContentId>();

    /// <summary>Strength of a bird when bought (10 to 80).</summary>
    public int Power { get; init; } = 30;

    /// <summary>How far feeding can raise a bird above its bought strength (0 to 40).</summary>
    public int Growth { get; init; } = 20;

    /// <summary>Silver a bird costs.</summary>
    public int Price { get; init; } = 30;
}
