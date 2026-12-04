using Hanul.Sim.Battle;
using Hanul.Sim.Numerics;

namespace Hanul.Shared.Command;

/// <summary>How a squad fights, as far as a battle plan cares where to put it.</summary>
public enum PlanGroup : byte
{
    /// <summary>Foot that fight hand to hand: the line.</summary>
    Foot = 0,

    /// <summary>Bows, slings and crossbows: behind the line.</summary>
    Ranged = 1,

    /// <summary>Riders: the wings.</summary>
    Horse = 2,
}

/// <summary>A squad as the planner sees it: where it stands, how wide its front is and what kind it is.</summary>
public readonly record struct PlanSquad(int Id, FixVec2 Anchor, Fix64 Frontage, PlanGroup Group);

/// <summary>Where a planned squad goes and which way it faces once there.</summary>
public readonly record struct PlannedMove(int Id, FixVec2 Target, Fix64 Facing);

/// <summary>
/// The geometry behind the battlefield's easy orders: a line dragged on the ground becomes one spot per squad along it,
/// a click moves a group without scrambling it, and the one-click stratagems (hold a line, envelop with the horse,
/// fall back and re-form) become ordinary move orders. It only plans; the client sends the orders, so the simulation
/// never sees anything but <see cref="SquadOrderCommand"/> and <see cref="SquadFaceCommand"/>.
/// </summary>
public static partial class BattlePlanner
{
    /// <summary>Space kept between two squads standing side by side on a planned line.</summary>
    public static readonly Fix64 Gap = Fix64.FromInt(2);

    /// <summary>A drag shorter than this is a click, not a line.</summary>
    public static readonly Fix64 MinimumLine = Fix64.FromInt(3);

    /// <summary>How far behind the foot the archers of a held line stand.</summary>
    public static readonly Fix64 RangedBehind = Fix64.FromInt(5);

    /// <summary>How far past the ends of the foot the riders of a held line wait.</summary>
    public static readonly Fix64 WingOut = Fix64.FromInt(3);

    /// <summary>How far round an enemy's end the riders of an envelopment swing before they turn in.</summary>
    public static readonly Fix64 EnvelopOut = Fix64.FromInt(7);

    /// <summary>How far behind the enemy's front the riders of an envelopment come round.</summary>
    public static readonly Fix64 EnvelopBehind = Fix64.FromInt(5);

    /// <summary>The front of a squad of this many men in this formation, in tiles.</summary>
    public static Fix64 FrontageOf(FormationKind formation, int soldiers) =>
        FormationLayout.Spacing(formation) * System.Math.Max(1, FormationLayout.WidthFor(formation, soldiers));

    /// <summary>
    /// The facing square to the line from <paramref name="from"/> to <paramref name="to"/>, turned to the side
    /// <paramref name="toward"/> lies on (the enemy). With no side to prefer it faces to the right of the drag.
    /// </summary>
    public static Fix64 FacingAcross(FixVec2 from, FixVec2 to, FixVec2 toward)
    {
        FixVec2 along = to - from;
        if (along.IsZero)
        {
            return (toward - from).IsZero ? Fix64.Zero : (toward - from).Angle();
        }

        // A squad's men stand along its local y axis, which is the facing turned a quarter to the left.
        var right = new FixVec2(along.Y, -along.X);
        FixVec2 mid = (from + to) / 2;
        if (FixVec2.Dot(toward - mid, right) < Fix64.Zero)
        {
            right = -right;
        }

        return right.Angle();
    }

    /// <summary>
    /// One spot per squad along a dragged line, squads kept in the order they already stand in along it so no two
    /// cross. A line longer than the squads need spreads them evenly; a shorter one packs them shoulder to shoulder
    /// about its middle.
    /// </summary>
    public static IReadOnlyList<PlannedMove> AlongLine(IReadOnlyList<PlanSquad> squads, FixVec2 from, FixVec2 to, FixVec2 toward)
    {
        ArgumentNullException.ThrowIfNull(squads);
        var moves = new List<PlannedMove>(squads.Count);
        if (squads.Count == 0)
        {
            return moves;
        }

        FixVec2 along = to - from;
        Fix64 length = along.Length;
        if (length < MinimumLine)
        {
            return KeepShape(squads, (from + to) / 2, toward);
        }

        FixVec2 unit = along / length;
        Fix64 facing = FacingAcross(from, to, toward);
        List<PlanSquad> ordered = squads.OrderBy(s => FixVec2.Dot(s.Anchor - from, unit).Raw).ThenBy(s => s.Id).ToList();
        Fix64 needed = Fix64.Zero;
        foreach (PlanSquad squad in ordered)
        {
            needed += squad.Frontage;
        }

        Fix64 spare = length - needed;
        Fix64 gap = ordered.Count > 1 ? spare / (ordered.Count - 1) : Fix64.Zero;
        Fix64 start = Fix64.Zero;
        if (ordered.Count == 1 || gap < Gap)
        {
            // Not room to spread: shoulder to shoulder, centred on the line's middle.
            gap = Gap;
            Fix64 total = needed + Gap * (ordered.Count - 1);
            start = (length - total) / 2;
        }

        Fix64 at = start;
        foreach (PlanSquad squad in ordered)
        {
            Fix64 centre = at + squad.Frontage / 2;
            moves.Add(new PlannedMove(squad.Id, from + unit * centre, facing));
            at += squad.Frontage + gap;
        }

        return moves;
    }

    /// <summary>
    /// Moves a group to a point without scrambling it: every squad keeps its place relative to the group's middle,
    /// and all face from that middle towards <paramref name="toward"/> once there.
    /// </summary>
    public static IReadOnlyList<PlannedMove> KeepShape(IReadOnlyList<PlanSquad> squads, FixVec2 point, FixVec2 toward)
    {
        ArgumentNullException.ThrowIfNull(squads);
        var moves = new List<PlannedMove>(squads.Count);
        if (squads.Count == 0)
        {
            return moves;
        }

        FixVec2 middle = Centre(squads);
        FixVec2 look = toward - point;
        Fix64 facing = look.IsZero ? (point - middle).Angle() : look.Angle();
        foreach (PlanSquad squad in squads.OrderBy(s => s.Id))
        {
            moves.Add(new PlannedMove(squad.Id, point + (squad.Anchor - middle), facing));
        }

        return moves;
    }

    /// <summary>
    /// Hold a line (방어선): the foot shoulder to shoulder square to the enemy, <paramref name="forward"/> tiles from
    /// <paramref name="home"/> towards <paramref name="enemy"/>; archers behind them; riders split onto both wings.
    /// A negative <paramref name="forward"/> is a fall-back to re-form.
    /// </summary>
    public static IReadOnlyList<PlannedMove> HoldLine(IReadOnlyList<PlanSquad> squads, FixVec2 home, FixVec2 enemy, Fix64 forward)
    {
        ArgumentNullException.ThrowIfNull(squads);
        var moves = new List<PlannedMove>(squads.Count);
        FixVec2 toEnemy = enemy - home;
        FixVec2 ahead = toEnemy.IsZero ? FixVec2.UnitX : toEnemy.Normalized();
        Fix64 facing = ahead.Angle();

        // Squads stand along the facing turned a quarter to the left (their local y axis).
        var across = new FixVec2(-ahead.Y, ahead.X);
        FixVec2 centre = home + ahead * forward;

        List<PlanSquad> foot = Sorted(squads, PlanGroup.Foot, across, home);
        List<PlanSquad> ranged = Sorted(squads, PlanGroup.Ranged, across, home);
        List<PlanSquad> horse = Sorted(squads, PlanGroup.Horse, across, home);
        if (foot.Count == 0)
        {
            // No foot to hold the front: the archers make the line and the riders still take the wings.
            foot = ranged;
            ranged = new List<PlanSquad>();
        }

        Fix64 frontWidth = Row(moves, foot, centre, across, facing);
        Row(moves, ranged, centre - ahead * RangedBehind, across, facing);

        Fix64 half = frontWidth / 2 + WingOut;
        for (int i = 0; i < horse.Count; i++)
        {
            // Alternate left and right wings, the first rider squads closest to the line's ends.
            bool left = i % 2 == 0;
            Fix64 reach = half + horse[i].Frontage / 2 + (horse[i].Frontage + Gap) * (i / 2);
            FixVec2 at = centre + across * (left ? -reach : reach);
            moves.Add(new PlannedMove(horse[i].Id, at, facing));
        }

        return moves;
    }

    /// <summary>
    /// Where each rider squad swings round to take the enemy in the side and back (양익 포위): past the ends of an enemy
    /// front <paramref name="enemyFrontage"/> wide centred on <paramref name="enemy"/>, a little behind it, alternating
    /// wings. Only the horse are planned; the rest of the army simply attacks.
    /// </summary>
    public static IReadOnlyList<PlannedMove> Envelop(IReadOnlyList<PlanSquad> squads, FixVec2 home, FixVec2 enemy, Fix64 enemyFrontage)
    {
        ArgumentNullException.ThrowIfNull(squads);
        var moves = new List<PlannedMove>();
        FixVec2 toEnemy = enemy - home;
        FixVec2 ahead = toEnemy.IsZero ? FixVec2.UnitX : toEnemy.Normalized();
        var across = new FixVec2(-ahead.Y, ahead.X);
        List<PlanSquad> horse = Sorted(squads, PlanGroup.Horse, across, home);
        Fix64 reach = enemyFrontage / 2 + EnvelopOut;
        for (int i = 0; i < horse.Count; i++)
        {
            bool left = i % 2 == 0;
            Fix64 side = reach + Gap * (i / 2) * 2;
            FixVec2 at = enemy + ahead * EnvelopBehind + across * (left ? -side : side);
            moves.Add(new PlannedMove(horse[i].Id, at, (enemy - at).Angle()));
        }

        return moves;
    }

    /// <summary>The middle of a group's anchors.</summary>
    public static FixVec2 Centre(IReadOnlyList<PlanSquad> squads)
    {
        ArgumentNullException.ThrowIfNull(squads);
        if (squads.Count == 0)
        {
            return FixVec2.Zero;
        }

        FixVec2 sum = FixVec2.Zero;
        foreach (PlanSquad squad in squads)
        {
            sum += squad.Anchor;
        }

        return sum / squads.Count;
    }

    private static List<PlanSquad> Sorted(IReadOnlyList<PlanSquad> squads, PlanGroup group, FixVec2 across, FixVec2 home) =>
        squads.Where(s => s.Group == group).OrderBy(s => FixVec2.Dot(s.Anchor - home, across).Raw).ThenBy(s => s.Id).ToList();

    /// <summary>Puts a row of squads shoulder to shoulder about <paramref name="centre"/>; returns its width.</summary>
    private static Fix64 Row(List<PlannedMove> moves, List<PlanSquad> row, FixVec2 centre, FixVec2 across, Fix64 facing)
    {
        if (row.Count == 0)
        {
            return Fix64.Zero;
        }

        Fix64 width = Gap * (row.Count - 1);
        foreach (PlanSquad squad in row)
        {
            width += squad.Frontage;
        }

        Fix64 at = -width / 2;
        foreach (PlanSquad squad in row)
        {
            moves.Add(new PlannedMove(squad.Id, centre + across * (at + squad.Frontage / 2), facing));
            at += squad.Frontage + Gap;
        }

        return width;
    }
}
