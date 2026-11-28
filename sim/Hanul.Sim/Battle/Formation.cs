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

    /// <summary>As deep as wide; resists cavalry from every side.</summary>
    Square = 3,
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
            _ => System.Math.Max(1, (soldiers + 2) / 3),
        };
    }

    public static Fix64 Spacing(FormationKind kind) => kind == FormationKind.Loose ? LooseSpacing : Fix64.One;

    /// <summary>Slot offset before rotation. Row 0 is the front rank; later rows stand behind it (negative x).</summary>
    public static FixVec2 LocalSlot(FormationKind kind, int width, int slot)
    {
        int row = slot / width;
        int column = slot % width;
        Fix64 spacing = Spacing(kind);
        Fix64 x = -spacing * row;
        Fix64 y = spacing * (2 * column - (width - 1)) / 2;
        return new FixVec2(x, y);
    }

    public static FixVec2 Rotate(FixVec2 local, Fix64 cos, Fix64 sin) =>
        new(local.X * cos - local.Y * sin, local.X * sin + local.Y * cos);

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
