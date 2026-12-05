namespace Hanul.Sim.Campaign;

/// <summary>What lies on one tile of a town plan's ground.</summary>
public enum TownTile : byte
{
    /// <summary>Open ground a structure may stand on.</summary>
    Open,

    /// <summary>A main street, two tiles wide, from a gate to the square.</summary>
    Road,

    /// <summary>A narrow lane between the houses.</summary>
    Lane,

    /// <summary>The square at the heart of the town.</summary>
    Plaza,

    /// <summary>The town wall.</summary>
    Wall,

    /// <summary>A tower in the wall, at its corners and bends.</summary>
    Tower,

    /// <summary>A gate through the wall where a street runs out.</summary>
    Gate,

    /// <summary>Sea, river or canal.</summary>
    Water,

    /// <summary>A street over water.</summary>
    Bridge,
}

/// <summary>Which way a structure's door looks; the footprint turns with it.</summary>
public enum Facing : byte
{
    South,
    East,
    North,
    West,
}

/// <summary>A structure standing on a town plan: its top-left tile, the way its door looks, and who put it there.</summary>
public sealed class TownLot
{
    public TownLot(int id, int structure, int x, int y, Facing facing)
    {
        Id = id;
        Structure = structure;
        X = x;
        Y = y;
        Facing = facing;
    }

    /// <summary>Number within the plan, never reused.</summary>
    public int Id { get; }

    /// <summary>Index into <see cref="CampaignWorld.StructureList"/>.</summary>
    public int Structure { get; }

    public int X { get; set; }

    public int Y { get; set; }

    public Facing Facing { get; set; }

    /// <summary>Put down or last moved by the town's holder rather than grown by itself.</summary>
    public bool ByHand { get; set; }
}

/// <summary>
/// The ground plan of a region's town: a tile grid of streets, lanes, the square, the wall with its towers and gates,
/// water and bridges, and the structures standing on it. A town is generated from its region and culture style the
/// first time it is needed; once its holder rearranges it, the plan is kept in the world and grows from there.
/// </summary>
public sealed class TownPlan
{
    public TownPlan(int width, int height)
    {
        Width = width;
        Height = height;
        Tiles = new TownTile[width * height];
    }

    public int Width { get; }

    public int Height { get; }

    public TownTile[] Tiles { get; }

    /// <summary>Structures in the order they were put down.</summary>
    public List<TownLot> Lots { get; } = new();

    public int NextLot { get; set; }

    /// <summary>The square's middle tile, where the town's paths meet.</summary>
    public int CenterX { get; set; }

    public int CenterY { get; set; }

    public bool Walled { get; set; }

    public TownTile this[int x, int y]
    {
        get => Tiles[y * Width + x];
        set => Tiles[y * Width + x] = value;
    }

    public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;

    public TownLot? LotById(int id)
    {
        foreach (TownLot lot in Lots)
        {
            if (lot.Id == id)
            {
                return lot;
            }
        }

        return null;
    }

    /// <summary>A street, lane, square or bridge a door may open on and people walk along.</summary>
    public static bool IsStreet(TownTile tile) => tile is TownTile.Road or TownTile.Lane or TownTile.Plaza or TownTile.Bridge or TownTile.Gate;

    /// <summary>The tiles a structure covers when turned to <paramref name="facing"/>.</summary>
    public static (int W, int H) Footprint(int width, int depth, Facing facing) =>
        facing is Facing.South or Facing.North ? (width, depth) : (depth, width);

    /// <summary>The street tile in front of the door of a footprint at (x, y).</summary>
    public static (int X, int Y) DoorTile(int x, int y, int w, int h, Facing facing) => facing switch
    {
        Facing.South => (x + w / 2, y + h),
        Facing.North => (x + w / 2, y - 1),
        Facing.East => (x + w, y + h / 2),
        _ => (x - 1, y + h / 2),
    };

    public TownPlan Clone() => CopyWithWidth(Width);

    internal TownPlan CopyWithWidth(int width)
    {
        var copy = new TownPlan(width, Height) { NextLot = NextLot, CenterX = CenterX, CenterY = CenterY, Walled = Walled };
        if (width == Width)
        {
            Array.Copy(Tiles, copy.Tiles, Tiles.Length);
        }
        else
        {
            for (int y = 0; y < Height; y++)
            {
                Array.Copy(Tiles, y * Width, copy.Tiles, y * width, Width);
            }
        }
        foreach (TownLot lot in Lots)
        {
            copy.Lots.Add(new TownLot(lot.Id, lot.Structure, lot.X, lot.Y, lot.Facing) { ByHand = lot.ByHand });
        }

        return copy;
    }

    /// <summary>Which tiles lie within the wall (every tile when the town has none).</summary>
    public bool[] Inside()
    {
        var inside = new bool[Tiles.Length];
        if (!Walled)
        {
            Array.Fill(inside, true);
            return inside;
        }

        var stack = new Stack<int>();
        stack.Push(CenterY * Width + CenterX);
        while (stack.Count > 0)
        {
            int i = stack.Pop();
            if (inside[i] || Tiles[i] is TownTile.Wall or TownTile.Tower or TownTile.Gate)
            {
                continue;
            }

            inside[i] = true;
            int x = i % Width;
            int y = i / Width;
            if (x > 0)
            {
                stack.Push(i - 1);
            }

            if (x < Width - 1)
            {
                stack.Push(i + 1);
            }

            if (y > 0)
            {
                stack.Push(i - Width);
            }

            if (y < Height - 1)
            {
                stack.Push(i + Width);
            }
        }

        return inside;
    }

    /// <summary>For every tile, the id of the lot standing on it plus one (0 for none).</summary>
    public int[] Occupancy(IReadOnlyList<Content.StructureDef> structures)
    {
        ArgumentNullException.ThrowIfNull(structures);
        var occupied = new int[Tiles.Length];
        foreach (TownLot lot in Lots)
        {
            Content.StructureDef def = structures[lot.Structure];
            (int w, int h) = Footprint(def.Width, def.Depth, lot.Facing);
            for (int y = lot.Y; y < lot.Y + h; y++)
            {
                for (int x = lot.X; x < lot.X + w; x++)
                {
                    if (InBounds(x, y))
                    {
                        occupied[y * Width + x] = lot.Id + 1;
                    }
                }
            }
        }

        return occupied;
    }
}

/// <summary>Why a structure cannot be put down, moved, pulled down or a street laid; the client words them.</summary>
public static class TownObstacle
{
    public const string Owner = "owner";
    public const string Place = "place";
    public const string Street = "street";
    public const string Walls = "walls";
    public const string Water = "water";
    public const string Silver = "silver";
    public const string Unique = "unique";
    public const string Development = "development";
    public const string Fixed = "fixed";
}
