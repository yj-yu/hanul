namespace Hanul.Sim.Content;

/// <summary>
/// 문화의 전통: what a people carries from its own past. Every court of a listed culture keeps it: its realm modifiers
/// count beside doctrines and edicts, its people's legends hold their towns harder, and its generals' victories carry
/// their legends farther and their names higher.
/// </summary>
public sealed record TraditionDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    /// <summary>Where the tradition came from, as its people tell it.</summary>
    public required LocalizedText Text { get; init; }

    /// <summary>Cultures that keep it.</summary>
    public IReadOnlyList<ContentId> Cultures { get; init; } = Array.Empty<ContentId>();

    /// <summary>What it adds to the realms of those cultures (no ground, no seat).</summary>
    public IReadOnlyList<RealmModifier> Effects { get; init; } = Array.Empty<RealmModifier>();

    /// <summary>Strength added to a legend about one of its people.</summary>
    public int LegendStrength { get; init; }

    /// <summary>Only legends of this theme gain <see cref="LegendStrength"/>; null for every theme.</summary>
    public LegendTheme? LegendTheme { get; init; }

    /// <summary>Towns a victorious general's spreading legend reaches at once, beyond the one every victory carries it.</summary>
    public int VictorySpread { get; init; }

    /// <summary>Renown a victorious general of its people gains.</summary>
    public int VictoryFame { get; init; }
}
