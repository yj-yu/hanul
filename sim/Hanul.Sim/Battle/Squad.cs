using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle;

public enum SquadOrderKind : byte
{
    /// <summary>Stand on the anchor; engage enemies that come close.</summary>
    Hold = 0,

    /// <summary>March the anchor to a position, then hold.</summary>
    MoveTo = 1,

    /// <summary>Close with a squad (or the nearest enemy squad) and fight.</summary>
    Attack = 2,

    /// <summary>Back away from the nearest enemy while keeping formation.</summary>
    Retreat = 3,
}

public enum SquadState : byte
{
    Steady = 0,
    Wavering = 1,
    Routing = 2,
    Destroyed = 3,
}

/// <summary>A unit of 20 to 200 soldiers of one type that takes one order at a time.</summary>
public sealed class Squad
{
    public int Id { get; init; }

    public byte Side { get; init; }

    public int UnitIndex { get; init; }

    public int FirstSoldier { get; init; }

    public int SoldierCount { get; init; }

    public int Alive { get; set; }

    public int AliveAtLastCheck { get; set; }

    /// <summary>Soldiers who ran off the field alive. They are out of this battle but survive it, so a campaign gets them back.</summary>
    public int Fled { get; set; }

    /// <summary>Everyone who will walk away: still on the field or already fled.</summary>
    public int Survivors => Alive + Fled;

    /// <summary>How many times the squad has rallied after routing. After <see cref="MaxRallies"/> it is broken for good.</summary>
    public int Rallies { get; set; }

    public const int MaxRallies = 1;

    /// <summary>Set each tick while a ranged squad is backing away from a slower enemy squad (shoot-and-fall-back).</summary>
    public bool Skirmishing { get; set; }

    public SquadOrderKind Order { get; set; }

    public FixVec2 TargetPosition { get; set; }

    public int TargetSquadId { get; set; } = -1;

    public FormationKind Formation { get; set; }

    public int Width { get; set; }

    /// <summary>Formation centre of the front rank; soldiers take slots relative to it.</summary>
    public FixVec2 Anchor { get; set; }

    /// <summary>Facing angle in radians (0 = +x).</summary>
    public Fix64 Facing { get; set; }

    /// <summary>0 to 100. Below 20 the squad routs.</summary>
    public Fix64 Morale { get; set; }

    /// <summary>Ticks left of a binding skill: the squad cannot rout while above zero.</summary>
    public int BoundTicks { get; set; }

    /// <summary>Ticks left of fog over the squad: its soldiers cannot shoot or advance while above zero.</summary>
    public int BlindTicks { get; set; }

    public SquadState State { get; set; }

    /// <summary>Cached per tick from <see cref="Facing"/>; never saved or hashed.</summary>
    public Fix64 FacingCos { get; set; } = Fix64.One;

    public Fix64 FacingSin { get; set; }

    public bool IsFighting => State is SquadState.Steady or SquadState.Wavering;

    public void RefreshFacing()
    {
        FacingCos = Fix64.Cos(Facing);
        FacingSin = Fix64.Sin(Facing);
    }

    public FixVec2 SlotPosition(int slotIndex) =>
        Anchor + FormationLayout.Rotate(FormationLayout.LocalSlot(Formation, Width, slotIndex), FacingCos, FacingSin);
}
