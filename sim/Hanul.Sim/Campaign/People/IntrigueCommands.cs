using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign.People;

/// <summary>
/// A person starts a plot: a court acts for its ruler (player id the faction), a hero for themselves. The target is a
/// person, or a faction for a <see cref="SchemeKind.Network"/>; a forged claim also names the region.
/// </summary>
public sealed record StartSchemeCommand : SimCommand
{
    public required int OwnerId { get; init; }

    public required SchemeKind Kind { get; init; }

    public required int Target { get; init; }

    public int Region { get; init; } = -1;
}

/// <summary>The plotter lets a plot drop.</summary>
public sealed record AbandonSchemeCommand : SimCommand
{
    public required int SchemeId { get; init; }
}

/// <summary>A court (player id the faction) makes a grown member its spymaster, or with -1 dismisses the one it has.</summary>
public sealed record AppointSpymasterCommand : SimCommand
{
    public required int CharacterId { get; init; }
}

/// <summary>The holder of a hook (the ruler for a court's player, or a hero) calls it in.</summary>
public sealed record UseHookCommand : SimCommand
{
    public required int HolderId { get; init; }

    public required int TargetId { get; init; }

    public required HookDemand Demand { get; init; }
}

/// <summary>Someone who knows a secret tells the world.</summary>
public sealed record ExposeSecretCommand : SimCommand
{
    public required int HolderId { get; init; }

    public required int SecretId { get; init; }
}

/// <summary>
/// A court (player id the faction) goes to war over a claim on a region: its own ancestral claim, or one its ruler or
/// a member holds. Taking the region ends the war and wins the claim; a member's claim becomes their fief.
/// </summary>
public sealed record PressClaimCommand : SimCommand
{
    public required int Region { get; init; }
}

/// <summary>A ruler's court (player id the faction) gives way to a faction's demand or refuses it.</summary>
public sealed record AnswerFactionCommand : SimCommand
{
    public required int CourtFactionId { get; init; }

    public required bool Accept { get; init; }
}

/// <summary>The head of a house (a court acting for its ruler, or a hero) spends renown on the next step of a legacy.</summary>
public sealed record UnlockLegacyCommand : SimCommand
{
    public required int HouseId { get; init; }

    public required LegacyTrack Track { get; init; }
}

/// <summary>The person a court event happened to (their court for a ruler or courtier, or their hero player) chooses an option.</summary>
public sealed record ChooseCourtEventCommand : SimCommand
{
    public required int EventId { get; init; }

    public required int Option { get; init; }

    public int Mediator { get; init; } = -1;
}

/// <summary>A hero or ruler brings up an inherited connection in person.</summary>
public sealed record DiscussHouseTieCommand : SimCommand
{
    public required int Other { get; init; }
}

/// <summary>Ask a local representative to provide help promised by their house.</summary>
public sealed record RequestHouseAidCommand : SimCommand
{
    public required int Donor { get; init; }
}
