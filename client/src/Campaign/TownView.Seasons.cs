using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

/// <summary>
/// The season on the town's ground: in winter snow lies over the open ground and the verges (thin on the trodden
/// streets) and caps every roof and ledge; in the rainy summer the streets darken and puddles mirror the sky, rings
/// spreading in them while it rains. Presentation only.
/// </summary>
public sealed partial class TownView
{
    private static readonly Color SnowLit = new("#f4f8ff");
    private static readonly Color SnowShade = new("#b9c8e0");
    private static readonly Color SnowEdge = new("#8fa2c4");
    private static readonly Color WetTint = new(0.08f, 0.12f, 0.2f, 0.2f);
    private static readonly Color PuddleSky = new("#7f97b4");
    private static readonly Color PuddleRim = new("#3d4a5c");

    private readonly Dictionary<(Texture2D, Rect2), ImageTexture?> _caps = new();
    private readonly List<Vector2> _puddles = new();
    private ImageTexture? _snowGround;
    private TownPlan? _seasonFor;
    private float _snow;
    private float _wetness;

    /// <summary>Screenshot tooling: a season id the town is dressed in instead of the calendar's, or null.</summary>
    public static string? SeasonOverride { get; set; }

    /// <summary>Eases snow and wetness toward the season's, so walking into town in a new season they settle in.</summary>
    private void UpdateSeasonGround(double delta)
    {
        string season = SeasonOverride ?? _run?.World.CurrentSeason?.Id ?? string.Empty;
        float snowGoal = season.EndsWith("winter", StringComparison.Ordinal) ? 1f : 0f;
        float wetGoal = season.EndsWith("summer", StringComparison.Ordinal) ? 1f : 0f;
        if (_seasonFor != _plan)
        {
            // A new town (or a screenshot): start settled.
            _snow = snowGoal;
            _wetness = wetGoal;
            _seasonFor = _plan;
            _snowGround = null;
            BuildSeasonPuddles();
        }

        _snow = Mathf.MoveToward(_snow, snowGoal, (float)delta / 20f);
        _wetness = Mathf.MoveToward(_wetness, wetGoal, (float)delta / 20f);
        if (_snow > 0.01f && _snowGround is null && _plan is { } plan && _run is { } run)
        {
            _snowGround = BuildTownSnow(plan, run.World.Seed * 977 + (ulong)_region);
        }
    }

    private static ImageTexture BuildTownSnow(TownPlan plan, ulong seed)
    {
        int w = plan.Width * Tile;
        int h = plan.Height * Tile;
        var pixels = new byte[w * h * 4];
        var cover = new bool[w * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                TownTile tile = plan[x / Tile, y / Tile];
                // Open ground drifts deep; streets are trodden to slush, the square swept in its middle.
                float threshold = tile switch
                {
                    TownTile.Open => 0.32f,
                    TownTile.Lane => 0.58f,
                    TownTile.Road or TownTile.Gate => 0.66f,
                    TownTile.Plaza => 0.7f,
                    _ => 2f,
                };
                if (threshold < 1f)
                {
                    cover[y * w + x] = Noise(seed, x / 9f, y / 7f) * 0.7f + Noise(seed + 7, x / 3f, y / 3f) * 0.3f > threshold;
                }
            }
        }

        byte[] lit = SnowPixel(SnowLit, 0.95f);
        byte[] shade = SnowPixel(SnowShade, 0.95f);
        byte[] sideShade = SnowPixel(SnowShade, 0.85f);
        byte[] footShade = SnowPixel(SnowEdge, 0.85f);
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int pixel = y * w + x;
                if (!cover[pixel])
                {
                    continue;
                }

                bool top = y == 0 || !cover[pixel - w];
                bool foot = y == h - 1 || !cover[pixel + w];
                bool side = x == 0 || x == w - 1 || !cover[pixel - 1] || !cover[pixel + 1];
                // Lit from the top-left: drifts catch light on their upper edge and shade at the foot.
                byte[] snow = foot ? footShade : side ? sideShade : top || (x + y * 3) % 11 != 0 ? lit : shade;
                snow.AsSpan().CopyTo(pixels.AsSpan(pixel * 4, 4));
            }
        }

        using Image image = Image.CreateFromData(w, h, false, Image.Format.Rgba8, pixels);
        return ImageTexture.CreateFromImage(image);

        static byte[] SnowPixel(Color color, float alpha) =>
            [(byte)(color.R * 255f), (byte)(color.G * 255f), (byte)(color.B * 255f), (byte)(alpha * 255f)];
    }

    private void BuildSeasonPuddles()
    {
        _puddles.Clear();
        if (_plan is not { } plan || _run is null)
        {
            return;
        }

        ulong seed = _run.World.Seed * 977 + (ulong)_region;
        // Puddles in the low spots of the streets and the square.
        var random = new Random((int)(seed % int.MaxValue));
        for (int ty = 0; ty < plan.Height; ty++)
        {
            for (int tx = 0; tx < plan.Width; tx++)
            {
                if (plan[tx, ty] is TownTile.Road or TownTile.Lane or TownTile.Plaza && random.Next(9) == 0)
                {
                    _puddles.Add(new Vector2(tx * Tile + 3 + random.Next(Tile - 6), ty * Tile + 3 + random.Next(Tile - 6)));
                }
            }
        }
    }

    /// <summary>Snow and wet over the ground, under everything that stands on it.</summary>
    private void PaintSeasonGround(Node2D canvas, Rect2 view)
    {
        if (_snow > 0.01f && _snowGround is not null)
        {
            canvas.DrawTexture(_snowGround, Vector2.Zero, new Color(1f, 1f, 1f, _snow));
        }

        PaintFloodPools(canvas, view);

        if (_wetness <= 0.01f || _plan is null)
        {
            return;
        }

        canvas.DrawRect(new Rect2(Vector2.Zero, new Vector2(_plan.Width * Tile, _plan.Height * Tile)), new Color(WetTint, WetTint.A * _wetness));
        bool raining = _wetness > 0.5f;
        foreach (Vector2 p in _puddles)
        {
            if (!view.HasPoint(p))
            {
                continue;
            }

            float r = 3f + (p.X * 7 + p.Y * 3) % 3;
            DrawFlatEllipse(canvas, p, r + 1f, new Color(PuddleRim, 0.5f * _wetness));
            DrawFlatEllipse(canvas, p, r, new Color(PuddleSky, 0.7f * _wetness));
            canvas.DrawRect(new Rect2(p + new Vector2(-r * 0.5f, -1), new Vector2(r * 0.6f, 1)), new Color(1f, 1f, 1f, 0.35f * _wetness));
            if (raining)
            {
                // A drop lands now and then: a ring opens and fades.
                float t = (_time * 0.9f + p.X * 0.37f + p.Y * 0.11f) % 1.6f;
                if (t < 1f)
                {
                    canvas.DrawSetTransform(p, 0f, new Vector2(1f, 0.45f));
                    canvas.DrawArc(Vector2.Zero, 1f + t * r, 0, Mathf.Tau, 14, new Color(0.85f, 0.92f, 1f, (1f - t) * 0.6f * _wetness), 1f);
                    canvas.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
                }
            }
        }
    }

    private static void DrawFlatEllipse(Node2D canvas, Vector2 at, float radius, Color colour)
    {
        canvas.DrawSetTransform(at, 0f, new Vector2(1f, 0.45f));
        canvas.DrawCircle(Vector2.Zero, radius, colour);
        canvas.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }

    /// <summary>Snow on a structure's roofs and ledges: a blanket over the topmost surface of each column, a crust on every lower ledge.</summary>
    private void PaintSnowCap(Node2D canvas, Placed placed)
    {
        if (_snow <= 0.01f || placed.Flat)
        {
            return;
        }

        TownSprite sprite = placed.Sprite;
        if (CapOf(sprite) is not { } cap)
        {
            return;
        }

        Rect2 src = new(Vector2.Zero, sprite.Source.Size);
        if (sprite.Mirrored)
        {
            src = new Rect2(src.Size.X, 0, -src.Size.X, src.Size.Y);
        }

        canvas.DrawTextureRectRegion(cap, new Rect2(placed.Position, sprite.Source.Size), src, new Color(1f, 1f, 1f, _snow));
    }

    private ImageTexture? CapOf(TownSprite sprite)
    {
        if (_caps.TryGetValue((sprite.Sheet, sprite.Source), out ImageTexture? known))
        {
            return known;
        }

        if (!_sheetImages.TryGetValue(sprite.Sheet, out Image? sheet))
        {
            sheet = sprite.Sheet.GetImage();
            _sheetImages[sprite.Sheet] = sheet;
        }

        ImageTexture? cap = null;
        if (sheet is not null)
        {
            var r = (Rect2I)sprite.Source;
            var image = Image.CreateEmpty(r.Size.X, r.Size.Y, false, Image.Format.Rgba8);
            bool Solid(int x, int y) => x >= 0 && y >= 0 && x < r.Size.X && y < r.Size.Y && sheet.GetPixel(r.Position.X + x, r.Position.Y + y).A > 0.5f;
            int feet = Math.Min(sprite.Feet, r.Size.Y) - 3;
            for (int x = 0; x < r.Size.X; x++)
            {
                for (int y = 0; y < feet; y++)
                {
                    if (!Solid(x, y) || Solid(x, y - 1))
                    {
                        continue;
                    }

                    // The pixel is open to the sky. The topmost surface of a column (the roof) takes a blanket that
                    // thins into a dither; a lower ledge or sill only a crust.
                    bool roof = true;
                    for (int above = y - 1; above >= 0; above--)
                    {
                        if (Solid(x, above))
                        {
                            roof = false;
                            break;
                        }
                    }

                    int deep = roof ? Math.Min(9, Math.Max(2, (feet - y) / 4)) : 2;
                    for (int d = 0; d < deep + 3 && y + d < feet && Solid(x, y + d); d++)
                    {
                        bool solid = d < deep;
                        bool dither = !solid && d < deep + 2 && (x + d) % 2 == 0 && Lattice(9, x, y + d) > 0.35f;
                        if (solid || dither)
                        {
                            Color c = d == 0 ? SnowLit : solid && d < deep - 1 ? ((x + y + d) % 7 == 0 ? SnowShade : SnowLit) : SnowShade;
                            image.SetPixel(x, y + d, c);
                        }
                        else if (d == deep && (x % 3) != 1)
                        {
                            image.SetPixel(x, y + d, new Color(SnowEdge, 0.7f));
                        }
                    }
                }
            }

            cap = ImageTexture.CreateFromImage(image);
        }

        _caps[(sprite.Sheet, sprite.Source)] = cap;
        return cap;
    }

    /// <summary>Smooth value noise in 0..1, from a hash of the lattice corners.</summary>
    private static float Noise(ulong seed, float x, float y)
    {
        int x0 = (int)MathF.Floor(x);
        int y0 = (int)MathF.Floor(y);
        float fx = x - x0;
        float fy = y - y0;
        fx = fx * fx * (3 - 2 * fx);
        fy = fy * fy * (3 - 2 * fy);
        float a = Lattice(seed, x0, y0);
        float b = Lattice(seed, x0 + 1, y0);
        float c = Lattice(seed, x0, y0 + 1);
        float d = Lattice(seed, x0 + 1, y0 + 1);
        return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
    }

    private static float Lattice(ulong seed, int x, int y)
    {
        ulong h = seed ^ ((ulong)(uint)x * 0x9E3779B97F4A7C15UL) ^ ((ulong)(uint)y * 0xC2B2AE3D27D4EB4FUL);
        h ^= h >> 33;
        h *= 0xFF51AFD7ED558CCDUL;
        h ^= h >> 33;
        return (h & 0xFFFF) / 65535f;
    }
}
