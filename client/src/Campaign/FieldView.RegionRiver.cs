using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private static readonly (float Across, float Alpha, Color Tint)[] RegionRiverBands =
    {
        (-1.47f, 0f, new Color("#8b8864")),
        (-1.15f, 0.60f, new Color("#8b8864")),
        (-0.98f, 0.89f, new Color("#779c89")),
        (-0.74f, 1f, new Color("#4d8686")),
        (-0.31f, 1f, new Color("#306f7d")),
        (0.32f, 1f, new Color("#316f80")),
        (0.73f, 1f, new Color("#498181")),
        (0.98f, 0.88f, new Color("#6a9580")),
        (1.15f, 0.60f, new Color("#817e5c")),
        (1.46f, 0f, new Color("#817e5c")),
    };
    private static readonly Color RiverGlance = new("#a6d4c3");
    private ArrayMesh? _flatRegionRiver;

    private void DrawRegionRiver(Vector2 offset) => DrawRiverStrip(offset, ref _flatRegionRiver, null);

    private void DrawRiverStrip(Vector2 offset, ref ArrayMesh? mesh, FieldFord? ford)
    {
        float start = ford?.Head ?? 0f;
        float end = ford is null ? FieldHeight : WayHeight;
        mesh ??= BakeRiverStrip(ford, start, end);
        DrawMesh(mesh, texture: null, transform: new Transform2D(0f, offset));

        float time = UiFx.Still || GameOptions.LowGraphics ? 0f : _time;
        const float spacing = 27f;
        int first = Math.Max(-1, Mathf.FloorToInt((_camera.Y - spacing) / spacing));
        int last = Mathf.CeilToInt(Math.Min(end, _camera.Y + Height + spacing) / spacing);
        for (int i = first; i < last; i++)
        {
            float phase = Mathf.PosMod(time * (0.30f + (i & 3) * 0.025f) + i * 0.61f, 1f);
            float y = (i + phase) * spacing;
            if (y < start || y > end)
            {
                continue;
            }

            float lateral = Mathf.Sin(i * 2.21f) * 0.66f;
            float x = ford?.CentreAt(y) ?? RiverX(y);
            float half = ford?.HalfWidthAt(y) ?? RiverHalfAt(y);
            Vector2 at = new(x + lateral * half, y);
            if (!InView(at, 8f))
            {
                continue;
            }

            float alpha = Mathf.Sin(phase * Mathf.Pi) * (0.36f + (i & 3) * 0.06f);
            Vector2 pixel = (at + offset).Round();
            Vector2 spark = new(Mathf.Sin(lateral) * 2f, 2f + (i & 1) * 2f);
            DrawLine(pixel, pixel + spark, new Color(RiverGlance, alpha));
        }
    }

    private ArrayMesh BakeRiverStrip(FieldFord? ford, float start, float end)
    {
        const int step = 4;
        int columns = Mathf.CeilToInt((end - start) / step) + 1;
        int rows = RegionRiverBands.Length;
        var points = new Vector2[columns * rows];
        var colors = new Color[points.Length];
        var indices = new int[(columns - 1) * (rows - 1) * 6];
        UpdateDecorationGround();
        int index = 0;
        for (int column = 0; column < columns; column++)
        {
            float y = Math.Min(start + column * step, end);
            float x = ford?.CentreAt(y) ?? RiverX(y);
            float half = ford?.HalfWidthAt(y) ?? RiverHalfAt(y);
            float bank = Mathf.Sin(y * 0.082f + (ford is null ? _riverPhase : 0f)) * 0.85f + Mathf.Sin(y * 0.19f) * 0.46f;
            // Fade the opening into the upstream channel, not across the dry bank.
            float opacity = ford is null ? 1f : Mathf.SmoothStep(start, start + 12f, y);
            float light = (Mathf.Sin(y * 0.052f) + 0.55f * Mathf.Cos(y * 0.143f + x * 0.036f)) * 0.028f;
            for (int row = 0; row < rows; row++)
            {
                int v = column * rows + row;
                var (side, alpha, tint) = RegionRiverBands[row];
                float amount = Mathf.Abs(side);
                float edge = Mathf.SmoothStep(0.74f, 1.42f, amount);
                points[v] = new Vector2(x + side * half + bank * edge, y);
                tint = tint.Lerp(_decorationGround, edge * 0.58f);
                tint = light > 0f ? tint.Lightened(light) : tint.Darkened(-light);
                colors[v] = new Color(tint, alpha * opacity);
                if (column + 1 < columns && row + 1 < rows)
                {
                    indices[index++] = v;
                    indices[index++] = v + 1;
                    indices[index++] = v + rows;
                    indices[index++] = v + 1;
                    indices[index++] = v + rows + 1;
                    indices[index++] = v + rows;
                }
            }
        }
        return ShoreMesh(points, colors, indices);
    }
}
