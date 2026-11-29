namespace Hanul.Sim.Content;

/// <summary>Five-colour culture palette as hex strings; the client maps them onto sprite palette indices.</summary>
public sealed record Palette
{
    public required string Base { get; init; }

    public required string Accent1 { get; init; }

    public required string Accent2 { get; init; }

    public required string Dark { get; init; }

    public required string Light { get; init; }
}

/// <summary>Procedural name rule: parts joined together, optionally followed by a suffix.</summary>
public sealed record NameRule
{
    public required IReadOnlyList<string> Parts { get; init; }

    /// <summary>Latin-script spelling of each part in the same order, for English display; may be empty.</summary>
    public IReadOnlyList<string> PartsEn { get; init; } = Array.Empty<string>();

    public required int MinParts { get; init; }

    public required int MaxParts { get; init; }

    public IReadOnlyList<string> Suffixes { get; init; } = Array.Empty<string>();

    /// <summary>Latin-script spelling of each suffix in the same order; may be empty.</summary>
    public IReadOnlyList<string> SuffixesEn { get; init; } = Array.Empty<string>();

    public string Joiner { get; init; } = string.Empty;

    public IReadOnlyList<string> Examples { get; init; } = Array.Empty<string>();
}

public sealed record NameRules
{
    public required NameRule Given { get; init; }

    public required NameRule Place { get; init; }

    /// <summary>House names; when absent, houses are named after places.</summary>
    public NameRule? Family { get; init; }

    /// <summary>Whether the house name is spoken before the given name.</summary>
    public bool FamilyFirst { get; init; } = true;

    /// <summary>Text between house and given name, empty for 솔마루한, a space for 발트리크 하르트만.</summary>
    public string Separator { get; init; } = string.Empty;
}

public sealed record CultureMusic
{
    public IReadOnlyList<string> Instruments { get; init; } = Array.Empty<string>();

    public string? Meter { get; init; }

    public LocalizedText? Mood { get; init; }
}

public sealed record CultureArchitecture
{
    public LocalizedText? Walls { get; init; }

    public LocalizedText? Roofs { get; init; }

    public LocalizedText? Landmark { get; init; }

    public LocalizedText? Layout { get; init; }
}

/// <summary>One of the seven lands, or a culture added by a pack. Everything a culture needs is data.</summary>
public sealed record Culture
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public required LocalizedText Adjective { get; init; }

    public LocalizedText? Tagline { get; init; }

    public required Palette Palette { get; init; }

    /// <summary>Banner glyph name (cloud, mountain, wave, star, shield, falcon, lotus).</summary>
    public required string Banner { get; init; }

    /// <summary>Parts for this culture's general sprite; the same kit format units use.</summary>
    public SpriteKit? GeneralSprite { get; init; }

    /// <summary>Combat numbers and culture skills of this culture's general; null keeps the shared defaults and no skills.</summary>
    public GeneralArchetype? General { get; init; }

    public required NameRules NameRules { get; init; }

    /// <summary>How the culture's courts pass a seat on: eldest, elective, chosen or strongest.</summary>
    public string Succession { get; init; } = "eldest";

    /// <summary>Names of the five court ranks merit earns, lowest first; null leaves the client's generic titles.</summary>
    public IReadOnlyList<LocalizedText>? Ranks { get; init; }

    public required IReadOnlyList<ContentId> Units { get; init; }

    public CultureMusic? Music { get; init; }

    public CultureArchitecture? Architecture { get; init; }
}
