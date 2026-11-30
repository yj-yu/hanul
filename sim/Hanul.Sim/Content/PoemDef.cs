namespace Hanul.Sim.Content;

/// <summary>
/// A theme set at court poetry gatherings: the cultures whose courts set it, a sample couplet, and its mood, which
/// decides what a winning poem brings ("war" stirs the poet's army, "court" adds renown, "nature" and "love" ease the
/// heart).
/// </summary>
public sealed record PoemDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    /// <summary>A couplet in the theme, shown when a poem wins.</summary>
    public required LocalizedText Text { get; init; }

    /// <summary>Cultures whose courts set this theme; empty for every court.</summary>
    public IReadOnlyList<ContentId> Cultures { get; init; } = Array.Empty<ContentId>();

    /// <summary>"war", "court", "nature" or "love".</summary>
    public string Mood { get; init; } = "court";

    /// <summary>How hard the court's poets find the theme: added to their score (0 to 30).</summary>
    public int Difficulty { get; init; } = 10;
}
