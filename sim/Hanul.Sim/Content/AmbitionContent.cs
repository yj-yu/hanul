namespace Hanul.Sim.Content;

/// <summary>What a ruler's ambition asks for; the world measures it from the day it is vowed.</summary>
public enum AmbitionKind : byte
{
    /// <summary>Hold more regions than on the day of the vow (by <see cref="AmbitionDef.Amount"/>).</summary>
    Conquest,

    /// <summary>See the most hated rival court lose a region (or its ruler).</summary>
    Vengeance,

    /// <summary>Fill the treasury by the amount.</summary>
    Wealth,

    /// <summary>Bring the realm's average order up to the amount.</summary>
    Order,

    /// <summary>Raise the house's prestige by the amount.</summary>
    Glory,

    /// <summary>Learn more doctrines than on the day of the vow (by the amount).</summary>
    Learning,

    /// <summary>Have more living children than on the day of the vow (by the amount).</summary>
    Dynasty,

    /// <summary>Have every estate of the realm at least this content.</summary>
    Harmony,
}

/// <summary>How a facet of the ruler's nature draws them to an ambition: weight per 50 points.</summary>
public sealed record AmbitionLean
{
    public required Facet Facet { get; init; }

    public required int Weight { get; init; }
}

/// <summary>
/// A long goal a ruler vows (CK3's ambitions, Bannerlord's lords' plans): chosen by their nature, pursued by the AI,
/// told to the world when vowed, kept or broken, and rewarded or punished when its days run out.
/// </summary>
public sealed record AmbitionDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    /// <summary>What the ruler swears, with {ruler} and {target} (the rival court) standing for names.</summary>
    public required LocalizedText Vow { get; init; }

    public required AmbitionKind Kind { get; init; }

    /// <summary>How much the kind asks for (regions, silver, order, prestige, doctrines, children or approval).</summary>
    public int Amount { get; init; } = 1;

    /// <summary>Days the ruler gives themselves.</summary>
    public int Days { get; init; } = 960;

    public int Weight { get; init; } = 4;

    public IReadOnlyList<AmbitionLean> Leans { get; init; } = Array.Empty<AmbitionLean>();

    /// <summary>The ambition is only vowed by a ruler holding at least this many regions.</summary>
    public int MinRegions { get; init; }

    public int Prestige { get; init; }

    public int Fame { get; init; }

    public int Authority { get; init; }

    /// <summary>Stress lifted when kept (and laid on, at half, when it fails).</summary>
    public int Stress { get; init; } = 20;
}
