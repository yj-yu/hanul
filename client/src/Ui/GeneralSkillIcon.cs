using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Ui;

/// <summary>Small ability marks shared by the training, deployment, and battle screens.</summary>
internal sealed partial class GeneralSkillIcon : Control
{
    private GeneralSkillKind? _kind;

    public GeneralSkillIcon()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Resized += QueueRedraw;
    }

    // A missing kind is the universal rally ability.
    public void SetKind(GeneralSkillKind? kind)
    {
        if (_kind == kind)
        {
            return;
        }

        _kind = kind;
        QueueRedraw();
    }

    public static Color Accent(GeneralSkillKind? kind) => kind switch
    {
        GeneralSkillKind.Bind => new Color(0.63f, 0.96f, 0.68f),
        GeneralSkillKind.Fervour => new Color(1f, 0.74f, 0.32f),
        GeneralSkillKind.Terror => new Color(0.76f, 0.46f, 0.93f),
        GeneralSkillKind.Fog => new Color(0.72f, 0.86f, 1f),
        GeneralSkillKind.Sweep => new Color(1f, 0.50f, 0.35f),
        GeneralSkillKind.Bulwark => new Color("#efd38c"),
        GeneralSkillKind.FieldAid => new Color("#99edcb"),
        GeneralSkillKind.BreakCharge => new Color("#f2a9f0"),
        _ => UiPalette.Cream,
    };

    public override void _Draw()
    {
        float edge = Mathf.Min(Size.X, Size.Y);
        Vector2 origin = (Size - new Vector2(edge, edge)) / 2;
        float scale = edge / 16;
        Color ink = Accent(_kind);
        Color shade = new(0.08f, 0.10f, 0.12f, 0.92f);

        void Stroke(params Vector2[] points)
        {
            for (int i = 0; i < points.Length; i++)
            {
                points[i] = origin + points[i] * scale;
            }

            DrawPolyline(points, shade, 3.1f * scale, antialiased: true);
            DrawPolyline(points, ink, 1.5f * scale, antialiased: true);
        }

        switch (_kind)
        {
            case GeneralSkillKind.Bind: // Shield.
                Stroke(new(3, 4), new(8, 2), new(13, 4), new(12, 9), new(8, 14), new(4, 9), new(3, 4));
                Stroke(new(6, 8), new(7.5f, 9.5f), new(10, 6.5f));
                break;
            case GeneralSkillKind.Fervour: // Flame.
                Stroke(new(8, 14), new(4, 12), new(3, 9), new(6, 6), new(7, 9), new(9, 2),
                    new(13, 8), new(13, 11), new(11, 13), new(8, 14));
                break;
            case GeneralSkillKind.Terror: // Eye.
                Stroke(new(1.5f, 8), new(5, 4.5f), new(11, 4.5f), new(14.5f, 8), new(11, 11.5f),
                    new(5, 11.5f), new(1.5f, 8));
                Stroke(new(8, 7), new(8, 9));
                break;
            case GeneralSkillKind.Fog: // Drifting bands.
                Stroke(new(4, 4), new(11, 4), new(13, 6));
                Stroke(new(2, 8), new(12, 8), new(14, 9));
                Stroke(new(3, 11), new(5, 12), new(11, 12));
                break;
            case GeneralSkillKind.Sweep: // Blade with a sweeping trail.
                Stroke(new(4, 12), new(13, 3), new(11, 8));
                Stroke(new(3, 8), new(8, 13));
                Stroke(new(9, 13), new(12, 12), new(14, 10));
                break;
            case GeneralSkillKind.Bulwark:
                Stroke(new(2, 5), new(5, 3), new(8, 5), new(8, 10), new(5, 13), new(2, 10), new(2, 5));
                Stroke(new(8, 5), new(11, 3), new(14, 5), new(14, 10), new(11, 13), new(8, 10));
                break;
            case GeneralSkillKind.FieldAid:
                Stroke(new(6, 2), new(10, 2), new(10, 6), new(14, 6), new(14, 10), new(10, 10),
                    new(10, 14), new(6, 14), new(6, 10), new(2, 10), new(2, 6), new(6, 6), new(6, 2));
                break;
            case GeneralSkillKind.BreakCharge:
                Stroke(new(2, 4), new(6, 8), new(2, 12));
                Stroke(new(8, 3), new(10, 6), new(8, 9), new(11, 10), new(10, 13));
                Stroke(new(13, 4), new(15, 8), new(13, 12));
                break;
            default: // Rally banner.
                Stroke(new(4, 14), new(4, 2), new(13, 4), new(11, 6), new(13, 8), new(4, 7));
                break;
        }
    }
}
