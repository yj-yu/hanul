using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private sealed record LevyLane(Vector2[] Route, float FromPost, float Length);
    private readonly LevyLane?[] _levyLanes = new LevyLane?[2];
    private GateClash? _watchClash;

    // A short fight can resolve between two draws. Finish the call to arms
    // before bringing back the survivors, without keeping a second watch at
    // the braziers. A new garrison or a new levy supersedes this handover.
    private bool DrawGateLevy(GateClash clash, GateDuty duty, TownSpatialView? view, Color light,
        List<(float Y, Action Draw)>? order)
    {
        const float muster = 1.35f, home = 1.85f;
        float after = Mathf.Min(clash.After, clash.Age - muster);
        if (after >= home || clash.Disbanded && duty.Recruits != clash.Survivors
            || duty.Company is { } current && current.Id != clash.MilitiaId
            || duty.Company == null && !clash.Disbanded && clash.Survivors != 0) return false;
        if (_watchClash != clash)
        {
            // Opening the road after a defeat must not conjure a fresh levy.
            _watchClash = clash;
            Array.Clear(_levyLanes);
            if (!clash.Resolved || _watchFeet[0] != null || _watchFeet[1] != null)
            {
                for (int i = 0; i < 2; i++)
                    _levyLanes[i] = _posts[i] is { } post ? TraceLevyLane(post, i) : null;
                if (_levyLanes[_frontWatch] == null && _levyLanes[1 - _frontWatch] != null)
                    _frontWatch = 1 - _frontWatch;
            }
        }
        if (_levyLanes[0] == null && _levyLanes[1] == null) return false;
        Array.Clear(_watchFeet);
        bool outward = clash.Age < muster;
        Army? bearer = outward ? _run!.World.ArmyById(clash.MilitiaId) : duty.Company;
        int standard = _levyLanes[0] != null && (outward || duty.Posted(WatchSide(duty, 0))) ? 0 : 1;
        for (int i = 0; i < 2; i++)
        {
            if (_posts[i] is not { } post)
            {
                view?.SetWatchFire(i, null, false, false);
                continue;
            }
            int side = outward ? i * 2 - 1 : WatchSide(duty, i);
            bool posted = duty.Posted(side);
            bool returning = !outward && after >= 0f && posted && clash.Survivors > 0;
            float back = Mathf.Clamp((after - i * .13f) / (home - .18f), 0, 1);
            bool lit = returning && back >= .95f && _levyLanes[i] != null;
            var uniform = outward ? (i == 0 ? clash.FirstUnit : clash.LastUnit)
                : clash.Disbanded && back < 1f ? null : duty.UnitAt(side);
            if (view != null) view.SetWatchFire(i, post.Fire, lit, uniform != null);
            else if (post.Fire is { } pit && InView(pit, 42))
                OrderWatchFire(order!, pit, lit, uniform != null);
            if (!outward && !returning || _levyLanes[i] is not { } lane) continue;

            // Sample the infantry and spear ends of the actual levy. Both
            // files follow the same stones, with room for the pole to pass.
            int files = outward && !GameOptions.LowGraphics && clash.Mobilized >= 4 ? 2 : 1;
            for (int rank = 0; rank < files; rank++)
            {
                float pace = Mathf.Max(0f, clash.Age - .08f * i) / (muster - .34f);
                float distance = outward ? pace * lane.Length - rank * 21f
                    : Mathf.Lerp(lane.Length, lane.FromPost, back);
                if (distance > lane.Length || rank > 0 && distance < lane.FromPost) continue;
                var feet = ApproachLane(lane.Route, distance, out var heading);
                if (!outward) heading = back >= 1 ? _hero - feet : -heading;
                float walked = outward ? distance : lane.Length - distance;
                bool carrying = bearer != null && i == standard && rank == 0;
                bool lamp = returning && uniform == null || rank == 0 && _run!.World.IsNight && !carrying;
                if (!DrawWatchman(view, order, light, uniform, side + 1 + rank, feet, heading,
                    walked, outward || back < 1, lamp)) continue;
                _watchFeet[rank * 2 + i] = feet;
                if (!carrying || bearer == null) continue;
                int pole = FieldScreenDirection(heading).X < 0 ? 1 : -1;
                WatchStandard(bearer, feet, pole, view, light, order);
            }
        }
        return true;
    }

    // Start where the greeter was last seen. Trace the road towards the
    // town on this side of the midpoint, leaving its centre for the hero's
    // files. Cache the tested walk once for both directions and renderers.
    private LevyLane? TraceLevyLane(WatchPost post, int slot)
    {
        var route = new List<Vector2>(16);
        var start = _watchFeet[slot] ?? post.Door;
        if (start.DistanceSquaredTo(post.Door) > .01f) route.Add(start);
        route.Add(post.Door);
        float approach = start.DistanceTo(post.Door), length = approach;
        float sign = post.Station < .5f ? -1 : 1;
        float shoulder = 22f;
        for (int step = 1; step <= 12; step++)
        {
            float t = post.Station + sign * step * 8f / (WayWidth - 68f);
            if (t < .006f || t > .994f) break;
            Vector2 centre = RoadPoint(t);
            Vector2 across = RoadPoint(t - .008f).DirectionTo(RoadPoint(t + .008f)).Orthogonal() * (1 - 2 * slot);
            bool clear = false;
            for (int choice = 0; choice < 5; choice++)
            {
                float width = Mathf.MoveToward(shoulder, 27f, 3f) + (choice % 2 == 0 ? 1 : -1) * ((choice + 1) / 2) * 4f;
                if (width < 17 || width > 34 || Mathf.Abs(width - shoulder) > 7) continue;
                Vector2 next = centre + across * width;
                if (!Free(next) || !Free(route[^1].Lerp(next, .5f))) continue;
                length += route[^1].DistanceTo(next);
                route.Add(next);
                shoulder = width;
                clear = true;
                break;
            }
            if (!clear) break;
        }
        return route.Count < 2 || length - approach < 15f ? null : new(route.ToArray(), approach, length);

        bool Free(Vector2 at)
        {
            if (!DryWayGround(at) || post.Fire?.DistanceSquaredTo(at) < 15 * 15) return false;
            if (_mountainRelief is { } relief && (at.Y - relief.TrailY(at.X)) * relief.ValleySide > 27f)
                return false;
            foreach (var prop in _decor)
                if (prop.Feet.DistanceSquaredTo(at) < 9 * 9) return false;
            foreach (var node in _nodes)
                if (node.Feet.DistanceSquaredTo(at) < 13 * 13) return false;
            return true;
        }
    }
}
