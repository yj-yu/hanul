using Godot;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private Vector2[]? _workLane;
    private Vector2 _workStart, _workStop;
    private ReturnStroke[] _workPrints = [];

    // Reuse the town's depth-tested inbound tracks. The bridge deck, slopes
    // and occlusion under the travelling party follow the same geometry.
    private void StageWorkTrail(TownSpatialView view) =>
        view.ShowReturnTrail(WorkTrail());

    private void DrawWorkTrail(Vector2 offset)
    {
        var visible = new Rect2(-offset, new Vector2(Width, Height)).Grow(10);
        foreach (var stroke in WorkTrail())
            if (visible.HasPoint(stroke.A))
                DrawLine(stroke.A + offset, stroke.B + offset, stroke.Ink, stroke.Width);
    }

    private ReturnStroke[] WorkTrail()
    {
        float progress = WayProgress();
        var stop = WalkingPoint(progress);
        if (_workLane == _wayRoad && _workStop == stop && (_resuming || _hero == _workStart))
            return _workPrints;
        _workLane = _wayRoad;
        _workStart = _hero;
        _workStop = stop;

        // Preview ReturnToWay without taking control of the walk queue. Keep
        // the same prints under the rider when work ends, even on pause.
        if (!Walkable(stop)) return _workPrints = [];
        var path = new Queue<Vector2>();
        if (_resuming && _walkTo is { } first)
        {
            path.Enqueue(first);
            foreach (var point in _exitSteps) path.Enqueue(point);
        }
        else if (CanWalkStraight(_hero, stop)) path.Enqueue(stop);
        else if (!PlanFieldWalk(stop, path)) return _workPrints = [];

        // Journey progress runs away from home on either orientation of the
        // ford. Rejoin at the original stop, then turn towards the gate.
        // Leave the first stride clear for the bundle on either side.
        float next = 27f;
        int step = 0;
        var marks = new List<ReturnStroke>();
        var from = _hero;
        foreach (var point in path) Stamp(point, false);
        const float sample = 8f / (WayWidth - 68);
        for (int i = 1; i <= 28 && (i - 1) * sample < progress; i++)
            Stamp(WalkingPoint(Mathf.Max(0, progress - i * sample)), true);
        return _workPrints = marks.ToArray();

        void Stamp(Vector2 to, bool road)
        {
            var run = to - from;
            float span = run.Length();
            if (span < .01f) return;
            var along = run / span;
            var right = along.Orthogonal();
            for (; next < span; next += 13f)
            {
                float side = step++ % 2 == 0 ? 1f : -1f;
                var foot = from + along * next + right * (side * 2.2f);
                if (!Walkable(foot) || foot.DistanceSquaredTo(_workStart) < 26 * 26
                    || _roadWreckFoot is { } wheel && foot.DistanceSquaredTo(wheel) < 20 * 20) continue;
                var toe = along + right * (.12f * side);
                marks.Add(new(foot - toe * 3.4f, foot + toe * 3.4f, 4.6f, new Color("#142536"), .97f));
                marks.Add(new(foot - toe * 2.8f, foot - toe * 1.1f, 2.6f, new Color("#47aa99"), 1.08f));
                marks.Add(new(foot, foot + toe * 2.9f, 3.6f, road ? new Color("#ffde8b") : ReturnInk, 1.15f));
            }
            next -= span;
            from = to;
        }
    }

    // Test the contact edge of each shoe. Gaps between adjacent soles
    // still belong to the terrain, even round a bend.
    private bool HitsWorkTrail(Vector2 screen)
    {
        if (!WorkReturnActive || _postcardFrame || _workLane != _wayRoad
            || screen.Y < WayHeaderHeight || _captionClockBounds.HasPoint(screen)
            || FieldActionOverlaps(new Rect2(screen, Vector2.One))
            || SpatialActive && (_spatialDirty || _spatial!.OrbitDragging || _spatial.HitsFieldWreck(screen)))
            return false;
        for (int i = 0; i < _workPrints.Length; i += 3)
        {
            var sole = _workPrints[i];
            var a = RackPoint(sole.A, sole.Lift);
            var b = RackPoint(sole.B, sole.Lift);
            var closest = Geometry2D.GetClosestPointToSegment(screen, a, b);
            if (closest.DistanceSquaredTo(screen) <= 5f * 5f) return true;
        }
        return false;
    }
}
