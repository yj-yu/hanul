namespace Hanul.Sim.Content;

/// <summary>
/// A kind of court feast a ruler throws: a hunt supper, a night of verses, a wedding table. It costs the court silver,
/// eases its guests' cares, puts one guest in the seat of honour (and may slight the one who thought it theirs), and
/// the host raises a toast whose words are tested on one ability.
/// </summary>
public sealed record FeastDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    /// <summary>Cultures whose courts throw it; empty for every court.</summary>
    public IReadOnlyList<ContentId> Cultures { get; init; } = Array.Empty<ContentId>();

    /// <summary>Silver the court spends on the feast.</summary>
    public int Cost { get; init; } = 40;

    /// <summary>Stress eased for every guest.</summary>
    public int Calm { get; init; } = 6;

    /// <summary>Renown the host gains for a feast well thrown.</summary>
    public int Fame { get; init; } = 2;

    /// <summary>Loyalty the guest in the seat of honour gains.</summary>
    public int Honour { get; init; } = 8;

    /// <summary>Loyalty lost by a more famous guest passed over for the seat of honour.</summary>
    public int Snub { get; init; } = 5;

    /// <summary>The words of the host's toast, shown in the chronicle.</summary>
    public required LocalizedText Toast { get; init; }

    /// <summary>Ability the toast is tested on (lowercase).</summary>
    public string ToastAbility { get; init; } = "charm";

    /// <summary>Score (ability plus the night's luck) the toast must reach to move the hall.</summary>
    public int ToastDifficulty { get; init; } = 60;

    /// <summary>Loyalty every guest of the court gains when the toast lands.</summary>
    public int ToastLoyalty { get; init; } = 3;

    /// <summary>Stress the host suffers when the toast falls flat.</summary>
    public int ToastStress { get; init; } = 6;
}

/// <summary>
/// Something that happens to one guest at a court feast: a drunken boast, a verse that is remembered, a quarrel over
/// dice. Its numbers are added to that guest; loyalty only counts for guests who serve the host.
/// </summary>
public sealed record FeastIncidentDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    public int Fame { get; init; }

    public int Stress { get; init; }

    public int Loyalty { get; init; }

    /// <summary>Silver the guest gains (or, when negative, loses from their purse, never below nothing).</summary>
    public int Silver { get; init; }
}
