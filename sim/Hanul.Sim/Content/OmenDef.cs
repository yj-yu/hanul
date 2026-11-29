namespace Hanul.Sim.Content;

/// <summary>
/// A fortune a teller may read for a hero: how many days it holds, and how it bends the hero's luck at the card table,
/// on the race course and in a companion's trial, with an ease or a weight on the heart the moment it is heard.
/// </summary>
public sealed record OmenDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    /// <summary>What the teller says.</summary>
    public required LocalizedText Text { get; init; }

    /// <summary>Cultures whose tellers read this fortune; empty for every teller.</summary>
    public IReadOnlyList<ContentId> Cultures { get; init; } = Array.Empty<ContentId>();

    /// <summary>Days the fortune holds.</summary>
    public int Days { get; init; } = 10;

    /// <summary>Added to the hero's edge on every card they lay (-2 to 2).</summary>
    public int CardEdge { get; init; }

    /// <summary>Added to the hero's horse's score in a race (-20 to 20).</summary>
    public int Race { get; init; }

    /// <summary>Added to the hero's score when helping with a companion's story (-20 to 20).</summary>
    public int Story { get; init; }

    /// <summary>Stress the hero gains (or, negative, loses) on hearing it.</summary>
    public int Stress { get; init; }
}
