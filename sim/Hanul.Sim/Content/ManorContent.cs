namespace Hanul.Sim.Content;

/// <summary>What a manor ware is for: worked further, eaten, drunk, built with, or carried to war.</summary>
public enum WareKind
{
    /// <summary>A crop or a half-made thing that feeds another workshop (grain, flour).</summary>
    Raw,

    /// <summary>Eaten by the people; each kind on the table makes them happier.</summary>
    Food,

    /// <summary>Poured at the tavern.</summary>
    Drink,

    /// <summary>Building stuff and smelted metal: timber, stone, ore, iron.</summary>
    Material,

    /// <summary>Weapons and armour a commoner takes up when enlisted.</summary>
    Arms,
}

/// <summary>Which store of a manor holds a ware: the granary, the storehouse or the armoury.</summary>
public enum WareStore
{
    Food,
    Goods,
    Arms,
}

/// <summary>
/// A thing a manor makes, keeps and spends: grain and the cakes made of it, timber and stone, ore and iron, the
/// weapons its soldiers carry. Data only; the manor keeps the counts.
/// </summary>
public sealed record WareDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    public required WareKind Kind { get; init; }

    /// <summary>Silver one unit fetches at a market; buying costs twice as much.</summary>
    public required int Value { get; init; }

    /// <summary>For weapons, the unit role a soldier who carries it fights in ("spear", "archer", "infantry").</summary>
    public string? Arms { get; init; }

    public WareStore Store => Kind switch
    {
        WareKind.Food or WareKind.Drink or WareKind.Raw => WareStore.Food,
        WareKind.Arms => WareStore.Arms,
        _ => WareStore.Goods,
    };
}

/// <summary>An amount of one ware, in a cost or a recipe.</summary>
public sealed record WareAmount
{
    public required ContentId Ware { get; init; }

    public required int Amount { get; init; }
}

/// <summary>What a workshop turns into what, once every <see cref="Days"/> days of full work.</summary>
public sealed record EstateRecipe
{
    public int Days { get; init; } = 1;

    public IReadOnlyList<WareAmount> Inputs { get; init; } = Array.Empty<WareAmount>();

    public IReadOnlyList<WareAmount> Outputs { get; init; } = Array.Empty<WareAmount>();
}

/// <summary>The broad kind of an estate building, for the build menu and the steward.</summary>
public enum EstateCategory
{
    Hall,
    Housing,
    Storage,
    Food,
    Industry,
    Military,
    Civic,
    Defense,
}

/// <summary>The part a defensive piece plays in the manor's ring.</summary>
public enum EstateDefense
{
    None,
    Wall,
    Gate,
    Tower,
}

/// <summary>
/// A building of a manor (장원): placed on the manor's grid, staffed by its commoners, turning wares into wares, housing
/// people, lifting their mood, or closing the ring of walls that defends them. Data only; the manor keeps what stands.
/// </summary>
public sealed record EstateDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    public required EstateCategory Category { get; init; }

    /// <summary>Width and height in grid tiles.</summary>
    public required IReadOnlyList<int> Size { get; init; }

    public int Silver { get; init; }

    public IReadOnlyList<WareAmount> Wares { get; init; } = Array.Empty<WareAmount>();

    /// <summary>Days of building before it stands.</summary>
    public required int Days { get; init; }

    /// <summary>Commoners who can work here at once.</summary>
    public int Workers { get; init; }

    public EstateRecipe? Recipe { get; init; }

    /// <summary>The harvest of the season scales the work (fields and orchards).</summary>
    public bool Seasonal { get; init; }

    /// <summary>Region grounds where the work goes a quarter faster.</summary>
    public IReadOnlyList<Terrain> TerrainBonus { get; init; } = Array.Empty<Terrain>();

    /// <summary>Region grounds where it may be built at all, when any are listed.</summary>
    public IReadOnlyList<Terrain> Needs { get; init; } = Array.Empty<Terrain>();

    /// <summary>A harbour allows it too, whatever the ground.</summary>
    public bool Port { get; init; }

    /// <summary>Only one may stand in a manor.</summary>
    public bool Unique { get; init; }

    public int MinDevelopment { get; init; }

    public int Housing { get; init; }

    public int StoreFood { get; init; }

    public int StoreGoods { get; init; }

    public int StoreArms { get; init; }

    /// <summary>Mood it adds while it stands (shrines, gardens, wells).</summary>
    public int Happiness { get; init; }

    /// <summary>Mood it adds on a day its recipe was supplied (the tavern's wine), for up to <see cref="Serves"/> people.</summary>
    public int Mood { get; init; }

    public int Serves { get; init; }

    /// <summary>Soldiers it quarters.</summary>
    public int Garrison { get; init; }

    /// <summary>Soldiers quartered here grow stronger by drill.</summary>
    public bool Drill { get; init; }

    /// <summary>Wares may be bought and sold while it is staffed.</summary>
    public bool Market { get; init; }

    /// <summary>The young grow wiser while it is staffed.</summary>
    public bool School { get; init; }

    /// <summary>Fewer die of sickness and old age while it is staffed.</summary>
    public bool Herbs { get; init; }

    public EstateDefense Defense { get; init; }

    /// <summary>For walls and towers, how strong a piece is (1 timber, 2 stone); for gates, the gate's strength in percent of a town gate.</summary>
    public int Strength { get; init; }

    /// <summary>Built of stone.</summary>
    public bool Stone { get; init; }

    /// <summary>The steward's order of interest (lower first); 0 when the steward never raises it by itself.</summary>
    public int Steward { get; init; }

    /// <summary>Name of the painted piece in the client's manor sheet.</summary>
    public string? Art { get; init; }

    /// <summary>What it is glad or sorry to stand near (어울림): a category or another estate building.</summary>
    public IReadOnlyList<HarmonyRule> Harmony { get; init; } = Array.Empty<HarmonyRule>();

    public int Width => Size.Count > 0 ? Size[0] : 1;

    public int Height => Size.Count > 1 ? Size[1] : 1;
}
