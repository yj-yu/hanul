using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Content;

/// <summary>Who leads a faith: nobody, the most pious of its faithful who rules no land, or whoever holds its first holy site.</summary>
public enum FaithHead : byte
{
    None,
    Spiritual,
    Temporal,
}

/// <summary>How hard a faith looks on others: one step softer or harder than the plain family rule.</summary>
public enum FaithStance : byte
{
    Pluralist,
    Orthodox,
    Zealous,
}

/// <summary>Whether a faith's rites are led by the ruler (more piety for the crown) or by a priesthood of its own (faster conversion).</summary>
public enum ClergyRule : byte
{
    Lay,
    Devoted,
}

/// <summary>What the faith thinks of pilgrimages to its holy sites.</summary>
public enum PilgrimageRule : byte
{
    Forbidden,
    Welcome,
    Duty,
}

/// <summary>A family of related faiths (신앙 계통): faiths of one family look on each other as astray rather than heathen.</summary>
public sealed record FaithFamilyDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    public int Order { get; init; }

    public string? Colour { get; init; }

    /// <summary>The family's own telling of the creation myth, a lore entry.</summary>
    public ContentId? Myth { get; init; }

    /// <summary>The family's own record of the night Heavenspire broke, a lore entry, if it keeps one.</summary>
    public ContentId? Breaking { get; init; }
}

/// <summary>A tenet (교의): realm modifiers for every court whose ruler keeps it, and how it bends holy wars, pilgrimages and fervour.</summary>
public sealed record TenetDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    public int Order { get; init; }

    public IReadOnlyList<RealmModifier> Effects { get; init; } = Array.Empty<RealmModifier>();

    /// <summary>Percent change to the piety a holy war costs.</summary>
    public int HolyWar { get; init; }

    /// <summary>Percent more piety from a pilgrimage.</summary>
    public int Pilgrimage { get; init; }

    /// <summary>Points added to the fervour the faith drifts toward.</summary>
    public int Fervor { get; init; }
}

/// <summary>A faith (신앙): its family, doctrines, tenets, virtues and sins, holy sites, and the cultures born into it.</summary>
public sealed record FaithDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    public int Order { get; init; }

    public required ContentId Family { get; init; }

    public string? Colour { get; init; }

    public required FaithHead Head { get; init; }

    /// <summary>What the head of the faith is called.</summary>
    public LocalizedText? HeadTitle { get; init; }

    public required FaithStance Stance { get; init; }

    public required ClergyRule Clergy { get; init; }

    public required PilgrimageRule Pilgrimage { get; init; }

    public required IReadOnlyList<ContentId> Tenets { get; init; }

    /// <summary>Traits the faith praises: a ruler who has them gains piety and the clergy's favour.</summary>
    public IReadOnlyList<CharacterTrait> Virtues { get; init; } = Array.Empty<CharacterTrait>();

    /// <summary>Traits the faith condemns.</summary>
    public IReadOnlyList<CharacterTrait> Sins { get; init; } = Array.Empty<CharacterTrait>();

    /// <summary>Holy sites in order; the first is the seat of a temporal head.</summary>
    public required IReadOnlyList<ContentId> HolySites { get; init; }

    /// <summary>Shrines where traveling heroes can perform a rite as guests of another tradition.</summary>
    public IReadOnlyList<ContentId> GuestShrines { get; init; } = Array.Empty<ContentId>();

    public IReadOnlyList<ContentId> StartCultures { get; init; } = Array.Empty<ContentId>();

    /// <summary>The faith this one broke from as a heresy, or null.</summary>
    public ContentId? HeresyOf { get; init; }

    /// <summary>Kept in hiding: its followers at a court of another faith carry it as a secret.</summary>
    public bool Secret { get; init; }
}
