using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Battle;
using Hanul.Sim.Numerics;

namespace Hanul.Client;

public partial class BattleScene
{
    private readonly record struct MarchCrossing(Vector2 From, Vector2 To, Ground Ground)
    {
        internal float LengthSquared => From.DistanceSquaredTo(To);
    }

    private readonly List<MarchCrossing> _marchCrossings = new();
    private readonly List<MarchCrossing> _mountedMarchCrossings = new();
    private static readonly Color DeepMarchColor = new("#f2ab7e");

    private void CaptureMarchCrossings(FixVec2 anchor, List<FixVec2> route, List<MarchCrossing> crossings)
    {
        Vector2 from = ToPixels(anchor);
        foreach (FixVec2 waypoint in route)
        {
            Vector2 to = ToPixels(waypoint);
            // Route segments can span several tiles. Sample the same ground the soldiers will march through.
            int samples = Mathf.CeilToInt(from.DistanceTo(to) / (PixelsPerTile * 0.5f));
            if (samples == 0)
            {
                continue;
            }

            Ground current = Ground.Open;
            int start = 0;
            for (int i = 0; i <= samples; i++)
            {
                Ground next = i == samples ? Ground.Open : World.GroundAt(ToTiles(from.Lerp(to, (i + 0.5f) / samples)));
                if (next is not (Ground.Ford or Ground.Water))
                {
                    next = Ground.Open;
                }
                if (next == current)
                {
                    continue;
                }
                if (current != Ground.Open)
                {
                    crossings.Add(new MarchCrossing(from.Lerp(to, start / (float)samples),
                        from.Lerp(to, i / (float)samples), current));
                }
                start = i;
                current = next;
            }
            from = to;
        }
    }

    private void DrawMarchCrossings(bool mixed, float unit)
    {
        MarchCrossing? mostImportant = null;
        DrawCrossings(_marchCrossings, 0f);
        DrawCrossings(_mountedMarchCrossings, mixed ? 2.7f * unit : 0f);
        if (mostImportant is { } crossing)
        {
            string label = crossing.Ground == Ground.Water ? Loc.T("깊은 물") : Loc.T("여울");
            DrawMarchTag(crossing.From.Lerp(crossing.To, 0.5f), label, Ink(crossing.Ground), unit, 7f);
        }

        void DrawCrossings(List<MarchCrossing> crossings, float shift)
        {
            foreach (MarchCrossing crossing in crossings)
            {
                Vector2 offset = (crossing.To - crossing.From).Orthogonal().Normalized() * shift;
                DrawLine(crossing.From + offset, crossing.To + offset, RouteOutline, 3.8f * unit, antialiased: true);
                DrawLine(crossing.From + offset, crossing.To + offset, Ink(crossing.Ground), 1.8f * unit, antialiased: true);
                if (mostImportant is not { } previous || (previous.Ground == crossing.Ground
                        ? crossing.LengthSquared > previous.LengthSquared : crossing.Ground == Ground.Water))
                {
                    mostImportant = crossing;
                }
            }
        }

        static Color Ink(Ground ground) => ground == Ground.Water ? DeepMarchColor : FordContourColor;
    }

    private void DrawMarchTag(Vector2 at, string label, Color ink, float unit, float top)
    {
        DrawSetTransform(at, _viewYawRadians, Vector2.One * unit);
        int size = PixelFont.SmallSize;
        float width = Mathf.Ceil(PixelFont.Small.GetStringSize(label, fontSize: size).X);
        DrawRect(new Rect2(new Vector2(-width / 2f - 4f, top), new Vector2(width + 8f, 13f)),
            new Color(UiPalette.Ink, 0.88f));
        DrawString(PixelFont.Small, new Vector2(-width / 2f, top + 9f), label, fontSize: size, modulate: ink);
        DrawSetTransform(Vector2.Zero);
    }
}
