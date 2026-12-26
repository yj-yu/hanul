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
    private ArrayMesh? _flatChannelWater;
    private Texture2D? _flatChannelWaterTile;
    private const int ReedWindFrames = 24;
    private const float ReedWindPeriod = 4.8f;
    private readonly ArrayMesh?[] _flatChannelReeds = new ArrayMesh?[ReedWindFrames];
    private ArrayMesh? _stillChannelReeds;

    private void DrawFlatChannel(Vector2 centre, Vector2 radii, Vector2 offset)
    {
        Texture2D? tile = _waterTile;
        if (_flatChannelWater is null || _flatChannelWaterTile != tile)
        {
            _flatChannelWaterTile = tile;
            _flatChannelWater = BakeShoreFill(tile is null ? EllipseOutline : TexturedEllipseOutline, centre, radii, tile);
        }
        DrawMesh(_flatChannelWater, tile, new Transform2D(0f, centre + offset),
            tile is null ? new Color("#406e67") : new Color("#89c8b0"));

        _flatChannelBank ??= BakeChannelBank(centre, radii);
        DrawMesh(_flatChannelBank, texture: null, transform: new Transform2D(0f, offset));
        bool still = UiFx.Still || GameOptions.LowGraphics;
        float time = still ? 0f : _time;
        var view = new Rect2(-offset, new Vector2(Width, Height)).Grow(2f);
        DrawFlatRiffle(centre + new Vector2(-WayWidth * 0.25f, radii.Y * 0.70f), offset, time, view);
        DrawFlatRiffle(centre + new Vector2(WayWidth * 0.23f, radii.Y * 0.56f), offset, time + 2f, view);

        DrawChannelDrift(centre, radii, offset, time);
        int frame = (int)(time / ReedWindPeriod * ReedWindFrames) % ReedWindFrames;
        ArrayMesh reeds = still
            ? _stillChannelReeds ??= BakeChannelReeds(centre, radii, null)
            : _flatChannelReeds[frame] ??= BakeChannelReeds(centre, radii, frame * Mathf.Tau / ReedWindFrames);
        DrawMesh(reeds, texture: null, transform: new Transform2D(0f, offset));
    }

    private void DrawChannelDrift(Vector2 centre, Vector2 radii, Vector2 offset, float time)
    {
        const int count = 32;
        for (int i = 0; i < count; i++)
        {
            uint seed = TownGround.Hash(i, 0, 1943UL);
            float drift = (time / (8f + seed % 4) + (seed >> 6) % 113 / 113f) % 1f;
            float x = (i + 0.2f) * WayWidth / count + (drift - 0.5f) * 117f;
            float axis = (x - centre.X) / radii.X;
            float bank = centre.Y + radii.Y * Mathf.Sqrt(Mathf.Max(0f, 1f - axis * axis));
            Vector2 at = new(x, bank - 20f - (seed >> 15) % 32f + Mathf.Sin(drift * Mathf.Tau) * 3f);
            if (x < 0f || x > WayWidth || !InView(at, 8f))
            {
                continue;
            }

            float fade = Mathf.Sin(drift * Mathf.Pi);
            Vector2 pixel = (at + offset).Round();
            DrawRect(new Rect2(pixel, new Vector2(3f, 1f)), new Color("#a1a16a", 0.72f * fade));
            DrawRect(new Rect2(pixel + Vector2.Left, Vector2.One), new Color("#cad191", 0.66f * fade));
            DrawLine(pixel - new Vector2(8f, 0f), pixel + Vector2.Left * 3f, new Color("#a2c6b3", 0.37f * fade));
        }
    }

    private void DrawFlatRiffle(Vector2 centre, Vector2 offset, float time, Rect2 view)
    {
        // A stroke can move 58px either side of its origin and extend up to 12px downstream.
        if (!view.Intersects(new Rect2(centre - new Vector2(58f, 17f), new Vector2(128f, 42f))))
        {
            return;
        }
        for (int i = 0; i < 17; i++)
        {
            float channel = i / 16f;
            float phase = (time * 0.22f + i * 0.311f) % 1f;
            float width = 4f + i % 5 * 2f;
            Vector2 ripple = new(phase * 116f - 58f, (channel - 0.5f) * 34f + i % 4 * 2f);
            Vector2 at = centre + ripple;
            Vector2 span = new(width, width * 0.11f);
            if (!view.Intersects(new Rect2(at, span)))
            {
                continue;
            }

            float fade = Mathf.Sin(phase * Mathf.Pi) * Mathf.Sin(channel * Mathf.Pi);
            Vector2 screen = centre + offset + ripple;
            DrawLine(screen.Round(), (screen + span).Round(), new Color("#bee0c3", fade * 0.59f));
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

    private ArrayMesh BakeChannelReeds(Vector2 centre, Vector2 radii, float? phase)
    {
        var points = new List<Vector2>();
        var colours = new List<Color>();
        var order = new List<int>();
        var stem = new Color("#747747");
        var leaf = new Color("#9c9859");
        var seedHead = new Color("#bb975a");
        foreach (Vector2 feet in TownSpatialView.WetlandReedFeet(centre, radii, WayWidth))
        {
            if (NearRoad(feet, 20f) || _ford?.BankDistance(feet) < 6f)
            {
                continue;
            }
            uint salt = TownGround.Hash((int)feet.X, (int)feet.Y, 236UL);
            float gust = phase is float wind
                ? 2.4f * Mathf.Sin(wind - feet.X * 0.019f) + 0.62f * Mathf.Sin(wind * 2f - feet.X * 0.061f)
                : 0f;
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

                void Blade(Vector2 start, Vector2 end, float halfWidth, Color tint)
                {
                    float height = root.Y - tip.Y;
                    AddBlade(Bend(start), Bend(end), halfWidth, tint);

                    Vector2 Bend(Vector2 vertex)
                    {
                        float rise = Mathf.Clamp((root.Y - vertex.Y) / height, 0f, 1f);
                        return vertex + Vector2.Right * (gust * rise * rise * height / 13f);
                    }
                }
            }
        }
        return ShoreMesh(points.ToArray(), colours.ToArray(), order.ToArray());

        void AddBlade(Vector2 start, Vector2 end, float halfWidth, Color tint)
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
