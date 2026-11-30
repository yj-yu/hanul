namespace Hanul.Sim.Content;

/// <summary>How the town painter draws a structure; each culture's style dresses the shape in its own materials.</summary>
public enum StructureShape
{
    House,
    Townhouse,
    Mansion,
    Shop,
    Stall,
    Tavern,
    Market,
    Hall,
    Palace,
    Temple,
    Shrine,
    School,
    Library,
    Workshop,
    Warehouse,
    Granary,
    Barracks,
    Yard,
    Stable,
    Tower,
    Pavilion,
    Landmark,
    Lookout,
    Dock,
    Den,
    Well,
    Tree,
    Garden,
    Pond,
    Statue,
    Field,
}

/// <summary>The quarter of a town a structure belongs in; the plan generator groups them by it.</summary>
public enum TownDistrict
{
    Residential,
    Market,
    Civic,
    Military,
    Sacred,
    Craft,
    Harbour,
    Farm,
    Green,
    Noble,
}

/// <summary>
/// Something that stands on a town plan: a home, a shop, a hall, a temple, a well. Its footprint is in tiles with the
/// door on the south side; a plan may turn it to face any road. It may stand for realm buildings, for the city
/// economy's workshops, or for a venue of the town screen.
/// </summary>
public sealed record StructureDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    public required StructureShape Shape { get; init; }

    public required TownDistrict District { get; init; }

    /// <summary>Tiles along the door side.</summary>
    public required int Width { get; init; }

    /// <summary>Tiles from the door side to the back.</summary>
    public required int Depth { get; init; }

    /// <summary>The town-screen venue its door opens (tavern, market, office ...), or null.</summary>
    public string? Venue { get; init; }

    public IReadOnlyList<ContentId> Buildings { get; init; } = Array.Empty<ContentId>();

    public IReadOnlyList<ContentId> Workshops { get; init; } = Array.Empty<ContentId>();

    /// <summary>Stands for any wonder the region raises.</summary>
    public bool Wonder { get; init; }

    /// <summary>Only in a court's seat, where it replaces the other structure of the same venue.</summary>
    public bool Seat { get; init; }

    public bool Unique { get; init; }

    /// <summary>Needs no door on a road.</summary>
    public bool Decor { get; init; }

    /// <summary>Belongs outside the walls.</summary>
    public bool Outside { get; init; }

    /// <summary>Only in a town on the sea.</summary>
    public bool Port { get; init; }

    /// <summary>Silver to raise one by hand; zero when it cannot be.</summary>
    public int Cost { get; init; }

    public int Development { get; init; } = 1;

    /// <summary>How often the town fills empty lots with this as it grows (0 never).</summary>
    public int Weight { get; init; }

    public int Storeys { get; init; } = 1;

    /// <summary>What it is glad or sorry to have within two tiles (어울림).</summary>
    public IReadOnlyList<HarmonyRule> Harmony { get; init; } = Array.Empty<HarmonyRule>();
}

/// <summary>One liking of a structure: a district, a plan feature (water, plaza, road, wall) or a structure id, and the points it is worth.</summary>
public sealed record HarmonyRule
{
    public required string With { get; init; }

    public required int Points { get; init; }
}

/// <summary>The shape of a culture's street plan.</summary>
public enum TownLayout
{
    /// <summary>A walled chessboard of straight streets round a central hall.</summary>
    Grid,

    /// <summary>Rings round a central fire, tent or well, with spokes out to the gates.</summary>
    Ring,

    /// <summary>Lanes that bend and branch as they please.</summary>
    Organic,

    /// <summary>Long streets stepping up a slope, joined by stairs.</summary>
    Terraced,

    /// <summary>One long street along a shore or valley with lanes off it.</summary>
    Linear,

    /// <summary>A grid with water running beside its streets, crossed by bridges.</summary>
    Canal,

    /// <summary>Homes scattered along a few paths, hardly walled.</summary>
    Scattered,
}

/// <summary>The outline a culture gives its town wall.</summary>
public enum WallShape
{
    /// <summary>A straight curtain round a rectangle, towers at the corners and along the runs.</summary>
    Square,

    /// <summary>A smooth ring.</summary>
    Round,

    /// <summary>A ring of pointed bastions jutting out between the curtains.</summary>
    Star,

    /// <summary>Eight straight sides with a tower at every corner.</summary>
    Octagon,

    /// <summary>A wall that bends with the ground.</summary>
    Irregular,
}

/// <summary>
/// How a culture builds its towns: plan, wall, roofs, homes, paving, landmark and colours. The sim reads the layout;
/// tools/townpaint paints every structure in the style's materials.
/// </summary>
public sealed record TownStyleDef
{
    public required ContentId Id { get; init; }

    public required ContentId Culture { get; init; }

    public required TownLayout Layout { get; init; }

    public required string Wall { get; init; }

    public required string Roof { get; init; }

    public required string Dwelling { get; init; }

    public required string Street { get; init; }

    public required string Landmark { get; init; }

    public required TownColors Colors { get; init; }

    public IReadOnlyList<string> Trees { get; init; } = Array.Empty<string>();

    public bool Canals { get; init; }

    /// <summary>The outline of the town wall, or null to let the layout decide.</summary>
    public WallShape? WallShape { get; init; }

    public TownAmbience? Ambience { get; init; }
}

/// <summary>The air of a culture's towns (presentation only): colour grade, what drifts on the wind, street props.</summary>
public sealed record TownAmbience
{
    public required string Grade { get; init; }

    /// <summary>How strongly the grade tints the streets, in percent.</summary>
    public int Strength { get; init; }

    public required string Drift { get; init; }

    public IReadOnlyList<string> Props { get; init; } = Array.Empty<string>();

    /// <summary>What the farmland outside the walls grows (outskirts pieces of the streets sheet).</summary>
    public IReadOnlyList<string> Fields { get; init; } = Array.Empty<string>();

    /// <summary>The colour of the town's night light (windows, lanterns, street lamps).</summary>
    public string Light { get; init; } = "#ffb860";
}

/// <summary>A town style's colours as #rrggbb strings (presentation only).</summary>
public sealed record TownColors
{
    public required string Wall { get; init; }

    public required string Roof { get; init; }

    public required string Trim { get; init; }

    public required string Accent { get; init; }

    public string? Ground { get; init; }
}

/// <summary>
/// A piece of street talk: what a townsperson of some trade says on some topic (the hour, the season, a festival, news,
/// an old tale), in one or more lines said in turn. The town screen picks it; the sim only loads and checks it.
/// </summary>
public sealed record ChatterDef
{
    public required ContentId Id { get; init; }

    /// <summary>When it is said (greeting, morning, festival, rumour, legend…), as the schema lists them.</summary>
    public required string Topic { get; init; }

    /// <summary>The townsfolk looks (folk.json ids) that say it; empty for anyone.</summary>
    public IReadOnlyList<string> Roles { get; init; } = Array.Empty<string>();

    /// <summary>Cultures whose towns say it; empty for every town.</summary>
    public IReadOnlyList<ContentId> Cultures { get; init; } = Array.Empty<ContentId>();

    /// <summary>A one-liner said in passing.</summary>
    public bool Bark { get; init; }

    /// <summary>Only the night watch says it.</summary>
    public bool Watch { get; init; }

    public int Weight { get; init; } = 1;

    public required IReadOnlyList<LocalizedText> Lines { get; init; }
}
