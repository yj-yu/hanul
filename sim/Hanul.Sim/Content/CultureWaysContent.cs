namespace Hanul.Sim.Content;

/// <summary>The pillar a tradition stands on, which groups the traditions on the culture screen and steers the AI.</summary>
public enum TraditionPillar : byte
{
    Martial,
    Land,
    Court,
    Sea,
    Craft,
    Spirit,
    Roam,
}

/// <summary>An age (문화 시대) a court grows into once it has learned enough doctrines; each opens more tradition slots.</summary>
public sealed record AgeDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    public int Order { get; init; }

    /// <summary>Doctrines a court must know to reach the age.</summary>
    public int Doctrines { get; init; }

    /// <summary>Traditions a court of this age may keep.</summary>
    public int Slots { get; init; }
}

/// <summary>A tradition (전통) a culture keeps: realm modifiers for every court that keeps it, adopted with the ruler's renown.</summary>
public sealed record TraditionDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    public int Order { get; init; }

    public required TraditionPillar Pillar { get; init; }

    /// <summary>Renown the ruler spends to adopt it.</summary>
    public int Cost { get; init; }

    public IReadOnlyList<RealmModifier> Effects { get; init; } = Array.Empty<RealmModifier>();

    /// <summary>Ground the court must hold <see cref="NeedsCount"/> regions of before it may adopt the tradition.</summary>
    public Terrain? NeedsTerrain { get; init; }

    public int NeedsCount { get; init; }

    /// <summary>The age (0 the first) the court must have reached.</summary>
    public int NeedsAge { get; init; }

    /// <summary>Cultures whose courts keep the tradition from the start.</summary>
    public IReadOnlyList<ContentId> StartCultures { get; init; } = Array.Empty<ContentId>();
}
