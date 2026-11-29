namespace Hanul.Sim.Content;

/// <summary>Whose part in an event counts toward an achievement.</summary>
public enum AchievementSubject : byte
{
    /// <summary>The played hero is the event's first person (CharacterA).</summary>
    Hero,

    /// <summary>The played hero is the event's second person (CharacterB).</summary>
    HeroSecond,

    /// <summary>The player's court, or the court the hero serves, is the event's faction.</summary>
    Court,
}

/// <summary>
/// A deed remembered beyond one campaign: a count of chronicle events of one kind (an oath kept, ten errands done, a
/// victory won) that, once reached, stays unlocked on that player's machine and may sweeten the next hero's start.
/// </summary>
public sealed record AchievementDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    /// <summary>The <c>CampaignEventKind</c> name the achievement counts.</summary>
    public required string Event { get; init; }

    public AchievementSubject Subject { get; init; } = AchievementSubject.Hero;

    /// <summary>Times the event must happen, summed over every campaign played.</summary>
    public int Count { get; init; } = 1;

    /// <summary>When set, only events whose Value equals this count.</summary>
    public int? Value { get; init; }

    /// <summary>Silver added to a new hero's purse while this achievement is unlocked.</summary>
    public int Silver { get; init; }

    /// <summary>Kept secret in the list until unlocked.</summary>
    public bool Hidden { get; init; }
}
