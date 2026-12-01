namespace Hanul.Sim.Content;

/// <summary>What a market commodity is for; needs and modifiers can name a whole kind instead of one commodity.</summary>
public enum CommodityKind
{
    /// <summary>Grain: the meal everyone must have.</summary>
    Staple,

    /// <summary>Fish, meat and salt that fill out the table.</summary>
    Food,

    Drink,
    Cloth,

    /// <summary>Half-made stuff that only workshops use: raw cotton, cocoons, ore, herbs.</summary>
    Raw,

    /// <summary>Timber, stone and iron.</summary>
    Material,

    Tool,
    Luxury,
    Learning,
    Faith,
    Remedy,
    Arms,
}

/// <summary>
/// A good bought and sold at town markets (쌀, 소금, 비단…), loaded from <c>content/&lt;pack&gt;/commodities/</c>.
/// Prices are in 푼, a hundredth of a silver, per unit.
/// </summary>
public sealed record CommodityDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    public required CommodityKind Kind { get; init; }

    /// <summary>1 (common) and up; for the screens and the steward's taste.</summary>
    public int Tier { get; init; } = 1;

    /// <summary>The price in 푼 a unit when the market holds as much as it wants.</summary>
    public required int Price { get; init; }

    /// <summary>Per mille of the stock lost a day.</summary>
    public int Spoil { get; init; }

    /// <summary>The world good (strategic resource) this commodity is the market face of, if any.</summary>
    public ContentId? Good { get; init; }

    /// <summary>Units a thousand soldiers quartered in the town buy of it a day.</summary>
    public int Army { get; init; }

    /// <summary>Manor wares that are this commodity: manors in the region sell onto and buy from the town's market.</summary>
    public IReadOnlyList<ContentId> Wares { get; init; } = Array.Empty<ContentId>();

    /// <summary>Whether a manor can dispatch this commodity to a neighbouring town through its market.</summary>
    public bool ManorConsignment { get; init; }

    /// <summary>Percent more (or less) the town wants of it in a season, by season id: firewood in winter, salt for the autumn pickling.</summary>
    public IReadOnlyDictionary<string, int> Seasons { get; init; } = new Dictionary<string, int>();

    /// <summary>Percent more (or less) the town wants of it with an enemy at the gates; half that with one nearby.</summary>
    public int War { get; init; }

    /// <summary>Percent more (or less) the town wants of it while its land suffers a hard time (drought, famine, plague).</summary>
    public int Hard { get; init; }

    /// <summary>Percent more (or less) the town wants of it as a holy site of a faith; twice that with pilgrims on the road to it.</summary>
    public int Holy { get; init; }
}

/// <summary>How much a need matters: going without the basic ones starves people, the others only sour them.</summary>
public enum NeedLevel
{
    Basic,
    Comfort,
    Luxury,
}

/// <summary>What a thousand people of a class use a day: one commodity, or any commodities of a kind.</summary>
public sealed record ClassNeed
{
    public ContentId? Commodity { get; init; }

    public CommodityKind? Kind { get; init; }

    public required int Amount { get; init; }

    public NeedLevel Level { get; init; } = NeedLevel.Basic;
}

/// <summary>A stratum of townsfolk (농민, 장인, 상인, 선비…): what they need, where they work and who they become.</summary>
public sealed record ClassDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    /// <summary>Standing from the bottom (0); screens list classes by it.</summary>
    public int Rank { get; init; }

    /// <summary>Per mille of a new town's people who belong to the class.</summary>
    public int Share { get; init; }

    /// <summary>The class lives on its means and is never counted as out of work.</summary>
    public bool Idle { get; init; }

    /// <summary>The class carries trade: its numbers set how much merchants can move on a town's roads.</summary>
    public bool Trades { get; init; }

    /// <summary>The class hires out to the town's building works: its numbers set how fast they go.</summary>
    public bool Builds { get; init; }

    /// <summary>The class those who prosper here rise into.</summary>
    public ContentId? RisesTo { get; init; }

    public IReadOnlyList<ClassNeed> Needs { get; init; } = Array.Empty<ClassNeed>();
}

/// <summary>What a city modifier changes; values are per level of a workshop, or at ability 100 for an office.</summary>
public enum CityStat
{
    /// <summary>Percent added to what workshops make (filtered by class or commodity kind).</summary>
    Output,

    /// <summary>Points added to the contentment a class settles toward.</summary>
    Approval,

    /// <summary>Per mille a year added to how fast people are born.</summary>
    Growth,

    /// <summary>Homes for this many people of the class.</summary>
    Housing,

    /// <summary>Units a day merchants can carry along each of the town's trade roads.</summary>
    Trade,

    /// <summary>Percent added to the stock the market wants to hold (filtered by kind).</summary>
    Storage,

    /// <summary>Percent added to how fast stock spoils (negative keeps it).</summary>
    Spoil,

    /// <summary>Percent added to every tax collected.</summary>
    Tax,

    /// <summary>Percent added to the upkeep of the workshops.</summary>
    Upkeep,

    /// <summary>Points the town adds to its region's order.</summary>
    Order,

    /// <summary>Percent added to how fast the prosperous rise into the next class.</summary>
    Promotion,

    /// <summary>Points of percent of the taxes that clerks skim.</summary>
    Corruption,

    /// <summary>Percent cut from the cost and time of works.</summary>
    Build,

    /// <summary>Percent added to how much grain the merchant houses buy up and hold back in a lean year; -100 forbids it.</summary>
    Speculation,

    /// <summary>Percent added to the pirates' chance on the town's sea roads (sea patrols cut it).</summary>
    Piracy,
}

/// <summary>One number a district, workshop, office, policy or guild adds to a town, optionally only for one class or commodity kind.</summary>
public sealed record CityModifier
{
    public required CityStat Stat { get; init; }

    public required int Value { get; init; }

    public ContentId? Class { get; init; }

    public CommodityKind? Kind { get; init; }
}

/// <summary>An amount of one commodity in a workshop's daily inputs or outputs.</summary>
public sealed record CommodityAmount
{
    public required ContentId Commodity { get; init; }

    public required int Amount { get; init; }
}

/// <summary>People of one class a district houses.</summary>
public sealed record ClassHousing
{
    public required ContentId Class { get; init; }

    public required int People { get; init; }
}

/// <summary>A quarter of a town (들녘, 장인방, 시전, 포구…): its workshop places and the homes it holds.</summary>
public sealed record DistrictDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    /// <summary>Workshops the district holds.</summary>
    public required int Slots { get; init; }

    public IReadOnlyList<ClassHousing> Housing { get; init; } = Array.Empty<ClassHousing>();

    /// <summary>Lowest town tier (rank) that may lay it out.</summary>
    public int Tier { get; init; }

    /// <summary>Silver from the town's coffer.</summary>
    public required int Cost { get; init; }

    public required int Days { get; init; }

    /// <summary>Every town is founded with one.</summary>
    public bool Start { get; init; }

    public bool Port { get; init; }

    /// <summary>Only on these grounds; empty for any.</summary>
    public IReadOnlyList<Terrain> Terrain { get; init; } = Array.Empty<Terrain>();

    public IReadOnlyList<CityModifier> Effects { get; init; } = Array.Empty<CityModifier>();

    /// <summary>Timber, stone and iron the work uses up in all, drawn from the market as it goes.</summary>
    public IReadOnlyList<CommodityAmount> Materials { get; init; } = Array.Empty<CommodityAmount>();

    /// <summary>Hands of the building class the work wants at full pace.</summary>
    public int Labour { get; init; }
}

/// <summary>
/// A workshop or institution in a district (논, 대장간, 객주집, 서원…): the class that works it, what it turns into what
/// each day at full work, and what it adds to the town. Every level adds the same again; levels may go on without end.
/// </summary>
public sealed record WorkshopDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    public required ContentId District { get; init; }

    public required ContentId Class { get; init; }

    /// <summary>Workers each level employs.</summary>
    public required int Workers { get; init; }

    public IReadOnlyList<CommodityAmount> Inputs { get; init; } = Array.Empty<CommodityAmount>();

    public IReadOnlyList<CommodityAmount> Outputs { get; init; } = Array.Empty<CommodityAmount>();

    /// <summary>Silver for the first level; each further level costs half as much again as the one before it in a straight line.</summary>
    public required int Cost { get; init; }

    public required int Days { get; init; }

    /// <summary>푼 a day each level costs to keep.</summary>
    public int Upkeep { get; init; }

    /// <summary>0 for no limit.</summary>
    public int MaxLevel { get; init; }

    public int Tier { get; init; }

    /// <summary>A new town may already have one where it fits.</summary>
    public bool Seed { get; init; }

    /// <summary>Only where the region yields one of these world goods; empty for anywhere.</summary>
    public IReadOnlyList<ContentId> Goods { get; init; } = Array.Empty<ContentId>();

    public IReadOnlyList<Terrain> Terrain { get; init; } = Array.Empty<Terrain>();

    public bool Port { get; init; }

    public IReadOnlyList<CityModifier> Effects { get; init; } = Array.Empty<CityModifier>();

    /// <summary>Timber, stone and iron the work uses up in all, drawn from the market as it goes.</summary>
    public IReadOnlyList<CommodityAmount> Materials { get; init; } = Array.Empty<CommodityAmount>();

    /// <summary>Hands of the building class the work wants at full pace.</summary>
    public int Labour { get; init; }
}

/// <summary>A seat at the town office (이방, 호방, 예방…): the ability it calls for and what a holder of ability 100 brings.</summary>
public sealed record OfficeDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    /// <summary>"valour", "wisdom", "command", "governance" or "charm".</summary>
    public required string Ability { get; init; }

    public int Tier { get; init; }

    /// <summary>푼 a day paid to the holder from the town's coffer.</summary>
    public int Salary { get; init; }

    public IReadOnlyList<CityModifier> Effects { get; init; } = Array.Empty<CityModifier>();
}

/// <summary>Contentment a policy or tax gives one class, or every class when none is named.</summary>
public sealed record ClassApproval
{
    public ContentId? Class { get; init; }

    public required int Value { get; init; }
}

/// <summary>The circumstances in which an automatic steward may use a policy during a shortage.</summary>
public enum FoodCrisisResponse : byte
{
    None,
    ReleaseHoard,
    OpenImports,
    PreserveStores,
}

/// <summary>A standing order for a town (진휼, 금난전권, 향약…); one policy of each group at a time.</summary>
public sealed record PolicyDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    public required string Group { get; init; }

    public int Tier { get; init; }

    /// <summary>푼 a day from the coffer while it holds.</summary>
    public int Upkeep { get; init; }

    public bool Port { get; init; }

    public IReadOnlyList<CityModifier> Effects { get; init; } = Array.Empty<CityModifier>();

    public FoodCrisisResponse FoodCrisis { get; init; }
    public IReadOnlyList<ClassApproval> Approval { get; init; } = Array.Empty<ClassApproval>();
}

/// <summary>
/// A guild (객주, 보부상, 두레…) that forms by itself where a class is many and its workshops stand, grows in influence,
/// wants a policy, and may be chartered for more or put down.
/// </summary>
public sealed record GuildDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    public required ContentId Class { get; init; }

    public IReadOnlyList<ContentId> Workshops { get; init; } = Array.Empty<ContentId>();

    /// <summary>People of the class the town needs before the guild forms.</summary>
    public required int People { get; init; }

    /// <summary>Levels of its workshops together the town needs before the guild forms.</summary>
    public required int Levels { get; init; }

    public IReadOnlyList<CityModifier> Effects { get; init; } = Array.Empty<CityModifier>();

    /// <summary>What it adds besides once chartered.</summary>
    public IReadOnlyList<CityModifier> Charter { get; init; } = Array.Empty<CityModifier>();

    public ContentId? Wants { get; init; }
}

/// <summary>What a tax is laid on.</summary>
public enum TaxBase
{
    /// <summary>Per mille of the worth of what a class's workers made.</summary>
    Output,

    /// <summary>푼 per thousand people a day (of one class, or everyone).</summary>
    Head,

    /// <summary>Per mille of the worth of goods carried in and out.</summary>
    Trade,

    /// <summary>Per mille of the worth of one commodity as it is used up.</summary>
    Sales,
}

/// <summary>A step on a tax's scale: the rate and the contentment it costs.</summary>
public sealed record TaxLevelDef
{
    public required int Rate { get; init; }

    public int Approval { get; init; }
}

/// <summary>A town tax (전세, 호포, 상세…): what it is laid on and the scale the governor picks from.</summary>
public sealed record TaxDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    public required TaxBase Base { get; init; }

    public ContentId? Class { get; init; }

    public ContentId? Commodity { get; init; }

    public required IReadOnlyList<TaxLevelDef> Levels { get; init; }

    public int Default { get; init; }

    /// <summary>The class whose contentment the level moves; everyone when null.</summary>
    public ContentId? ApprovalClass { get; init; }
}

/// <summary>A town tier (마을, 촌, 읍, 현…): the people it takes and the districts it may hold. Past the last, tiers go on by rule.</summary>
public sealed record CityTierDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public required int Rank { get; init; }

    public required int Population { get; init; }

    public required int Districts { get; init; }
}

/// <summary>
/// A famous make (명품), loaded from <c>content/&lt;pack&gt;/specialties/</c>: a town whose workshop stands at the levels,
/// on the listed land or with one of the listed goods, makes more of the commodity and sells it dear in other towns.
/// </summary>
public sealed record SpecialtyDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    public required ContentId Commodity { get; init; }

    public required ContentId Workshop { get; init; }

    /// <summary>Levels of the workshop the town must hold in all.</summary>
    public required int Levels { get; init; }

    /// <summary>The land it needs, any of them; none means any land.</summary>
    public IReadOnlyList<Terrain> Terrain { get; init; } = Array.Empty<Terrain>();

    /// <summary>Region goods it needs, any of them; none means none needed.</summary>
    public IReadOnlyList<ContentId> Goods { get; init; } = Array.Empty<ContentId>();

    /// <summary>Percent added to what the town makes of the commodity.</summary>
    public int Output { get; init; }

    /// <summary>Percent over the market price it fetches in other towns.</summary>
    public int Premium { get; init; }
}

/// <summary>
/// A market shock (장터 파동), loaded from <c>content/&lt;pack&gt;/shocks/</c>: now and then one strikes a town, losing or
/// bringing a share of one commodity's (or one kind's) stock at once and raising what the town wants of it for some days.
/// </summary>
public sealed record ShockDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    public ContentId? Commodity { get; init; }

    public CommodityKind? Kind { get; init; }

    /// <summary>Percent of the stock lost (negative) or found (positive) when it strikes.</summary>
    public int Stock { get; init; }

    /// <summary>Percent added to what the town wants of it while it lasts.</summary>
    public int Demand { get; init; }

    public required int Days { get; init; }

    /// <summary>How likely it is to be the one that strikes, against the others.</summary>
    public required int Weight { get; init; }

    /// <summary>Only in towns with a harbour.</summary>
    public bool Port { get; init; }
}
