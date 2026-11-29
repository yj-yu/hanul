using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle;

/// <summary>How closely the enemy hems a squad in.</summary>
public enum Encirclement : byte
{
    None = 0,

    /// <summary>Enemies on most sides with a gap left open: the men look over their shoulders and drift towards it.</summary>
    Encircled = 1,

    /// <summary>
    /// Enemies on every side and no way out: death ground. The men no longer think of running and sell their lives
    /// dearly, which is why the old manuals say to leave a besieged enemy a way out.
    /// </summary>
    Trapped = 2,
}

/// <summary>
/// The rules that make the classic stratagems work: encirclement with or without a way out, the disorder of a pursuit
/// that a feigned retreat punishes, and the strengths and weaknesses of the crane's wings and the fish-scale wedge.
/// </summary>
public static class Stratagems
{
    /// <summary>How far around a squad's anchor enemy soldiers count towards hemming it in.</summary>
    public static readonly Fix64 EncircleRadius = Fix64.FromInt(6);

    /// <summary>Enemy soldiers it takes in one of the eight directions to close that direction.</summary>
    public const int SoldiersToCloseSide = 3;

    /// <summary>Closed directions, of eight, from which a squad counts as encircled.</summary>
    public const int SidesToEncircle = 5;

    /// <summary>Morale an encircled squad loses at every morale check on top of its losses.</summary>
    public static readonly Fix64 EncircledPenalty = Fix64.FromInt(3);

    /// <summary>Extra melee damage of a soldier fighting on death ground.</summary>
    public const int DeathGroundBonus = 1;

    /// <summary>How long a squad stays strung out after it last chased a fleeing or withdrawing enemy.</summary>
    public const int DisorderWindowTicks = SimClock.BattleTicksPerSecond * 4;

    /// <summary>Extra melee damage a strung-out pursuer takes.</summary>
    public const int DisorderBonus = 2;

    /// <summary>Extra damage of a wedge's blow into the front it drives at.</summary>
    public const int WedgePointBonus = 1;

    /// <summary>Extra damage a wedge takes on its slanted sides and back.</summary>
    public const int WedgeSideExposure = 1;

    /// <summary>Extra damage the crane's thin centre takes from the front.</summary>
    public const int CraneCentreExposure = 1;

    private static readonly Fix64 EncircleRadiusSquared = EncircleRadius * EncircleRadius;

    /// <summary>The direction, 0 to 7 counter-clockwise from east, of an offset; each covers 45 degrees.</summary>
    public static int Octant(FixVec2 offset)
    {
        Fix64 x = offset.X;
        Fix64 y = offset.Y;
        Fix64 ax = Fix64.Abs(x);
        Fix64 ay = Fix64.Abs(y);

        // tan(22.5 deg) is about 0.4142: within that slope of an axis the offset points along the axis.
        Fix64 slope = Fix64.FromFraction(4142, 10000);
        bool alongX = ay <= ax * slope;
        bool alongY = ax <= ay * slope;
        if (alongX)
        {
            return x.Sign >= 0 ? 0 : 4;
        }

        if (alongY)
        {
            return y.Sign >= 0 ? 2 : 6;
        }

        if (x.Sign >= 0)
        {
            return y.Sign >= 0 ? 1 : 7;
        }

        return y.Sign >= 0 ? 3 : 5;
    }

    /// <summary>True when an enemy soldier stands close enough to the anchor to count towards hemming the squad in.</summary>
    public static bool WithinEncircleRange(FixVec2 anchor, FixVec2 enemy) =>
        FixVec2.DistanceSquared(anchor, enemy) <= EncircleRadiusSquared;

    /// <summary>Judges the closed directions: all eight is death ground, five or more an encirclement.</summary>
    public static Encirclement Judge(int closedSides) => closedSides switch
    {
        >= 8 => Encirclement.Trapped,
        >= SidesToEncircle => Encirclement.Encircled,
        _ => Encirclement.None,
    };

    /// <summary>Extra damage a striker's own formation adds to its blow: the wedge drives its point into a front.</summary>
    public static int StrikerBonus(FormationKind striker, StrikeAspect aspect) =>
        striker == FormationKind.Wedge && aspect == StrikeAspect.Front ? WedgePointBonus : 0;

    /// <summary>Extra damage a formation lets in: the crane's thin centre from the front, the wedge's sides and back.</summary>
    public static int Exposure(FormationKind target, StrikeAspect aspect) => target switch
    {
        FormationKind.Crane when aspect == StrikeAspect.Front => CraneCentreExposure,
        FormationKind.Wedge when aspect != StrikeAspect.Front => WedgeSideExposure,
        _ => 0,
    };

    /// <summary>A wedge's charge lands half as hard again.</summary>
    public static int ChargeOf(FormationKind striker, int charge) => striker == FormationKind.Wedge ? charge * 3 / 2 : charge;
}
