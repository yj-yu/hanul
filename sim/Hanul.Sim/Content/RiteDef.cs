namespace Hanul.Sim.Content;

/// <summary>
/// A memorial rite (위령제) a hero holds on a haunted battlefield: the cultures that keep it, its words, the silver it
/// costs before the weight of the dead, and how many days the flowers it leaves keep the place blooming.
/// </summary>
public sealed record RiteDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public required LocalizedText Text { get; init; }

    /// <summary>Cultures whose lands keep it; empty for every land.</summary>
    public IReadOnlyList<ContentId> Cultures { get; init; } = Array.Empty<ContentId>();

    /// <summary>Silver it costs before the spirits' weight (10 to 80).</summary>
    public int Cost { get; init; } = 30;

    /// <summary>Days the field blooms afterwards (20 to 60).</summary>
    public int Bloom { get; init; } = 30;
}
