using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign.People;

/// <summary>
/// Offer a drifter a place at court. The drifter must stand in a region the player holds or where one of the player's
/// armies rests; the treasury pays the asking price only when the drifter accepts, and a refusal closes the door for ten days.
/// </summary>
public sealed record RecruitCharacterCommand : SimCommand
{
    public required int CharacterId { get; init; }
}

/// <summary>
/// Give one of the player's people a post: <see cref="CharacterPost.General"/> of the army <see cref="Target"/>,
/// <see cref="CharacterPost.Governor"/> of the region <see cref="Target"/>, or <see cref="CharacterPost.Courtier"/> to
/// relieve them of whatever they hold. The ruler may lead an army but never governs a region.
/// </summary>
public sealed record AppointCommand : SimCommand
{
    public required int CharacterId { get; init; }

    public required CharacterPost Post { get; init; }

    public int Target { get; init; } = -1;
}

/// <summary>
/// Propose a marriage between two grown people, at least one of them the player's; the other may be a drifter, who
/// joins the court on acceptance. Both charms and how the two feel about each other decide the answer.
/// </summary>
public sealed record ProposeMarriageCommand : SimCommand
{
    public required int CharacterId { get; init; }

    public required int SpouseId { get; init; }
}

/// <summary>Give a child of the court a tutor in one ability; their yearly growth leans that way until they come of age.</summary>
public sealed record EducateCommand : SimCommand
{
    public required int CharacterId { get; init; }

    public required Ability Focus { get; init; }
}

public enum PrisonerFate : byte
{
    /// <summary>Set free: the prisoner walks out a drifter and remembers the kindness.</summary>
    Release,

    /// <summary>Offer a place at court; loyal men refuse, and a refusal keeps them in the cell.</summary>
    Recruit,

    /// <summary>Put to death; the kind-hearted at court lose faith unless the ruler is known to be cruel.</summary>
    Execute,
}

/// <summary>Decide what becomes of a prisoner the player holds.</summary>
public sealed record PrisonerCommand : SimCommand
{
    public required int CharacterId { get; init; }

    public required PrisonerFate Fate { get; init; }
}
