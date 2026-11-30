using Hanul.Sim.Numerics;

namespace Hanul.Sim.Content;

/// <summary>The sim's vocabulary of battle sorcery; a unit's spell names one and brings its own numbers.</summary>
public enum SpellKind : byte
{
    /// <summary>A ball of fire bursts on a spot after a long wind-up: everyone there burns, friend or foe, and dry ground catches.</summary>
    Fire,

    /// <summary>A bolt from the sky after a short wind-up: enemies on the spot take damage no armour stops and are thrown into disorder.</summary>
    Thunder,

    /// <summary>A shield of light over a friendly squad: blows and shots against it land a third weaker while it lasts.</summary>
    Ward,

    /// <summary>A healing rite over a friendly squad: its wounded mend and it takes heart.</summary>
    Mend,

    /// <summary>A shriek of dread over enemy squads: they lose heart; monsters do not listen.</summary>
    Dread,
}

/// <summary>
/// The spell a squad of sorcerers casts in battle. The squad casts on its own whenever the spell is ready and a fitting
/// target stands in reach, or where its commander points; every cast is marked on the ground for its wind-up first, so
/// the other side can see it coming and step out.
/// </summary>
public sealed record UnitSpell
{
    public required SpellKind Kind { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    /// <summary>Tiles from the squad to the spot it casts on.</summary>
    public required Fix64 Range { get; init; }

    /// <summary>Tiles around the spot the spell reaches.</summary>
    public required Fix64 Radius { get; init; }

    /// <summary>Damage, healing or morale moved, depending on the kind; a thinned squad casts weaker.</summary>
    public required int Power { get; init; }

    /// <summary>Seconds before the squad can cast again.</summary>
    public required int Cooldown { get; init; }

    /// <summary>Battle ticks between the cast and its landing, while the spot is marked.</summary>
    public int Windup { get; init; } = 20;

    /// <summary>Seconds a lasting effect holds (a ward, a bolt's disorder).</summary>
    public int Duration { get; init; }
}
