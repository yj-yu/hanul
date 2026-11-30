namespace Hanul.Sim.Content;

/// <summary>
/// A pattern a patron can commission from an artisan (공방 도안): which item it makes, the silver and days it takes,
/// and the ability of the artisan that decides how fine the work turns out.
/// </summary>
public sealed record CraftDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    /// <summary>The crafted item kind it makes (an item marked <c>crafted</c>).</summary>
    public required ContentId Item { get; init; }

    /// <summary>Silver of a plain commission; generous and lavish funding pay two and three times as much.</summary>
    public int Silver { get; init; } = 100;

    /// <summary>Days from the order to the finished work.</summary>
    public int Days { get; init; } = 20;

    /// <summary>The artisan's ability that shapes the work: valour, wisdom, command, governance or charm.</summary>
    public string Ability { get; init; } = "wisdom";
}

/// <summary>When an artifact may earn a title (명호).</summary>
public enum RelicTitleWhen : byte
{
    /// <summary>Its fame rose after battles won with it: {region} is the field of its last victory.</summary>
    Victory,

    /// <summary>It was commissioned: {maker} is the artisan.</summary>
    Crafted,

    /// <summary>It has passed down a house: {house} is the house.</summary>
    Heirloom,

    /// <summary>Its fame rose with its holder's: {holder} is the holder.</summary>
    Renown,
}

/// <summary>
/// A title an artifact earns as its fame rises: "Breaker of {region}", "{maker}'s Last Work". The holder's deeds decide
/// which kind fits; the words name the place, maker, house or holder of that moment.
/// </summary>
public sealed record RelicTitleDef
{
    public required ContentId Id { get; init; }

    /// <summary>The title with {region}, {maker}, {house} or {holder} standing for the name the kind calls for.</summary>
    public required LocalizedText Names { get; init; }

    public RelicTitleWhen When { get; init; }

    /// <summary>Slots it fits; empty for any.</summary>
    public IReadOnlyList<ItemSlot> Slots { get; init; } = Array.Empty<ItemSlot>();
}
