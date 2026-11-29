using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle;

public enum FormationKind : byte
{
    /// <summary>Wide and shallow: three ranks. The default fighting shape.</summary>
    Line = 0,

    /// <summary>Four abreast; moves through gaps and roads.</summary>
    Column = 1,

    /// <summary>Line with double spacing; takes fewer arrows, loses in melee.</summary>
    Loose = 2,

    /// <summary>As deep as wide; resists cavalry from every side (방원진).</summary>
    Square = 3,

    /// <summary>
    /// Crane's wings (학익진): two ranks bent into a crescent with the wings thrown forward, so its ends reach round an
    /// enemy's sides and its blows land there; the thin centre gives way more easily.
    /// </summary>
    Crane = 4,

    /// <summary>
    /// Fish-scale wedge (어린진): a point that widens rank by rank. Its charge and front blows hit harder and it breaks
    /// through a line, but its slanted sides are easy to strike.
    /// </summary>
    Wedge = 5,
}

/// <summary>Slot positions of a formation in squad-local space: x along the facing, y to the right.</summary>
public static class FormationLayout
{
    private static readonly Fix64 LooseSpacing = Fix64.FromInt(2);

    public static int WidthFor(FormationKind kind, int soldiers)
    {
        if (soldiers <= 0)
        {
            return 1;
        }

        return kind switch
        {
            FormationKind.Column => System.Math.Min(4, soldiers),
            FormationKind.Square => IntegerSqrtCeiling(soldiers),
            FormationKind.Crane => System.Math.Max(1, (soldiers + 1) / 2),
            FormationKind.Wedge => 2 * IntegerSqrtCeiling(soldiers) - 1,
            _ => System.Math.Max(1, (soldiers + 2) / 3),
        };
    }

    public static Fix64 Spacing(FormationKind kind) => kind == FormationKind.Loose ? LooseSpacing : Fix64.One;

    /// <summary>Slot offset before rotation. Row 0 is the front rank; later rows stand behind it (negative x).</summary>
    public static FixVec2 LocalSlot(FormationKind kind, int width, int slot)
    {
        if (kind == FormationKind.Wedge)
        {
            // Row r holds 2r + 1 men: one at the point, three behind him, five behind them.
            int rank = IntegerSqrtFloor(slot);
            int place = slot - rank * rank;
            return new FixVec2(-Fix64.FromInt(rank), Fix64.FromInt(place - rank));
        }

        if (kind == FormationKind.Crane)
        {
            // Two ranks; each man stands forward by half his distance from the centre, so the wings curl ahead.
            int craneRow = slot / width;
            int craneColumn = slot % width;
            Fix64 across = Fix64.FromInt(2 * craneColumn - (width - 1)) / 2;
            return new FixVec2(Fix64.Abs(across) / 2 - Fix64.FromInt(craneRow), across);
        }

        int row = slot / width;
        int column = slot % width;
        Fix64 spacing = Spacing(kind);
        Fix64 x = -spacing * row;
        Fix64 y = spacing * (2 * column - (width - 1)) / 2;
        return new FixVec2(x, y);
    }

    public static FixVec2 Rotate(FixVec2 local, Fix64 cos, Fix64 sin) =>
        new(local.X * cos - local.Y * sin, local.X * sin + local.Y * cos);

    private static int IntegerSqrtFloor(int value)
    {
        int root = 0;
        while ((root + 1) * (root + 1) <= value)
        {
            root++;
        }

        return root;
    }

    private static int IntegerSqrtCeiling(int value)
    {
        int root = 1;
        while (root * root < value)
        {
            root++;
        }

        return root;
    }
}
