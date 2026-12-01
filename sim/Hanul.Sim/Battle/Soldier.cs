using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle;

public enum SoldierState : byte
{
    Fighting = 0,
    Routing = 1,
    Dead = 2,
    Fled = 3,
}

/// <summary>One soldier. Stats come from the squad's unit type; only per-soldier state lives here.</summary>
public struct Soldier
{
    public int Id { get; set; }

    public int SquadId { get; set; }

    public byte Side { get; set; }

    public int UnitIndex { get; set; }

    public int SlotIndex { get; set; }

    public FixVec2 Position { get; set; }

    public int Hp { get; set; }

    public int Cooldown { get; set; }

    public int TargetId { get; set; }

    public int Ammo { get; set; }

    /// <summary>Consecutive ticks spent moving; cavalry charges once this is long enough.</summary>
    public int MovingTicks { get; set; }

    public SoldierState State { get; set; }

    public bool IsAlive => State is SoldierState.Fighting or SoldierState.Routing;
}

/// <summary>An arrow or bolt in flight. It lands after a fixed number of ticks at the aim point.</summary>
public struct Projectile
{
    public int ShooterId { get; set; }

    public byte Side { get; set; }

    public FixVec2 Origin { get; set; }

    public FixVec2 Target { get; set; }

    public int TotalTicks { get; set; }

    public int TicksLeft { get; set; }

    public int Attack { get; set; }

    /// <summary>The siege engine aimed at, if this shot is part of a focused volley.</summary>
    public int? TargetEngineId { get; set; }

    /// <summary>A fire arrow: it can set woods alight where it lands, and the burn terrifies whoever it hits.</summary>
    public bool Flaming { get; set; }

    /// <summary>Interpolated position for rendering; the simulation only uses the landing point.</summary>
    public FixVec2 CurrentPosition =>
        TotalTicks <= 0 ? Target : FixVec2.Lerp(Origin, Target, Fix64.FromFraction(TotalTicks - TicksLeft, TotalTicks));
}
