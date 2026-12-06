using Hanul.Sim.Numerics;

namespace Hanul.Sim.Content;

/// <summary>The small signature a skill path adds once mastered: one extra touch when the skill is used.</summary>
public enum SkillFlourish : byte
{
    None,

    /// <summary>The general's own fighting squads around take a little heart.</summary>
    Rally,

    /// <summary>The general's own squads around are warded for a few seconds, as if a sorcerer had veiled them.</summary>
    Ward,

    /// <summary>The general gets part of the stamina back.</summary>
    SecondWind,

    /// <summary>Enemies close around the general take a light blow.</summary>
    Sting,
}

/// <summary>Percent changes a path makes to a skill at each rank; negative numbers shrink, a negative cooldown is faster.</summary>
public sealed record SkillPathRank
{
    public int Power { get; init; }

    public int Radius { get; init; }

    public int Cooldown { get; init; }

    public int Duration { get; init; }

    public int Stamina { get; init; }
}

/// <summary>
/// A way a general grows into a culture skill (넓게, 맹렬하게, 재빠르게, 오래): the same skill turned a little toward one
/// side with each rank, and a flourish at the last. The path suits a temperament, so who the general is decides how
/// their skills grow; the numbers stay small so no path outweighs the culture balance.
/// </summary>
public sealed record SkillPathDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    /// <summary>The skill kinds the path fits; empty fits every kind.</summary>
    public IReadOnlyList<GeneralSkillKind> Kinds { get; init; } = Array.Empty<GeneralSkillKind>();

    /// <summary>The temperament facet that draws a general to this path.</summary>
    public required Facet Facet { get; init; }

    /// <summary>What each rank changes.</summary>
    public required SkillPathRank PerRank { get; init; }

    /// <summary>The touch the path adds at the top rank.</summary>
    public SkillFlourish Flourish { get; init; }

    public TrainingTechniqueDef? Technique { get; init; }
    public bool TechniqueOnly { get; init; }
    /// <summary>An alternate lesson for a commander whose strongest aptitude is this facet.</summary>
    public bool PracticeAlternative { get; init; }

    public bool Fits(GeneralSkillKind kind) => !TechniqueOnly && (Kinds.Count == 0 || Kinds.Contains(kind));
}

/// <summary>A signature battle skill learned through a matching campaign aptitude.</summary>
public sealed record TrainingTechniqueDef
{
    public required ContentId PracticeSkill { get; init; }
    public required int RequiredLevel { get; init; }
    public required GeneralSkill Skill { get; init; }
    public required LocalizedText TrainingHint { get; init; }
}

/// <summary>Turns a culture skill along a path.</summary>
public static class SkillPaths
{
    /// <summary>The top rank of a path; a general reaches it after nine victories.</summary>
    public const int MaxRank = 3;

    /// <summary>Victories a general needs for each rank.</summary>
    public const int VictoriesPerRank = 3;

    /// <summary>The rank a general with this many victories has reached.</summary>
    public static int RankFor(int victories) => Math.Clamp(victories / VictoriesPerRank, 0, MaxRank);

    /// <summary>
    /// The skill as a general of <paramref name="rank"/> on <paramref name="path"/> uses it: each number moved by the
    /// path's percent per rank (cooldown never under a second, reach never under a tile), the flourish at the top rank.
    /// </summary>
    public static GeneralSkill Apply(GeneralSkill skill, SkillPathDef path, int rank)
    {
        ArgumentNullException.ThrowIfNull(skill);
        ArgumentNullException.ThrowIfNull(path);
        rank = Math.Clamp(rank, 0, MaxRank);
        SkillPathRank r = path.PerRank;
        static int Scale(int value, int percent, int rank) => value * (100 + percent * rank) / 100;
        Fix64 radius = skill.Radius * Fix64.FromFraction(100 + r.Radius * rank, 100);
        return skill with
        {
            Power = Math.Max(1, Scale(skill.Power, r.Power, rank)),
            Radius = Fix64.Max(Fix64.One, radius),
            Cooldown = Math.Max(1, Scale(skill.Cooldown, r.Cooldown, rank)),
            Duration = Math.Max(0, Scale(skill.Duration, r.Duration, rank)),
            Stamina = Math.Max(0, Scale(skill.Stamina, r.Stamina, rank)),
            Rank = rank,
            Path = path.Names,
            Flourish = rank >= MaxRank ? path.Flourish : SkillFlourish.None,
        };
    }
}
