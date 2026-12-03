using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private static readonly (float Depth, Color Tint)[] ChannelColours =
    {
        (-52f, Colors.Transparent),
        (-30f, new Color("#36706c", 0.37f)),
        (-11f, new Color("#6b9f86", 0.64f)),
        (-3f, new Color("#9fb498", 0.73f)),
        (4f, new Color("#68734d", 0.72f)),
        (10f, new Color("#8e8b60", 0.41f)),
        (19f, Colors.Transparent),
    };

    private ArrayMesh? _flatChannelBank;
    private ArrayMesh? _flatChannelReeds;

    private void DrawFlatChannel(Vector2 centre, Vector2 radii, Vector2 offset)
    {
        if (_waterTile is { } tile)
        {
            DrawTexturedEllipse(centre + offset, radii, tile, new Color("#89c8b0"));
        }
        else
        {
            DrawEllipse(centre + offset, radii, new Color("#406e67"));
        }

        _flatChannelBank ??= BakeChannelBank(centre, radii);
        DrawMesh(_flatChannelBank, texture: null, transform: new Transform2D(0f, offset));
        float time = UiFx.Still || GameOptions.LowGraphics ? 0f : _time;
        DrawFlatRiffle(centre + new Vector2(-WayWidth * 0.25f, radii.Y * 0.70f), offset, time);
        DrawFlatRiffle(centre + new Vector2(WayWidth * 0.23f, radii.Y * 0.56f), offset, time + 2f);

        _flatChannelReeds ??= BakeChannelReeds(centre, radii);
        DrawMesh(_flatChannelReeds, texture: null, transform: new Transform2D(0f, offset));
    }

    private void DrawFlatRiffle(Vector2 centre, Vector2 offset, float time)
    {
        if (!InView(centre, 125f))
        {
            return;
        }
        for (int i = 0; i < 17; i++)
        {
            float channel = i / 16f;
            float phase = (time * 0.22f + i * 0.311f) % 1f;
            float width = 4f + i % 5 * 2f;
            float fade = Mathf.Sin(phase * Mathf.Pi) * Mathf.Sin(channel * Mathf.Pi);
            Vector2 at = centre + offset + new Vector2(phase * 116f - 58f, (channel - 0.5f) * 34f + i % 4 * 2f);
            DrawLine(at.Round(), (at + new Vector2(width, width * 0.11f)).Round(), new Color("#bee0c3", fade * 0.59f));
        }
    }

    private static ArrayMesh BakeChannelBank(Vector2 centre, Vector2 radii)
    {
        const int step = 15;
        const int columns = WayWidth / step + 1;
        int rows = ChannelColours.Length;
        var vertices = new Vector2[rows * columns];
        var colours = new Color[vertices.Length];
        var indices = new int[(columns - 1) * (rows - 1) * 6];
        int index = 0;
        for (int column = 0; column < columns; column++)
        {
            float x = column * step;
            float unit = (x - centre.X) / radii.X;
            float edge = centre.Y + radii.Y * Mathf.Sqrt(Mathf.Max(0f, 1f - unit * unit));
            float cut = Mathf.Sin(x * 0.049f) * 2.2f + Mathf.Cos(x * 0.019f) * 1.7f;
            for (int row = 0; row < rows; row++)
            {
                int at = column * rows + row;
                var (depth, tint) = ChannelColours[row];
                vertices[at] = new Vector2(x, edge + depth + cut);
                colours[at] = new Color(tint, tint.A * (0.85f + 0.15f * Mathf.Sin(x * 0.08f)));
                if (column + 1 < columns && row + 1 < rows)
                {
                    indices[index++] = at;
                    indices[index++] = at + 1;
                    indices[index++] = at + rows;
                    indices[index++] = at + rows;
                    indices[index++] = at + 1;
                    indices[index++] = at + rows + 1;
                }
            }
        }
        return ShoreMesh(vertices, colours, indices);
    }

    private ArrayMesh BakeChannelReeds(Vector2 centre, Vector2 radii)
    {
        var points = new List<Vector2>();
        var colours = new List<Color>();
        var order = new List<int>();
        var stem = new Color("#747747");
        var leaf = new Color("#9c9859");
        var seedHead = new Color("#bb975a");
        foreach (Vector2 feet in TownSpatialView.WetlandReedFeet(centre, radii, WayWidth))
        {
            if (NearRoad(feet, 20f))
            {
                continue;
            }
            uint salt = TownGround.Hash((int)feet.X, (int)feet.Y, 236UL);
            int stems = 3 + (int)(salt % 5);
            for (int i = 0; i < stems; i++)
            {
                uint reed = TownGround.Hash((int)feet.X, i, salt);
                Vector2 root = (feet + new Vector2(i * 2 - stems, (int)(reed % 5) - 2)).Round();
                Vector2 tip = root + new Vector2((int)(reed >> 6) % 7 - 3, -7 - (int)((reed >> 11) % 10));
                Blade(root, tip, 0.65f, stem.Lightened((reed % 4) * 0.07f));
                Vector2 joint = root.Lerp(tip, 0.52f);
                Blade(joint, joint + new Vector2(i % 2 == 0 ? 4f : -4f, -4f), 0.6f, leaf);
                if (i % 2 == 0)
                {
                    Blade(tip + Vector2.Down * 3f, tip, 1.08f, seedHead);
                }
            }
        }
        return ShoreMesh(points.ToArray(), colours.ToArray(), order.ToArray());

        void Blade(Vector2 start, Vector2 end, float halfWidth, Color tint)
        {
            Vector2 across = (end - start).Orthogonal().Normalized() * halfWidth;
            int first = points.Count;
            points.Add(start - across);
            points.Add(start + across);
            points.Add(end);
            colours.Add(tint.Darkened(0.24f));
            colours.Add(tint.Darkened(0.24f));
            colours.Add(tint);
            order.Add(first);
            order.Add(first + 1);
            order.Add(first + 2);
        }
    }
}
