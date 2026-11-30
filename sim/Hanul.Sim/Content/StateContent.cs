using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Content;

/// <summary>One task a council minister may take up; its effects hold for the whole realm, scaled by the minister's skill.</summary>
public sealed record DutyDef
{
    public required string Key { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    /// <summary>Worth their face value with a minister of 50 in the seat's ability, twice that at 100.</summary>
    public IReadOnlyList<RealmModifier> Effects { get; init; } = Array.Empty<RealmModifier>();
}

/// <summary>A seat of a court's council (조정): the ability its minister works by and the duties they may take up.</summary>
public sealed record SeatDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    /// <summary>Where the seat sits on the council screen.</summary>
    public int Order { get; init; }

    public required Ability Ability { get; init; }

    public required IReadOnlyList<DutyDef> Duties { get; init; }
}

/// <summary>A ladder of laws (국법) of which a court keeps exactly one rung in force: land, service, trade, crown...</summary>
public sealed record LawGroupDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    public int Order { get; init; }
}

/// <summary>One rung of a law group: what it does while in force, what reforming to it costs, and who welcomes or resents it.</summary>
public sealed record LawDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    public required ContentId Group { get; init; }

    /// <summary>Rung of the ladder from 0; a court moves one rung at a time.</summary>
    public required int Level { get; init; }

    /// <summary>Authority the reform takes.</summary>
    public required int Cost { get; init; }

    /// <summary>Days the reform takes before the law stands.</summary>
    public required int Days { get; init; }

    public IReadOnlyList<RealmModifier> Effects { get; init; } = Array.Empty<RealmModifier>();

    /// <summary>Doctrine the court must know before it may reform toward this law.</summary>
    public ContentId? Doctrine { get; init; }

    /// <summary>The law every court starts with unless its culture names another.</summary>
    public bool Default { get; init; }

    /// <summary>Cultures whose courts start with this law in place of the default.</summary>
    public IReadOnlyList<ContentId> StartCultures { get; init; } = Array.Empty<ContentId>();

    /// <summary>How each estate's approval leans while the law is in force.</summary>
    public IReadOnlyList<BlocShift> Blocs { get; init; } = Array.Empty<BlocShift>();

    /// <summary>Traits of ministers who speak for the law.</summary>
    public IReadOnlyList<CharacterTrait> Favoured { get; init; } = Array.Empty<CharacterTrait>();

    /// <summary>Traits of ministers who speak against it.</summary>
    public IReadOnlyList<CharacterTrait> Opposed { get; init; } = Array.Empty<CharacterTrait>();
}

/// <summary>An estate of the realm (신분 세력): its approval drifts toward what the laws, taxes, wars and council give it, and pays or costs the court.</summary>
public sealed record BlocDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    public int Order { get; init; }

    /// <summary>Approval with no law, tax or war leaning on it.</summary>
    public int Base { get; init; } = 50;

    /// <summary>Ministers with any of these traits speak for the estate at court.</summary>
    public IReadOnlyList<CharacterTrait> Traits { get; init; } = Array.Empty<CharacterTrait>();

    public int TaxLow { get; init; }

    public int TaxHigh { get; init; }

    /// <summary>Approval while the court is at war.</summary>
    public int War { get; init; }

    /// <summary>Approval per ten points the realm's cheapest grain stands over a fair price; negative for those who buy their bread.</summary>
    public int Bread { get; init; }

    /// <summary>Approval per hundred silver the crown owes the merchant houses.</summary>
    public int Debt { get; init; }

    /// <summary>What the estate gives while its approval is high.</summary>
    public IReadOnlyList<RealmModifier> Pleased { get; init; } = Array.Empty<RealmModifier>();

    /// <summary>What it costs while its approval is low.</summary>
    public IReadOnlyList<RealmModifier> Angry { get; init; } = Array.Empty<RealmModifier>();

    /// <summary>Approval per piety level of the ruler above the first; an estate that cares also minds the crown's faith itself.</summary>
    public int Piety { get; init; }

    /// <summary>Approval per renown level of the ruler above the first.</summary>
    public int Renown { get; init; }

    /// <summary>What the estate likes in a ruler's nature: approval by value per 50 points of the ruler's facet.</summary>
    public IReadOnlyList<FacetValue> Facets { get; init; } = Array.Empty<FacetValue>();
}
