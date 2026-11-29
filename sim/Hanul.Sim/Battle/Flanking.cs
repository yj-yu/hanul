using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle;

/// <summary>Which side of the struck soldier's squad a blow comes from.</summary>
public enum StrikeAspect : byte
{
    Front = 0,
    Flank = 1,
    Rear = 2,
}

/// <summary>
/// Flank and rear attacks, and what each formation gives and costs in a fight. A squad faces one way; blows from its
/// sides hurt more, and blows from behind hurt most and shake it twice as hard. A square has no flank or rear.
/// </summary>
public static class Flanking
{
    /// <summary>Extra damage of a blow into a squad's side.</summary>
    public const int FlankBonus = 2;

    /// <summary>Extra damage of a blow into a squad's back.</summary>
    public const int RearBonus = 4;

    /// <summary>Extra damage a soldier in a loose or marching column takes in melee: no shoulder to shoulder.</summary>
    public const int OpenOrderPenalty = 1;

    private static readonly Fix64 SquareShotFactor = Fix64.FromFraction(5, 4);
    private static readonly Fix64 LooseShotFactor = Fix64.FromFraction(2, 3);
    private static readonly Fix64 SquareSpeedFactor = Fix64.Half;
    private static readonly Fix64 ColumnSpeedFactor = Fix64.FromFraction(11, 10);
    private static readonly Fix64 CraneSpeedFactor = Fix64.FromFraction(9, 10);

    /// <summary>
    /// The side a blow lands on: the front within 60 degrees either way of the squad's facing, the rear within 45
    /// degrees of its back, the flank between. Squares face every way.
    /// </summary>
    public static StrikeAspect AspectOf(FixVec2 attacker, FixVec2 target, Fix64 facingCos, Fix64 facingSin, FormationKind formation)
    {
        if (formation == FormationKind.Square)
        {
            return StrikeAspect.Front;
        }

        FixVec2 from = attacker - target;
        Fix64 lengthSquared = from.LengthSquared;
        if (lengthSquared.Raw == 0)
        {
            return StrikeAspect.Front;
        }

        Fix64 along = from.X * facingCos + from.Y * facingSin;
        Fix64 alongSquared = along * along;
        if (along.Sign > 0 && alongSquared * 4 >= lengthSquared)
        {
            return StrikeAspect.Front;
        }

        if (along.Sign < 0 && alongSquared * 2 >= lengthSquared)
        {
            return StrikeAspect.Rear;
        }

        return StrikeAspect.Flank;
    }

    /// <summary>Extra melee damage for the side the blow lands on and the formation it lands in.</summary>
    public static int MeleeBonus(StrikeAspect aspect, FormationKind targetFormation)
    {
        int bonus = aspect switch
        {
            StrikeAspect.Flank => FlankBonus,
            StrikeAspect.Rear => RearBonus,
            _ => 0,
        };

        if (targetFormation is FormationKind.Loose or FormationKind.Column)
        {
            bonus += OpenOrderPenalty;
        }

        return bonus;
    }

    /// <summary>Divisor of a charge into this formation: a square of levelled spears takes half of it.</summary>
    public static int ChargeDivisor(FormationKind targetFormation) => targetFormation == FormationKind.Square ? 2 : 1;

    /// <summary>Factor on the chance an arrow hurts a soldier of this formation: packed squares are easy, loose order hard.</summary>
    public static Fix64 ShotFactor(FormationKind formation) => formation switch
    {
        FormationKind.Square => SquareShotFactor,
        FormationKind.Loose => LooseShotFactor,
        _ => Fix64.One,
    };

    /// <summary>Factor on how fast the squad's anchor moves in this formation.</summary>
    public static Fix64 SpeedFactor(FormationKind formation) => formation switch
    {
        FormationKind.Square => SquareSpeedFactor,
        FormationKind.Column => ColumnSpeedFactor,
        FormationKind.Crane => CraneSpeedFactor,
        _ => Fix64.One,
    };
}
