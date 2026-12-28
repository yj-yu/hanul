using Godot;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private HashSet<Vector2>? _onBypass;

    // A route drawn around the placeholder town may go straight through
    // the real wall. Fit the shared lane itself before measuring its verge,
    // once the sites have been rolled and before anyone starts walking.
    private void FollowOuterWall(GateSurvey survey)
    {
        if (_river || _sea || _roads.Count == 0) return;
        const float shoulder = 24f;
        bool moved = false;
        float face = survey.Front.Y;
        for (int side = -1; side <= 1; side += 2)
        {
            float reach = (survey.Front.X - _townAt.X) * side + survey.StraightWall(side) + shoulder;
            float half = survey.GateWard.Size.X * .5f;
            if (reach <= half + shoulder) continue;
            for (int i = 0; i < _roads.Count; i++)
            {
                var road = _roads[i];
                if (road.Length < 2 || (road[^1].X - _townAt.X) * side < reach + 10f
                    || road[^1].Y >= face || road[0].Y < face
                    || !road.Any(p => (p.X - _townAt.X) * side > half
                        && (p.X - _townAt.X) * side < reach && Mathf.Abs(p.Y - face) < 16f)) continue;
                var bend = AroundTown(road[0], road[^1], reach);
                if (!Clear(road, bend)) continue;
                _roads[i] = bend;
                if (_gateThroughRoad == i && _gateApproach != null)
                    _gateThroughPath = [.. _gateApproach, .. bend.AsSpan(1)];
                moved = true;
            }
        }
        if (!moved) return;
        _townLights.Clear();
        PlanTownLights();
        // Scattering and muster positions depend on the original ordering.
        // Mask only the displaced plants, without deleting or reseeding them.
        foreach (var item in _decor)
            if (NearRoad(item.Feet, 14f) || _townLights.Exists(lamp => lamp.Feet.DistanceSquaredTo(item.Feet) < 24f * 24f))
                (_onBypass ??= new()).Add(item.Feet);

        bool Clear(Vector2[] old, Vector2[] lane)
        {
            if (CrossesOpenWater(lane)) return false;
            bool shared = true;
            foreach (Vector2 at in lane)
            {
                if (!Walkable(at)) return false;
                // The foot of the lane remains in the existing right of way.
                // Only a new stretch needs room for the entire shoulder.
                if (shared)
                {
                    shared = false;
                    for (int i = 1; i < old.Length; i++)
                        if (at.DistanceSquaredTo(Geometry2D.GetClosestPointToSegment(at, old[i - 1], old[i])) < .01f)
                        {
                            shared = true;
                            break;
                        }
                    if (shared) continue;
                }
                foreach (var site in _sites)
                {
                    float radius = SiteClearance(site);
                    if (at.DistanceSquaredTo(site.Feet) < radius * radius) return false;
                }
                if (_solid.Exists(b => b.Grow(12f).HasPoint(at))
                    || _nodes.Exists(n => at.DistanceSquaredTo(n.Feet) < 21 * 21)
                    || _cacheMark is { } cache && at.DistanceSquaredTo(cache) < 32 * 32
                    || _rackFeet is { } rack && at.DistanceSquaredTo(rack) < 38 * 38) return false;
            }
            return true;
        }
    }
}
