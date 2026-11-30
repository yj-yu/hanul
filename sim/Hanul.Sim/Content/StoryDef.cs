namespace Hanul.Sim.Content;

/// <summary>
/// A companion's past that surfaces once they trust the hero: an old enemy, a lost sister, a debt to a moneylender.
/// The hero may help (paying the cost and testing one ability with the companion beside them) or turn away. Helping
/// well wins the companion's heart and sharpens their best ability; turning away costs their goodwill and may cost
/// the companion.
/// </summary>
public sealed record StoryDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    /// <summary>What the companion tells the hero.</summary>
    public required LocalizedText Text { get; init; }

    /// <summary>Painted scene (a picture of client/assets/story) shown on the story's card; null for the inn lamp.</summary>
    public string? Scene { get; init; }

    /// <summary>
    /// The chapter before this one, or null for a first chapter: a later chapter is told only by a companion who saw
    /// the one it follows through with the same hero, some days after it.
    /// </summary>
    public ContentId? Follows { get; init; }

    /// <summary>Backgrounds whose people may carry this past; empty for anyone.</summary>
    public IReadOnlyList<ContentId> Backgrounds { get; init; } = Array.Empty<ContentId>();

    /// <summary>Ability (lowercase) the hero and the companion are tested on together.</summary>
    public string Ability { get; init; } = "valour";

    /// <summary>Score the hero's ability, half the companion's and the luck must reach.</summary>
    public int Difficulty { get; init; } = 70;

    /// <summary>Silver the hero spends to help.</summary>
    public int Cost { get; init; }

    /// <summary>Loyalty the companion gains when the hero sees it through (half of it when the attempt fails).</summary>
    public int Loyalty { get; init; } = 20;

    /// <summary>Points added to the ability that grows with the companion.</summary>
    public int Growth { get; init; } = 3;

    /// <summary>Renown the hero gains when the story is seen through.</summary>
    public int Fame { get; init; } = 3;

    /// <summary>Loyalty the companion loses when the hero turns away or lets the days run out.</summary>
    public int Refusal { get; init; } = 30;

    /// <summary>Stress the hero suffers when the attempt fails.</summary>
    public int FailStress { get; init; } = 8;
}
