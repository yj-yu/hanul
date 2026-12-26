using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private readonly record struct TrailPost(Vector2 Feet, Vector2 Direction);
    private sealed record CarpRoute(GateTrail Note, TrailPost? Entrance, TrailPost? Fork, Vector2[] Lane)
    {
        public int Goal => Note.Blocked ? Note.Alternative : Note.Beyond;
    }

    private CarpRoute? _carpRoute;
    private int _trailTick = -1;
    private FieldCaption? _trailLabel;
    private Rect2 _trailButton;
    private bool _followingCarp;
    private Vector2? _carpFeet;
    private Vector2 _carpHeading;
    private Vector2? _carpSource;
    private float _carpStart;

    private void ClearCarpTrail()
    {
        if (_followingCarp) CancelFieldWalk();
        _carpRoute = null;
        _trailTick = -1;
        _trailButton = default;
        _trailLabel?.Line.Dispose();
        _trailLabel = null;
    }

    private bool CheckCarpTrail(CampaignWorld world, Character hero, bool justArrived)
    {
        if (_way >= 0 || !_hasTown || _sea || Peek || hero.TravelTo >= 0 || hero.Region != _region)
        {
            if (_trailTick < 0) return false;
            ClearCarpTrail();
            return true;
        }
        if (_trailTick == world.Tick) return false;
        _trailTick = world.Tick;
        GateTrail? note = world.GateTrailFor(hero);
        if (_carpRoute?.Note == note) return false;

        // A warning changes what the player agreed to follow. Never switch roads underfoot.
        if (_followingCarp)
        {
            CancelFieldWalk();
            Toast(Loc.T("길잉어가 멈췄다. 길 사정이 달라졌다."));
        }
        _trailButton = default;
        _carpRoute = note is { } remembered ? PlanCarpTrail(remembered) : null;
        if (justArrived && _carpRoute != null && AcceptsWorldInput) _run!.Time.Pause();
        return true;
    }

    private CarpRoute? PlanCarpTrail(GateTrail note)
    {
        int from = _exits.FindIndex(e => e.Region == note.Origin);
        int toward = _exits.FindIndex(e => e.Region == note.Beyond);
        if (from < 0 || toward < 0 || from >= _roads.Count || toward >= _roads.Count) return null;
        // Both posts stay on the road as it was described, even after a closure.
        var incoming = BranchLane(from).Reverse().ToArray();
        var entrance = RoadShoulder(incoming, 91f);
        var fork = RoadShoulder(_roads[toward], 98f);
        if (entrance == null && fork == null) return null;
        int target = note.Blocked ? _exits.FindIndex(e => e.Region == note.Alternative) : toward;
        Vector2[] lane = [];
        if (target >= 0 && target < _roads.Count)
        {
            lane = BranchLane(target);
            if (target != from)
            {
                // Stop retracing the incoming road where the target branch joins it.
                int split = 0;
                while (split + 1 < lane.Length && split + 1 < incoming.Length
                    && lane[split + 1] == incoming[^(split + 2)]) split++;
                lane = [.. incoming.AsSpan(0, incoming.Length - split - 1), .. lane.AsSpan(split)];
            }
        }
        return new(note, entrance, fork, lane);
    }

    private TrailPost? RoadShoulder(Vector2[] path, float along)
    {
        for (int i = 1; i < path.Length; i++)
        {
            Vector2 leg = path[i] - path[i - 1];
            if (leg.IsZeroApprox()) continue;
            if (along > leg.Length()) { along -= leg.Length(); continue; }
            Vector2 heading = leg.Normalized();
            Vector2 centre = path[i - 1] + heading * along;
            foreach (float offset in new[] { 19f, -19f, 15f, -15f })
            {
                Vector2 post = centre + heading.Orthogonal() * offset;
                if (!Walkable(post) || IsWater(post) || NearRoad(post, 10f)
                    || post.DistanceTo(_gate) < 59f || (_rackFeet is { } rack && post.DistanceTo(rack) < 36f) || _sites.Exists(x => x.Feet.DistanceTo(post) < 26f)) continue;
                return new TrailPost(post, heading);
            }
            // A bridge or a crowded junction can occupy the preferred shoulder.
            along = 0;
        }
        return null;
    }

    private bool CanCallCarp => _carpRoute is { } route && GuideInput && AcceptsWorldInput
        && _guide == null && !_walkingWithGuide && !_followingCarp && !InteractionOpen
        && (_nearExit == null || _nearExit.Region != route.Goal);

    private void FollowCarp()
    {
        if (!CanCallCarp || _carpRoute is not { } route || _run!.Hero is not { } hero) return;
        if (_run.World.GateTrailFor(hero) != route.Note) return;
        if (route.Lane.Length < 2)
        {
            Toast(Loc.T("길잉어가 매듭 아래 숨었다. 안전한 샛길이 없다."));
            return;
        }
        if (!WalkAlongLane(route.Lane)) return;
        _followingCarp = true;
        _carpStart = _time;
        _carpSource = null;
        foreach (var post in new[] { route.Entrance, route.Fork })
            if (post is { } sign && sign.Feet.DistanceTo(_hero) < 98f
                && (_carpSource == null || sign.Feet.DistanceTo(_hero) < _carpSource.Value.DistanceTo(_hero)))
                _carpSource = sign.Feet;
        if (_carpSource != null && !route.Note.Blocked)
            Toast(Loc.F("{0} 묶은 잉어가 실을 풀고 헤엄친다.", PeopleText.Subject(_run.PersonName(route.Note.Guide))));
        _fieldArrival = () =>
        {
            _followingCarp = false;
            _carpFeet = null;
            GameAudio.Play("drop_002", -9f, 150);
        };
        GameAudio.Play("cloth2", -10f, 120);
    }

    // Look ahead along the actual queue (including any rejoin or bridge), never through a bend.
    private void SwimCarp()
    {
        if (!_followingCarp || _walkTo is not { } first) return;
        float ahead = 39f;
        Vector2 cursor = _hero;
        void Swim(Vector2 next)
        {
            if (cursor.IsEqualApprox(next)) return;
            _carpHeading = (next - cursor).Normalized();
            float step = Mathf.Min(ahead, cursor.DistanceTo(next));
            cursor += _carpHeading * step;
            ahead -= step;
        }
        Swim(first);
        foreach (Vector2 stop in _exitSteps)
        {
            if (ahead <= 0) break;
            Swim(stop);
        }
        if (_carpSource is { } knot && !UiFx.Still && !GameOptions.LowGraphics)
        {
            // Start on the silk itself, then slip down to the lane alongside the traveller.
            float wake = Mathf.SmoothStep(0f, 0.64f, _time - _carpStart);
            cursor = knot.Lerp(cursor, wake);
        }
        _carpFeet = cursor;
    }

    private bool ClickCarpTrail(Vector2 click)
    {
        if (!CanCallCarp || _carpRoute is not { } route || FieldActionOverlaps(new Rect2(click, Vector2.One))) return false;
        bool Hit(TrailPost? sign) => sign is { } post && InView(post.Feet, 10f)
            && RackPoint(post.Feet, 11f).DistanceSquaredTo(click) <= 16 * 16;
        if (!Hit(route.Entrance) && !Hit(route.Fork) && !_trailButton.HasPoint(click)) return false;
        FollowCarp();
        return true;
    }

    private void DrawTrailLabel()
    {
        _trailButton = default;
        if (_followingCarp)
        {
            // Keep the names of passing ruins off the moving pair.
            _regionalPlaques.Add(new Rect2(RackPoint(_hero, 9f) - new Vector2(11, 15), new Vector2(22, 30)));
            if (_carpFeet is { } fish)
                _regionalPlaques.Add(new Rect2(RackPoint(fish, 11f) - new Vector2(13, 10), new Vector2(26, 20)));
        }
        if (_postcardFrame || !CanCallCarp || _carpRoute is not { } route || _walkTo != null) return;
        TrailPost? closest = null;
        void Consider(TrailPost? sign)
        {
            if (sign is not { } p || !InView(p.Feet, 0)) return;
            if (closest == null || _hero.DistanceSquaredTo(p.Feet) < _hero.DistanceSquaredTo(closest.Value.Feet))
                closest = p;
        }
        Consider(route.Entrance);
        Consider(route.Fork);
        if (closest is not { } post) return;
        var run = _run!;
        string text = !route.Note.Blocked ? Loc.F("Shift+E  길잉어 따라 {0} 방면", run.RegionName(route.Note.Beyond))
            : route.Goal < 0 ? Loc.F("{0} 길 위험", run.RegionName(route.Note.Beyond))
            : Loc.F("길 위험 · Shift+E  {0} 방면", run.RegionName(route.Goal));
        if (_trailLabel is not { } caption || caption.Text != text || caption.Language != Loc.Language)
        {
            _trailLabel?.Line.Dispose();
            _trailLabel = caption = ShapeFieldCaption(text, Loc.Language, PixelFont.Bold, UiTheme.JourneyLandmarkSize);
        }
        Rect2 area = FieldTagBounds(caption, RackPoint(post.Feet, 28f));
        if (!PlaceExitTag(area, FieldHeaderHeight + 2f, _captionClockBounds,
            ExitTagObstacle(_fieldNotice, GetGlobalTransformWithCanvas().AffineInverse()), out _trailButton)) return;
        DrawFieldTag(caption, _trailButton, route.Note.Blocked ? new Color("#ffbf92") : new Color("#ffe1a0"));
    }

    private void StageCarpTrail(TownSpatialView view)
    {
        void Stage(TrailPost? post, int slot) => view.ShowCarpTrail(post?.Feet, post?.Direction ?? default,
            _carpRoute?.Note.Blocked == true, slot);
        Stage(_carpRoute?.Entrance, 0);
        Stage(_carpRoute?.Fork, 1);
        view.ShowCarpSpirit(_carpFeet, _carpHeading, _time, UiFx.Still || GameOptions.LowGraphics);
    }

    private void OrderFlatCarpTrail(List<(float Y, Action Draw)> order)
    {
        if (SpatialActive || _carpRoute is not { } route) return;
        void Add(TrailPost? post)
        {
            if (post is { } p) order.Add((p.Feet.Y, () =>
                DrawCarpTrail(this, p.Feet - _camera, p.Direction, route.Note.Blocked)));
        }
        Add(route.Entrance);
        Add(route.Fork);
        if (_carpFeet is { } fish)
            order.Add((fish.Y, () => DrawCarpSpirit(fish - _camera, _carpHeading, _time, UiFx.Still || GameOptions.LowGraphics)));
    }
}
