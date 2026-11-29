using Godot;

namespace Hanul.Client.Campaign;

/// <summary>
/// Composes the ground of a walkable town once per visit: the region's battlefield ground (grass, steppe, sand ...)
/// mottled by soft noise, a worn earth street (paved in seats and rich towns) with ragged verges and wheel ruts,
/// a beach and sea along a port, and tufts, flowers and pebbles strewn round the buildings. Presentation only.
/// </summary>
public static class TownGround
{
    private static readonly Color Tuft = new("#86b45a");
    private static readonly Color TuftDark = new("#4f7a3a");
    private static readonly Color[] Flowers = { new("#f2e27a"), new("#f0f0e8"), new("#e48aa0"), new("#9cb8f0") };
    private static readonly Color Pebble = new("#8c8070");
    private static readonly Color Foam = new("#dcecf0");

    /// <summary>Everything the composer needs to know about the town.</summary>
    public readonly record struct Spec(
        int Width,
        int Height,
        int StreetTop,
        int StreetBottom,
        string Terrain,
        bool Coast,
        bool Paved,
        ulong Seed,
        IReadOnlyList<Rect2> Solids);

    public static ImageTexture? Compose(Spec spec, GroundArt? ground, TownArt town)
    {
        ArgumentNullException.ThrowIfNull(town);
        Image? baseTile = ground?.Tile(spec.Terrain)?.GetImage();
        Image? roadTile = ground?.Tile("road")?.GetImage();
        Image? waterTile = ground?.Tile("water")?.GetImage();
        Image? sheet = town.Sheet.GetImage();
        if (baseTile is null || roadTile is null || sheet is null)
        {
            return null;
        }

        baseTile = Rgba(baseTile);
        roadTile = Rgba(roadTile);
        waterTile = waterTile is null ? null : Rgba(waterTile);
        sheet = Rgba(sheet);
        Rect2I cobble = (Rect2I)town.Get("ground_cobble").Source;
        Rect2I sand = (Rect2I)town.Get("ground_sand").Source;
        bool green = spec.Terrain is "plain" or "river" or "forest" or "hills" or "jungle" or "coast";

        var image = Image.CreateEmpty(spec.Width, spec.Height, false, Image.Format.Rgba8);
        int shoreY = spec.Height - 30;
        for (int y = 0; y < spec.Height; y++)
        {
            for (int x = 0; x < spec.Width; x++)
            {
                Color c = baseTile.GetPixel(x % baseTile.GetWidth(), y % baseTile.GetHeight());

                // Soft light and shade patches, posterised through a 4x4 Bayer so they stay pixel art.
                float n = Noise(x / 26f, y / 22f, spec.Seed);
                float step = MathF.Floor((n - 0.5f) * 3f + Bayer(x, y)) / 3f;
                c = step >= 0 ? c.Lightened(step * 0.08f) : c.Darkened(-step * 0.1f);

                // The street: ragged verges, a darker lip at the edge and two wheel ruts down a dirt road.
                float top = spec.StreetTop + 1 + (Noise(x / 6f, 3.1f, spec.Seed) - 0.5f) * 5f;
                float bottom = spec.StreetBottom - 1 + (Noise(x / 6f, 7.7f, spec.Seed) - 0.5f) * 5f;
                if (y >= top && y < bottom)
                {
                    Color road = spec.Paved
                        ? sheet.GetPixel(cobble.Position.X + x % cobble.Size.X, cobble.Position.Y + y % cobble.Size.Y)
                        : roadTile.GetPixel(x % roadTile.GetWidth(), y % roadTile.GetHeight());
                    if (y - top < 1.5f || bottom - y < 1.5f)
                    {
                        road = road.Darkened(0.18f);
                    }
                    else if (!spec.Paved && (Math.Abs(y - (spec.StreetTop + 10)) < 1 || Math.Abs(y - (spec.StreetBottom - 10)) < 1) && Hash(x / 3, y, spec.Seed) % 5 != 0)
                    {
                        road = road.Darkened(0.12f);
                    }

                    c = road;
                }
                else if (y >= top - 2 && y < bottom + 2 && Hash(x, y, spec.Seed) % 3 == 0)
                {
                    // Trodden grass on the verge.
                    c = c.Lerp(roadTile.GetPixel(x % roadTile.GetWidth(), y % roadTile.GetHeight()), 0.5f);
                }

                if (spec.Coast)
                {
                    float wave = shoreY + (Noise(x / 18f, 1.7f, spec.Seed) - 0.5f) * 8f;
                    if (y >= wave + 12 && waterTile is not null)
                    {
                        c = waterTile.GetPixel(x % waterTile.GetWidth(), y % waterTile.GetHeight());
                        if (y < wave + 14 && Hash(x, 0, spec.Seed) % 4 != 0)
                        {
                            c = Foam;
                        }
                    }
                    else if (y >= wave)
                    {
                        c = sheet.GetPixel(sand.Position.X + x % sand.Size.X, sand.Position.Y + y % sand.Size.Y);
                    }
                }

                image.SetPixel(x, y, c);
            }
        }

        Strew(image, spec, green);
        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>Tufts and flowers on open ground, pebbles on the dirt street; never under a building.</summary>
    private static void Strew(Image image, Spec spec, bool green)
    {
        var rng = new Random(unchecked((int)(spec.Seed * 2654435761UL)));
        int count = spec.Width * spec.Height / 260;
        for (int i = 0; i < count; i++)
        {
            int x = rng.Next(2, spec.Width - 2);
            int y = rng.Next(4, spec.Height - 2);
            int kind = rng.Next(10);
            if (Covered(spec, x, y) || (spec.Coast && y > spec.Height - 40))
            {
                continue;
            }

            bool street = y > spec.StreetTop + 2 && y < spec.StreetBottom - 2;
            if (street)
            {
                if (!spec.Paved && kind < 3)
                {
                    image.SetPixel(x, y, Pebble);
                    image.SetPixel(x + 1, y, Pebble.Lightened(0.2f));
                }

                continue;
            }

            if (y > spec.StreetTop - 3 && y < spec.StreetBottom + 3)
            {
                continue;
            }

            if (!green)
            {
                if (kind < 2)
                {
                    image.SetPixel(x, y, Pebble);
                }

                continue;
            }

            if (kind < 6)
            {
                // A tuft: two or three blades with a dark root.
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

    private static bool Covered(Spec spec, int x, int y)
    {
        foreach (Rect2 solid in spec.Solids)
        {
            if (solid.Grow(2).HasPoint(new Vector2(x, y)))
            {
                return true;
            }
        }

        return false;
    }

    private static Image Rgba(Image image)
    {
        if (image.GetFormat() != Image.Format.Rgba8)
        {
            image = (Image)image.Duplicate();
            image.Convert(Image.Format.Rgba8);
        }

        return image;
    }

    private static float Bayer(int x, int y)
    {
        ReadOnlySpan<int> m = stackalloc int[] { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
        return (m[(y & 3) * 4 + (x & 3)] + 0.5f) / 16f;
    }

    private static uint Hash(int x, int y, ulong seed)
    {
        unchecked
        {
            uint h = (uint)x * 374761393u + (uint)y * 668265263u + (uint)seed * 2246822519u;
            h = (h ^ (h >> 13)) * 1274126177u;
            return h ^ (h >> 16);
        }
    }

    /// <summary>Smooth value noise in 0..1.</summary>
    private static float Noise(float x, float y, ulong seed)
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
