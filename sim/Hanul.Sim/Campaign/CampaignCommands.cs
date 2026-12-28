using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign;

/// <summary>March an army to a region; the path is found on the map graph, preferring roads and easy ground.</summary>
public sealed record ArmyMoveCommand : SimCommand
{
    public required int ArmyId { get; init; }

    public required ContentId Target { get; init; }

    /// <summary>An optional region to pass through before continuing to the target.</summary>
    public ContentId? Via { get; init; }

    /// <summary>The remaining legs after a supply stop, or just the current land link's origin to turn back immediately.</summary>
    public IReadOnlyList<int>? FixedPath { get; init; }
}

/// <summary>Hand an army to the court's own AI to command (위임), or take it back; the player's orders still win while it is theirs.</summary>
public sealed record DelegateArmyCommand : SimCommand
{
    public required int ArmyId { get; init; }

    public required bool Delegated { get; init; }
}

/// <summary>A person the player speaks for turns to another lifestyle; perks already won are kept.</summary>
public sealed record ChooseLifestyleCommand : SimCommand
{
    public required int CharacterId { get; init; }

    /// <summary>The lifestyle's index in id order.</summary>
    public required int Lifestyle { get; init; }
}

/// <summary>Stop an army where it is, or at the next region if it is on a link; it also ends a chase or a raid.</summary>
public sealed record ArmyHaltCommand : SimCommand
{
    public required int ArmyId { get; init; }

    /// <summary>The player's saved march, set aside when this halt takes effect.</summary>
    public SavedSupplyMarch? SupplyMarch { get; init; }
}

/// <summary>Follow a hostile army wherever it goes until it is caught, destroyed or out of reach; any other order ends the chase.</summary>
public sealed record ArmyPursueCommand : SimCommand
{
    public required int ArmyId { get; init; }

    public required int TargetArmyId { get; init; }
}

/// <summary>Carry off the food and scatter the recruits of the region the army stands in instead of taking it; marching or halting ends the raid.</summary>
public sealed record ArmyRaidCommand : SimCommand
{
    public required int ArmyId { get; init; }
}

/// <summary>March the army's men into another army of the same faction standing in the same region; the first army is struck off.</summary>
public sealed record ArmyMergeCommand : SimCommand
{
    public required int ArmyId { get; init; }

    public required int IntoArmyId { get; init; }
}

/// <summary>
/// The result of a battle the host fought, fed back into the map as a command so that replays and every peer apply
/// the same survivors on the same tick. <see cref="Winner"/> is 0 for army A, 1 for army B, 2 for a draw.
/// </summary>
public sealed record BattleResultCommand : SimCommand
{
    public required int BattleId { get; init; }

    public required int Winner { get; init; }

    public required IReadOnlyList<int> SurvivorsA { get; init; }

    public required IReadOnlyList<int> SurvivorsB { get; init; }
    public IReadOnlyList<BattleTechniquePractice> TechniquePractice { get; init; } = [];
    public IReadOnlyList<BattleTechniqueUse> TechniqueUses { get; init; } = [];
    public PledgeChoice? Pledge { get; init; }
    public IReadOnlyList<int> SevereWoundsA { get; init; } = [];
    public IReadOnlyList<int> SevereWoundsB { get; init; } = [];
}

/// <summary>Raise a fleet of marines on a known, open sea region off one of the court's own harbours; it costs silver and ships and starts on station.</summary>
public sealed record RaiseFleetCommand : SimCommand
{
    public required ContentId Region { get; init; }
}

/// <summary>Send the court's navigators out over a sea region it knows: the waters next to it come out of the fog, and the far shores of the lanes open today.</summary>
public sealed record ExploreCommand : SimCommand
{
    public required ContentId Region { get; init; }
}
