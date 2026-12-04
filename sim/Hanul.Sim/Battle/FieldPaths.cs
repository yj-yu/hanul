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
    private readonly bool[] _footBad;
    private readonly bool[] _mountBad;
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
        _footBad = new bool[cells];
        _mountBad = new bool[cells];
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
                bool footBad = false;
                bool mountBad = false;
                bool cliff = false;
                for (int dy = 0; dy < CellTiles; dy++)
                {
                    for (int dx = 0; dx < CellTiles; dx++)
                    {
                        Ground ground = field.At(cx * CellTiles + dx, cy * CellTiles + dy);
                        foot = System.Math.Max(foot, TileCost(ground, mounted: false));
                        mount = System.Math.Max(mount, TileCost(ground, mounted: true));
                        footBad |= IsBad(ground, mounted: false);
                        mountBad |= IsBad(ground, mounted: true);
                        cliff |= ground == Ground.Cliff;
                    }
                }

                int index = cy * _width + cx;
                _footCost[index] = (byte)foot;
                _mountCost[index] = (byte)mount;
                _footBad[index] = footBad;
                _mountBad[index] = mountBad;
                if (_blocked is not null)
                {
                    _blocked[index] = cliff;
                }
            }
        }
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
        bool[] bad = mounted ? _mountBad : _footBad;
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
            int currentRow = cy * _width;
            int costSoFar = _g[current];
            for (int dy = -1; dy <= 1; dy++)
            {
                int ny = cy + dy;
                if (ny < 0 || ny >= _width)
                {
                    continue;
                }

                int nextRow = ny * _width;
                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = cx + dx;
                    if ((dx == 0 && dy == 0) || nx < 0 || nx >= _width)
                    {
                        continue;
                    }

                    int next = nextRow + nx;
                    if (_blocked is not null && _blocked[next])
                    {
                        continue;
                    }

                    bool fresh = _seen[next] != _search;
                    if (!fresh && _closed[next])
                    {
                        continue;
                    }

                    bool diagonal = dx != 0 && dy != 0;
                    if (diagonal && (bad[currentRow + nx] || bad[nextRow + cx]))
                    {
                        // No cutting the corner of water or marsh: the straight leg between the centres would touch it.
                        continue;
                    }

                    int step = cost[next] * (diagonal ? DiagonalScale : StraightScale);
                    int tentative = costSoFar + step;
                    if (fresh || tentative < _g[next])
                    {
                        _g[next] = tentative;
                        _parent[next] = current;
                        int key = tentative + Heuristic(nx, ny, goalX, goalY);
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
        _heap[slot] = node;
        _heapKey[slot] = key;
        _heapSlot[node] = slot;
        SiftUp(slot);
    }

    private int Pop()
    {
        int top = _heap[0];
        _heapCount--;
        if (_heapCount > 0)
        {
            _heap[0] = _heap[_heapCount];
            _heapKey[0] = _heapKey[_heapCount];
            _heapSlot[_heap[0]] = 0;
            SiftDown(0);
        }

        return top;
    }

    private void Decrease(int node, int key)
    {
        int slot = _heapSlot[node];
        if (key < _heapKey[slot])
        {
            _heapKey[slot] = key;
            SiftUp(slot);
        }
    }

    private void SiftUp(int slot)
    {
        while (slot > 0)
        {
            int parent = (slot - 1) / 2;
            if (_heapKey[parent] < _heapKey[slot] || (_heapKey[parent] == _heapKey[slot] && _heap[parent] <= _heap[slot]))
            {
                break;
            }

            Swap(slot, parent);
            slot = parent;
        }
    }

    private void SiftDown(int slot)
    {
        while (true)
        {
            int left = slot * 2 + 1;
            if (left >= _heapCount)
            {
                break;
            }

            int right = left + 1;
            int child = right < _heapCount && Before(right, left) ? right : left;
            if (!Before(child, slot))
            {
                break;
            }

            Swap(slot, child);
            slot = child;
        }
    }

    private bool Before(int a, int b) => _heapKey[a] < _heapKey[b] || (_heapKey[a] == _heapKey[b] && _heap[a] < _heap[b]);

    private void Swap(int a, int b)
    {
        (_heap[a], _heap[b]) = (_heap[b], _heap[a]);
        (_heapKey[a], _heapKey[b]) = (_heapKey[b], _heapKey[a]);
        _heapSlot[_heap[a]] = a;
        _heapSlot[_heap[b]] = b;
    }
}
