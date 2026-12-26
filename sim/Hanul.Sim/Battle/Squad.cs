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

    /// <summary>
    /// Follow the banner: keep the anchor at an offset (<see cref="Squad.TargetPosition"/>) from the general
    /// (<see cref="Squad.TargetSquadId"/> holds the general's id), engaging enemies that come close; hold when the general falls.
    /// </summary>
    Follow = 4,

    /// <summary>Focus fire arrows on a siege engine. The target id is an engine id.</summary>
    BurnEngine = 5,

    /// <summary>Sally through an open gate to dismantle a siege engine and return to the target position.</summary>
    SabotageEngine = 6,

    /// <summary>Break off an engine assault and follow the sortie route back to the original post.</summary>
    RecallSortie = 7,

    /// <summary>Send an infantry squad to the inner gate post to fit the garrison's one gate brace.</summary>
    BraceGate = 8,

    /// <summary>Leave an open battle across the friendly rear edge. Those already off the field cannot be recalled.</summary>
    Extract = 9,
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

    /// <summary>Soldiers killed by terrifying enemies or struck down from behind since the last morale check; each counts double in the shock.</summary>
    public int ShockLosses { get; set; }

    /// <summary>Blows the squad has taken in its sides this battle.</summary>
    public int FlankHits { get; set; }

    /// <summary>Blows the squad has taken in its back this battle.</summary>
    public int RearHits { get; set; }

    /// <summary>True while the squad lies unseen in woods: enemies farther than <see cref="BattleWorld.SpotRadius"/> cannot target it.</summary>
    public bool Hidden { get; set; }

    /// <summary>Set by a hidden squad's first blow or volley; the next tick's cover pass springs the ambush.</summary>
    public bool Springing { get; set; }

    /// <summary>Ticks left of a sprung ambush, during which the squad's blows land as if from behind.</summary>
    public int AmbushTicks { get; set; }

    /// <summary>Ambushes the squad has sprung this battle.</summary>
    public int Ambushes { get; set; }

    /// <summary>How closely the enemy hems the squad in, judged at each morale check.</summary>
    public Encirclement Encirclement { get; set; }

    /// <summary>Times this squad has been hemmed in (encircled or trapped) this battle; the enemy's stratagem.</summary>
    public int TimesEncircled { get; set; }

    /// <summary>Ticks left during which the squad is strung out from chasing a fleeing enemy and fights in disorder.</summary>
    public int DisorderTicks { get; set; }

    /// <summary>True while the squad's archers shoot fire arrows.</summary>
    public bool FireArrows { get; set; }

    /// <summary>Blows the squad took while strung out in pursuit: the enemy's feigned retreat paying off.</summary>
    public int DisorderedHits { get; set; }

    /// <summary>Everyone who will walk away: still on the field or already fled.</summary>
    public int Survivors => Alive + Fled;

    /// <summary>How many times the squad has rallied after routing. After <see cref="MaxRallies"/> it is broken for good.</summary>
    public int Rallies { get; set; }

    /// <summary>Soldiers who have lived through a battle before: the first slots of the squad (see <see cref="Veterancy"/>).</summary>
    public int Veterans { get; init; }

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

    /// <summary>Ticks before a sorcerer squad can cast again; zero when ready (and always for ordinary soldiers).</summary>
    public int SpellCooldown { get; set; }

    /// <summary>Spells the squad has cast this battle, for the report.</summary>
    public int SpellCasts { get; set; }

    /// <summary>Ticks left of a ward over the squad: blows and shots against its soldiers land a third weaker.</summary>
    public int WardTicks { get; set; }

    /// <summary>Time remaining before this formation can use charge bonuses again.</summary>
    public int ChargeBreakTicks { get; internal set; }
    internal (int General, int Slot)? ChargeBreakSource { get; set; }

    /// <summary>True when the commander pointed the squad's next spell at <see cref="CastTarget"/>.</summary>
    public bool CastOrdered { get; set; }

    /// <summary>Where the commander wants the next spell to land.</summary>
    public FixVec2 CastTarget { get; set; }

    /// <summary>Waypoints of the route the squad marches around water and marsh; empty when it goes straight.</summary>
    public List<FixVec2> Path { get; } = new();

    /// <summary>Index of the next waypoint in <see cref="Path"/>.</summary>
    public int PathIndex { get; set; }

    /// <summary>Where the route was planned to; the squad replans when its goal drifts from this.</summary>
    public FixVec2 PathGoal { get; set; }

    /// <summary>Tick the route was planned, or -1 when none is planned.</summary>
    public int PathPlannedTick { get; set; } = -1;

    public void ClearPath()
    {
        Path.Clear();
        PathIndex = 0;
        PathPlannedTick = -1;
    }

    /// <summary>Passage assigned when this sortie starts, shared by the squad and its formation.</summary>
    internal int? SortiePassageRow { get; set; }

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
