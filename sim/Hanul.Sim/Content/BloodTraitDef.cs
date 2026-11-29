namespace Hanul.Sim.Content;

/// <summary>How a blood trait shows in the person who carries it.</summary>
public enum BloodInheritance : byte
{
    /// <summary>One copy, from either parent, is enough for it to show.</summary>
    Dominant,

    /// <summary>It shows only with a copy from each parent; one copy is carried unseen and passed on.</summary>
    Recessive,
}

/// <summary>
/// A congenital trait (선천 특성) carried in the blood: a genius, a giant's frame, a radiant face, a long life, dragon
/// blood. Each parent passes one of their two copies; a recessive trait needs both. Two parents who both show a trait
/// may give a child its higher form, and close kin breed the taints. Data only; the campaign does the inheriting.
/// </summary>
public sealed record BloodTraitDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    /// <summary>One line for the player on what the trait does.</summary>
    public required LocalizedText Text { get; init; }

    /// <summary>Traits of a group compete: a person shows only the strongest of a group.</summary>
    public required string Group { get; init; }

    /// <summary>How good the trait is: negative for flaws, 1 for the common gift, 2 or more for its higher forms.</summary>
    public int Tier { get; init; }

    public BloodInheritance Inheritance { get; init; } = BloodInheritance.Recessive;

    /// <summary>Added to the abilities (by lowercase name) of a person who shows it, once, at birth.</summary>
    public IReadOnlyDictionary<string, int> Abilities { get; init; } = new Dictionary<string, int>();

    /// <summary>Added to the aptitudes (by lowercase name) of a person who shows it, for as long as they live.</summary>
    public IReadOnlyDictionary<string, int> Aptitudes { get; init; } = new Dictionary<string, int>();

    /// <summary>Years of life, roughly: each step makes a death in any year a quarter less (or more) likely.</summary>
    public int Lifespan { get; init; }

    /// <summary>Percent more (or fewer) children.</summary>
    public int Fertility { get; init; }

    /// <summary>Percent chance that a child of a parent showing it comes with a twin.</summary>
    public int Twins { get; init; }

    /// <summary>Percent more (or less) stress taken.</summary>
    public int Stress { get; init; }

    /// <summary>The higher form a child may show when both parents show this one.</summary>
    public ContentId? Upgrade { get; init; }

    /// <summary>Percent chance of the higher form when both parents show this one.</summary>
    public int UpgradeOdds { get; init; }

    /// <summary>Per mille of the first generation (people the campaign makes, not born) who show it.</summary>
    public int BirthOdds { get; init; }

    /// <summary>Per mille of the first generation who carry one hidden copy.</summary>
    public int CarrierOdds { get; init; }

    /// <summary>Per ten thousand of births where a fresh copy appears in the child out of nowhere.</summary>
    public int MutationOdds { get; init; }

    /// <summary>A taint of close kin: the closer the parents' blood, the likelier the child shows it.</summary>
    public bool Inbred { get; init; }

    /// <summary>A rare gift the chronicle tells of when a child is born with it.</summary>
    public bool Rare { get; init; }
}
