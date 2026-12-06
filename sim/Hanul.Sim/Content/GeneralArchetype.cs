using Hanul.Sim.Numerics;

namespace Hanul.Sim.Content;

/// <summary>The skill behaviours the simulation implements; cultures name them and set their numbers.</summary>
public enum GeneralSkillKind
{
    /// <summary>진: nearby friendly squads take heart and cannot break while it lasts.</summary>
    Bind,

    /// <summary>맑음: nearby friendly squads take heart and every soldier strikes at once.</summary>
    Fervour,

    /// <summary>거리·검: nearby enemy squads lose heart.</summary>
    Terror,

    /// <summary>검: everything around the general is struck.</summary>
    Sweep,

    /// <summary>거리: nearby enemy archers cannot shoot while it lasts.</summary>
    Fog,

    /// <summary>Friendly formations temporarily take less damage.</summary>
    Bulwark,

    /// <summary>Treats wounds in nearby friendly formations.</summary>
    FieldAid,

    /// <summary>Opposing formations with charge attacks temporarily lose that bonus.</summary>
    BreakCharge,
}

/// <summary>One culture skill of a general: a sim-implemented kind carrying the culture's name and numbers.</summary>
public sealed record GeneralSkill
{
    public required string Id { get; init; }

    public required GeneralSkillKind Kind { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    /// <summary>Seconds before the skill can be used again.</summary>
    public required int Cooldown { get; init; }

    /// <summary>Stamina spent on use.</summary>
    public required int Stamina { get; init; }

    /// <summary>Tiles around the general that the skill reaches.</summary>
    public required Fix64 Radius { get; init; }

    /// <summary>Morale points moved or damage dealt, depending on the kind.</summary>
    public required int Power { get; init; }

    /// <summary>Seconds the effect lasts, for kinds that last.</summary>
    public int Duration { get; init; }

    /// <summary>How far the general has grown into the skill along its path (0 to <see cref="SkillPaths.MaxRank"/>); 0 is the culture's own skill.</summary>
    public int Rank { get; init; }

    /// <summary>The name of the path the skill grew along, or null for the culture's own skill.</summary>
    public LocalizedText? Path { get; init; }

    /// <summary>The extra touch of a mastered path.</summary>
    public SkillFlourish Flourish { get; init; }
}

/// <summary>
/// A culture's general on the battlefield: combat numbers and the culture skills. Fields a culture leaves out
/// keep the shared defaults, so a pack can add a culture with nothing but two skills.
/// </summary>
public sealed record GeneralArchetype
{
    public const int MaxSkills = 2;

    public int Hp { get; init; } = 600;

    public int Attack { get; init; } = 45;

    public int Defense { get; init; } = 12;

    /// <summary>Tiles per second on foot.</summary>
    public Fix64 Speed { get; init; } = Fix64.FromInt(3);

    /// <summary>Melee reach in tiles.</summary>
    public Fix64 Reach { get; init; } = Fix64.FromFraction(3, 2);

    public int Stamina { get; init; } = 100;

    public IReadOnlyList<GeneralSkill> Skills { get; init; } = Array.Empty<GeneralSkill>();
}
