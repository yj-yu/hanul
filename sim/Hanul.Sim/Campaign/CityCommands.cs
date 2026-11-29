using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

/// <summary>
/// Queue a town work: lay out a district, raise a new workshop in a district, or add a level to a workshop. The silver
/// comes from the town's coffer at once.
/// </summary>
public sealed record CityBuildCommand : SimCommand
{
    public required int Region { get; init; }

    public required CityWorkKind Kind { get; init; }

    /// <summary>The district or workshop to raise; unused for a level.</summary>
    public ContentId? Def { get; init; }

    /// <summary>The district a new workshop goes in, or the workshop a level goes on.</summary>
    public int Target { get; init; } = -1;
}

/// <summary>Drop a queued work; half its silver returns to the coffer.</summary>
public sealed record CityCancelCommand : SimCommand
{
    public required int Region { get; init; }

    public required int Index { get; init; }
}

/// <summary>Seat someone in a town office: a person of the court (<see cref="Person"/> ≥ 0), a new local clerk (<see cref="HireClerk"/>), or nobody.</summary>
public sealed record CityAppointCommand : SimCommand
{
    public required int Region { get; init; }

    public required ContentId Office { get; init; }

    public int Person { get; init; } = -1;

    public bool HireClerk { get; init; }
}

/// <summary>Put a policy into force or lift it; putting one in force lifts any other of its group.</summary>
public sealed record CityPolicyCommand : SimCommand
{
    public required int Region { get; init; }

    public required ContentId Policy { get; init; }

    public required bool On { get; init; }
}

/// <summary>Lay a town tax at one of its levels.</summary>
public sealed record CityTaxCommand : SimCommand
{
    public required int Region { get; init; }

    public required ContentId Tax { get; init; }

    public required int Level { get; init; }
}

/// <summary>
/// Set how the town is run: the percent of its taxes sent up to the court (0-100) and whether the clerks manage it by
/// themselves. Null leaves a setting as it is.
/// </summary>
public sealed record CityRunCommand : SimCommand
{
    public required int Region { get; init; }

    public int? Remit { get; init; }

    public bool? Steward { get; init; }
}

/// <summary>Move silver into the town's coffer: from the hero's purse, or from the court's treasury.</summary>
public sealed record CityFundCommand : SimCommand
{
    public required int Region { get; init; }

    public required int Silver { get; init; }
}

/// <summary>What a governor does with a guild.</summary>
public enum GuildAction : byte
{
    /// <summary>Grant its charter: it gives more and its class is pleased; the other classes grumble.</summary>
    Charter,

    /// <summary>Take its charter back.</summary>
    Revoke,

    /// <summary>Break it up; its class is angered and it may not form again for a year.</summary>
    Suppress,
}

public sealed record CityGuildCommand : SimCommand
{
    public required int Region { get; init; }

    public required ContentId Guild { get; init; }

    public required GuildAction Action { get; init; }
}

/// <summary>What a governor does to a merchant house of their town.</summary>
public enum HouseAction : byte
{
    /// <summary>Take the grain it holds back and put it on the market (merchants sour).</summary>
    Seize,

    /// <summary>Take a fifth of its capital into the town coffer, once a season (merchants sour).</summary>
    Levy,
}

/// <summary>The governor's hand on a merchant house based in their town.</summary>
public sealed record CityHouseCommand : SimCommand
{
    public required int Region { get; init; }

    public required int House { get; init; }

    public required HouseAction Action { get; init; }
}
