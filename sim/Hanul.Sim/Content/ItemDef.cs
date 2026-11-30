namespace Hanul.Sim.Content;

/// <summary>Where an item is carried. A person equips at most one of each; a treasure is kept in the house, not worn.</summary>
public enum ItemSlot : byte
{
    Weapon,
    Armour,
    Mount,
    Trinket,
    Treasure,
}

/// <summary>
/// A kind of item people own: a blade, a coat of mail, a horse, a talisman or a treasure of a house. Data only; the
/// campaign forges instances, moves them by loot, gift and inheritance, and lets the equipped ones shape a general's
/// battle numbers and a person's abilities.
/// </summary>
public sealed record ItemDef
{
    public const int MinTier = 1;
    public const int MaxTier = 4;

    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    public required ItemSlot Slot { get; init; }

    /// <summary>1 범품 (plain ware), 2 명품 (fine work), 3 보물 (treasure), 4 신기 (a legend).</summary>
    public int Tier { get; init; } = MinTier;

    /// <summary>Culture whose smiths and vaults produce it; null for wares found anywhere.</summary>
    public ContentId? Culture { get; init; }

    /// <summary>Ability shifts (by lowercase ability name) while equipped.</summary>
    public IReadOnlyDictionary<string, int> Abilities { get; init; } = new Dictionary<string, int>();

    /// <summary>Percent of the general's archetype hp added while equipped.</summary>
    public int HpPercent { get; init; }

    /// <summary>Percent of the general's archetype attack added while equipped.</summary>
    public int AttackPercent { get; init; }

    /// <summary>Flat defense added while equipped.</summary>
    public int Defense { get; init; }

    /// <summary>Percent added to the general's speed while equipped.</summary>
    public int SpeedPercent { get; init; }

    /// <summary>Prestige the holder's house gains each year while the item is held.</summary>
    public int Prestige { get; init; }

    /// <summary>Worth in silver: the measure of a gift and of a ransom.</summary>
    public int Value { get; init; } = 10;

    /// <summary>Only one may ever exist in a world: the named legends.</summary>
    public bool Unique { get; init; }

    /// <summary>Made only to order by an artisan (see <see cref="CraftDef"/>), never drawn as loot or found in a vault.</summary>
    public bool Crafted { get; init; }

    /// <summary>For a chart or guidebook: the lands and sites it shows whoever holds it; such items are bought, found in delves and never drawn as loot.</summary>
    public ItemChart? Chart { get; init; }

    /// <summary>The set the item belongs to, whose bonuses come with enough of its pieces worn; null for none.</summary>
    public ContentId? Set { get; init; }
}
