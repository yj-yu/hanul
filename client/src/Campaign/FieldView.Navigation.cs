using Godot;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private const int WalkGridSize = 6;
    private readonly Queue<Vector2> _exitSteps = new();

    // A manual step or a ground click can interrupt a marching escort.
    // At the milestone the same input still stands the company down.
    private void InterruptFieldWalk()
    {
        if (_rallyWalk != null && _onTownRoad && _walkTo.HasValue) HaltRallyWalk();
        else CancelFieldWalk();
    }

    private void CancelFieldWalk()
    {
        _chosenMooring = null;
        _walkingFromGate = false;
        _crossingPorters = false;
        _rejoiningCart = false;
        if (_rallyWalk != null)
        {
            _rallyWalk = null;
            _rallyCart = null;
            ClearRallyTrail();
        }
        _followingSwallow = false;
        _onTownRoad = false;
        _seeking = null;
        _followingCarp = false;
        _carpFeet = null;
        _walkingWithGuide = false;
        _walkTo = null;
        _resuming = false;
        _turnAtRoad = null;
        _exitSteps.Clear();
        _fieldArrival = null;
        _bond = null;
        _terms = null;
        _pendingBeast = null;
        _pendingNode = null;
    }

    private Vector2[] BranchLane(int index)
    {
        // Each branch owns only its part beyond the fork. Recover the shared
        // approach as far as this branch, not as far as the last junction.
        Vector2[] branch = _roads[index];
        int split = _gateApproach == null ? 0 : Array.IndexOf(_gateApproach, branch[0]);
        return split > 0 ? [.. _gateApproach!.AsSpan(0, split), .. branch] : branch;
    }

    // From the entrance turn onto the next branch at the first common bend. Never
    // backtrack to the gate along the part the roads share, or cut across the river.
    private static Vector2[] JoinFieldRoads(Vector2[] incoming, Vector2[] outgoing)
    {
        int split = 0;
        while (split + 1 < outgoing.Length && split + 1 < incoming.Length
            && outgoing[split + 1] == incoming[^(split + 2)]) split++;
        return [.. incoming.AsSpan(0, incoming.Length - split - 1), .. outgoing.AsSpan(split)];
    }

    private (int Join, Vector2 Foot) NearestLaneStep(Vector2[] lane)
    {
        // After a detour, rejoin the nearest part of the road, even round the back of the wall.
        float nearest = float.PositiveInfinity;
        int join = 1;
        Vector2 foot = _hero;
        for (int i = 1; i < lane.Length; i++)
        {
            Vector2 point = Geometry2D.GetClosestPointToSegment(_hero, lane[i - 1], lane[i]);
            float distance = point.DistanceSquaredTo(_hero);
            if (distance >= nearest) continue;
            nearest = distance;
            join = i;
            foot = point;
        }
        return (join, foot);
    }

    private bool WalkAlongLane(Vector2[] lane)
    {
        CancelFieldWalk();
        var (join, foot) = NearestLaneStep(lane);
        var previous = _hero;
        bool AddStep(Vector2 point)
        {
            if (point.DistanceSquaredTo(previous) < 0.01f) return true;
            if (!CanWalkStraight(previous, point)) return false;
            _exitSteps.Enqueue(point);
            previous = point;
            return true;
        }

        bool clear = AddStep(foot);
        for (int i = join; clear && i < lane.Length; i++) clear = AddStep(lane[i]);
        if (clear && _exitSteps.TryDequeue(out var first)) _walkTo = first;
        // Some mountain tracks end on a ledge or have an obstacle across the lane.
        // Use the same bounded walk planner as a click, without its departure callback.
        else if (!WalkToFieldPoint(lane[^1], approach: true)) return false;

        return true;
    }

    private bool WalkToFieldPoint(Vector2 target, Action? arrival = null, bool approach = false)
    {
        CancelFieldWalk();
        if (approach && !Walkable(target))
        {
            target = ClosestFieldFooting(target);
        }

        if (Walkable(target) && (CanWalkStraight(_hero, target) || PlanFieldWalk(target, _exitSteps)))
        {
            if (_exitSteps.Count == 0) PlanPastHaltedCart(target);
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
            : _hasTown ? _landingSurvey?.FieldFoot ?? _gate + new Vector2(0, 18) : centre;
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

    private bool PlanFieldWalk(Vector2 target, Queue<Vector2> steps) => PlanFieldWalk(_hero, target, steps);

    private bool PlanFieldWalk(Vector2 origin, Vector2 target, Queue<Vector2> steps)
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
        int startX = Mathf.RoundToInt(origin.X / WalkGridSize);
        int startY = Mathf.RoundToInt(origin.Y / WalkGridSize);
        for (int y = Math.Max(0, startY - 2); y <= Math.Min(rows - 1, startY + 2); y++)
        {
            for (int x = Math.Max(0, startX - 2); x <= Math.Min(columns - 1, startX + 2); x++)
            {
                int cell = y * columns + x;
                Vector2 point = Point(cell);
                if (CanWalkStraight(origin, point))
                {
                    cost[cell] = origin.DistanceTo(point);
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
                EnqueueFieldWalk(origin, path, steps);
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

    private void EnqueueFieldWalk(Vector2 from, List<Vector2> path, Queue<Vector2> steps)
    {
        int next = 0;
        while (next < path.Count)
        {
            int visible = path.Count - 1;
            while (visible > next && !CanWalkStraight(from, path[visible]))
            {
                visible--;
            }
            from = path[visible];
            steps.Enqueue(from);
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
