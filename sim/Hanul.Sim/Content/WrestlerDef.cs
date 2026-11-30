namespace Hanul.Sim.Content;

/// <summary>
/// A town champion who keeps the wrestling ring on market days: the cultures whose towns they wrestle in, their brag,
/// their strength and the prize ox they put up.
/// </summary>
public sealed record WrestlerDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    /// <summary>What the champion says as a challenger steps into the ring.</summary>
    public required LocalizedText Text { get; init; }

    /// <summary>Cultures whose towns this champion wrestles in; empty for every town.</summary>
    public IReadOnlyList<ContentId> Cultures { get; init; } = Array.Empty<ContentId>();

    /// <summary>The champion's strength in each round before luck (20 to 70).</summary>
    public int Strength { get; init; } = 40;

    /// <summary>Silver the prize ox is worth.</summary>
    public int Prize { get; init; } = 40;
}
