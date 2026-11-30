namespace Hanul.Sim.Content;

/// <summary>What a lifestyle perk does.</summary>
public enum PerkEffectKind : byte
{
    /// <summary>Raises one ability once, when the perk is won.</summary>
    Ability,

    /// <summary>Adds to one of the realm's numbers while the bearer rules.</summary>
    Realm,

    /// <summary>Lifts this much stress every month.</summary>
    Calm,

    /// <summary>Adds this much renown every month.</summary>
    Renown,

    /// <summary>Makes the bearer this much more feared, once.</summary>
    Dread,
}

/// <summary>One effect of a perk.</summary>
public sealed record PerkEffect
{
    public required PerkEffectKind Kind { get; init; }

    public int Amount { get; init; }

    /// <summary>For <see cref="PerkEffectKind.Ability"/>: valour, wisdom, command, governance or charm.</summary>
    public string? Ability { get; init; }

    /// <summary>For <see cref="PerkEffectKind.Realm"/>: the realm number.</summary>
    public RealmStat? Stat { get; init; }
}

/// <summary>A step along a lifestyle, won with experience.</summary>
public sealed record PerkDef
{
    public required string Key { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    public IReadOnlyList<PerkEffect> Effects { get; init; } = Array.Empty<PerkEffect>();
}

/// <summary>
/// A path a grown person walks for years (Crusader Kings' lifestyles, with paths of this world such as the mystic's):
/// experience comes with the days, more for the able, and each step unlocks the next perk in order.
/// </summary>
public sealed record LifestyleDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    public int Order { get; init; }

    /// <summary>The ability that speeds the path (valour, wisdom, command, governance or charm).</summary>
    public required string Ability { get; init; }

    /// <summary>How the person's facets draw them to the path, per 50 points.</summary>
    public IReadOnlyList<AmbitionLean> Leans { get; init; } = Array.Empty<AmbitionLean>();

    public required IReadOnlyList<PerkDef> Perks { get; init; }
}
