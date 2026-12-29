using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

// The field and town have separate grids. A transfer is valid only during the synchronous
// gate crossing. Opening a town from the atlas or loading a save never inherits a walk.
public sealed partial class CampaignRun
{
    internal int? WalkThroughGate { get; set; }
    internal int? WalkToContactId { get; set; }
    internal SavedHostStop? WalkToHostStop { get; set; }
    internal bool WalkToKeeper { get; set; }
    internal string? WalkToVenue { get; set; }
    internal TownDirections? ReturnToPost { get; set; }
}

public partial class FieldView
{
    private readonly record struct GateLight(Vector2 Feet, Vector2 Inward, bool Gate);
    private readonly List<GateLight> _townLights = new();
    private bool _onTownRoad;
    private Vector2 _townLook;

    private bool OnTownGround => !OnWay && _hasTown && !_sea && !Peek;
    private bool TownWalkAllowed => OnTownGround && GuideInput;

    // Bedtime can fall between a requested walk and its last step. Finish the
    // crossing without starting a visit, handing in a letter or claiming a cart.
    private bool EnterForNight(int region)
    {
        if (_region != region || !OnTownGround || _hero.DistanceSquaredTo(_gate) >= Reach * Reach
            || _run?.SleepingInTown(region) != true || !FieldApproachClear) return false;
        TownEntered?.Invoke();
        return true;
    }

    // The ordinary E action remains local to a road. It never replaces a nearer door,
    // settlement, exit, travelling companion or gathering interaction.
    private bool CanTakeTownRoad => TownWalkAllowed && !_moving && _walkTo == null && !_onTownRoad
        && !_nearGate && !AtGuideKnot && _guide == null && NearRoad(_hero, 37f);

    private int TownRoadUnderfoot(out int towardGate)
    {
        towardGate = 0;
        // Find the road under the traveller, including the common approach to the gate.
        int branch = -1;
        float best = 40 * 40;
        for (int i = 0; i < _roads.Count; i++)
        {
            var road = RegionalRoadPath(i);
            for (int s = 1; s < road.Length; s++)
            {
                var foot = Geometry2D.GetClosestPointToSegment(_hero, road[s - 1], road[s]);
                float d = foot.DistanceSquaredTo(_hero);
                if (d >= best) continue;
                best = d;
                branch = i;
                towardGate = s - 1;
            }
        }
        return branch;
    }

    private Vector2 GateApproachFoot => _gate + Vector2.Down * 10f;

    private int? _seeking;
    private void WalkToTownGate(bool square = false, string? venue = null, TownDirections? back = null,
        int? seek = null, TownLot? lot = null, int? worker = null, SavedHostStop? hostStop = null)
    {
        if (!TownWalkAllowed) return;
        if (_onTownRoad) { CancelFieldWalk(); return; }
        int branch = TownRoadUnderfoot(out _);
        Vector2 threshold = GateApproachFoot;
        if (branch >= 0 && _hero.DistanceSquaredTo(_gate) > 45f * 45f)
        {
            // Reverse a copy. The same arrays are used for leaving, rendering and bridges.
            var lane = BranchLane(branch).Reverse().ToArray();
            lane[^1] = threshold;
            if (!WalkAlongLane(lane)) return;
        }
        else if (!WalkToFieldPoint(threshold, approach: true)) return;
        _onTownRoad = true;
        _seeking = seek;
        LightPlannedWalk();
        int region = _region;
        _fieldArrival = () =>
        {
            _onTownRoad = false;
            _townLook = Vector2.Zero;
            _seeking = null;
            if (EnterForNight(region)) return;
            // Cancelling the walk drops this callback. Only the town entered
            // on this step can see which roof or lantern the traveller chose.
            GateDestinationLot = lot;
            GateDestinationWorker = worker;
            try { CrossTownGate(region, square, venue, back, seek: seek, hostStop: hostStop); }
            finally { GateDestinationLot = null; GateDestinationWorker = null; }
        };
    }

    private void CrossTownGate(int region, bool square, string? venue, TownDirections? back = null, bool keeper = false,
        int? seek = null, SavedHostStop? hostStop = null)
    {
        if (!TownWalkAllowed || _region != region || _hero.DistanceTo(_gate) >= Reach) return;
        if (hostStop != null && hostStop != ReturningHost(out _)) return;
        _guide = null;
        var run = _run!;
        run.WalkThroughGate = square ? region : null;
        run.WalkToContactId = ContactAtGate(seek);
        run.WalkToHostStop = hostStop;
        run.WalkToVenue = venue;
        run.WalkToKeeper = keeper;
        run.ReturnToPost = back;
        try { TownEntered?.Invoke(); }
        finally
        {
            run.WalkThroughGate = null;
            run.WalkToContactId = null;
            run.WalkToHostStop = null;
            run.WalkToVenue = null;
            run.WalkToKeeper = false;
            run.ReturnToPost = null;
        }
        if (_directions is { Market: true }) run.ForgetMarketLeg();
        if (venue != null || seek != null || hostStop != null) ClearDirections();
    }

    // Frame the bend ahead without moving either the input surface or an idle camera.
    private Vector2 TownRoadLook(float delta, float zoom)
    {
        if (TownSpatialView.SteadyCamera || _way >= 0) return _townLook = Vector2.Zero;
        Vector2 aim = Vector2.Zero;
        if ((_onTownRoad || _followingSwallow) && _walkTo is { } first)
        {
            Vector2 next = first;
            foreach (Vector2 step in _exitSteps)
            {
                if (next.DistanceTo(_hero) >= 54) break;
                next = step;
            }
            aim = (next - _hero).LimitLength(46f) * (0.8f / zoom);
        }
        _townLook = _townLook.Lerp(aim, 1f - Mathf.Exp(-5f * delta));
        if (_townLook.LengthSquared() < 0.01f) _townLook = Vector2.Zero;
        return _townLook;
    }

    // Landmarks are part of the layout, not effects attached to the screen. Both renderers
    // and pointer selection use the same planted foot. Keep them clear of future carp knots.
    private void PlanTownLights()
    {
        if (!_hasTown || _sea) return;
        // Plant lamps beside the piers. From the water the nearer lamp
        // otherwise covers the entire opening and takes clicks on the road.
        ReadOnlySpan<int> widths = [48, 39, 31, 23];
        foreach (int sign in new[] { -1, 1 })
        foreach (int width in widths)
        {
            var at = _gate + new Vector2(width * sign, 9);
            if (!Clear(at)) continue;
            _townLights.Add(new(at, Vector2.Up, true));
            break;
        }
        foreach (var road in _roads)
        {
            float until = 148;
            float travelled = 0;
            for (int i = road.Length - 1; i > 0; i--)
            {
                var start = road[i];
                var end = road[i - 1];
                float span = start.DistanceTo(end);
                if (span < 0.01f) continue;
                var dir = (end - start) / span;
                while (until <= travelled + span)
                {
                    var centre = start + dir * (until - travelled);
                    until += 139;
                    if (centre.DistanceTo(_gate) < 102 || Math.Abs(centre.DistanceTo(_gate) - 155) < 25) continue;
                    var shoulder = dir.Orthogonal() * 22;
                    var feet = centre + shoulder;
                    if (!Clear(feet)) feet = centre - shoulder;
                    if (Clear(feet)) _townLights.Add(new(feet, dir, false));
                }
                travelled += span;
            }
        }

        bool Clear(Vector2 p) => Walkable(p) && !IsWater(p) && !NearRoad(p, 13f)
            && !_sites.Exists(s => s.Feet.DistanceSquaredTo(p) < 39 * 39)
            && !_exits.Exists(e => e.Point.DistanceSquaredTo(p) < 55 * 55)
            && !_townLights.Exists(l => l.Feet.DistanceSquaredTo(p) < 36 * 36)
            && !(_rackFeet is { } rack && rack.DistanceSquaredTo(p) < 25 * 25);
    }

    private bool ClickTownLight(Vector2 point)
    {
        if (!TownWalkAllowed) return false;
        if (SpatialActive && _spatial is { } view)
        {
            var ray = view.FieldRayAt(point);
            float reach = ray.Far;
            view.GateRoofAt(ray, ref reach);
            foreach (var site in _sites)
                if (site.Shown(_run!, Peek) && _spatialLandmarkBounds.TryGetValue(site.Id, out var box)
                    && box is { } solid) ray.Nearer(solid, ref reach);
            if (!view.HitsGateLight(ray, reach)) return false;
            if (!_onTownRoad) WalkToTownGate(square: true);
            return true;
        }
        foreach (var post in _townLights)
        {
            if (!InView(post.Feet, 20)) continue;
            Vector2 head = RackPoint(post.Feet, post.Gate ? 19 : 16);
            if (Geometry2D.GetClosestPointToSegment(point, head, RackPoint(post.Feet, 0)).DistanceTo(point) > 10f)
                continue;
            if (!_onTownRoad) WalkToTownGate(square: true);
            return true;
        }
        return false;
    }

    private void OrderTownLights(List<(float Y, Action Draw)> order)
    {
        if (SpatialActive || _way >= 0) return;
        foreach (var post in _townLights)
        {
            if (!InView(post.Feet, 34f)) continue;
            order.Add((post.Feet.Y, () =>
            {
                Vector2 at = (post.Feet - _camera).Round();
                Vector2 top = at + Vector2.Up * (post.Gate ? 19 : 16);
                float night = FieldClock(_run!.World).Moon;
                if (night > 0)
                {
                    DrawFieldGlow(top, 21, new Color(1f, 0.48f, 0.12f, 0.48f * night));
                    DrawFieldLight(at, new(54, 21), new(1f, 0.63f, 0.21f, 0.42f * night));
                }
                DrawEllipse(at, new(5, 2), Shadow);
                DrawRect(new Rect2(top.X - 1, top.Y, 3, at.Y - top.Y), new Color("#533930"));
                DrawRect(new Rect2(top.X - 3, top.Y - 5, 7, 10), new Color("#ae381e"));
                DrawRect(new Rect2(top.X - 2, top.Y - 4, 5, 8), new Color("#ffb441"));
                DrawRect(new Rect2(top.X - 6, top.Y - 6, 13, 2), new Color("#243d43"));
                DrawRect(new Rect2(top.X - 4, top.Y - 8, 9, 2), new Color("#477475"));
                DrawRect(new Rect2(top.X, top.Y - 3, 2, 6), new Color("#fff4ac"));
            }));
        }
    }
}
