namespace Hanul.Sim.Content;

/// <summary>
/// A day in the year a court keeps: lanterns, wrestling, archery, verses on the first snow. On its day every court of
/// the named cultures that can pay for it eases its people's cares, and when the festival has a contest the best of
/// those standing in the court's seat that day takes the purse and the renown.
/// </summary>
public sealed record FestivalDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    public LocalizedText? Description { get; init; }

    /// <summary>An annual local ceremony carried from a witnessed outcome.</summary>
    public LocalObservance? Observance { get; init; }

    /// <summary>Season id of the calendar the festival falls in.</summary>
    public required string Season { get; init; }

    /// <summary>Day of that season, counted from 1.</summary>
    public int Day { get; init; } = 1;

    /// <summary>Cultures whose courts keep it; empty for every court.</summary>
    public IReadOnlyList<ContentId> Cultures { get; init; } = Array.Empty<ContentId>();

    /// <summary>Silver the court spends on the festival itself.</summary>
    public int Cost { get; init; } = 20;

    /// <summary>Stress eased for everyone of the court.</summary>
    public int Calm { get; init; } = 6;

    /// <summary>Ability the contest is decided on (lowercase), or null for a festival without a contest.</summary>
    public string? Contest { get; init; }

    /// <summary>Silver the contest's winner takes from the court.</summary>
    public int Purse { get; init; } = 30;

    /// <summary>Renown the contest's winner gains.</summary>
    public int Fame { get; init; } = 4;
}

/// <summary>The place and precedent of a local ceremony, with its effects on order and the provisions it shares.</summary>
public sealed record LocalObservance(ContentId Region, ContentId Outcome, int Order = 0, bool Quiet = false, int Rations = 0,
    bool CurrentAge = false, ObservanceRoute? Route = null);

/// <summary>Markings that shorten individual travel on one land link during the observance's season.</summary>
public sealed record ObservanceRoute(ContentId To, int TimePercent)
{
    public const int MinTimePercent = 75;
    public const int MaxTimePercent = 99;
}
