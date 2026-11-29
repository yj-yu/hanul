namespace Hanul.Sim.Content;

/// <summary>
/// A line of horses bred in some lands: how fast and how enduring its horses are born, what a horse of the line costs at
/// the market, and the cultures whose horse fairs sell it. Foals of two parents inherit their parents' gifts, not the line's.
/// </summary>
public sealed record BreedDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    /// <summary>Cultures whose horse fairs sell the line; empty for every fair.</summary>
    public IReadOnlyList<ContentId> Cultures { get; init; } = Array.Empty<ContentId>();

    /// <summary>Speed of a horse bought from the line (0 to 100).</summary>
    public int Speed { get; init; } = 40;

    /// <summary>Endurance of a horse bought from the line (0 to 100).</summary>
    public int Stamina { get; init; } = 40;

    /// <summary>Silver a horse of the line costs.</summary>
    public int Price { get; init; } = 60;
}
