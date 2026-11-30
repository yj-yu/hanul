namespace Hanul.Sim.Content;

/// <summary>
/// A war proclamation (격문) a general reads to the army and has cried in the town while the realm is at war: the
/// cultures that write it, the words, the heart it puts into the soldiers, the volunteers it draws from the town and
/// what the scribes and criers cost.
/// </summary>
public sealed record ProclamationDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    /// <summary>The proclamation's ringing line.</summary>
    public required LocalizedText Text { get; init; }

    /// <summary>Cultures whose generals proclaim it; empty for every army.</summary>
    public IReadOnlyList<ContentId> Cultures { get; init; } = Array.Empty<ContentId>();

    /// <summary>Morale it puts into the army (3 to 12), before the general's charm.</summary>
    public int Morale { get; init; } = 6;

    /// <summary>Volunteers it draws in a town the general's court holds (0 to 10).</summary>
    public int Recruits { get; init; }

    /// <summary>Silver for the scribes and criers.</summary>
    public int Cost { get; init; } = 15;
}
