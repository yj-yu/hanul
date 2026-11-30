namespace Hanul.Sim.Content;

/// <summary>
/// A game a general holds in camp between battles: the cultures whose soldiers play it, the ability of the general
/// that lifts it, how much heart it gives back and weariness it lifts, the prizes it costs, and whether it wants a
/// fighting cock.
/// </summary>
public sealed record CampGameDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public required LocalizedText Description { get; init; }

    /// <summary>Cultures whose armies play it; empty for every army.</summary>
    public IReadOnlyList<ContentId> Cultures { get; init; } = Array.Empty<ContentId>();

    /// <summary>The general's ability that adds to the game's lift ("valour", "wisdom", "command", "governance" or "charm").</summary>
    public string Ability { get; init; } = "command";

    /// <summary>Morale the game gives back (5 to 30).</summary>
    public int Morale { get; init; } = 12;

    /// <summary>Fatigue the game lifts (0 to 30).</summary>
    public int Fatigue { get; init; }

    /// <summary>Silver the general pays out in prizes.</summary>
    public int Cost { get; init; } = 20;

    /// <summary>True when the general must keep a fighting cock to hold it.</summary>
    public bool Rooster { get; init; }
}
