namespace Hanul.Sim.Content;

/// <summary>
/// The game a court rides out after at its hunt: which courts hunt it, how hard it is to bring down, the renown and
/// silver for the guest who takes it, and the fright (stress) it gives the guest who comes off worst.
/// </summary>
public sealed record QuarryDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    /// <summary>Cultures whose courts hunt it; empty for every court.</summary>
    public IReadOnlyList<ContentId> Cultures { get; init; } = Array.Empty<ContentId>();

    /// <summary>Score (valour plus the day's luck) a guest needs to bring it down.</summary>
    public int Difficulty { get; init; } = 50;

    /// <summary>Renown for the guest who takes it.</summary>
    public int Fame { get; init; } = 3;

    /// <summary>The host's gift of silver to the guest who takes it.</summary>
    public int Silver { get; init; } = 20;

    /// <summary>Stress for the guest who comes off worst; 0 for quarry that harms nobody.</summary>
    public int Danger { get; init; }
}
