namespace Hanul.Sim.Content;

/// <summary>A mercenary band a people fields: which unit it is and how many march together.</summary>
public sealed record MercenaryBand
{
    public required ContentId Unit { get; init; }

    public required int Size { get; init; }
}

/// <summary>
/// One of the 맥겨레, the peoples who are not human: they live in villages inside the cultures' regions, hire out
/// as mercenary bands and judge every faction by a standing of their own. Data only; the battle rules act on the
/// trait tag their units carry and the campaign on the standing seeds.
/// </summary>
public sealed record Folk
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    /// <summary>The battle trait tag every unit of this people carries (stone_footed, forest_born, ...).</summary>
    public required string Trait { get; init; }

    /// <summary>Ground the people calls home; villages are placed on regions of these terrains.</summary>
    public IReadOnlyList<Terrain> HomeTerrains { get; init; } = Array.Empty<Terrain>();

    /// <summary>The bands the people hires out, in a fixed order; the campaign offers each where the people lives.</summary>
    public required IReadOnlyList<MercenaryBand> Bands { get; init; }

    /// <summary>Starting standing with each culture (-100..100) by culture id; cultures not named start at zero.</summary>
    public IReadOnlyDictionary<string, int> Standing { get; init; } = new Dictionary<string, int>();

    /// <summary>"open" marries humans freely, "rare" only through events, "never" not at all.</summary>
    public string Marriage { get; init; } = "open";

    /// <summary>Ability shifts (by lowercase ability name) a person of this people is born with.</summary>
    public IReadOnlyDictionary<string, int> Talents { get; init; } = new Dictionary<string, int>();

    /// <summary>Colours the sprite generator paints the people's bands with.</summary>
    public required Palette Palette { get; init; }

    /// <summary>Skin (hide, scale, fur) colour for the sprite generator, as #rrggbb.</summary>
    public string Skin { get; init; } = "#e8b98a";
}
