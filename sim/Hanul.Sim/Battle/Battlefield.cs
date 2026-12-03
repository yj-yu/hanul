using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;

namespace Hanul.Sim.Battle;

/// <summary>What a battlefield tile is made of; each kind changes how soldiers move, charge, shoot and strike on it.</summary>
public enum Ground : byte
{
    Open = 0,
    Forest = 1,
    Hill = 2,
    Road = 3,
    Ford = 4,
    Water = 5,
    Marsh = 6,

    /// <summary>A town wall: foot climb it on ladders at a crawl, horses cannot; its defenders strike down and shoot far.</summary>
    Wall = 7,

    /// <summary>A town gate: shut, nobody passes until it is battered down; then it is open road.</summary>
    Gate = 8,

    /// <summary>Farmhouse plots and the close ground around them provide cover against shots from outside.</summary>
    Hamlet = 9,

    /// <summary>The open square inside a roadside hamlet.</summary>
    Courtyard = 10,

    /// <summary>A low stone boundary that foot can cross and use as cover.</summary>
    StoneBank = 11,

    /// <summary>An exposed rock face. Both infantry and cavalry must go around it.</summary>
    Cliff = 12,
}

/// <summary>
/// The lie of the land under a battle: one <see cref="Ground"/> per tile, drawn deterministically from the battle seed
/// and the region's terrain so every participant stands on the same field. <see cref="Flat"/> is the featureless field
/// the balance benchmarks run on; <see cref="Generate"/> lays woods, hills, a river with fords, marshes, a coast and a
/// road while keeping both deployment zones clear of water and trees.
/// </summary>
public sealed partial class Battlefield
{
    public const int MinSize = 20;
    private const int GroundKinds = 13;

    private static readonly Fix64 FourFifths = Fix64.FromFraction(4, 5);
    private static readonly Fix64 ThreeFifths = Fix64.FromFraction(3, 5);
    private static readonly Fix64 NineTenths = Fix64.FromFraction(9, 10);
    private static readonly Fix64 SixFifths = Fix64.FromFraction(6, 5);
    private static readonly Fix64 ThreeQuarters = Fix64.FromFraction(3, 4);
    private static readonly Fix64 TwoFifths = Fix64.FromFraction(2, 5);
    private static readonly Fix64 TwoThirds = Fix64.FromFraction(2, 3);
    private static readonly Fix64 FiveSixths = Fix64.FromFraction(5, 6);
    private static readonly Fix64 OneQuarter = Fix64.FromFraction(1, 4);
    private static readonly Fix64 OneEighth = Fix64.FromFraction(1, 8);
    private static readonly Fix64 OneTwentieth = Fix64.FromFraction(1, 20);

    private readonly byte[] _cells;

    private Battlefield(int size, Terrain terrain, byte[] cells)
    {
        Size = size;
        Terrain = terrain;
        _cells = cells;
        Checksum = XxHash64.Hash(cells, ((ulong)terrain << 32) ^ (ulong)size);
        bool flat = true;
        for (int i = 0; i < cells.Length && flat; i++)
        {
            flat = cells[i] == (byte)Ground.Open;
        }

        IsFlat = flat;
        HasCliffs = cells.AsSpan().Contains((byte)Ground.Cliff);
    }

    /// <summary>Tiles along each side; positions run from 0 to this value.</summary>
    public int Size { get; }

    /// <summary>The region terrain the field was drawn for.</summary>
    public Terrain Terrain { get; }

    /// <summary>Hash of the cells, folded into the world hash so a field mismatch shows up on the first tick.</summary>
    public ulong Checksum { get; }

    /// <summary>True when every tile is open ground, as on the benchmark field.</summary>
    public bool IsFlat { get; }

    public bool HasCliffs { get; }

    /// <summary>Row-major cells, one <see cref="Ground"/> byte per tile.</summary>
    public ReadOnlySpan<byte> Cells => _cells;

    public Ground At(int x, int y)
    {
        x = x < 0 ? 0 : x >= Size ? Size - 1 : x;
        y = y < 0 ? 0 : y >= Size ? Size - 1 : y;
        return (Ground)_cells[y * Size + x];
    }

    public Ground At(FixVec2 position) => At(position.X.FloorToInt(), position.Y.FloorToInt());

    public int Count(Ground ground)
    {
        int count = 0;
        for (int i = 0; i < _cells.Length; i++)
        {
            if (_cells[i] == (byte)ground)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>A field of open ground only.</summary>
    public static Battlefield Flat(int size, Terrain terrain = Terrain.Plain)
    {
        CheckSize(size);
        return new Battlefield(size, terrain, new byte[size * size]);
    }

    /// <summary>
    /// The same field with a town wall two tiles thick running its whole height at <paramref name="wallX"/>, pierced by a
    /// gate <paramref name="gateHalfWidth"/> tiles either side of the middle row, with a road through the gate.
    /// </summary>
    public static Battlefield WithWall(Battlefield field, int wallX, int gateHalfWidth = 4) => WithWorks(field, wallX, gateHalfWidth, 2, 0);

    /// <summary>
    /// A wall of <paramref name="thickness"/> tiles (stone walls are thicker) with <paramref name="towers"/> towers: square
    /// bastions three tiles wide jutting two tiles out of the wall's outer face, spaced evenly up and down the field
    /// clear of the gate, from which archers shoot along the foot of the wall.
    /// </summary>
    public static Battlefield WithWorks(Battlefield field, int wallX, int gateHalfWidth, int thickness, int towers,
        bool wetApproach = false, bool ridgeCurtain = false)
    {
        ArgumentNullException.ThrowIfNull(field);
        Battlefield walled = Walled(field, wallX, gateHalfWidth, Math.Clamp(thickness, 1, 4), wetApproach, ridgeCurtain);
        if (towers <= 0)
        {
            return walled;
        }

        int size = walled.Size;
        byte[] cells = walled._cells.ToArray();
        int middle = size / 2;
        int count = Math.Min(towers, 8);
        int north = (count + 1) / 2;
        int south = count / 2;
        int spacing = Math.Max(8, (middle - gateHalfWidth - 12) / north);
        for (int t = 0; t < north; t++)
        {
            // The first pair sits clear of the gate. An odd last bastion leaves one flank less fortified.
            int offset = gateHalfWidth + 6 + t * spacing;
            PaintBastion(middle - offset);
            if (t < south)
            {
                PaintBastion(middle + offset - 1);
            }
        }

        return new Battlefield(size, walled.Terrain, cells);

        void PaintBastion(int centre)
        {
            for (int y = Math.Max(0, centre - 1); y <= Math.Min(size - 1, centre + 1); y++)
            {
                for (int x = Math.Max(0, wallX - 2); x < wallX; x++)
                {
                    cells[y * size + x] = (byte)Ground.Wall;
                }
            }
        }
    }

    private static Battlefield Walled(Battlefield field, int wallX, int gateHalfWidth, int thickness, bool wetApproach,
        bool ridgeCurtain)
    {
        ArgumentNullException.ThrowIfNull(field);
        int size = field.Size;
        if (wallX < 1 || wallX + thickness >= size || gateHalfWidth < 1 || gateHalfWidth * 2 >= size)
        {
            throw new ArgumentOutOfRangeException(nameof(wallX), "The wall and its gate must fit inside the field.");
        }

        byte[] cells = field._cells.ToArray();
        int middle = size / 2;
        int ridgeStart = Math.Max(17, gateHalfWidth + 5);
        const int ridgeEnd = 34;
        // A slope can carry a thinner curtain. Keep the gatehouse and opposite flank at full depth.
        int ridgeSide = ridgeCurtain && thickness > 2 && middle > ridgeEnd && ridgeStart <= ridgeEnd
            ? (HillGround(-1) >= HillGround(1) ? -1 : 1)
            : 0;
        for (int y = 0; y < size; y++)
        {
            bool gate = y >= middle - gateHalfWidth && y < middle + gateHalfWidth;
            int ridgeDistance = (y - middle) * ridgeSide;
            int rowThickness = ridgeDistance >= ridgeStart && ridgeDistance <= ridgeEnd ? thickness - 1 : thickness;
            int inside = wallX + rowThickness;
            for (int x = wallX; x < inside; x++)
            {
                cells[y * size + x] = (byte)(gate ? Ground.Gate : Ground.Wall);
            }

            for (int x = wallX - 6; x < inside + 6; x++)
            {
                // Clear ground beside the wall keeps the main gate and its approach open.
                if (x >= 0 && x < size && (x < wallX || x >= inside))
                {
                    cells[y * size + x] = (byte)(gate && (x < wallX - 3 || x >= inside) ? Ground.Road : Ground.Open);
                }
            }
        }

        if (wetApproach && field.Terrain is Terrain.River or Terrain.Coast)
        {
            bool north = field.Terrain == Terrain.River || field.At(Math.Max(0, wallX - 7), 0) == Ground.Water;
            int direction = north ? -1 : 1;
            int start = Math.Max(17, gateHalfWidth + 5);
            for (int distance = start; distance <= 34; distance++)
            {
                int row = middle + direction * distance;
                if (row < 0 || row >= size)
                {
                    continue;
                }

                // The flooded flank has one shallow crossing, leaving the gate road and opposite curtain dry.
                Ground ground = distance is >= 28 and <= 30 ? Ground.Ford : Ground.Water;
                int depth = Math.Min(6, 2 + Math.Min(distance - start, 34 - distance));
                for (int x = Math.Max(0, wallX - depth); x < wallX; x++)
                {
                    cells[row * size + x] = (byte)ground;
                }
            }
        }

        return new Battlefield(size, field.Terrain, cells);

        int HillGround(int direction)
        {
            int count = 0;
            for (int distance = ridgeStart; distance <= ridgeEnd; distance++)
            {
                int row = middle + direction * distance;
                for (int x = Math.Max(0, wallX - 16); x < wallX; x++)
                {
                    if (field.At(x, row) == Ground.Hill)
                    {
                        count++;
                    }
                }
            }

            return count;
        }
    }

    /// <summary>True when the field has a town wall.</summary>
    public bool HasWalls
    {
        get
        {
            for (int i = 0; i < _cells.Length; i++)
            {
                if (_cells[i] is (byte)Ground.Wall or (byte)Ground.Gate)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>Rebuilds a field from saved cells.</summary>
    public static Battlefield FromCells(int size, Terrain terrain, byte[] cells)
    {
        CheckSize(size);
        ArgumentNullException.ThrowIfNull(cells);
        if (cells.Length != size * size)
        {
            throw new ArgumentException($"A {size}-tile field needs {size * size} cells, not {cells.Length}.", nameof(cells));
        }

        for (int i = 0; i < cells.Length; i++)
        {
            if (cells[i] >= GroundKinds)
            {
                throw new ArgumentException($"Cell {i} holds unknown ground {cells[i]}.", nameof(cells));
            }
        }

        return new Battlefield(size, terrain, cells);
    }

    /// <summary>
    /// Draws the field a battle in <paramref name="terrain"/> is fought on. Hills come first (a plain gets a contested rise
    /// in the middle), then woods, marshes and ponds, then the water that cuts the field (a coast along one edge or a
    /// river down the middle with fords), and last the road, which crosses the river at a ford.
    /// </summary>
    public static Battlefield Generate(ulong seed, Terrain terrain, int size = 200) =>
        Generate(seed, terrain, size, null);

    private static Battlefield Generate(ulong seed, Terrain terrain, int size, RegionalSite? site)
    {
        CheckSize(size);
        var cells = new byte[size * size];
        var painter = new Painter(cells, size, new DeterministicRandom(seed ^ 0x4C616E644C6F7265UL));
        Profile profile = ProfileOf(terrain);
        painter.Hills(profile.Hills, profile.HillMin, profile.HillMax, centreFirst: profile.RiverWidth == 0 && !profile.Coast);
        if (site.HasValue && terrain is Terrain.Mountain or Terrain.Hills)
        {
            painter.Ridges(terrain == Terrain.Mountain);
        }

        painter.Forests(profile.Forests, profile.ForestMin, profile.ForestMax);
        if (site.HasValue && terrain == Terrain.Plain)
        {
            painter.FieldMargins();
        }
        painter.Marshes(profile.Marshes);
        painter.Ponds(profile.Ponds, oasis: terrain == Terrain.Desert);
        if (profile.Coast)
        {
            painter.Coast(site?.Shore ?? ShoreEdge.Unspecified);
        }

        RoadApproach? road = site?.Road;
        int preferredCrossing = road is { } approach ? size / 2 + size * (approach.West + approach.East) / 200 : -1;
        int crossing = profile.RiverWidth > 0 ? painter.River(profile.RiverWidth, profile.Fords, preferredCrossing, site?.Channel ?? ChannelForm.Classic) : -1;
        if (road is { } regionalRoad)
        {
            painter.RegionalRoad(regionalRoad, crossing, site!.Value.Shore);
            if (terrain is Terrain.Plain or Terrain.Hills or Terrain.Mountain or Terrain.Coast or Terrain.River or Terrain.Steppe)
            {
                painter.RoadsideHamlets();
            }
        }
        else if (!site.HasValue && profile.Road)
        {
            painter.Road(crossing);
        }

        if (site.HasValue && terrain is Terrain.River or Terrain.Coast)
        {
            painter.ReedBeds(terrain == Terrain.Coast);
        }

        if (road.HasValue && terrain is Terrain.Plain or Terrain.Steppe or Terrain.Hills or Terrain.Mountain)
        {
            painter.StoneBoundaries(terrain is Terrain.Hills or Terrain.Mountain);
        }

        if (site.HasValue && terrain is Terrain.Mountain or Terrain.Hills)
        {
            painter.RockFaces(terrain == Terrain.Mountain);
        }

        return new Battlefield(size, terrain, cells);
    }

    public void Write(SimWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteByte((byte)Terrain);
        writer.WriteInt32(Size);
        writer.WriteBytes(_cells);
    }

    public static Battlefield Read(SimReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var terrain = (Terrain)reader.ReadByte();
        int size = reader.ReadInt32();
        if (size < MinSize || size > 4096)
        {
            throw new InvalidDataException($"Battlefield size {size} in snapshot is out of range.");
        }

        byte[] cells = reader.ReadBytes();
        try
        {
            return FromCells(size, terrain, cells);
        }
        catch (ArgumentException error)
        {
            throw new InvalidDataException("Battlefield cells in snapshot are corrupt.", error);
        }
    }

    /// <summary>How fast a soldier moves over the ground, as a share of the unit's speed; mounts suffer more in woods and mud.</summary>
    public static Fix64 SpeedFactor(Ground ground, bool mounted) => ground switch
    {
        Ground.Forest => mounted ? ThreeFifths : FourFifths,
        Ground.Hill => NineTenths,
        Ground.Road => SixFifths,
        Ground.Ford => ThreeQuarters,
        Ground.Water => TwoFifths,
        Ground.Marsh => mounted ? Fix64.Half : ThreeFifths,
        Ground.Hamlet => mounted ? ThreeFifths : NineTenths,
        Ground.StoneBank => mounted ? Fix64.Half : ThreeQuarters,
        Ground.Cliff => Fix64.Zero,
        Ground.Wall => mounted ? OneTwentieth : OneEighth,
        Ground.Gate => OneTwentieth,
        _ => Fix64.One,
    };

    /// <summary>Charges need firm, open footing: no charge bonus out of woods, water or marsh.</summary>
    public static bool AllowsCharge(Ground ground) => ground is Ground.Open or Ground.Hill or Ground.Road;

    /// <summary>
    /// Speed multiplier for a soldier with these traits: forest-born keep full pace in woods, amphibious in water,
    /// ford and marsh, marsh-born in marsh and ford, giants climb walls at half pace, and the swift gain a fifth on
    /// open ground and roads.
    /// </summary>
    public static Fix64 SpeedFactor(Ground ground, UnitTraits traits, bool mounted)
    {
        if ((traits & UnitTraits.ForestBorn) != 0 && ground == Ground.Forest)
        {
            return Fix64.One;
        }

        if ((traits & UnitTraits.Amphibious) != 0 && ground is Ground.Ford or Ground.Water or Ground.Marsh)
        {
            return Fix64.One;
        }

        if ((traits & UnitTraits.MarshBorn) != 0 && ground is Ground.Marsh or Ground.Ford)
        {
            return Fix64.One;
        }

        if ((traits & UnitTraits.Giant) != 0 && ground == Ground.Wall)
        {
            // A giant steps up onto the battlements as a man climbs a stair.
            return Fix64.Half;
        }

        Fix64 factor = SpeedFactor(ground, mounted);
        if ((traits & UnitTraits.Swift) != 0 && ground is Ground.Open or Ground.Road)
        {
            factor *= SixFifths;
        }

        return factor;
    }

    /// <summary>
    /// Hit-chance multiplier against a target with these traits: giants get no cover at all, the forest-born hide
    /// twice as well in woods, and the elusive are hit two thirds as often anywhere.
    /// </summary>
    public static Fix64 CoverFactor(Ground shooter, Ground target, UnitTraits targetTraits)
    {
        Fix64 factor = (targetTraits & UnitTraits.Giant) != 0 ? Fix64.One : CoverFactor(shooter, target);
        if ((targetTraits & UnitTraits.ForestBorn) != 0 && target == Ground.Forest)
        {
            factor *= Fix64.Half;
        }

        if ((targetTraits & UnitTraits.Elusive) != 0)
        {
            factor *= TwoThirds;
        }

        return factor;
    }

    /// <summary>Melee bonus a soldier's own traits give on the ground it stands on: stone-footed +1 on hills, amphibious +2 in water and fords, marsh-born +2 in marsh.</summary>
    public static int TraitFooting(UnitTraits traits, Ground footing)
    {
        int bonus = 0;
        if ((traits & UnitTraits.StoneFooted) != 0 && footing == Ground.Hill)
        {
            bonus += 1;
        }

        if ((traits & UnitTraits.Amphibious) != 0 && footing is Ground.Water or Ground.Ford)
        {
            bonus += 2;
        }

        if ((traits & UnitTraits.MarshBorn) != 0 && footing == Ground.Marsh)
        {
            bonus += 2;
        }

        return bonus;
    }

    /// <summary>Range multiplier for a shooter standing on this ground: a hill adds a fifth.</summary>
    public static Fix64 RangeFactor(Ground shooter) => shooter is Ground.Hill or Ground.Wall ? SixFifths : Fix64.One;

    /// <summary>Hit-chance multiplier for an arrow landing on <paramref name="target"/> ground shot from <paramref name="shooter"/> ground: trees hide the target and shooting uphill falls short.</summary>
    public static Fix64 CoverFactor(Ground shooter, Ground target)
    {
        Fix64 factor = Fix64.One;
        if (target == Ground.Forest || (target == Ground.StoneBank && shooter != Ground.StoneBank))
        {
            factor = TwoThirds;
        }

        if (target is Ground.Wall or Ground.Gate && shooter is not (Ground.Wall or Ground.Gate))
        {
            // Behind the battlements.
            factor = Fix64.Half;
        }

        if (target == Ground.Hamlet && shooter != Ground.Hamlet)
        {
            factor = FiveSixths;
        }

        if (target == Ground.Hill && shooter != Ground.Hill)
        {
            factor *= FiveSixths;
        }

        return factor;
    }

    /// <summary>Damage a blow struck from below up onto the battlements loses.</summary>
    public const int WallReachMalus = 2;

    /// <summary>Melee damage from the footing: a blow struck downhill +1, uphill -1, from a river -2, from a marsh -1, down from a wall +2, up onto one -2.</summary>
    public static int MeleeBonus(Ground attacker, Ground target)
    {
        int bonus = 0;
        if (attacker == Ground.Hill && target != Ground.Hill)
        {
            bonus += 1;
        }
        else if (attacker != Ground.Hill && target == Ground.Hill)
        {
            bonus -= 1;
        }

        if (attacker == Ground.Water)
        {
            bonus -= 2;
        }
        else if (attacker == Ground.Marsh)
        {
            bonus -= 1;
        }

        bool fromWall = attacker is Ground.Wall or Ground.Gate;
        bool atWall = target is Ground.Wall or Ground.Gate;
        if (fromWall && !atWall)
        {
            bonus += 2;
        }
        else if (atWall && !fromWall)
        {
            // Up a ladder at a man on the battlements.
            bonus -= WallReachMalus;
        }

        return bonus;
    }

    private static void CheckSize(int size)
    {
        if (size < MinSize)
        {
            throw new ArgumentOutOfRangeException(nameof(size), $"A battlefield needs at least {MinSize} tiles a side.");
        }
    }

    /// <summary>Counts and tile radii (for a 200-tile field) of the features each terrain gets.</summary>
    private readonly record struct Profile(
        int Forests,
        int ForestMin,
        int ForestMax,
        int Hills,
        int HillMin,
        int HillMax,
        int Marshes,
        int Ponds,
        int RiverWidth,
        int Fords,
        bool Coast,
        bool Road);

    private static Profile ProfileOf(Terrain terrain) => terrain switch
    {
        Terrain.River => new Profile(2, 5, 8, 1, 8, 12, Marshes: 1, Ponds: 0, RiverWidth: 6, Fords: 2, Coast: false, Road: true),
        Terrain.Coast => new Profile(2, 5, 8, 1, 8, 12, Marshes: 0, Ponds: 0, RiverWidth: 0, Fords: 0, Coast: true, Road: true),
        Terrain.Forest => new Profile(7, 9, 15, 1, 8, 12, Marshes: 0, Ponds: 0, RiverWidth: 3, Fords: 3, Coast: false, Road: true),
        Terrain.Hills => new Profile(3, 6, 10, 4, 9, 15, Marshes: 0, Ponds: 0, RiverWidth: 0, Fords: 0, Coast: false, Road: true),
        Terrain.Mountain => new Profile(3, 6, 10, 4, 8, 13, Marshes: 0, Ponds: 0, RiverWidth: 3, Fords: 3, Coast: false, Road: true),
        Terrain.Steppe => new Profile(1, 4, 6, 2, 10, 16, Marshes: 0, Ponds: 1, RiverWidth: 0, Fords: 0, Coast: false, Road: true),
        Terrain.Desert => new Profile(0, 0, 0, 2, 10, 16, Marshes: 0, Ponds: 1, RiverWidth: 0, Fords: 0, Coast: false, Road: true),
        Terrain.Jungle => new Profile(8, 8, 13, 1, 8, 12, Marshes: 3, Ponds: 0, RiverWidth: 7, Fords: 2, Coast: false, Road: true),
        _ => new Profile(3, 5, 9, 1, 10, 16, Marshes: 0, Ponds: 1, RiverWidth: 0, Fords: 0, Coast: false, Road: true),
    };

    /// <summary>Paints features into the cell array in a fixed order with a fixed sequence of random draws.</summary>
    private sealed partial class Painter
    {
        private const int PlacementTries = 24;

        private readonly byte[] _cells;
        private readonly int _size;
        private readonly DeterministicRandom _rng;
        private readonly (int X0, int X1, int Y0, int Y1)[] _cores;
        private int _riverMin = int.MaxValue;
        private int _riverMax = int.MinValue;

        public Painter(byte[] cells, int size, DeterministicRandom rng)
        {
            _cells = cells;
            _size = size;
            _rng = rng;
            int y0 = size * 30 / 100;
            int y1 = size * 70 / 100;
            _cores = new[]
            {
                (size * 28 / 100, size * 42 / 100, y0, y1),
                (size * 58 / 100, size * 72 / 100, y0, y1),
            };
        }

        public void Hills(int count, int rMin, int rMax, bool centreFirst)
        {
            for (int i = 0; i < count; i++)
            {
                int r = Radius(rMin, rMax);
                int ry = System.Math.Max(2, r * _rng.NextInt(60, 101) / 100);
                int cx;
                int cy;
                if (i == 0 && centreFirst)
                {
                    // The contested rise between the armies: capped so it stays out of both deployment zones.
                    cx = _size / 2 + _rng.NextInt(-_size * 5 / 100, _size * 5 / 100 + 1);
                    cy = _rng.NextInt(_size * 25 / 100, _size * 75 / 100 + 1);
                    r = System.Math.Min(r, System.Math.Min(cx - _size * 43 / 100, _size * 57 / 100 - cx));
                    if (r < 3)
                    {
                        continue;
                    }

                    ry = System.Math.Min(ry, r);
                }
                else if (!TryPlace(System.Math.Max(r, ry), out cx, out cy))
                {
                    continue;
                }

                Ellipse(cx, cy, r, ry, Ground.Hill, OverOpen);
                int sx = cx + _rng.NextInt(-r / 2, r / 2 + 1);
                int sy = cy + _rng.NextInt(-ry / 2, ry / 2 + 1);
                Ellipse(sx, sy, System.Math.Max(2, r * 7 / 10), System.Math.Max(2, ry * 7 / 10), Ground.Hill, OverOpen);
            }
        }

        public void Forests(int count, int rMin, int rMax)
        {
            for (int i = 0; i < count; i++)
            {
                int r = Radius(rMin, rMax);
                if (!TryPlace(r * 3 / 2, out int cx, out int cy))
                {
                    continue;
                }

                int discs = _rng.NextInt(3, 6);
                for (int d = 0; d < discs; d++)
                {
                    int ox = _rng.NextInt(-r / 2, r / 2 + 1);
                    int oy = _rng.NextInt(-r / 2, r / 2 + 1);
                    int rr = System.Math.Max(2, r * _rng.NextInt(55, 96) / 100);
                    Ellipse(cx + ox, cy + oy, rr, rr, Ground.Forest, OverLand);
                }
            }
        }

        public void Marshes(int count)
        {
            for (int i = 0; i < count; i++)
            {
                int r = Radius(5, 8);
                if (!TryPlace(r, out int cx, out int cy))
                {
                    continue;
                }

                int discs = _rng.NextInt(2, 4);
                for (int d = 0; d < discs; d++)
                {
                    int ox = _rng.NextInt(-r / 2, r / 2 + 1);
                    int oy = _rng.NextInt(-r / 2, r / 2 + 1);
                    int rr = System.Math.Max(2, r * _rng.NextInt(55, 96) / 100);
                    Ellipse(cx + ox, cy + oy, rr, System.Math.Max(2, rr * 3 / 4), Ground.Marsh, OverLandOrWood);
                }
            }
        }

        public void Ponds(int count, bool oasis)
        {
            for (int i = 0; i < count; i++)
            {
                int r = Radius(3, 5);
                if (!TryPlace(r + (oasis ? 5 : 2), out int cx, out int cy))
                {
                    continue;
                }

                if (oasis)
                {
                    Ellipse(cx, cy, r + 4, r + 3, Ground.Forest, OverOpen);
                }

                Ellipse(cx, cy, r + 1, r + 1, Ground.Ford, OverAnything);
                Ellipse(cx, cy, r, System.Math.Max(2, r * 4 / 5), Ground.Water, OverAnything);
            }
        }

        public void Coast(ShoreEdge edge)
        {
            if (edge == ShoreEdge.Unspecified)
            {
                edge = _rng.NextBool() ? ShoreEdge.North : ShoreEdge.South;
            }

            int dMin = System.Math.Max(2, _size * 3 / 100);
            int dMax = System.Math.Max(dMin + 1, _size * 10 / 100);
            int depth = _rng.NextInt(System.Math.Max(dMin, _size * 5 / 100), System.Math.Max(dMin + 1, _size * 8 / 100 + 1));
            for (int x = 0; x < _size; x++)
            {
                depth = System.Math.Clamp(depth + _rng.NextInt(-1, 2), dMin, dMax);
                for (int k = 0; k < depth + 2; k++)
                {
                    (int sx, int sy) = edge switch
                    {
                        ShoreEdge.West => (k, x),
                        ShoreEdge.East => (_size - 1 - k, x),
                        ShoreEdge.South => (x, _size - 1 - k),
                        _ => (x, k),
                    };
                    Set(sx, sy, k < depth ? Ground.Water : Ground.Ford);
                }
            }
        }

        /// <summary>A river down the middle, meandering within the central band, with fords spread along it. Returns the row of the first ford, where the road will cross.</summary>
        public int River(int width, int fords, int preferredCrossing, ChannelForm form)
        {
            int half = width / 2;
            int lo = _size * 42 / 100 + half;
            int hi = _size * 58 / 100 - half;
            int xc = System.Math.Clamp(_size / 2 + _rng.NextInt(-_size * 5 / 100, _size * 5 / 100 + 1), lo, hi);
            fords = System.Math.Max(1, fords);
            var fordRows = new int[fords];
            int band = _size / fords;
            for (int k = 0; k < fords; k++)
            {
                int wiggle = System.Math.Max(1, band / 5);
                fordRows[k] = System.Math.Clamp(k * band + band / 2 + _rng.NextInt(-wiggle, wiggle + 1), 4, _size - 5);
            }

            int roadFord = 0;
            if (preferredCrossing >= 0)
            {
                for (int k = 1; k < fords; k++)
                {
                    if (Math.Abs(fordRows[k] - preferredCrossing) < Math.Abs(fordRows[roadFord] - preferredCrossing))
                    {
                        roadFord = k;
                    }
                }

                fordRows[roadFord] = preferredCrossing;
            }

            var channel = form == ChannelForm.Classic ? default : ChannelProfile(form);
            for (int y = 0; y < _size; y++)
            {
                int rowWidth;
                if (form == ChannelForm.Classic)
                {
                    xc += _rng.NextInt(-1, 2);
                    if (y % 7 == 0)
                    {
                        xc += xc < _size / 2 ? 1 : xc > _size / 2 ? -1 : 0;
                    }

                    xc = Math.Clamp(xc, lo, hi);
                    rowWidth = width + (((y / 9) & 1) == 1 ? 1 : 0);
                }
                else
                {
                    rowWidth = ChannelSample(channel.Width, channel.Span, y);
                    int offset = ChannelSample(channel.Bend, channel.Span, y);
                    // Keep the river out of both formations even at the outside of the widest bend.
                    xc = Math.Clamp(_size / 2 + offset, _size * 42 / 100 + rowWidth / 2, _size * 58 / 100 - rowWidth / 2);
                }

                int left = xc - rowWidth / 2;
                int right = left + rowWidth - 1;
                int fordDistance = int.MaxValue;
                for (int k = 0; k < fords; k++)
                {
                    fordDistance = Math.Min(fordDistance, Math.Abs(y - fordRows[k]));
                }

                for (int x = left; x <= right; x++)
                {
                    // Leave five full rows for formations. Extend the gravel fan at the banks and stagger its outer edge.
                    int shoulder = Math.Min(x - left, right - x);
                    int depth = form == ChannelForm.Classic ? 3
                        : (shoulder < 2 ? 4 : 3) + ((x + y / 3) % 4 == 0 ? 1 : 0);
                    Set(x, y, fordDistance <= depth ? Ground.Ford : Ground.Water);
                }

                _riverMin = System.Math.Min(_riverMin, left);
                _riverMax = System.Math.Max(_riverMax, right);
            }

            return fordRows[roadFord];
        }

        /// <summary>A two-tile road from the left edge to the right, wandering a little except where it fords the river.</summary>
        public void Road(int crossingRow)
        {
            int y0 = crossingRow >= 0 ? crossingRow : _size / 2 + _rng.NextInt(-_size * 10 / 100, _size * 10 / 100 + 1);
            int wobble = 0;
            int maxWobble = System.Math.Max(1, _size * 4 / 100);
            for (int x = 0; x < _size; x++)
            {
                if (x % 4 == 0)
                {
                    wobble = System.Math.Clamp(wobble + _rng.NextInt(-1, 2), -maxWobble, maxWobble);
                }

                int distance = _riverMin == int.MaxValue ? 64 : x < _riverMin ? _riverMin - x : x > _riverMax ? x - _riverMax : 0;
                int y = y0 + wobble * System.Math.Min(8, distance) / 8;
                for (int dy = 0; dy < 2; dy++)
                {
                    Ground here = Get(x, y + dy);
                    if (here == Ground.Water)
                    {
                        Set(x, y + dy, Ground.Ford);
                    }
                    else if (here != Ground.Ford)
                    {
                        Set(x, y + dy, Ground.Road);
                    }
                }
            }
        }

        private static bool OverOpen(Ground ground) => ground == Ground.Open;

        private static bool OverLand(Ground ground) => ground is Ground.Open or Ground.Hill;

        private static bool OverLandOrWood(Ground ground) => ground is Ground.Open or Ground.Hill or Ground.Forest;

        private static bool OverAnything(Ground ground) => ground != Ground.Water;

        private int Radius(int min, int max)
        {
            int tiles = _rng.NextInt(min, max + 1);
            int r = System.Math.Max(2, tiles * _size / 200);
            return System.Math.Min(r, (_size - 4) / 2);
        }

        private bool Clear(int cx, int cy, int r)
        {
            foreach ((int x0, int x1, int y0, int y1) in _cores)
            {
                if (cx + r >= x0 && cx - r <= x1 && cy + r >= y0 && cy - r <= y1)
                {
                    return false;
                }
            }

            return true;
        }

        private bool TryPlace(int r, out int cx, out int cy)
        {
            r = System.Math.Min(r, (_size - 4) / 2);
            for (int attempt = 0; attempt < PlacementTries; attempt++)
            {
                cx = _rng.NextInt(r + 1, _size - r - 1);
                cy = _rng.NextInt(r + 1, _size - r - 1);
                if (Clear(cx, cy, r))
                {
                    return true;
                }
            }

            cx = -1;
            cy = -1;
            return false;
        }

        private void Ellipse(int cx, int cy, int rx, int ry, Ground ground, Func<Ground, bool> over)
        {
            long rx2 = (long)rx * rx;
            long ry2 = (long)ry * ry;
            long bound = rx2 * ry2;
            for (int dy = -ry; dy <= ry; dy++)
            {
                for (int dx = -rx; dx <= rx; dx++)
                {
                    if ((long)dx * dx * ry2 + (long)dy * dy * rx2 <= bound && over(Get(cx + dx, cy + dy)))
                    {
                        Set(cx + dx, cy + dy, ground);
                    }
                }
            }
        }

        private Ground Get(int x, int y) =>
            x < 0 || y < 0 || x >= _size || y >= _size ? Ground.Water : (Ground)_cells[y * _size + x];

        private void Set(int x, int y, Ground ground)
        {
            if (x >= 0 && y >= 0 && x < _size && y < _size)
            {
                _cells[y * _size + x] = (byte)ground;
            }
        }
    }
}
