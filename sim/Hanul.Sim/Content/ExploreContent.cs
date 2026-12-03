namespace Hanul.Sim.Content;

/// <summary>What kind of place a site of the wide world is; the map draws each with its own mark and feats count them.</summary>
public enum SiteCategory : byte
{
    /// <summary>Broken walls and buried halls of the long silence.</summary>
    Ruin,

    /// <summary>A holy place: a mountain altar, a spirit gate, a wayside chapel.</summary>
    Shrine,

    /// <summary>A cave, a sinkhole, a sea grotto.</summary>
    Cave,

    /// <summary>Where vein beasts or worse make their den.</summary>
    Lair,

    /// <summary>A hidden settlement of one of the eight peoples.</summary>
    Village,

    /// <summary>A sight the whole world talks of.</summary>
    Wonder,

    /// <summary>Where a star shard fell, rests, or is said to rest.</summary>
    Shard,

    /// <summary>A grave mound, a royal tomb, a field of cairns.</summary>
    Tomb,

    /// <summary>A hot spring, a healing well, a sacred pool.</summary>
    Spring,

    /// <summary>An old battlefield, a wreck, a lost camp.</summary>
    Relic,
}

/// <summary>
/// A kind of site the world is strewn with: old towers, spirit shrines, vein-beast dens, hidden villages. Data only;
/// the campaign scatters sites of these kinds over the regions whose ground they fit, names them from the prefixes,
/// and runs their delves room by room with the danger and rewards given here.
/// </summary>
public sealed record SiteKindDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    /// <summary>What the explorer sees on finding one.</summary>
    public required LocalizedText Text { get; init; }

    public required SiteCategory Category { get; init; }

    /// <summary>Ground it appears on (plain, hills, forest, ...); any land when empty.</summary>
    public IReadOnlyList<string> Terrains { get; init; } = Array.Empty<string>();

    /// <summary>Continents it appears on; any when empty.</summary>
    public IReadOnlyList<ContentId> Continents { get; init; } = Array.Empty<ContentId>();

    /// <summary>For a hidden village: the people who live there (their home ground decides where, unless terrains are given).</summary>
    public ContentId? People { get; init; }

    /// <summary>How often it is drawn against the other kinds that fit a region; 0 for a kind only landmarks use.</summary>
    public int Weight { get; init; } = 10;

    /// <summary>Odds in a hundred that arriving in the region does not show it; a search or a guide finds it then.</summary>
    public int Hidden { get; init; }

    /// <summary>Rooms of its delve, the last one its heart; 0 for a place one visits and does not delve.</summary>
    public int Rooms { get; init; }

    /// <summary>Whether its entrance can only be reached while the sea is out.</summary>
    public bool TidalEntrance { get; init; }

    /// <summary>A route around the ordinary rooms that may be taken at the cost of rations.</summary>
    public LocalizedText? SidePassage { get; init; }

    /// <summary>How hard its traps and guardians are, as a difficulty for valour and wisdom (about 20 easy to 80 deadly).</summary>
    public int Danger { get; init; } = 30;

    /// <summary>Silver a treasure room holds, at least and at most.</summary>
    public int SilverMin { get; init; } = 4;

    public int SilverMax { get; init; } = 20;

    /// <summary>Tiers of the items its rooms and heart may yield.</summary>
    public int ItemTierMin { get; init; } = 1;

    public int ItemTierMax { get; init; } = 2;

    /// <summary>Renown for reaching the heart.</summary>
    public int Fame { get; init; } = 3;

    /// <summary>Days after it is emptied before something new fills it again; 0 for never.</summary>
    public int RefillDays { get; init; } = 90;

    /// <summary>What a first visit does (a shrine's peace, a spring's cure, a village's welcome); applied once per person.</summary>
    public IReadOnlyList<LifeEffect> Visit { get; init; } = Array.Empty<LifeEffect>();

    /// <summary>What the first visit is like.</summary>
    public LocalizedText? VisitText { get; init; }

    /// <summary>Words set before the kind's name to name one site ("무너진" / "Fallen"); {region} stands for the region's name.</summary>
    public IReadOnlyList<LocalizedText> Prefixes { get; init; } = Array.Empty<LocalizedText>();

    /// <summary>Lines describing the rooms as one goes deeper, picked one a room.</summary>
    public IReadOnlyList<LocalizedText> RoomTexts { get; init; } = Array.Empty<LocalizedText>();
}

/// <summary>
/// One named place of the world, written by hand: a wonder, a star-shard site, a famous ruin, the hidden hold of a
/// people. Data only; it stands in its region with the kind's rules unless it gives its own, and its lore enters the
/// explorer's codex when found.
/// </summary>
public sealed record LandmarkDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    /// <summary>What the explorer sees on finding it.</summary>
    public required LocalizedText Text { get; init; }

    /// <summary>The region it stands in.</summary>
    public required ContentId Region { get; init; }

    /// <summary>The kind of site it is (category, delve rules, visit effects).</summary>
    public required ContentId Kind { get; init; }

    /// <summary>What the codex keeps about it once found: its story, its rumour, its riddle.</summary>
    public LocalizedText? Lore { get; init; }

    /// <summary>The water required to visit or enter this landmark, overriding its site kind.</summary>
    public string? Tide { get; init; }

    /// <summary>Rooms of its delve, overriding the kind's when given.</summary>
    public int? Rooms { get; init; }

    /// <summary>Danger of its delve, overriding the kind's when given.</summary>
    public int? Danger { get; init; }

    /// <summary>Renown for being the first to find it (anyone after gets a third).</summary>
    public int Fame { get; init; } = 10;

    /// <summary>Odds in a hundred that arriving does not show it, overriding the kind's when given.</summary>
    public int? Hidden { get; init; }

    /// <summary>A unique treasure lying at its heart for whoever reaches it first.</summary>
    public ContentId? Item { get; init; }

    /// <summary>Marks a place tied to the star shards; the codex counts them.</summary>
    public bool Shard { get; init; }
}

/// <summary>What an exploration feat counts.</summary>
public enum FeatKind : byte
{
    /// <summary>Regions set foot in.</summary>
    Regions,

    /// <summary>Continents set foot on.</summary>
    Continents,

    /// <summary>Sites found.</summary>
    Sites,

    /// <summary>Landmarks found.</summary>
    Landmarks,

    /// <summary>Star-shard places found.</summary>
    Shards,

    /// <summary>Delves taken to the heart.</summary>
    Delves,

    /// <summary>Sites of one category found (named by <see cref="FeatDef.Category"/>).</summary>
    Category,

    /// <summary>Crossings of the open sea.</summary>
    Voyages,

    /// <summary>Lands of different cultures whose table one has sat at.</summary>
    Cuisines,

    /// <summary>Hidden villages of different peoples found.</summary>
    Peoples,
}

/// <summary>A deed of the wide world the journal keeps: a hundred regions walked, every continent, every shard place. Data only.</summary>
public sealed record FeatDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public required LocalizedText Text { get; init; }

    public required FeatKind Kind { get; init; }

    /// <summary>How many it takes.</summary>
    public required int Count { get; init; }

    /// <summary>For <see cref="FeatKind.Category"/>: which sites count.</summary>
    public SiteCategory? Category { get; init; }

    /// <summary>Renown on earning it.</summary>
    public int Fame { get; init; } = 5;
}

/// <summary>
/// The table and the ways of a culture's lands as a traveller meets them: dishes, customs, a greeting. Data only; the
/// client shows a line of each on arriving in a region of the culture.
/// </summary>
public sealed record CustomsDef
{
    public required ContentId Id { get; init; }

    public required ContentId Culture { get; init; }

    public IReadOnlyList<LocalizedText> Dishes { get; init; } = Array.Empty<LocalizedText>();

    public IReadOnlyList<LocalizedText> Customs { get; init; } = Array.Empty<LocalizedText>();

    public IReadOnlyList<LocalizedText> Greetings { get; init; } = Array.Empty<LocalizedText>();
}

/// <summary>Lines of landscape for one kind of ground, by season id, for the arrival card. Data only.</summary>
public sealed record LandscapeDef
{
    public required ContentId Id { get; init; }

    public required string Terrain { get; init; }

    /// <summary>Lines for any season.</summary>
    public IReadOnlyList<LocalizedText> Lines { get; init; } = Array.Empty<LocalizedText>();

    /// <summary>Lines for one season, by the calendar's season id (spring, summer, autumn, winter).</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<LocalizedText>> Seasons { get; init; } = new Dictionary<string, IReadOnlyList<LocalizedText>>();
}

/// <summary>What a chart or a guidebook shows whoever holds it: the lands of a continent, and perhaps where its sites lie.</summary>
public sealed record ItemChart
{
    /// <summary>The continent it maps.</summary>
    public required ContentId Continent { get; init; }

    /// <summary>Sites of these categories it marks as rumours; none when empty.</summary>
    public IReadOnlyList<SiteCategory> Sites { get; init; } = Array.Empty<SiteCategory>();

    /// <summary>Whether it also marks the continent's landmarks.</summary>
    public bool Landmarks { get; init; }

    /// <summary>Sold by map-sellers in the towns of its continent (and the harbours that sail there).</summary>
    public bool Sold { get; init; } = true;
}
