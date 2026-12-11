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

    /// <summary>How the facets of temperament lean a person toward it.</summary>
    public IReadOnlyList<AimFacetWeight> Facets { get; init; } = Array.Empty<AimFacetWeight>();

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

    /// <summary>Prefer a public holy destination of the traveller's faith when this pilgrimage has one in range.</summary>
    public bool PreferHolySites { get; init; }

    /// <summary>A personal courier quest a pilgrim can offer to someone who helped them reach a holy site.</summary>
    public ContentId? PatronReferral { get; init; }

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

    /// <summary>헐뜯기: a planted scandal about Subject.</summary>
    Slander,

    /// <summary>이름 높이기: planted praise of Subject.</summary>
    Praise,

    /// <summary>전쟁 부추기기: planted tale that Subject (ruler of Faction) insulted Other's court.</summary>
    Provoke,

    /// <summary>민심 흔들기: planted tale of hard times in Faction (ruled by Subject).</summary>
    Unrest,

    /// <summary>Subject and their lord Other have fallen out (an 이간계 that worked).</summary>
    Discord,

    /// <summary>Subject went over to Faction (a 내응 공작 that worked).</summary>
    Defected,

    /// <summary>Subject's supplies were fired (a 화공 that worked).</summary>
    Burned,

    /// <summary>Subject's army stands fooled by false orders.</summary>
    Misled,

    /// <summary>Subject's army ran into Other's ambush.</summary>
    Ambushed,

    /// <summary>A relief courier reached the town with its provisions.</summary>
    ReliefDelivered,
    SharedMemorial,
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

    /// <summary>Two who love the same thing falling to talk about it.</summary>
    Taste,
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

    /// <summary>For a taste talk: the liked things (quirk tags) that call it up when both speakers love one of them.</summary>
    public IReadOnlyList<string> Likes { get; init; } = Array.Empty<string>();

    /// <summary>Voice names (the name part of their ids): when set, only an opener with one of these voices says it, and prefers it.</summary>
    public IReadOnlyList<string> Voices { get; init; } = Array.Empty<string>();

    /// <summary>Bounds on the opener's temperament.</summary>
    public IReadOnlyList<FacetCondition> Facets { get; init; } = Array.Empty<FacetCondition>();

    /// <summary>The least the opener's opinion of the other may be.</summary>
    public int? MinRelation { get; init; }

    /// <summary>The most the opener's opinion of the other may be.</summary>
    public int? MaxRelation { get; init; }

    /// <summary>Memories of the opener's that call this talk up (any one of them); lines may then name {them} and {where} from it.</summary>
    public IReadOnlyList<MemoryCue> Recalls { get; init; } = Array.Empty<MemoryCue>();

    /// <summary>Lifestyle names (the name part of their ids) the opener must walk; empty for any.</summary>
    public IReadOnlyList<string> Lifestyles { get; init; } = Array.Empty<string>();

    /// <summary>Cultures the opener must belong to; empty for any.</summary>
    public IReadOnlyList<ContentId> Cultures { get; init; } = Array.Empty<ContentId>();

    public required IReadOnlyList<TalkLine> Lines { get; init; }
}

/// <summary>
/// The eight axes of temperament every person carries, each from -100 to 100. The simulation reads them by name
/// (courage decides who picks fights, temperance who keeps their temper); the content names their two ends.
/// </summary>
public enum Facet : byte
{
    /// <summary>용기: steps toward danger (high) or away (low).</summary>
    Courage,

    /// <summary>자비: feels another's pain.</summary>
    Compassion,

    /// <summary>야망: reaches for more.</summary>
    Ambition,

    /// <summary>의리: keeps promises and bonds.</summary>
    Honor,

    /// <summary>호기심: drawn to the unfamiliar.</summary>
    Curiosity,

    /// <summary>절제: keeps drink, dice, anger and appetite in hand.</summary>
    Temperance,

    /// <summary>사교: comes alive among people.</summary>
    Sociability,

    /// <summary>경건: honours heaven, the ancestors and the spirits.</summary>
    Piety,
}

/// <summary>How a facet leans a person toward an aim: <see cref="Weight"/> per 50 points of the facet.</summary>
public sealed record AimFacetWeight
{
    public required Facet Facet { get; init; }

    public required int Weight { get; init; }
}

/// <summary>A nudge one facet gets from a quirk or a voice.</summary>
public sealed record FacetValue
{
    public required Facet Facet { get; init; }

    public required int Value { get; init; }
}

/// <summary>The names of one facet and of its two ends, for the people screens.</summary>
public sealed record FacetDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public required LocalizedText High { get; init; }

    public required LocalizedText Low { get; init; }

    public LocalizedText? Description { get; init; }
}

/// <summary>
/// A habit, taste or foible: it leans its carrier's facets, and its likes and dislikes (free tags) make two people get
/// on when they love the same things and grate when one loves what the other cannot stand.
/// </summary>
public sealed record QuirkDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    public IReadOnlyList<FacetValue> Facets { get; init; } = Array.Empty<FacetValue>();

    public IReadOnlyList<string> Likes { get; init; } = Array.Empty<string>();

    public IReadOnlyList<string> Dislikes { get; init; } = Array.Empty<string>();
}

/// <summary>A way of talking (speech level and manner), chosen by temperament; the style briefs a local language model.</summary>
public sealed record VoiceDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    public required LocalizedText Style { get; init; }

    public IReadOnlyList<FacetValue> Facets { get; init; } = Array.Empty<FacetValue>();
}

/// <summary>A bound on one facet: the person's value must be at least <see cref="Min"/> and at most <see cref="Max"/>.</summary>
public sealed record FacetCondition
{
    public required Facet Facet { get; init; }

    public int? Min { get; init; }

    public int? Max { get; init; }

    public bool Holds(int value) => (Min is not { } min || value >= min) && (Max is not { } max || value <= max);
}

/// <summary>
/// What someone says aloud when a thing they will remember happens to them, chosen by the kind of memory and their
/// temperament, and how it moves their stress.
/// </summary>
public sealed record ReactionDef
{
    public required ContentId Id { get; init; }

    public required MemoryKind Memory { get; init; }

    public IReadOnlyList<FacetCondition> Facets { get; init; } = Array.Empty<FacetCondition>();

    public int Weight { get; init; } = 1;

    public int Stress { get; init; }

    public required LocalizedText Text { get; init; }
}

/// <summary>Where a habit is done; flavour for the screens.</summary>
public enum HabitPlace : byte
{
    Any,
    Inn,
    Market,
    Outdoors,
    Shrine,
    Home,
}

/// <summary>A small thing someone with a quirk does with a free stretch of the day, what it does to their stress and what it costs.</summary>
public sealed record HabitDef
{
    public required ContentId Id { get; init; }

    public required ContentId Quirk { get; init; }

    public required LocalizedText Text { get; init; }

    public int Stress { get; init; }

    public int Silver { get; init; }

    public HabitPlace Place { get; init; }
}

/// <summary>A remembered moment a line may call up: one of the speaker's own memories of this kind, made within <see cref="Days"/>.</summary>
public sealed record MemoryCue
{
    public required MemoryKind Kind { get; init; }

    /// <summary>When true, the memory must be about the one spoken to (the hero for a reply, the other speaker for a talk).</summary>
    public bool With { get; init; }

    /// <summary>How many days back an ordinary memory may lie. A remembered wedding has no age limit.</summary>
    public int Days { get; init; } = 48;

    /// <summary>An optional detail recorded on the memory, such as which childhood lesson it came from.</summary>
    public int? Value { get; init; }

    /// <summary>Whether a memory answers the cue on the given day, spoken to <paramref name="other"/>.</summary>
    public bool Matches(Memory memory, int day, int other) =>
        (memory.Kind == Kind || (Kind == MemoryKind.Mourned && memory.Kind == MemoryKind.MournedBattleDead))
        && (Value is null || memory.Value == Value)
        && day >= memory.Day && (Kind == MemoryKind.MarriedUnderHousePeace || day - memory.Day <= Days)
        && (!With || memory.Other == other);
}
