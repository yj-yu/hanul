namespace Hanul.Sim.Content;

public sealed record DojoCurriculum(ContentId Skill, int Points);

/// <summary>
/// A famous training hall a hero may study at: the master who teaches there, the one ability the hall trains, the fee
/// and days of a course, the ability gain and its cap, and any optional skill curriculum. The higher the student
/// already stands, the dearer and longer the course.
/// </summary>
public sealed record DojoDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    /// <summary>The master who teaches there.</summary>
    public required LocalizedText Master { get; init; }

    /// <summary>What the master says to a new student.</summary>
    public required LocalizedText Text { get; init; }

    /// <summary>Cultures whose towns keep such a hall; empty for every town.</summary>
    public IReadOnlyList<ContentId> Cultures { get; init; } = Array.Empty<ContentId>();

    /// <summary>The ability taught: valour, wisdom, command, governance or charm.</summary>
    public string Ability { get; init; } = "valour";

    /// <summary>Silver a course costs a beginner; it grows with the student's standing.</summary>
    public int Fee { get; init; } = 20;

    /// <summary>Days a course takes a beginner; it grows with the student's standing.</summary>
    public int Days { get; init; } = 6;

    /// <summary>Points a course adds while the student stands below the hall's middle mark.</summary>
    public int Gain { get; init; } = 2;

    /// <summary>The ability at which the course stops granting further ability gains.</summary>
    public int Cap { get; init; } = 80;

    /// <summary>Stress a course costs (or, negative, eases).</summary>
    public int Stress { get; init; }

    /// <summary>Optional practical instruction earned by completing the course.</summary>
    public DojoCurriculum? Curriculum { get; init; }
}
