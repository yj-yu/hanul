namespace Hanul.Sim.Content;

/// <summary>
/// A trade good regions produce (iron, horses, salt, silk, spice...), loaded from <c>content/&lt;pack&gt;/goods/</c>.
/// A realm that holds a good earns from it; a realm at peace and in reach of another that lacks it trades it for silver.
/// </summary>
public sealed record Good
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    /// <summary>Silver a day the good is worth in trade to a partner that lacks it; holding it pays a third of that.</summary>
    public required int Value { get; init; }
}
