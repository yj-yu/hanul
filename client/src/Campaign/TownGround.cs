using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

/// <summary>
/// Composes the ground of a town plan once per visit (and again when its holder changes it): the region's battlefield
/// ground mottled by soft noise, the culture's paving on streets, lanes and the square with worn verges, water with a
/// foam edge and bridges across it, and tufts, flowers and pebbles strewn over open ground. Where the culture has a painted
/// ground (<c>assets/town/paving/&lt;culture&gt;.png</c>: street, square, lane and open ground side by side, seamless), those
/// textures replace the paving pieces and the region's ground, so every culture's town has its own floor. Presentation only.
/// </summary>
public static class TownGround
{
    public const int Tile = 16;
    private static readonly Color Tuft = new("#86b45a");
    private static readonly Color TuftDark = new("#4f7a3a");
    private static readonly Color[] Flowers = { new("#f2e27a"), new("#f0f0e8"), new("#e48aa0"), new("#9cb8f0") };
    private static readonly Color Pebble = new("#8c8070");
    private static readonly Color Foam = new("#dcecf0");
    private static readonly Color Deep = new("#3c6e8c");

    internal static bool HasSoftStreets(string? street) => street is "red_earth" or "moss" or "dirt" or "sand" or "snow";

    public static ImageTexture? Compose(TownPlan plan, TownSheets sheets, GroundArt? ground, string terrain, ulong seed, int[] occupancy, bool softStreets = false)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(sheets);
        ArgumentNullException.ThrowIfNull(occupancy);
        Image? baseTile = Rgba(ground?.Tile(terrain)?.GetImage());
        Image? painted = PaintedFloor(sheets.Culture);
        int pw = painted is null ? 0 : painted.GetHeight();
        Image? waterTile = Rgba(ground?.Tile("water")?.GetImage());
        Image sheet = sheets.PaintedImage;
        int width = plan.Width * Tile;
        int height = plan.Height * Tile;
        bool green = painted is null && terrain is "plain" or "river" or "forest" or "hills" or "jungle" or "coast" or "marsh";
        using var image = Image.CreateEmpty(width, height, false, Image.Format.Rgba8);
        Rect2I[] street = Sources(sheets, "street");
        Rect2I[] plaza = Sources(sheets, "plaza");
        Rect2I[] lane = Sources(sheets, "lane");
        bool[]? inside = plan.Walled ? plan.Inside() : null;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int tx = x / Tile;
                int ty = y / Tile;
                TownTile tile = plan[tx, ty];
                Color c = painted is not null ? painted.GetPixel(3 * pw + x % pw, y % pw)
                    : baseTile is null ? new Color("#6f9a4e") : baseTile.GetPixel(x % baseTile.GetWidth(), y % baseTile.GetHeight());
                float n = Noise(x / 26f, y / 22f, seed);
                float step = MathF.Floor((n - 0.5f) * 3f + Bayer(x, y)) / 3f;
                c = step >= 0 ? c.Lightened(step * 0.08f) : c.Darkened(-step * 0.1f);
                Rect2I[]? paving = tile switch
                {
                    TownTile.Road or TownTile.Gate or TownTile.Bridge => street,
                    TownTile.Plaza => plaza,
                    TownTile.Lane => lane,
                    _ => null,
                };
                if (tile is TownTile.Water or TownTile.Bridge)
                {
                    c = waterTile is null ? Deep : waterTile.GetPixel(x % waterTile.GetWidth(), y % waterTile.GetHeight());
                    int lx = x % Tile;
                    int ly = y % Tile;
                    bool shore = (ly < 2 && ty > 0 && !Wet(plan[tx, ty - 1])) || (ly > 13 && ty < plan.Height - 1 && !Wet(plan[tx, ty + 1]))
                        || (lx < 2 && tx > 0 && !Wet(plan[tx - 1, ty])) || (lx > 13 && tx < plan.Width - 1 && !Wet(plan[tx + 1, ty]));
                    if (shore && Hash(x, y, seed) % 4 != 0)
                    {
                        c = Foam;
                    }
                }
                else if (paving is { Length: > 0 })
                {
                    Rect2I src = paving[Hash(tx, ty, seed) % (uint)paving.Length];
                    // Outside the walls the main roads are packed earth with wheel ruts; inside they are paved.
                    bool country = tile == TownTile.Road && inside is not null && !inside[ty * plan.Width + tx];
                    int band = tile switch
                    {
                        TownTile.Plaza => 1,
                        TownTile.Lane => 2,
                        TownTile.Road when country => 2,
                        _ => 0,
                    };
                    Color p = painted is not null ? painted.GetPixel(band * pw + x % pw, y % pw) : sheet.GetPixel(src.Position.X + x % Tile, src.Position.Y + y % Tile);
                    if (p.A > 0.5f)
                    {
                        // Ragged, trodden verges where the paving meets open ground.
                        int lx = x % Tile;
                        int ly = y % Tile;
                        bool edge = (ly == 0 && ty > 0 && Open(plan[tx, ty - 1])) || (ly == Tile - 1 && ty < plan.Height - 1 && Open(plan[tx, ty + 1]))
                            || (lx == 0 && tx > 0 && Open(plan[tx - 1, ty])) || (lx == Tile - 1 && tx < plan.Width - 1 && Open(plan[tx + 1, ty]));
                        bool paved = tile is TownTile.Road or TownTile.Plaza or TownTile.Gate && !country;
                        bool softVerge = softStreets || country;
                        int kerb = paved || softVerge ? KerbDistance(plan, tx, ty, lx, ly) : 99;
                        if (softVerge)
                        {
                            if (kerb < 4)
                            {
                                float fringe = 2.5f + Noise(x / 6f, y / 6f, seed) * 2f;
                                p = c.Lerp(p, Mathf.SmoothStep(0.35f, fringe, kerb + 0.55f));
                            }
                            c = p;
                        }
                        else if (kerb == 0)
                        {
                            // A dressed stone kerb: a dark edge, a lit top, a joint every few stones.
                            c = (x + y) % 7 == 0 ? p.Darkened(0.45f) : p.Darkened(0.32f);
                        }
                        else if (kerb == 1)
                        {
                            c = (x + y) % 7 == 0 ? p.Darkened(0.3f) : p.Lightened(0.22f);
                        }
                        else
                        {
                            c = edge ? (Hash(x, y, seed) % 3 == 0 ? c.Lerp(p, 0.5f) : p.Darkened(0.2f)) : p;
                        }

                        // Worn tracks down the middle of the main roads: cart ruts outside, a smoother lane of stone inside.
                        if (tile == TownTile.Road && Rut(plan, tx, ty, lx, ly))
                        {
                            c = country ? c.Darkened(0.16f + 0.06f * Bayer(x, y)) : c.Lightened(0.05f);
                        }
                    }
                }
                else if (tile is TownTile.Wall or TownTile.Tower)
                {
                    c = c.Darkened(0.25f);
                }
                else if (!softStreets && Open(tile) && BesidePaving(plan, inside, tx, ty, x % Tile, y % Tile))
                {
                    // The kerb casts a thin shadow on the verge beside it.
                    c = c.Darkened(0.18f);
                }

                image.SetPixel(x, y, c);
            }
        }

        // Bridges laid over the water.
        if (sheets.Piece("bridge") is { } bridge)
        {
            var src = (Rect2I)bridge.Source;
            for (int ty = 0; ty < plan.Height; ty++)
            {
                for (int tx = 0; tx < plan.Width; tx++)
                {
                    if (plan[tx, ty] == TownTile.Bridge)
                    {
                        image.BlendRect(sheet, new Rect2I(src.Position, new Vector2I(Tile, Math.Min(src.Size.Y, Tile + 2))), new Vector2I(tx * Tile, ty * Tile - 1));
                    }
                }
            }
        }

        Strew(image, plan, occupancy, seed, green);
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }

    private static readonly Dictionary<string, Image?> Floors = new();

    /// <summary>The culture's painted floor strip (street, square, lane, open ground), or null when it has none.</summary>
    private static Image? PaintedFloor(string culture)
    {
        if (!Floors.TryGetValue(culture, out Image? image))
        {
            // Kept as raw PNGs (importer "keep"), so read the bytes rather than going through the resource loader.
            byte[] bytes = Godot.FileAccess.GetFileAsBytes($"res://assets/town/paving/{culture}.png");
            image = null;
            if (bytes.Length > 0)
            {
                var loaded = new Image();
                image = loaded.LoadPngFromBuffer(bytes) == Error.Ok ? Rgba(loaded) : null;
            }

            Floors[culture] = image;
        }

        return image;
    }

    private static bool Paved(TownPlan plan, bool[]? inside, int tx, int ty) =>
        plan.InBounds(tx, ty) && plan[tx, ty] is TownTile.Plaza or TownTile.Gate
        || (plan.InBounds(tx, ty) && plan[tx, ty] == TownTile.Road && (inside is null || inside[ty * plan.Width + tx]));

    /// <summary>How far a pixel of a paved tile is from an edge it shares with open ground (99 when none is near).</summary>
    private static int KerbDistance(TownPlan plan, int tx, int ty, int lx, int ly)
    {
        int d = 99;
        if (ty > 0 && Open(plan[tx, ty - 1]))
        {
            d = Math.Min(d, ly);
        }

        if (ty < plan.Height - 1 && Open(plan[tx, ty + 1]))
        {
            d = Math.Min(d, Tile - 1 - ly);
        }

        if (tx > 0 && Open(plan[tx - 1, ty]))
        {
            d = Math.Min(d, lx);
        }

        if (tx < plan.Width - 1 && Open(plan[tx + 1, ty]))
        {
            d = Math.Min(d, Tile - 1 - lx);
        }

        return d;
    }

    /// <summary>True for the pixel row of open ground right under a paved tile's kerb (the shadow side: below and right).</summary>
    private static bool BesidePaving(TownPlan plan, bool[]? inside, int tx, int ty, int lx, int ly) =>
        (ly == 0 && Paved(plan, inside, tx, ty - 1)) || (ly == 1 && Paved(plan, inside, tx, ty - 1) && (lx & 1) == 0)
        || (lx == 0 && Paved(plan, inside, tx - 1, ty));

    /// <summary>Two worn tracks along a main road, running the way the road runs.</summary>
    private static bool Rut(TownPlan plan, int tx, int ty, int lx, int ly)
    {
        bool across = tx > 0 && tx < plan.Width - 1 && plan[tx - 1, ty] == TownTile.Road && plan[tx + 1, ty] == TownTile.Road;
        bool down = ty > 0 && ty < plan.Height - 1 && plan[tx, ty - 1] == TownTile.Road && plan[tx, ty + 1] == TownTile.Road;
        if (across && !down)
        {
            return ly is 5 or 10;
        }

        return down && !across && lx is 5 or 10;
    }

    private static bool Wet(TownTile tile) => tile is TownTile.Water or TownTile.Bridge;

    private static bool Open(TownTile tile) => tile == TownTile.Open;

    private static Rect2I[] Sources(TownSheets sheets, string stem)
    {
        var list = new List<Rect2I>();
        for (int i = 0; i < 4 && sheets.Piece(stem + i) is { } piece; i++)
        {
            list.Add((Rect2I)piece.Source);
        }

        return list.ToArray();
    }

    /// <summary>Tufts and flowers on open ground, pebbles on the lanes; never under a structure.</summary>
    private static void Strew(Image image, TownPlan plan, int[] occupancy, ulong seed, bool green)
    {
        var rng = new Random(unchecked((int)(seed * 2654435761UL)));
        int count = image.GetWidth() * image.GetHeight() / 90;
        for (int i = 0; i < count; i++)
        {
            int x = rng.Next(2, image.GetWidth() - 2);
            int y = rng.Next(4, image.GetHeight() - 2);
            int kind = rng.Next(10);
            int tx = x / Tile;
            int ty = y / Tile;
            int index = ty * plan.Width + tx;
            TownTile tile = plan.Tiles[index];
            if (occupancy[index] != 0 || tile is TownTile.Water or TownTile.Bridge or TownTile.Wall or TownTile.Tower)
            {
                continue;
            }

            if (tile == TownTile.Lane)
            {
                if (kind < 2)
                {
                    image.SetPixel(x, y, Pebble);
                    image.SetPixel(x + 1, y, Pebble.Lightened(0.2f));
                }

                continue;
            }

            if (tile != TownTile.Open)
            {
                continue;
            }

            if (!green)
            {
                if (kind < 3)
                {
                    image.SetPixel(x, y, Pebble);
                }

                continue;
            }

            if (kind < 6)
            {
                image.SetPixel(x, y, TuftDark);
                image.SetPixel(x - 1, y - 1, Tuft);
                image.SetPixel(x + 1, y - 1, Tuft);
                image.SetPixel(x, y - 2, Tuft.Lightened(0.15f));
            }
            else if (kind < 8)
            {
                Color petal = Flowers[rng.Next(Flowers.Length)];
                image.SetPixel(x, y, TuftDark);
                image.SetPixel(x, y - 1, petal);
            }
        }
    }

    private static Image? Rgba(Image? image)
    {
        if (image is not null && image.GetFormat() != Image.Format.Rgba8)
        {
            image = (Image)image.Duplicate();
            image.Convert(Image.Format.Rgba8);
        }

        return image;
    }

    internal static float Bayer(int x, int y)
    {
        ReadOnlySpan<int> m = stackalloc int[] { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
        return (m[(y & 3) * 4 + (x & 3)] + 0.5f) / 16f;
    }

    public static uint Hash(int x, int y, ulong seed)
    {
        unchecked
        {
            uint h = (uint)x * 374761393u + (uint)y * 668265263u + (uint)seed * 2246822519u;
            h = (h ^ (h >> 13)) * 1274126177u;
            return h ^ (h >> 16);
        }
    }

    /// <summary>Smooth value noise in 0..1.</summary>
    internal static float Noise(float x, float y, ulong seed)
    {
        int x0 = (int)MathF.Floor(x);
        int y0 = (int)MathF.Floor(y);
        float fx = x - x0;
        float fy = y - y0;
        fx = fx * fx * (3 - 2 * fx);
        fy = fy * fy * (3 - 2 * fy);
        float V(int i, int j) => (Hash(i, j, seed) & 0xffff) / 65535f;
        float a = V(x0, y0) + (V(x0 + 1, y0) - V(x0, y0)) * fx;
        float b = V(x0, y0 + 1) + (V(x0 + 1, y0 + 1) - V(x0, y0 + 1)) * fx;
        return a + (b - a) * fy;
    }
}
