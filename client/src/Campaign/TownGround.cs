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
    private static readonly Color HarbourShallow = new("#478777");
    private static readonly Color HarbourDeep = new("#193e51");
    private static readonly Color HarbourFoam = new("#a5beb0");

    internal static bool HasSoftStreets(string? street) => street is "red_earth" or "moss" or "dirt" or "sand" or "snow";

    public static ImageTexture? Compose(TownPlan plan, TownSheets sheets, GroundArt? ground, string terrain, ulong seed, int[] occupancy, bool softStreets = false)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(sheets);
        ArgumentNullException.ThrowIfNull(occupancy);
        using Image? baseImage = Rgba(ground?.Tile(terrain)?.GetImage());
        RgbaPixels? baseTile = baseImage is null ? null : new RgbaPixels(baseImage);
        Image? paintedImage = PaintedFloor(sheets.Culture);
        RgbaPixels? painted = paintedImage is null ? null : new RgbaPixels(paintedImage);
        int pw = painted?.Height ?? 0;
        byte[]? harbourDepth = sheets.Culture == "haein_tidecourt" ? HarbourDepth(plan) : null;
        using Image? waterImage = harbourDepth is null ? Rgba(ground?.Tile("water")?.GetImage()) : null;
        RgbaPixels? waterTile = waterImage is null ? null : new RgbaPixels(waterImage);
        Image sheet = sheets.PaintedImage;
        RgbaPixels sheetPixels = painted is null ? new RgbaPixels(sheet) : default;
        int width = plan.Width * Tile;
        int height = plan.Height * Tile;
        bool green = painted is null && terrain is "plain" or "river" or "forest" or "hills" or "jungle" or "coast" or "marsh";
        var pixels = GC.AllocateUninitializedArray<byte>(width * height * 4);
        var fallback = new Color("#6f9a4e");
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
                Color c = painted is { } floor ? floor.At(3 * pw + x % pw, y % pw)
                    : baseTile is { } tilePixels ? tilePixels.Repeat(x, y) : fallback;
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
                    c = harbourDepth is not null ? HarbourColour(harbourDepth, plan, x, y, n, seed)
                        : waterTile is { } water ? water.Repeat(x, y) : Deep;
                    int lx = x % Tile;
                    int ly = y % Tile;
                    bool shore = (ly < 2 && ty > 0 && !Wet(plan[tx, ty - 1])) || (ly > 13 && ty < plan.Height - 1 && !Wet(plan[tx, ty + 1]))
                        || (lx < 2 && tx > 0 && !Wet(plan[tx - 1, ty])) || (lx > 13 && tx < plan.Width - 1 && !Wet(plan[tx + 1, ty]));
                    if (shore && Hash(x, y, seed) % 4 != 0)
                    {
                        c = harbourDepth is null ? Foam : c.Lerp(HarbourFoam, 0.64f + 0.2f * n);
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
                    Color p = painted is { } pavingArt ? pavingArt.At(band * pw + x % pw, y % pw)
                        : sheetPixels.At(src.Position.X + x % Tile, src.Position.Y + y % Tile);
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

                int offset = (y * width + x) * 4;
                pixels[offset] = Pack(c.R);
                pixels[offset + 1] = Pack(c.G);
                pixels[offset + 2] = Pack(c.B);
                pixels[offset + 3] = Pack(c.A);
            }
        }

        using Image image = Image.CreateFromData(width, height, false, Image.Format.Rgba8, pixels);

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

    // Short distance to the nearest bank, measured once on the town grid before drawing pixels.
    // Sampling between tile centers keeps the depth bands continuous through canals and bends.
    private static byte[] HarbourDepth(TownPlan plan)
    {
        const byte far = 4;
        int stride = plan.Width;
        var depth = new byte[plan.Width * plan.Height];
        for (int y = 0; y < plan.Height; y++)
        {
            for (int x = 0; x < stride; x++)
            {
                if (!Wet(plan[x, y]))
                {
                    continue;
                }

                int i = y * stride + x;
                int west = x == 0 ? far : depth[i - 1] + 1;
                int north = y == 0 ? far : depth[i - stride] + 1;
                depth[i] = (byte)Math.Min(far, Math.Min(west, north));
            }
        }

        for (int y = plan.Height - 1; y >= 0; y--)
        {
            for (int x = stride - 1; x >= 0; x--)
            {
                int i = y * stride + x;
                int east = x == stride - 1 ? far : depth[i + 1] + 1;
                int south = y == plan.Height - 1 ? far : depth[i + stride] + 1;
                depth[i] = (byte)Math.Min(depth[i], Math.Min(east, south));
            }
        }

        return depth;
    }

    private static Color HarbourColour(byte[] depths, TownPlan plan, int x, int y, float grain, ulong seed)
    {
        float sx = Mathf.Clamp((x + 0.5f) / Tile - 0.5f, 0f, plan.Width - 1);
        float sy = Mathf.Clamp((y + 0.5f) / Tile - 0.5f, 0f, plan.Height - 1);
        int left = (int)sx;
        int top = (int)sy;
        int right = Math.Min(left + 1, plan.Width - 1);
        int bottom = Math.Min(top + 1, plan.Height - 1);
        float acrossTop = Mathf.Lerp(depths[top * plan.Width + left], depths[top * plan.Width + right], sx - left);
        float acrossBottom = Mathf.Lerp(depths[bottom * plan.Width + left], depths[bottom * plan.Width + right], sx - left);
        float depth = Mathf.Lerp(acrossTop, acrossBottom, sy - top);
        float ink = Mathf.SmoothStep(0.56f, 3.1f, depth + (grain - 0.5f) * 0.31f);
        Color water = HarbourShallow.Lerp(HarbourDeep, ink);

        float band = Noise(x / 63f, (y + x * 0.087f) / 7f, seed + 2971);
        float crest = Mathf.SmoothStep(0.55f, 0.83f, band + Bayer(x, y) * 0.09f);
        return water.Darkened(0.10f * (1f - band)).Lightened(crest * (0.075f + 0.035f * ink));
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

    // Match Godot's RGBA8 Image.SetPixel conversion so the packed ground keeps the original colours.
    private static byte Pack(float value) => (byte)Math.Clamp(value * 255.0, 0.0, 255.0);

    private readonly record struct RgbaPixels(byte[] Data, int Width, int Height)
    {
        internal RgbaPixels(Image image) : this(image.GetData(), image.GetWidth(), image.GetHeight()) { }

        internal Color Repeat(int x, int y) => At(x % Width, y % Height);

        internal Color At(int x, int y)
        {
            int start = (y * Width + x) * 4;
            return new Color((float)(Data[start] / 255.0), (float)(Data[start + 1] / 255.0),
                (float)(Data[start + 2] / 255.0), (float)(Data[start + 3] / 255.0));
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
