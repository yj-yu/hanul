using Hanul.Sim.Campaign.People;

namespace Hanul.Sim.Content;

/// <summary>
/// What a person who is nobody's puppet wants out of the next stretch of their life. The kind is a rule the campaign
/// knows how to pursue (where to ride, what counts as done); the content says how strongly each nature leans to it.
/// </summary>
public enum AimKind : byte
{
    /// <summary>출사: find a lord worth serving and offer oneself at their seat.</summary>
    Service,

    /// <summary>재물: work, errands and trade where the silver is.</summary>
    Fortune,

    /// <summary>명성: the lists, the outlaw country, wherever a name is made.</summary>
    Glory,

    /// <summary>순례: a far holy place or wonder, seen once before one dies.</summary>
    Pilgrimage,

    /// <summary>복수: run down the one who wronged them.</summary>
    Vengeance,

    /// <summary>인연: find someone to share the road with, and wed them.</summary>
    Love,

    /// <summary>귀향: back to the land of one's own people.</summary>
    Homecoming,

    /// <summary>수학: sit at the feet of a wise court and learn.</summary>
    Learning,

    /// <summary>유람: see what lies over the next mountains.</summary>
    Wander,

    /// <summary>봉공: serve the court one is sworn to as well as one can (court members only).</summary>
    Duty,

    /// <summary>입신: rise in rank at the court one serves (court members only).</summary>
    Rank,
}

/// <summary>How strongly one cast of character leans toward an aim.</summary>
public sealed record AimTraitWeight
{
    public required CharacterTrait Trait { get; init; }

    public required int Weight { get; init; }
}

/// <summary>
/// An aim a person may take up: its kind, how often it is chosen and by which natures, how long it is pursued before
/// it is given up, and what fulfilling it gives (renown, peace of mind, an ability).
/// </summary>
public sealed record AimDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    public required AimKind Kind { get; init; }

    /// <summary>Base weight when a person picks what to do next.</summary>
    public int Weight { get; init; } = 1;

    public IReadOnlyList<AimTraitWeight> Traits { get; init; } = Array.Empty<AimTraitWeight>();

    /// <summary>Days pursued before it is given up as out of reach.</summary>
    public int Days { get; init; } = 60;

    /// <summary>Renown when it is fulfilled.</summary>
    public int Fame { get; init; }

    /// <summary>Stress added (negative: taken off) when it is fulfilled.</summary>
    public int Stress { get; init; }

    /// <summary>Ability (lowercase name) raised when it is fulfilled, or null.</summary>
    public string? Ability { get; init; }

    /// <summary>Points the ability is raised by.</summary>
    public int Gain { get; init; }

    /// <summary>For a wandering aim: the goal lies on another continent, over the sea.</summary>
    public bool Abroad { get; init; }

    /// <summary>For a pilgrimage: the kinds of sites that count; empty means shrines, wonders and named landmarks.</summary>
    public IReadOnlyList<SiteCategory> Sites { get; init; } = Array.Empty<SiteCategory>();

    /// <summary>For seeking service: only a court where someone dear (regard 40 or more) already serves.</summary>
    public bool Friend { get; init; }
}

/// <summary>What a piece of talk is about; each kind has its own lines in the content.</summary>
public enum RumourKind : byte
{
    Victory,
    Fell,
    Captured,
    Wed,
    Tournament,
    Outlaws,
    Legend,
    Conquest,
    Left,
    Joined,
    Avenged,
    Cleared,
    Landfall,
    Pilgrimage,
    Homecoming,
    Learned,
    Wandered,
    Duel,
    Sworn,
    Spurned,
    Fortune,
    Glory,
    Death,
    Feud,
    Stranger,
}

/// <summary>
/// One way of telling a piece of talk, with {a} (the person it is about), {b} (the other person), {region} and
/// {faction} filled in by whoever tells it. The campaign picks one line per rumour by weight.
/// </summary>
public sealed record RumourDef
{
    public required ContentId Id { get; init; }

    public required RumourKind Kind { get; init; }

    public int Weight { get; init; } = 1;

    public required LocalizedText Text { get; init; }
}

/// <summary>What a conversation is like; the meeting decides it from how the two feel and what they are after.</summary>
public enum TalkTone : byte
{
    /// <summary>Two strangers' first words.</summary>
    Greeting,

    /// <summary>Old friends at ease.</summary>
    Friendly,

    /// <summary>Idle talk and jokes.</summary>
    Banter,

    /// <summary>Needling between two who do not like each other.</summary>
    Rivalry,

    /// <summary>Open hatred.</summary>
    Grudge,

    /// <summary>Two hearts drawing close.</summary>
    Romance,

    /// <summary>An elder's counsel to someone younger.</summary>
    Advice,

    /// <summary>Someone of a name crowing about it.</summary>
    Boast,

    /// <summary>A challenge thrown before blades are drawn.</summary>
    Challenge,

    /// <summary>The words of an oath of kinship.</summary>
    Oath,

    /// <summary>Someone of the road telling a hero what they are after.</summary>
    Aim,
}

/// <summary>One line of a conversation: who says it (a, the first speaker, or b) and the words.</summary>
public sealed record TalkLine
{
    public required string Speaker { get; init; }

    public required LocalizedText Text { get; init; }
}

/// <summary>
/// A short exchange two people may have. Lines take {a}, {b}, {region} and the Korean particle forms like rumours do;
/// a talk naming traits is spoken only by someone with one of them (and is then preferred), and an aim talk only by
/// someone pursuing that kind of aim.
/// </summary>
public sealed record TalkDef
{
    public required ContentId Id { get; init; }

    public required TalkTone Tone { get; init; }

    public AimKind? Aim { get; init; }

    public int Weight { get; init; } = 1;

    public IReadOnlyList<CharacterTrait> Traits { get; init; } = Array.Empty<CharacterTrait>();

    public required IReadOnlyList<TalkLine> Lines { get; init; }
}
