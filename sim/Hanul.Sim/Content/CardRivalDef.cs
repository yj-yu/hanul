namespace Hanul.Sim.Content;

/// <summary>How a tavern card player lays their cards across the three rounds.</summary>
public enum CardTactic : byte
{
    /// <summary>Best cards first: wins early, runs dry late.</summary>
    Bold,

    /// <summary>A good card, a middling one, then the best.</summary>
    Steady,

    /// <summary>Throws the worst card first to save the two best for the last rounds.</summary>
    Sly,
}

/// <summary>
/// Someone who sits at a tavern's card table: their habit decides the order they lay their cards, their skill is
/// added to every card, and they play for a stake of their own. Beating a famous player is talked about.
/// </summary>
public sealed record CardRivalDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    /// <summary>Cultures in whose lands the player sits at the tables; empty for anywhere.</summary>
    public IReadOnlyList<ContentId> Cultures { get; init; } = Array.Empty<ContentId>();

    /// <summary>How the player lays their cards.</summary>
    public CardTactic Habit { get; init; } = CardTactic.Steady;

    /// <summary>Added to every card the player lays (0 to 4).</summary>
    public int Skill { get; init; } = 1;

    /// <summary>Silver each side puts on the table.</summary>
    public int Stake { get; init; } = 10;

    /// <summary>Renown for beating them.</summary>
    public int Fame { get; init; }
}
