using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    // Local motion only. The volunteer checks the wheel, then waits on the
    // correct branch. Walking out to the sign is still the player's choice.
    private sealed class SearchSortie(int id, RallyReport report, Vector2 cart, Vector2[] path, float start)
    {
        public readonly int Id = id;
        public readonly RallyReport Report = report;
        public readonly Vector2 Cart = cart;
        public readonly Vector2[] Path = path;
        public float Last = start, Distance, Pause = .65f;
        public readonly float Wheel = path[0].DistanceTo(path[1]) + path[1].DistanceTo(path[2]);
        public float End => Wheel + Path[2].DistanceTo(Path[3]);
    }

    private SearchSortie? _searchSortie;

    private Vector2 SearchGateFoot()
    {
        var side = ColumnCartFeet is { } cart && cart.X > _gate.X ? 1 : -1;
        var start = _gate + new Vector2(10 * side, -8);
        return Walkable(start) ? start : _gate;
    }

    private SearchLead? WalkSearchSortie(int id, SearchLead? previous)
    {
        if (_rallyReport is not { Won: false } report || ColumnCartFeet is not { } cart) return null;
        var trip = _searchSortie;
        if (trip == null || trip.Id != id || trip.Report != report || trip.Cart != cart)
        {
            var route = PlanSearchSortie(report, cart);
            trip = _searchSortie = new(id, report, cart, route, _time);
        }
        else if (previous == null)
        {
            // Don't march the same bearer out of the gate again after a detour.
            trip.Distance = trip.End;
        }

        float dt = Mathf.Clamp(_time - trip.Last, 0f, .2f);
        trip.Last = _time;
        float before = trip.Distance;
        if (TownWalkAllowed && trip.Distance < trip.End)
        {
            float pace = dt * _run!.Time.LocalWalkMultiplier;
            if (trip.Distance < trip.Wheel)
                trip.Distance = Mathf.Min(trip.Wheel, trip.Distance + pace * HeroSpeed);
            else if (trip.Pause > 0f) trip.Pause -= pace;
            else trip.Distance = Mathf.Min(trip.End, trip.Distance + pace * HeroSpeed);
        }
        var feet = ApproachLane(trip.Path, trip.Distance, out var heading);
        bool moving = trip.Distance > before;
        if (!moving) heading = feet.DirectionTo(trip.Distance < trip.End ? cart : _hero);
        return new SearchLead(id, feet, heading, trip.Distance, moving);
    }

    private Vector2[] PlanSearchSortie(RallyReport report, Vector2 cart)
    {
        int branch = _exits.FindIndex(e => e.Region == report.Offer.To && !e.ToSea);
        var start = SearchGateFoot();
        float side = cart.X > _gate.X ? 1f : -1f;
        var post = _gate + new Vector2(30 * side, 17);
        // A coastal wall can leave no space for the turn. Keep the existing
        // tested station at the wreck rather than cut across a wall or bay.
        if (branch < 0 || branch >= _roads.Count || _roads[branch].Length < 2
            || !CanWalkStraight(start, post))
            return [_rallyFlag, _rallyFlag, _rallyFlag, _rallyFlag];

        var lane = BranchLane(branch);
        var wheel = cart + new Vector2(-16 * side, 25);
        if (!ClearStep(post, wheel)) wheel = _rallyFlag;
        if (!ClearStep(post, wheel)) return [_rallyFlag, _rallyFlag, _rallyFlag, _rallyFlag];

        ReadOnlySpan<float> arcs = [92, 78, 105, 66];
        ReadOnlySpan<float> shifts = [17, -17, 8, -8, 0];
        foreach (float arc in arcs)
        {
            var bend = ApproachLane(lane, arc, out var heading);
            foreach (float shift in shifts)
            {
                var at = bend + heading.Orthogonal() * shift;
                if (at.DistanceSquaredTo(_gate) < 55 * 55 || at.DistanceSquaredTo(wheel) < 26 * 26
                    || at.DistanceSquaredTo(cart) < 32 * 32 || !ClearStep(wheel, at)
                    || !CanWalkStraight(at, bend) || _townLights.Exists(light => light.Feet.DistanceSquaredTo(at) < 17 * 17)
                    || _decor.Exists(d => d.Feet.DistanceSquaredTo(at) < 15 * 15)) continue;
                return [start, post, wheel, at];
            }
        }
        return [start, post, wheel, wheel];

        bool ClearStep(Vector2 from, Vector2 to)
        {
            if (IsWater(to) || NearGatePost(to) || CrowdsEscort(to) || !CanWalkStraight(from, to)) return false;
            var closest = Geometry2D.GetClosestPointToSegment(cart, from, to);
            return closest.DistanceSquaredTo(cart) >= 22 * 22;
        }
    }

    private bool JoinSearchLane(SearchLead lead, VergeWalk walk)
    {
        _searchApproach.Clear();
        _searchTarget = Math.Min(SearchJoinDistance(lead, walk.Path), walk.Turn);
        walk.AdvanceTo(_searchTarget);

        // The wreck is a movable prop, not part of the terrain. Give just
        // this one approach the footprint of the broken shafts. Restore
        // the layout before any other actor (or the next click) uses it.
        int count = _solid.Count;
        if (ColumnCartFeet is { } axle && CartState < 0)
        {
            var bounds = new Rect2(axle - new Vector2(22, 22), new Vector2(44, 44));
            if (!bounds.HasPoint(lead.Feet)) _solid.Add(bounds);
        }
        try
        {
            if (!CanWalkStraight(lead.Feet, walk.Feet))
                return PlanFieldWalk(lead.Feet, walk.Feet, _searchApproach);
            _searchApproach.Enqueue(walk.Feet);
            return true;
        }
        finally
        {
            if (_solid.Count != count) _solid.RemoveAt(count);
        }
    }

    // A late join can find the lamp already ahead of the usual lead distance.
    // Rejoin past its nearest stone so the searcher doesn't double back.
    private float SearchJoinDistance(SearchLead lead, Vector2[] path)
    {
        float arc = 0f, best = 32 * 32, ahead = 76f;
        for (int i = 1; i < path.Length && arc < 135f; i++)
        {
            var point = Geometry2D.GetClosestPointToSegment(lead.Feet, path[i - 1], path[i]);
            float gap = point.DistanceSquaredTo(lead.Feet);
            if (gap < best)
            {
                best = gap;
                ahead = Math.Max(ahead, arc + point.DistanceTo(path[i - 1]) + 16f);
            }
            if (ColumnCartFeet is { } axle && CartState < 0)
            {
                var wheel = Geometry2D.GetClosestPointToSegment(axle, path[i - 1], path[i]);
                if (wheel.DistanceSquaredTo(axle) < 32 * 32)
                    ahead = Math.Max(ahead, arc + wheel.DistanceTo(path[i - 1]) + 34f);
            }
            arc += path[i - 1].DistanceTo(path[i]);
        }
        return ahead;
    }
}
