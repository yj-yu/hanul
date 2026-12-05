using System.Numerics;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle;

/// <summary>
/// Finds marching routes over a <see cref="Battlefield"/>: an A* search on 2x2-tile cells whose costs follow the ground's
/// speed, with deep water and marsh priced high enough that a squad takes a ford or skirts a bog unless the detour is
/// very long (a mounted squad also avoids woods). Everything is integer and runs in a fixed order; the search reuses
/// its buffers, so a <see cref="BattleWorld"/> owns one and nothing here is state.
/// </summary>
public sealed class FieldPaths
{
    public const int CellTiles = 2;
    private const int StraightScale = 10;
    private const int DiagonalScale = 14;
    private const int MinCost = 8;
    private const int SmoothingWindow = 40;
    private static readonly Fix64 Tiny = Fix64.FromFraction(1, 1024);

    private readonly Battlefield _field;
    private readonly int _width;
    private readonly byte[] _footCost;
    private readonly byte[] _mountCost;
    private readonly byte[] _footExits;
    private readonly byte[] _mountExits;
    private readonly (int X, int Y, int Offset, int Scale)[] _directions;
    private readonly bool[]? _blocked;
    private readonly int[] _g;
    private readonly int[] _parent;
    private readonly int[] _seen;
    private readonly bool[] _closed;
    private readonly int[] _heap;
    private readonly int[] _heapKey;
    private readonly int[] _heapSlot;
    private readonly List<int> _cellPath = new();
    private readonly List<FixVec2> _rawPath = new();
    private int _search;
    private int _heapCount;

    public FieldPaths(Battlefield field)
    {
        ArgumentNullException.ThrowIfNull(field);
        _field = field;
        _width = (field.Size + CellTiles - 1) / CellTiles;
        int cells = _width * _width;
        _footCost = new byte[cells];
        _mountCost = new byte[cells];
        var footBad = new bool[cells];
        var mountBad = new bool[cells];
        _directions =
        [
            (-1, -1, -_width - 1, DiagonalScale), (0, -1, -_width, StraightScale), (1, -1, -_width + 1, DiagonalScale),
            (-1,  0,          -1, StraightScale),                                (1,  0,           1, StraightScale),
            (-1,  1,  _width - 1, DiagonalScale), (0,  1,  _width, StraightScale), (1,  1,  _width + 1, DiagonalScale),
        ];
        _blocked = field.HasCliffs ? new bool[cells] : null;
        _g = new int[cells];
        _parent = new int[cells];
        _seen = new int[cells];
        _closed = new bool[cells];
        _heap = new int[cells];
        _heapKey = new int[cells];
        _heapSlot = new int[cells];
        for (int cy = 0; cy < _width; cy++)
        {
            for (int cx = 0; cx < _width; cx++)
            {
                int foot = 0;
                int mount = 0;
                bool badForFoot = false;
                bool badForMount = false;
                bool cliff = false;
                for (int dy = 0; dy < CellTiles; dy++)
                {
                    for (int dx = 0; dx < CellTiles; dx++)
                    {
                        Ground ground = field.At(cx * CellTiles + dx, cy * CellTiles + dy);
                        foot = System.Math.Max(foot, TileCost(ground, mounted: false));
                        mount = System.Math.Max(mount, TileCost(ground, mounted: true));
                        badForFoot |= IsBad(ground, mounted: false);
                        badForMount |= IsBad(ground, mounted: true);
                        cliff |= ground == Ground.Cliff;
                    }
                }

                int index = cy * _width + cx;
                _footCost[index] = (byte)foot;
                _mountCost[index] = (byte)mount;
                footBad[index] = badForFoot;
                mountBad[index] = badForMount;
                if (_blocked is not null)
                {
                    _blocked[index] = cliff;
                }
            }
        }
        // The field is immutable. Bake the same row-major neighbor order and corner rules once for every march.
        _footExits = BuildExits(footBad);
        _mountExits = BuildExits(mountBad);
    }

    private byte[] BuildExits(bool[] bad)
    {
        var exits = new byte[bad.Length];
        for (int y = 0; y < _width; y++)
        {
            for (int x = 0; x < _width; x++)
            {
                int row = y * _width;
                int cell = row + x;
                for (int i = 0; i < _directions.Length; i++)
                {
                    var (dx, dy, offset, scale) = _directions[i];
                    int nx = x + dx;
                    int ny = y + dy;
                    if ((uint)nx >= (uint)_width || (uint)ny >= (uint)_width
                        || (_blocked is not null && _blocked[cell + offset])
                        || (scale == DiagonalScale && (bad[row + nx] || bad[ny * _width + x])))
                    {
                        continue;
                    }
                    exits[cell] |= (byte)(1 << i);
                }
            }
        }
        return exits;
    }

    /// <summary>Ground a squad steers around when a reasonable way round exists: water, marsh, walls and gates, and woods or farm plots for mounts.</summary>
    public static bool IsBad(Ground ground, bool mounted) =>
        ground is Ground.Water or Ground.Marsh or Ground.Wall or Ground.Gate or Ground.Cliff || (mounted && ground is Ground.Forest or Ground.Hamlet or Ground.StoneBank);

    /// <summary>Planning cost of a tile relative to open ground at 10; water and marsh are priced far above their slowness so fords win.</summary>
    public static int TileCost(Ground ground, bool mounted) => ground switch
    {
        Ground.Road => 8,
        Ground.Hill => 11,
        Ground.Forest => mounted ? 25 : 13,
        Ground.Hamlet => mounted ? 23 : 12,
        Ground.StoneBank => mounted ? 80 : 17,
        Ground.Ford => 14,
        Ground.Water => mounted ? 250 : 200,
        Ground.Marsh => mounted ? 35 : 25,
        Ground.Wall => mounted ? 250 : 60,
        Ground.Gate => 30,
        _ => 10,
    };

    /// <summary>
    /// True when the straight line between two points crosses no tile the squad avoids. Walks the exact segment tile
    /// by tile (Amanatides-Woo), treating a corner touch as crossing both tiles that meet there.
    /// </summary>
    public bool LineIsClear(FixVec2 from, FixVec2 to, bool mounted, bool allowWalls = false) =>
        LineIsClear(from, to, mounted, allowWalls, cliffsOnly: false);

    internal bool CliffsClear(FixVec2 from, FixVec2 to) =>
        LineIsClear(from, to, mounted: false, allowWalls: true, cliffsOnly: true);

    private bool LineIsClear(FixVec2 from, FixVec2 to, bool mounted, bool allowWalls, bool cliffsOnly)
    {
        bool Blocks(int column, int row)
        {
            Ground ground = _field.At(column, row);
            return cliffsOnly ? ground == Ground.Cliff : !(allowWalls && ground == Ground.Wall) && IsBad(ground, mounted);
        }

        int x = TileOf(from.X);
        int y = TileOf(from.Y);
        int x1 = TileOf(to.X);
        int y1 = TileOf(to.Y);
        if (Blocks(x, y))
        {
            return false;
        }

        Fix64 dx = to.X - from.X;
        Fix64 dy = to.Y - from.Y;
        int stepX = dx.Sign;
        int stepY = dy.Sign;
        Fix64 ax = Fix64.Abs(dx);
        Fix64 ay = Fix64.Abs(dy);
        bool movesX = ax > Tiny && x != x1;
        bool movesY = ay > Tiny && y != y1;
        Fix64 tMaxX = movesX ? (stepX > 0 ? Fix64.FromInt(x + 1) - from.X : from.X - Fix64.FromInt(x)) / ax : Fix64.MaxValue;
        Fix64 tMaxY = movesY ? (stepY > 0 ? Fix64.FromInt(y + 1) - from.Y : from.Y - Fix64.FromInt(y)) / ay : Fix64.MaxValue;
        Fix64 tDeltaX = movesX ? Fix64.One / ax : Fix64.MaxValue;
        Fix64 tDeltaY = movesY ? Fix64.One / ay : Fix64.MaxValue;
        int guard = 4 * _field.Size + 4;
        while ((x != x1 || y != y1) && guard-- > 0)
        {
            if (tMaxX < tMaxY)
            {
                x += stepX;
                tMaxX += tDeltaX;
            }
            else if (tMaxY < tMaxX)
            {
                y += stepY;
                tMaxY += tDeltaY;
            }
            else
            {
                if (Blocks(x + stepX, y) || Blocks(x, y + stepY))
                {
                    return false;
                }

                x += stepX;
                y += stepY;
                tMaxX += tDeltaX;
                tMaxY += tDeltaY;
            }

            if (Blocks(x, y))
            {
                return false;
            }

            if (x == x1)
            {
                tMaxX = Fix64.MaxValue;
            }

            if (y == y1)
            {
                tMaxY = Fix64.MaxValue;
            }
        }

        return x == x1 && y == y1;
    }

    /// <summary>
    /// Fills <paramref name="path"/> with the waypoints of the cheapest route from <paramref name="from"/> to
    /// <paramref name="to"/>, smoothed so each leg is a clear straight line, ending exactly at <paramref name="to"/>.
    /// Returns false, leaving the list empty, when no route was found.
    /// </summary>
    public bool Find(FixVec2 from, FixVec2 to, bool mounted, List<FixVec2> path)
    {
        ArgumentNullException.ThrowIfNull(path);
        path.Clear();
        byte[] cost = mounted ? _mountCost : _footCost;
        byte[] exits = mounted ? _mountExits : _footExits;
        int start = CellOf(from.Y) * _width + CellOf(from.X);
        int goalX = CellOf(to.X);
        int goalY = CellOf(to.Y);
        int goal = goalY * _width + goalX;
        if (_blocked is not null && _blocked[goal])
        {
            return false;
        }

        if (start == goal)
        {
            path.Add(to);
            return true;
        }

        _search++;
        _heapCount = 0;
        _seen[start] = _search;
        _closed[start] = false;
        _g[start] = 0;
        _parent[start] = -1;
        Push(start, Heuristic(start % _width, start / _width, goalX, goalY));
        bool found = false;
        while (_heapCount > 0)
        {
            int current = Pop();
            if (current == goal)
            {
                found = true;
                break;
            }

            _closed[current] = true;
            int cx = current % _width;
            int cy = current / _width;
            int costSoFar = _g[current];
            for (uint neighbors = exits[current]; neighbors != 0; neighbors &= neighbors - 1)
            {
                var (dx, dy, offset, scale) = _directions[BitOperations.TrailingZeroCount(neighbors)];
                int next = current + offset;
                bool fresh = _seen[next] != _search;
                if (!fresh && _closed[next])
                {
                    continue;
                }

                int tentative = costSoFar + cost[next] * scale;
                if (fresh || tentative < _g[next])
                {
                    _g[next] = tentative;
                    _parent[next] = current;
                    int key = tentative + Heuristic(cx + dx, cy + dy, goalX, goalY);
                    if (fresh)
                    {
                        _seen[next] = _search;
                        _closed[next] = false;
                        Push(next, key);
                    }
                    else
                    {
                        Decrease(next, key);
                    }
                }
            }
        }

        if (!found)
        {
            return false;
        }

        _cellPath.Clear();
        for (int node = goal; node != -1; node = _parent[node])
        {
            _cellPath.Add(node);
        }

        _rawPath.Clear();
        for (int i = _cellPath.Count - 2; i >= 1; i--)
        {
            _rawPath.Add(Centre(_cellPath[i]));
        }

        _rawPath.Add(to);
        Smooth(from, mounted, path);
        return true;
    }

    private void Smooth(FixVec2 from, bool mounted, List<FixVec2> path)
    {
        FixVec2 position = from;
        int index = 0;
        while (index < _rawPath.Count)
        {
            int furthest = index;
            int last = _rawPath.Count - 1;
            if (last > index && LineIsClear(position, _rawPath[last], mounted))
            {
                furthest = last;
            }
            else
            {
                int limit = System.Math.Min(last - 1, index + SmoothingWindow);
                for (int j = limit; j > index; j--)
                {
                    if (LineIsClear(position, _rawPath[j], mounted))
                    {
                        furthest = j;
                        break;
                    }
                }
            }

            position = _rawPath[furthest];
            path.Add(position);
            index = furthest + 1;
        }
    }

    private static int Heuristic(int x, int y, int goalX, int goalY)
    {
        int dx = System.Math.Abs(x - goalX);
        int dy = System.Math.Abs(y - goalY);
        int diagonal = System.Math.Min(dx, dy);
        int straight = System.Math.Max(dx, dy) - diagonal;
        return straight * MinCost + diagonal * (MinCost * DiagonalScale / StraightScale);
    }

    private FixVec2 Centre(int cell) =>
        new(Fix64.FromInt(cell % _width * CellTiles) + Fix64.One, Fix64.FromInt(cell / _width * CellTiles) + Fix64.One);

    private int CellOf(Fix64 coordinate)
    {
        int cell = TileOf(coordinate) / CellTiles;
        return cell < 0 ? 0 : cell >= _width ? _width - 1 : cell;
    }

    private int TileOf(Fix64 coordinate)
    {
        int tile = coordinate.FloorToInt();
        return tile < 0 ? 0 : tile >= _field.Size ? _field.Size - 1 : tile;
    }

    private void Push(int node, int key)
    {
        int slot = _heapCount++;
        SiftUp(slot, node, key);
    }

    private int Pop()
    {
        int top = _heap[0];
        _heapCount--;
        if (_heapCount > 0)
        {
            SiftDown(_heap[_heapCount], _heapKey[_heapCount]);
        }

        return top;
    }

    private void Decrease(int node, int key)
    {
        int slot = _heapSlot[node];
        if (key < _heapKey[slot])
        {
            SiftUp(slot, node, key);
        }
    }

    private void SiftUp(int slot, int node, int key)
    {
        while (slot > 0)
        {
            int parent = (slot - 1) / 2;
            if (!Before(node, key, _heap[parent], _heapKey[parent]))
            {
                break;
            }

            Place(slot, _heap[parent], _heapKey[parent]);
            slot = parent;
        }
        Place(slot, node, key);
    }

    private void SiftDown(int node, int key)
    {
        int slot = 0;
        for (int left = 1; left < _heapCount; left = slot * 2 + 1)
        {
            int right = left + 1;
            int child = right < _heapCount && Before(_heap[right], _heapKey[right], _heap[left], _heapKey[left]) ? right : left;
            if (!Before(_heap[child], _heapKey[child], node, key))
            {
                break;
            }

            Place(slot, _heap[child], _heapKey[child]);
            slot = child;
        }
        Place(slot, node, key);
    }

    private static bool Before(int a, int aKey, int b, int bKey) => aKey < bKey || (aKey == bKey && a < b);

    private void Place(int slot, int node, int key)
    {
        _heap[slot] = node;
        _heapKey[slot] = key;
        _heapSlot[node] = slot;
    }
}
