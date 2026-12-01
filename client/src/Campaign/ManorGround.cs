using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// The manor's ground, composed once per layout: the region's battlefield ground mottled by soft noise, trodden paths
/// that wind from every door to the lane down from the hall (found round the buildings, so they grow as the lord
/// builds), tufts and flowers strewn over the grass, and the wild land beyond the lord's reach darkened under woods.
/// Also lists the trees, bushes and stones that stand on free tiles. Presentation only.
/// </summary>
public static class ManorGround
{
    private const int Tile = ManorField.Tile;
    private static readonly Color Dirt = new("#a8865a");
    private static readonly Color DirtDark = new("#8a6a44");
    private static readonly Color DirtLight = new("#c4a272");
    private static readonly Color Tuft = new("#4f7a34");
    private static readonly Color TuftDark = new("#3c5e28");
    private static readonly Color[] Flowers = { new("#f4e27a"), new("#f2a8c0"), new("#e8eef4"), new("#c890e0"), new("#f0905a") };

    /// <summary>The composed ground, which tiles are paths, and the decorations standing on free tiles (feet, piece name).</summary>
    public sealed record Layout(ImageTexture Texture, bool[] Paths, List<(Vector2 Feet, string Piece, bool Wild)> Decor, List<(Vector2 Feet, string Piece)> Props);

    /// <summary>The little things of daily life each kind of building gathers round it (pieces of the manor sheet).</summary>
    private static string[] PropsFor(EstateCategory category) => category switch
    {
        EstateCategory.Food => new[] { "prop_haystack", "prop_scarecrow", "prop_drying_rack", "prop_cart", "prop_beehives" },
        EstateCategory.Housing => new[] { "prop_jars", "prop_laundry", "prop_flowerbed", "prop_coop", "prop_bench", "prop_persimmon" },
        EstateCategory.Storage => new[] { "prop_barrels", "prop_cart", "prop_woodpile" },
        EstateCategory.Industry => new[] { "prop_woodpile", "prop_barrels", "prop_cart", "prop_millstone" },
        EstateCategory.Hall => new[] { "prop_lantern_stone", "prop_flowerbed", "prop_pond", "prop_bench", "prop_bamboo" },
        EstateCategory.Civic => new[] { "prop_lantern_post", "prop_lantern_stone", "prop_bench", "prop_flowerbed", "prop_bamboo" },
        EstateCategory.Military => new[] { "prop_barrels", "prop_signpost", "prop_woodpile" },
        _ => Array.Empty<string>(),
    };

    public static Layout Compose(CampaignWorld world, Manor manor, GroundArt? ground, ulong seed)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(manor);
        int w = Manor.GridWidth;
        int h = Manor.GridHeight;
        int usable = world.UsableWidth(manor);
        int[] cells = world.ManorCells(manor);
        string terrain = world.RegionData(manor.Region).Terrain.ToString().ToLowerInvariant();

        // A lord clears and tends their land: bare mountain and scrub read as the hills' grass and the plain's.
        terrain = terrain switch
        {
            "mountain" or "hills" or "forest" or "river" or "marsh" => "plain",
            _ => terrain,
        };
        bool[] paths = Paths(world, manor, cells, usable);
        Image? baseTile = Rgba(ground?.Tile(terrain)?.GetImage());
        bool green = terrain is "plain" or "river" or "forest" or "hills" or "jungle" or "coast";
        var image = Image.CreateEmpty(w * Tile, h * Tile, false, Image.Format.Rgba8);
        for (int y = 0; y < h * Tile; y++)
        {
            for (int x = 0; x < w * Tile; x++)
            {
                int tx = x / Tile;
                int ty = y / Tile;
                Color c = baseTile is null ? new Color("#6f9a4e") : baseTile.GetPixel(x % baseTile.GetWidth(), y % baseTile.GetHeight());
                float n = TownGround.Noise(x / 30f, y / 24f, seed);
                float step = MathF.Floor((n - 0.5f) * 3f + TownGround.Bayer(x, y)) / 3f;
                c = step >= 0 ? c.Lightened(step * 0.08f) : c.Darkened(-step * 0.1f);
                if (paths[ty * w + tx])
                {
                    c = PathPixel(paths, tx, ty, x % Tile, y % Tile, c, seed, x, y);
                }

                if (tx >= usable)
                {
                    // Beyond the lord's reach: the land falls into shade toward the edge of the screen.
                    float far = Math.Min(1f, (x - usable * Tile) / 48f);
                    c = c.Darkened(0.18f + 0.22f * far);
                }

                image.SetPixel(x, y, c);
            }
        }

        var decor = new List<(Vector2, string, bool)>();
        Strew(image, cells, paths, usable, seed, green);
        var taken = new bool[w * h];
        List<(Vector2, string)> props = Furnish(world, manor, cells, paths, usable, seed, taken);
        Plant(ground, terrain, cells, paths, usable, seed, decor, taken);
        image.GenerateMipmaps();
        return new Layout(ImageTexture.CreateFromImage(image), paths, decor, props);
    }

    /// <summary>A path pixel: packed earth with a ragged, grassy verge where it meets open ground.</summary>
    private static Color PathPixel(bool[] paths, int tx, int ty, int lx, int ly, Color grass, ulong seed, int x, int y)
    {
        int w = Manor.GridWidth;
        bool PathAt(int px, int py) => px < 0 || py < 0 || px >= w || py >= Manor.GridHeight || paths[py * w + px];
        int edge = Tile;
        edge = PathAt(tx - 1, ty) ? edge : Math.Min(edge, lx);
        edge = PathAt(tx + 1, ty) ? edge : Math.Min(edge, Tile - 1 - lx);
        edge = PathAt(tx, ty - 1) ? edge : Math.Min(edge, ly);
        edge = PathAt(tx, ty + 1) ? edge : Math.Min(edge, Tile - 1 - ly);
        uint r = TownGround.Hash(x, y, seed);
        if (edge < 3 && r % 3 != 0)
        {
            return edge == 0 ? grass.Darkened(0.08f) : grass.Lerp(Dirt, 0.4f);
        }

        Color c = (r % 11) switch
        {
            0 => DirtDark,
            1 => DirtLight,
            _ => Dirt,
        };

        // Two wheel ruts along the middle of a long run.
        return (lx is 5 or 10 || ly is 5 or 10) && r % 5 == 0 ? c.Darkened(0.12f) : c;
    }

    /// <summary>Which tiles are trodden: the lane from the hall's door to the bottom edge, and a way from every other door to it.</summary>
    private static bool[] Paths(CampaignWorld world, Manor manor, int[] cells, int usable)
    {
        int w = Manor.GridWidth;
        int h = Manor.GridHeight;
        var paths = new bool[w * h];
        bool Free(int x, int y) => x >= 0 && y >= 0 && x < usable && y < h && (cells[y * w + x] < 0 || Passable(world, manor, cells[y * w + x]));

        ManorBuilding? hall = null;
        foreach (ManorBuilding b in manor.Buildings)
        {
            if (b.Estate == world.HallIndex)
            {
                hall = b;
            }
        }

        if (hall is null)
        {
            return paths;
        }

        EstateDef hallDef = world.EstateList[hall.Estate];
        int doorX = hall.X + hallDef.Width / 2;
        for (int y = hall.Y + hallDef.Height; y < h; y++)
        {
            for (int x = doorX - 1; x <= doorX; x++)
            {
                if (x >= 0 && x < w)
                {
                    paths[y * w + x] = true;
                }
            }
        }

        // From each door, the shortest way over free ground to any trodden tile; nearer doors first so later paths join them.
        var doors = new List<(int X, int Y, int D)>();
        foreach (ManorBuilding b in manor.Buildings)
        {
            EstateDef def = world.EstateList[b.Estate];
            if (b.Id == hall.Id || def.Category == EstateCategory.Defense)
            {
                continue;
            }

            int dx = b.X + def.Width / 2;
            int dy = b.Y + def.Height;
            if (Free(dx, dy))
            {
                doors.Add((dx, dy, Math.Abs(dx - doorX) + Math.Abs(dy - (hall.Y + hallDef.Height))));
            }
        }

        doors.Sort((a, b) => a.D != b.D ? a.D.CompareTo(b.D) : a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.X.CompareTo(b.X));
        var from = new int[w * h];
        var queue = new Queue<int>();
        foreach ((int sx, int sy, int _) in doors)
        {
            Array.Fill(from, -2);
            queue.Clear();
            int start = sy * w + sx;
            from[start] = -1;
            queue.Enqueue(start);
            int reached = -1;
            while (queue.Count > 0)
            {
                int i = queue.Dequeue();
                if (paths[i])
                {
                    reached = i;
                    break;
                }

                int x = i % w;
                int y = i / w;
                // Prefer going down then sideways, so paths fall toward the lane like water.
                foreach ((int nx, int ny) in new[] { (x, y + 1), (x - 1, y), (x + 1, y), (x, y - 1) })
                {
                    if (Free(nx, ny) && from[ny * w + nx] == -2)
                    {
                        from[ny * w + nx] = i;
                        queue.Enqueue(ny * w + nx);
                    }
                }
            }

            for (int i = reached; i >= 0; i = from[i])
            {
                paths[i] = true;
            }
        }

        return paths;
    }

    /// <summary>Gates and the open parts of the ring may be walked through.</summary>
    private static bool Passable(CampaignWorld world, Manor manor, int building) =>
        manor.BuildingById(building) is { } b && world.EstateList[b.Estate].Defense == EstateDefense.Gate;

    /// <summary>Tufts and flowers on the grass, never on paths or under buildings.</summary>
    private static void Strew(Image image, int[] cells, bool[] paths, int usable, ulong seed, bool green)
    {
        var rng = new Random(unchecked((int)(seed * 2654435761UL)));
        int count = image.GetWidth() * image.GetHeight() / 70;
        for (int i = 0; i < count; i++)
        {
            int x = rng.Next(2, image.GetWidth() - 2);
            int y = rng.Next(4, image.GetHeight() - 2);
            int kind = rng.Next(10);
            int index = y / Tile * Manor.GridWidth + x / Tile;
            if (cells[index] >= 0 || paths[index])
            {
                continue;
            }

            bool wild = x / Tile >= usable;
            if (!green)
            {
                if (kind < 3)
                {
                    image.SetPixel(x, y, DirtDark);
                }

                continue;
            }

            if (kind < 6)
            {
                Color tuft = wild ? Tuft.Darkened(0.3f) : Tuft;
                image.SetPixel(x, y, TuftDark);
                image.SetPixel(x - 1, y - 1, tuft);
                image.SetPixel(x + 1, y - 1, tuft);
                image.SetPixel(x, y - 2, tuft.Lightened(0.15f));
            }
            else if (kind < 9 && !wild)
            {
                Color petal = Flowers[rng.Next(Flowers.Length)];
                image.SetPixel(x, y, TuftDark);
                image.SetPixel(x, y - 1, petal);
                if (kind == 8)
                {
                    image.SetPixel(x + 1, y - 1, petal.Lightened(0.2f));
                }
            }
        }
    }

    /// <summary>Trees and stones: a few on the lord's free ground, a wood on the wild land beyond it.</summary>
    /// <summary>Up to two props beside each standing building, on free tiles off the paths; a lantern where a path meets the lane.</summary>
    private static List<(Vector2, string)> Furnish(CampaignWorld world, Manor manor, int[] cells, bool[] paths, int usable, ulong seed, bool[] taken)
    {
        int w = Manor.GridWidth;
        var props = new List<(Vector2, string)>();
        bool Free(int x, int y) => x >= 0 && y >= 0 && x < usable && y < Manor.GridHeight && cells[y * w + x] < 0 && !paths[y * w + x] && !taken[y * w + x];
        foreach (ManorBuilding b in manor.Buildings)
        {
            EstateDef def = world.EstateList[b.Estate];
            string[] kinds = PropsFor(def.Category);
            if (!b.Standing || kinds.Length == 0)
            {
                continue;
            }

            // The ring of tiles round the footprint, sides and back first, never the doorstep.
            var ring = new List<(int X, int Y)>();
            for (int y = b.Y - 1; y <= b.Y + def.Height; y++)
            {
                for (int x = b.X - 1; x <= b.X + def.Width; x++)
                {
                    bool inside = x >= b.X && x < b.X + def.Width && y >= b.Y && y < b.Y + def.Height;
                    bool doorstep = y == b.Y + def.Height && Math.Abs(x - (b.X + def.Width / 2)) <= 1;
                    if (!inside && !doorstep && Free(x, y))
                    {
                        ring.Add((x, y));
                    }
                }
            }

            int count = Math.Min(ring.Count, def.Width * def.Height >= 9 ? 2 : 1);
            for (int i = 0; i < count; i++)
            {
                uint r = TownGround.Hash(b.Id * 7 + i, b.Estate, seed ^ 0xbeefUL);
                (int x, int y) = ring[(int)(r % (uint)ring.Count)];
                if (!Free(x, y))
                {
                    continue;
                }

                taken[y * w + x] = true;
                string kind = kinds[(int)((r >> 10) % (uint)kinds.Length)];
                props.Add((new Vector2(x * Tile + Tile / 2f, y * Tile + Tile - 1), kind));
            }
        }

        // Lanterns at the corners where the paths turn, now and then.
        for (int y = 1; y < Manor.GridHeight - 1; y++)
        {
            for (int x = 1; x < usable - 1; x++)
            {
                if (!Free(x, y) || TownGround.Hash(x, y, seed ^ 0x1a7eUL) % 4 != 0)
                {
                    continue;
                }

                int beside = (paths[y * w + x - 1] ? 1 : 0) + (paths[y * w + x + 1] ? 1 : 0) + (paths[(y - 1) * w + x] ? 1 : 0) + (paths[(y + 1) * w + x] ? 1 : 0);
                if (beside >= 2)
                {
                    taken[y * w + x] = true;
                    props.Add((new Vector2(x * Tile + Tile / 2f, y * Tile + Tile - 2), "prop_lantern_post"));
                }
            }
        }

        return props;
    }

    private static void Plant(GroundArt? ground, string terrain, int[] cells, bool[] paths, int usable, ulong seed, List<(Vector2, string, bool)> decor, bool[] taken)
    {
        if (ground is null)
        {
            return;
        }

        string[] open = terrain switch
        {
            "desert" => new[] { "rock", "cactus", "stump" },
            "steppe" => new[] { "bush", "rock", "flowers" },
            _ => new[] { "flowers", "flowers", "bush", "rock", "prop_persimmon", "prop_bamboo", "prop_pine" },
        };
        string[] woods = terrain switch
        {
            "desert" => new[] { "cactus", "cactus", "rock" },
            "steppe" => new[] { "bush", "bush", "oak", "rock" },
            "jungle" or "coast" => new[] { "palm", "palm", "thicket", "bush" },
            "hills" => new[] { "pine", "pine", "oak", "pine", "bush", "rock" },
            _ => new[] { "oak", "oak", "pine", "oak", "thicket", "bush" },
        };
        for (int ty = 0; ty < Manor.GridHeight; ty++)
        {
            for (int tx = 0; tx < Manor.GridWidth; tx++)
            {
                int index = ty * Manor.GridWidth + tx;
                if (cells[index] >= 0 || paths[index] || taken[index])
                {
                    continue;
                }

                uint r = TownGround.Hash(tx, ty, seed ^ 0x5eedUL);
                var feet = new Vector2(tx * Tile + 4 + r % 9, ty * Tile + 10 + (r >> 8) % 6);
                bool wild = tx >= usable;
                if (wild && r % 5 < 3)
                {
                    decor.Add((feet, woods[(r >> 12) % (uint)woods.Length], true));
                }
                else if (!wild && r % 11 == 0 && !NextToDoor(cells, paths, tx, ty))
                {
                    decor.Add((feet, open[(int)((r >> 12) % (uint)open.Length)], false));
                }
            }
        }

        decor.Sort((a, b) => a.Item1.Y.CompareTo(b.Item1.Y));
    }

    /// <summary>Keeps the tile in front of paths and buildings clear, so nothing stands in a doorway.</summary>
    private static bool NextToDoor(int[] cells, bool[] paths, int tx, int ty)
    {
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                int x = tx + dx;
                int y = ty + dy;
                if (x >= 0 && y >= 0 && x < Manor.GridWidth && y < Manor.GridHeight && (paths[y * Manor.GridWidth + x] || (dy == -1 && cells[y * Manor.GridWidth + x] >= 0)))
                {
                    return true;
                }
            }
        }

        return false;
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
}
