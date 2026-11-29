using Hanul.Sim.Content;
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

    /// <summary>Offer the prisoner back to their court for silver; the court answers within days.</summary>
    Ransom,

    /// <summary>Put to death; the kind-hearted at court lose faith unless the ruler is known to be cruel.</summary>
    Execute,
}

/// <summary>Decide what becomes of a prisoner the player holds.</summary>
public sealed record PrisonerCommand : SimCommand
{
    public required int CharacterId { get; init; }

    public required PrisonerFate Fate { get; init; }
}

/// <summary>
/// The ruler names one of their blood or house heir to the seat. Under the law of designation the heir inherits;
/// under the other laws the name weighs in the choice.
/// </summary>
public sealed record NameHeirCommand : SimCommand
{
    public required int CharacterId { get; init; }
}

/// <summary>The ruler (the player's faction) hands one of their own items to a grown person of the court.</summary>
public sealed record GiveItemCommand : SimCommand
{
    public required int ItemId { get; init; }

    public required int CharacterId { get; init; }
}

/// <summary>A person of the player's faction wears or puts away one of their items.</summary>
public sealed record EquipItemCommand : SimCommand
{
    public required int ItemId { get; init; }

    public required bool Equip { get; init; }
}

/// <summary>Hires a people's mercenary band into an army resting where that people lives; silver and standing decide the price.</summary>
public sealed record HireBandCommand : SimCommand
{
    public int ArmyId { get; init; }

    /// <summary>The people whose band is hired.</summary>
    public ContentId People { get; init; }

    /// <summary>Index into the people's band list.</summary>
    public int Band { get; init; }
}

/// <summary>Sends a mercenary block away from an army; the people take it as a slight.</summary>
public sealed record DismissBandCommand : SimCommand
{
    public int ArmyId { get; init; }

    /// <summary>Index of the block in the army's squads.</summary>
    public int Squad { get; init; }
}
