using Hanul.Sim.Numerics;

namespace Hanul.Sim.Battle;

/// <summary>Tile routes for siege wheels. Distances are rooted at the destination, so movement can resume
/// identically from a snapshot without serializing a path or depending on when the route was first queried.</summary>
internal sealed class EngineRoutes
{
    private const int RouteCacheSize = 6;
    private readonly int _size;
    private readonly byte[] _cost;
    private readonly int[] _component;
    private readonly Dictionary<int, int[]> _distanceTo = new();
    private readonly Queue<int> _cachedDocks = new();

    public EngineRoutes(Battlefield field, Func<int, int> wallFace)
    {
        _size = field.Size;
        _cost = new byte[_size * _size];
        _component = new int[_cost.Length];
        for (int y = 0; y < _size; y++)
        {
            int face = wallFace(y);
            for (int x = 0; x < face; x++)
            {
                _cost[y * _size + x] = field.At(x, y) switch
                {
                    Ground.Water or Ground.Wall or Ground.Gate => 0,
                    Ground.Road => 8,
                    Ground.Hill => 11,
                    Ground.Ford => 14,
                    Ground.Forest => 17,
                    Ground.Marsh => 20,
                    _ => 10,
                };
            }
        }

        var open = new Queue<int>();
        for (int i = 0, component = 0; i < _cost.Length; i++)
        {
            if (_cost[i] == 0 || _component[i] != 0)
            {
                continue;
            }

            _component[i] = ++component;
            open.Enqueue(i);
            while (open.TryDequeue(out int current))
            {
                foreach (int neighbour in Neighbours(current))
                {
                    if (_component[neighbour] == 0 && _cost[neighbour] > 0)
                    {
                        _component[neighbour] = component;
                        open.Enqueue(neighbour);
                    }
                }
            }
        }
    }

    public bool CanReach(FixVec2 from, FixVec2 to)
    {
        int region = _component[Tile(from)];
        return region != 0 && region == _component[Tile(to)];
    }

    public FixVec2? OnDryGround(FixVec2 desired)
    {
        if (_cost[Tile(desired)] > 0)
        {
            return desired;
        }

        int best = -1;
        Fix64 distance = Fix64.MaxValue;
        for (int i = 0; i < _cost.Length; i++)
        {
            if (_cost[i] > 0)
            {
                Fix64 candidate = FixVec2.DistanceSquared(desired, Centre(i));
                if (candidate < distance)
                {
                    best = i;
                    distance = candidate;
                }
            }
        }

        return best < 0 ? null : Centre(best);
    }

    public FixVec2? NearestReachable(FixVec2 from, FixVec2 desired, int radius)
    {
        int region = _component[Tile(from)];
        if (region == 0)
        {
            return null;
        }

        int tile = Tile(desired);
        if (_component[tile] == region)
        {
            return desired;
        }

        int cx = tile % _size;
        int cy = tile / _size;
        FixVec2? best = null;
        Fix64 distance = Fix64.MaxValue;
        for (int y = Math.Max(0, cy - radius); y <= Math.Min(_size - 1, cy + radius); y++)
        {
            for (int x = Math.Max(0, cx - radius); x <= Math.Min(_size - 1, cx + radius); x++)
            {
                int cell = y * _size + x;
                if (_component[cell] != region)
                {
                    continue;
                }

                FixVec2 position = Centre(cell);
                Fix64 candidate = FixVec2.DistanceSquared(desired, position);
                if (candidate < distance)
                {
                    distance = candidate;
                    best = position;
                }
            }
        }

        return best;
    }

    public FixVec2 NextWaypoint(FixVec2 from, FixVec2 to)
    {
        int start = Tile(from);
        int goal = Tile(to);
        if (start == goal)
        {
            return to;
        }

        int[] distance = Distances(goal);
        int next = start;
        int remaining = distance[start];
        foreach (int adjacent in Neighbours(start))
        {
            if (distance[adjacent] < remaining && distance[adjacent] + _cost[adjacent] == distance[start])
            {
                next = adjacent;
                remaining = distance[adjacent];
            }
        }

        FixVec2 centre = Centre(start);
        // Align on the perpendicular axis before rolling into the next tile, even when turning at a shoreline.
        if (start % _size == next % _size && from.X != centre.X)
        {
            return new FixVec2(centre.X, from.Y);
        }

        if (start / _size == next / _size && from.Y != centre.Y)
        {
            return new FixVec2(from.X, centre.Y);
        }

        return Centre(next);
    }

    private int[] Distances(int goal)
    {
        if (_distanceTo.TryGetValue(goal, out int[]? cached))
        {
            return cached;
        }

        int[] result = new int[_cost.Length];
        Array.Fill(result, int.MaxValue);
        var open = new PriorityQueue<int, (int Cost, int Tile)>();
        result[goal] = 0;
        open.Enqueue(goal, (0, goal));
        while (open.TryDequeue(out int current, out var priority))
        {
            if (result[current] != priority.Cost)
            {
                continue;
            }

            int candidate = result[current] + _cost[current];
            foreach (int previous in Neighbours(current))
            {
                if (_cost[previous] > 0 && candidate < result[previous])
                {
                    result[previous] = candidate;
                    open.Enqueue(previous, (candidate, previous));
                }
            }
        }

        if (_cachedDocks.Count == RouteCacheSize)
        {
            _distanceTo.Remove(_cachedDocks.Dequeue());
        }

        _cachedDocks.Enqueue(goal);
        _distanceTo.Add(goal, result);
        return result;
    }

    private int Tile(FixVec2 at) => Math.Clamp(at.Y.FloorToInt(), 0, _size - 1) * _size
        + Math.Clamp(at.X.FloorToInt(), 0, _size - 1);

    private FixVec2 Centre(int index) => FixVec2.FromInts(index % _size, index / _size) + new FixVec2(Fix64.Half, Fix64.Half);

    private IEnumerable<int> Neighbours(int i)
    {
        if (i >= _size) yield return i - _size;
        if (i % _size > 0) yield return i - 1;
        if (i % _size + 1 < _size) yield return i + 1;
        if (i < _cost.Length - _size) yield return i + _size;
    }
}
