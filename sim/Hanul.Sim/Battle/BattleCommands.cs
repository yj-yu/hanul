using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle;

/// <summary>Gives a squad a new order. <see cref="TargetSquadId"/> of -1 with <see cref="SquadOrderKind.Attack"/> means the nearest enemy squad.</summary>
public sealed record SquadOrderCommand : SimCommand
{
    public required int SquadId { get; init; }

    public required SquadOrderKind Order { get; init; }

    public FixVec2 TargetPosition { get; init; }

    public int TargetSquadId { get; init; } = -1;
    /// <summary>Requested passage for a new equipment sortie, or -1 to choose automatically.</summary>
    public int SortieExitRow { get; init; } = -1;
}

/// <summary>Changes a squad's formation; soldiers walk to their new slots.</summary>
public sealed record SquadFormationCommand : SimCommand
{
    public required int SquadId { get; init; }

    public required FormationKind Formation { get; init; }
}

/// <summary>Turns a squad to face a direction without moving its anchor.</summary>
public sealed record SquadFaceCommand : SimCommand
{
    public required int SquadId { get; init; }

    public required Fix64 Facing { get; init; }
}

/// <summary>Has a squad's archers light their arrows (or put them out). Fire arrows cost two arrows each and set woods ablaze.</summary>
public sealed record SquadFireCommand : SimCommand
{
    public required int SquadId { get; init; }

    public required bool Fire { get; init; }
}

/// <summary>Points a sorcerer squad's next spell at a spot; it casts as soon as the spell is ready and the spot is in reach.</summary>
public sealed record SquadCastCommand : SimCommand
{
    public required int SquadId { get; init; }

    public required FixVec2 Target { get; init; }
}

public enum SiegeEngineOrderKind : byte { Deploy, Hold, Withdraw }

/// <summary>Orders a mobile siege engine to a wall or gate row, or to stop and raise its bridge.</summary>
public sealed record SiegeEngineOrderCommand : SimCommand
{
    public required int EngineId { get; init; }

    public required SiegeEngineOrderKind Order { get; init; }

    public int Row { get; init; }
}
