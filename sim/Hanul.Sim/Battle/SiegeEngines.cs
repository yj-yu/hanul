using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle;

/// <summary>What a siege engine is: a ram for the gate, a tower that bridges the wall, or a ladder set against it.</summary>
public enum SiegeEngineKind : byte
{
    Ram = 0,
    Tower = 1,
    Ladder = 2,
}

/// <summary>Where a siege engine is in its work.</summary>
public enum SiegeEngineState : byte
{
    /// <summary>Being pushed towards the wall.</summary>
    Moving = 0,

    /// <summary>At the wall: the ram swings, the tower's bridge is down, the ladder is set.</summary>
    Docked = 1,

    /// <summary>Burnt, hacked apart or thrown down.</summary>
    Destroyed = 2,

    /// <summary>The crew is waiting for an order, with the bridge raised or the ram idle.</summary>
    Holding = 3,

    /// <summary>The crew is pulling the engine back to a rally point outside the wall.</summary>
    Withdrawing = 4,
    /// <summary>The crew has pulled back and no longer reserves the old approach.</summary>
    Withdrawn = 5,
}

/// <summary>
/// The engines a besieging army brings to an assault, built over the days of a siege: rams, siege towers and ladders.
/// An empty kit is the old assault, with men hacking at the gate and climbing the bare wall.
/// </summary>
public readonly record struct SiegeKit(int Rams, int Towers, int Ladders)
{
    /// <summary>No engines at all.</summary>
    public static SiegeKit None => default;

    /// <summary>True when the kit holds no engine.</summary>
    public bool IsEmpty => Rams <= 0 && Towers <= 0 && Ladders <= 0;

    /// <summary>
    /// The kit a siege of this many days has had time to build: ladders from the first day, a ram from the second,
    /// a tower from the fourth and a second from the eighth; never more than the rules allow.
    /// </summary>
    public static SiegeKit ForDays(int days)
    {
        if (days <= 0)
        {
            return None;
        }

        int rams = days >= 2 ? 1 : 0;
        int towers = days >= 8 ? 2 : days >= 4 ? 1 : 0;
        int ladders = System.Math.Min(SiegeRules.MaxLadders, 2 + days);
        return new SiegeKit(rams, towers, ladders);
    }
}

/// <summary>One siege engine on the field.</summary>
public sealed class SiegeEngine
{
    public SiegeEngine(int id, SiegeEngineKind kind, FixVec2 position, FixVec2 dock)
    {
        Id = id;
        Kind = kind;
        Position = position;
        Dock = dock;
        Hp = SiegeRules.MaxHp(kind);
        State = kind == SiegeEngineKind.Ladder ? SiegeEngineState.Docked : SiegeEngineState.Moving;
    }

    public int Id { get; }

    public SiegeEngineKind Kind { get; }

    /// <summary>Where the engine stands now.</summary>
    public FixVec2 Position { get; internal set; }

    /// <summary>The point at the foot of the wall it is pushed to.</summary>
    public FixVec2 Dock { get; internal set; }

    public SiegeEngineState State { get; internal set; }

    public int Hp { get; internal set; }

    /// <summary>True while the engine still does its work or can be pushed on.</summary>
    public bool Stands => State != SiegeEngineState.Destroyed;

    /// <summary>True once the crew relinquishes its approach and until it is deployed again.</summary>
    public bool HasReleasedApproach => State is SiegeEngineState.Withdrawing or SiegeEngineState.Withdrawn;

    /// <summary>Heavy damage leaves a usable but slower crossing when the tower docks.</summary>
    public bool BridgeDamaged => Kind == SiegeEngineKind.Tower && Stands && Hp <= SiegeRules.TowerBridgeDamageThreshold;

    /// <summary>Gate damage the ram has dealt, counted for the report.</summary>
    public int GateDamage { get; internal set; }
}

/// <summary>The numbers of the siege engines: how fast they roll, how much they take, what they do at the wall.</summary>
public static class SiegeRules
{
    /// <summary>The most ladders a kit carries.</summary>
    public const int MaxLadders = 8;

    /// <summary>Tiles a pushed engine rolls in a second.</summary>
    public static readonly Fix64 SpeedPerTick = Fix64.FromFraction(3, 2 * SimClock.BattleTicksPerSecond);

    /// <summary>How close a defender's blade must be to hack at an engine.</summary>
    public static readonly Fix64 HackRadius = Fix64.FromInt(2);

    /// <summary>Gate damage of one swing of a ram, once a second.</summary>
    public const int RamBlow = 600;

    /// <summary>Unopposed ram strikes needed to remove the gate's remaining durability.</summary>
    public static int RamBlowsToBreach(int gateHp) => gateHp <= 0 ? 0 : 1 + (gateHp - 1) / RamBlow;

    /// <summary>Damage a defending soldier with a blade does to an engine in a second.</summary>
    public const int HackDamage = 6;

    /// <summary>Damage an ordinary arrow does to a ram or tower in a second: the wet hides turn most.</summary>
    public const int ArrowDamage = 3;

    /// <summary>Damage a fire arrow does to a ram or tower in a second, when the weather lets things burn.</summary>
    public const int FireArrowDamage = 6;

    public const int FocusedFireDamage = 10;

    /// <summary>Projecting bastions give archers clearer shots at equipment along the wall.</summary>
    public static readonly Fix64 BastionEngineRange = Fix64.FromFraction(5, 4);

    public const int BastionArrowBonus = 1;
    public const int BastionFireArrowBonus = 3;

    public const int FocusedHackDamage = 9;

    /// <summary>Only soldiers with room to work around the engine can strike it at the same time.</summary>
    public static int DemolitionCapacity(SiegeEngineKind kind) => kind switch
    {
        SiegeEngineKind.Tower => 12,
        SiegeEngineKind.Ram => 8,
        _ => 4,
    };

    /// <summary>Rows either side of a docked tower whose wall its bridge opens.</summary>
    public const int TowerReach = 2;

    /// <summary>Rows either side of a ladder whose wall it opens.</summary>
    public const int LadderReach = 1;

    /// <summary>Climbing speed on the wall by a ladder, times the bare wall's.</summary>
    public const int LadderClimb = 3;

    /// <summary>Climbing speed on the wall over an intact tower's bridge, times the bare wall's.</summary>
    public const int TowerClimb = 6;

    /// <summary>Climbing speed on the wall when the tower's bridge is damaged.</summary>
    public const int DamagedTowerClimb = 3;

    /// <summary>Foot pace on a tower crossing, as a fraction of pace on open ground.</summary>
    public static Fix64 TowerWallPace(bool damaged) =>
        Battlefield.SpeedFactor(Ground.Wall, mounted: false) * (damaged ? DamagedTowerClimb : TowerClimb);

    /// <summary>Separation behind the front of an assault squad, including its rear ranks.</summary>
    public static Fix64 AssaultQueueSpacing(Squad squad)
    {
        int ranksBehindAnchor = (squad.SoldierCount - 1) / Math.Max(1, squad.Width);
        return Fix64.FromInt(3) + FormationLayout.Spacing(squad.Formation) * ranksBehindAnchor;
    }

    public static readonly int TowerBridgeDamageThreshold = MaxHp(SiegeEngineKind.Tower) * 2 / 3;

    /// <summary>How far before the wall the engines start.</summary>
    public const int StartDistance = 70;

    /// <summary>Rows from the gate the towers dock at, in the order they are placed.</summary>
    public static readonly int[] TowerOffsets = { -24, 24, -40, 40 };

    /// <summary>Rows from the gate the ladders are set at, in the order they are placed.</summary>
    public static readonly int[] LadderOffsets = { -12, 12, -18, 18, -30, 30, -36, 36 };

    /// <summary>How much an engine of a kind can take.</summary>
    public static int MaxHp(SiegeEngineKind kind) => kind switch
    {
        SiegeEngineKind.Ram => 600,
        SiegeEngineKind.Tower => 1500,
        _ => 150,
    };
}
