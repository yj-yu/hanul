namespace Hanul.Sim.Content;

/// <summary>Whom a court event can happen to.</summary>
public enum CourtEventSubject : byte
{
    /// <summary>Only the ruler.</summary>
    Ruler,

    /// <summary>A grown member of the court who is not the ruler.</summary>
    Courtier,

    /// <summary>Any grown member, the ruler included.</summary>
    Anyone,

    /// <summary>Someone of the road outside every court: a hero on their own, a captain or an outlaw chief. The other person is a companion or a fellow traveller.</summary>
    Road,
}

/// <summary>What choosing an option does.</summary>
public enum CourtEffectKind : byte
{
    /// <summary>The subject's stress.</summary>
    Stress,

    /// <summary>The subject's own purse.</summary>
    Silver,

    /// <summary>The court's treasury.</summary>
    Treasury,

    /// <summary>The subject's house's prestige.</summary>
    Prestige,

    /// <summary>The subject's renown.</summary>
    Fame,

    /// <summary>The subject's loyalty to the court (no effect on the ruler).</summary>
    Loyalty,

    /// <summary>How the subject and the other person feel about each other.</summary>
    RelationOther,

    /// <summary>How the subject and the ruler feel about each other.</summary>
    RelationRuler,

    /// <summary>One of the subject's abilities (named by <see cref="CourtEffect.Ability"/>).</summary>
    Ability,

    /// <summary>Heals the subject of every affliction.</summary>
    Cure,

    /// <summary>The loyalty of every other member of the court.</summary>
    CourtLoyalty,

    /// <summary>Renown for the artifact the event concerns.</summary>
    ArtifactRenown,

    /// <summary>The artifact the event concerns earns a title now, if it has none.</summary>
    ArtifactTitle,

    /// <summary>The subject commissions a work from the other person (the artisan); the amount is the funding, 0 plain to 2 lavish.</summary>
    Commission,

    /// <summary>The artifact the event concerns passes to the other person.</summary>
    ArtifactGive,

    /// <summary>The artifact the event concerns is stolen and lost in the land.</summary>
    ArtifactLose,
}

/// <summary>
/// A test of an option (기량 판정): the subject's ability against a difficulty, with traits that help. The odds in a
/// hundred are 50 plus one and a half per point above the difficulty plus the trait bonuses, within 5..95.
/// </summary>
public sealed record CourtCheck
{
    /// <summary>valour, wisdom, command, governance or charm.</summary>
    public required string Ability { get; init; }

    public int Difficulty { get; init; } = 50;

    /// <summary>Odds in a hundred each trait (by lowercase name) adds, or takes away when negative.</summary>
    public IReadOnlyDictionary<string, int> Traits { get; init; } = new Dictionary<string, int>();
}

/// <summary>One effect of an option; the amount is a whole number.</summary>
public sealed record CourtEffect
{
    public required CourtEffectKind Kind { get; init; }

    public int Amount { get; init; }

    /// <summary>For <see cref="CourtEffectKind.Ability"/>: valour, wisdom, command, governance or charm.</summary>
    public string? Ability { get; init; }
}

/// <summary>The mood of a court event, read by the storyteller.</summary>
public enum CourtEventTone
{
    Neutral,

    /// <summary>Strain: a debt, a slander, a quarrel.</summary>
    Trouble,

    /// <summary>A breath: a feast, a friend, a healer.</summary>
    Relief,
}

/// <summary>One answer to a court event.</summary>
public sealed record CourtEventOption
{
    public required LocalizedText Names { get; init; }

    public IReadOnlyList<CourtEffect> Effects { get; init; } = Array.Empty<CourtEffect>();

    /// <summary>How much each trait (by lowercase name) inclines a person to this answer; the AI and lapsed events go by it.</summary>
    public IReadOnlyDictionary<string, int> Traits { get; init; } = new Dictionary<string, int>();

    /// <summary>Traits whose bearer suffers stress for choosing this answer: it goes against their nature.</summary>
    public IReadOnlyList<string> Against { get; init; } = Array.Empty<string>();

    /// <summary>An event this answer leads to some days later, for the same person: the next step of a chain.</summary>
    public CourtEventFollowUp? Next { get; init; }

    /// <summary>A test the answer puts the subject to; when failed, <see cref="Failure"/> takes effect instead of the effects.</summary>
    public CourtCheck? Check { get; init; }

    /// <summary>What a failed test does.</summary>
    public IReadOnlyList<CourtEffect> Failure { get; init; } = Array.Empty<CourtEffect>();

    /// <summary>What the event window tells after the answer worked out (or simply after it, with no test).</summary>
    public LocalizedText? SuccessText { get; init; }

    /// <summary>What the event window tells after a failed test.</summary>
    public LocalizedText? FailureText { get; init; }
}

/// <summary>The next step of an event chain: which event, how many days on, and the odds in a hundred it comes at all.</summary>
public sealed record CourtEventFollowUp
{
    public required ContentId Event { get; init; }

    public int Days { get; init; } = 5;

    public int Odds { get; init; } = 100;
}

/// <summary>
/// Something that happens at court and asks the person it happens to for a choice: a feast, a duel, a debt, a vision.
/// Data only; the campaign fires events by weight, offers the options and applies the effects.
/// </summary>
public sealed record CourtEventDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    /// <summary>What happened, with {subject} and {other} standing for the people's names.</summary>
    public required LocalizedText Text { get; init; }

    public CourtEventSubject Subject { get; init; } = CourtEventSubject.Anyone;

    public int Weight { get; init; } = 10;

    /// <summary>The event only happens to someone at least this stressed.</summary>
    public int MinStress { get; init; }

    /// <summary>The subject must bear one of these traits, when any are listed.</summary>
    public IReadOnlyList<string> RequiresTraits { get; init; } = Array.Empty<string>();

    /// <summary>The event needs a second grown member of the court, the one the subject likes least or best.</summary>
    public string? Other { get; init; }

    /// <summary>The event needs the subject to be married.</summary>
    public bool Married { get; init; }

    /// <summary>What the event does to a court's story; the storyteller weighs relief up under strain and trouble up in a calm.</summary>
    public CourtEventTone Tone { get; init; }

    /// <summary>Happens only as the next step of another event's chain, never drawn on its own.</summary>
    public bool ChainOnly { get; init; }

    /// <summary>Concerns one of the subject's artifacts ({artifact} names it); the artifact system fires it, never the court's draw.</summary>
    public bool Artifact { get; init; }

    /// <summary>The illustration the event window shows (a picture under client/assets/events), or null for one by its tone.</summary>
    public string? Art { get; init; }

    public required IReadOnlyList<CourtEventOption> Options { get; init; }
}
