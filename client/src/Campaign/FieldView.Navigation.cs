using Godot;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private const int WalkGridSize = 6;
    private readonly Queue<Vector2> _exitSteps = new();

    private void CancelFieldWalk()
    {
        _walkTo = null;
        _resuming = false;
        _exitSteps.Clear();
        _fieldArrival = null;
        _pendingBeast = null;
        _pendingNode = null;
    }

    private bool WalkToFieldPoint(Vector2 target, Action? arrival = null, bool approach = false)
    {
        CancelFieldWalk();
        if (approach && !Walkable(target))
        {
            target = ClosestFieldFooting(target);
        }

        if (Walkable(target) && (CanWalkStraight(_hero, target) || PlanFieldWalk(target)))
        {
            _walkTo = _exitSteps.TryDequeue(out Vector2 first) ? first : target;
            _fieldArrival = arrival;
            return true;
        }

        Toast(Loc.T("이곳에서는 거기까지 걸어갈 길이 없다."));
        return false;
    }

    private Vector2 RegionalArrival(Exit? entrance)
    {
        var centre = new Vector2(FieldWidth / 2f, FieldHeight / 2f);
        Vector2 desired = entrance is { } exit
            ? exit.Point + (centre - exit.Point).Normalized() * 28
            : _hasTown ? _gate + new Vector2(0, 18) : centre;
        Vector2 footing = ClosestFieldFooting(desired, 64);
        if (Walkable(footing))
        {
            return footing;
        }

        return _roads.SelectMany(road => road).Where(Walkable)
            .OrderBy(point => point.DistanceSquaredTo(desired)).FirstOrDefault(centre);
    }

    private Vector2 ClosestFieldFooting(Vector2 origin, int range = 16)
    {
        if (Walkable(origin))
        {
            return origin;
        }

        for (int radius = 4; radius <= range; radius += 4)
        {
            for (int step = 0; step < 12; step++)
            {
                Vector2 point = origin + Vector2.FromAngle(step * Mathf.Tau / 12f) * radius;
                if (Walkable(point))
                {
                    return point;
                }
            }
        }

        return origin;
    }

    private bool PlanFieldWalk(Vector2 target)
    {
        int columns = (FieldWidth + WalkGridSize - 1) / WalkGridSize;
        int rows = (FieldHeight + WalkGridSize - 1) / WalkGridSize;
        int size = rows * columns;
        var previous = new int[size];
        Array.Fill(previous, -1);
        var cost = new float[size];
        Array.Fill(cost, float.PositiveInfinity);
        var open = new PriorityQueue<int, (float Score, int Cell)>();
        Vector2 Point(int cell) => new((cell % columns) * WalkGridSize, (cell / columns) * WalkGridSize);
        float Estimate(Vector2 point) => point.DistanceTo(target);
        int startX = Mathf.RoundToInt(_hero.X / WalkGridSize);
        int startY = Mathf.RoundToInt(_hero.Y / WalkGridSize);
        for (int y = Math.Max(0, startY - 2); y <= Math.Min(rows - 1, startY + 2); y++)
        {
            for (int x = Math.Max(0, startX - 2); x <= Math.Min(columns - 1, startX + 2); x++)
            {
                int cell = y * columns + x;
                Vector2 point = Point(cell);
                if (CanWalkStraight(_hero, point))
                {
                    cost[cell] = _hero.DistanceTo(point);
                    open.Enqueue(cell, (cost[cell] + Estimate(point), cell));
                }
            }
        }

        while (open.TryDequeue(out int cell, out var rank))
        {
            Vector2 point = Point(cell);
            float remaining = Estimate(point);
            if (rank.Score > cost[cell] + remaining)
            {
                continue;
            }

            if (remaining <= WalkGridSize * 2 && CanWalkStraight(point, target))
            {
                var path = new List<Vector2> { target };
                for (int step = cell; step >= 0; step = previous[step])
                {
                    path.Add(Point(step));
                }
                path.Reverse();
                EnqueueFieldWalk(path);
                return true;
            }

            int x = cell % columns;
            int y = cell / columns;
            for (int row = Math.Max(0, y - 1); row <= Math.Min(rows - 1, y + 1); row++)
            {
                for (int col = Math.Max(0, x - 1); col <= Math.Min(columns - 1, x + 1); col++)
                {
                    int next = row * columns + col;
                    Vector2 nextPoint = Point(next);
                    float candidate = cost[cell] + point.DistanceTo(nextPoint);
                    if (candidate >= cost[next] || !CanWalkStraight(point, nextPoint))
                    {
                        continue;
                    }

                    cost[next] = candidate;
                    previous[next] = cell;
                    open.Enqueue(next, (candidate + Estimate(nextPoint), next));
                }
            }
        }

        return false;
    }

    private void EnqueueFieldWalk(List<Vector2> path)
    {
        Vector2 from = _hero;
        int next = 0;
        while (next < path.Count)
        {
            int visible = path.Count - 1;
            while (visible > next && !CanWalkStraight(from, path[visible]))
            {
                visible--;
            }
            from = path[visible];
            _exitSteps.Enqueue(from);
            next = visible + 1;
        }
    }

    private bool CanWalkStraight(Vector2 start, Vector2 end)
    {
        int steps = Math.Max(1, Mathf.CeilToInt(start.DistanceTo(end)));
        for (int i = 1; i <= steps; i++)
        {
            if (!Walkable(start.Lerp(end, i / (float)steps)))
            {
                return false;
            }
        }

        return true;
    }
}
