namespace Hanul.Sim.Content;

/// <summary>
/// A way a victorious general shares out the spoils of a won battle (승전 잔치): the cultures that keep the custom, its
/// words, the share of the spoils the general keeps, and the heart it puts into the soldiers (negative when they
/// grumble at a greedy general) and the weariness it lifts.
/// </summary>
public sealed record RevelDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public required LocalizedText Text { get; init; }

    /// <summary>Cultures whose armies keep the custom; empty for every army.</summary>
    public IReadOnlyList<ContentId> Cultures { get; init; } = Array.Empty<ContentId>();

    /// <summary>Percent of the spoils the general keeps (0 to 100).</summary>
    public int Keep { get; init; }

    /// <summary>Morale it gives the army (-10 to 20).</summary>
    public int Morale { get; init; } = 8;

    /// <summary>Fatigue it lifts (0 to 15).</summary>
    public int Fatigue { get; init; }
}
