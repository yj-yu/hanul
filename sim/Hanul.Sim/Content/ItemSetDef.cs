namespace Hanul.Sim.Content;

/// <summary>What a set adds once its bearer wears at least <see cref="Count"/> of its pieces.</summary>
public sealed record ItemSetBonus
{
    public required int Count { get; init; }

    /// <summary>Ability shifts (by lowercase ability name).</summary>
    public IReadOnlyDictionary<string, int> Abilities { get; init; } = new Dictionary<string, int>();

    public int HpPercent { get; init; }

    public int AttackPercent { get; init; }

    public int Defense { get; init; }

    public int SpeedPercent { get; init; }
}

/// <summary>
/// A set of items made to be worn together, such as a culture's hunting gear: items name their set, and every bonus
/// whose count the bearer's worn pieces reach is added on top of the pieces' own numbers.
/// </summary>
public sealed record ItemSetDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    /// <summary>Bonuses in ascending count order; each one reached applies.</summary>
    public required IReadOnlyList<ItemSetBonus> Bonuses { get; init; }
}
