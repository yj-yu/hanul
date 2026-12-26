using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private readonly List<Vector2> _moonStones = new();
    private CampaignRun.MoonRoute? _moonRoute;
    private int _sung;
    private int _birdHero = -1;

    private void ResetMoonTrail()
    {
        _moonRoute = null;
        _moonStones.Clear();
        _sung = 0;
        _birdHero = -1;
        _teaBirds.Clear();
    }

    private void TendMoonTrail()
    {
        if (_run is not { } run || _sea || Peek) return;
        if (_birdHero != run.HeroId)
        {
            ResetMoonTrail();
            _birdHero = run.HeroId;
            LayMoonTrail(run);
        }
        if (_moonRoute is { } goal && (run.Explorer is not { } ex || (!goal.Revisit && ex.Sites[goal.Site] == SiteKnowledge.Visited)
            || (goal.Flag is { } pin && !ex.Notes.Contains(pin))))
            ResetMoonTrail();
        if (_teaBirds.Count > 0 && !InteractionOpen && AcceptsWorldInput)
        {
            if (_hero.DistanceTo(_teapot) > 100 || run.World.LocationOf(run.Hero!) != _region)
                _teaBirds.Clear();
            else if (_moving || _retryPerch)
                for (int i = 0; i < _teaBirds.Count; i++)
                    if (_hero.DistanceTo(_teaBirds[i].Feet) <= 8)
                    {
                        _retryPerch = false;
                        ChooseBird(i);
                        break;
                    }
        }
    }

    // Sample the very same walkable polyline as the feet. Planning a bird's
    // trail must not replace a pending walk or trigger a departure callback.
    private void LayMoonTrail(CampaignRun run)
    {
        if (run.MoonTrailFrom(_region) is not { } route) return;
        Vector2 target;
        if (route.Next == _region)
        {
            if (_sites.Find(s => s.Id == route.Site) is not { } site) return;
            target = ClosestFieldFooting(site.Feet + Vector2.Down * 8);
        }
        else
        {
            if (_exits.Find(e => e.Region == route.Next) is not { } exit
                || ExitObstacle(run, run.Hero!, exit.Region) is not null) return;
            target = ClosestFieldFooting(exit.Point.MoveToward(_gate, 8));
            if (target.DistanceTo(exit.Point) >= 20) return;
        }
        if (!Walkable(target)) return;
        Queue<Vector2> corners = new();
        if (CanWalkStraight(_hero, target)) corners.Enqueue(target);
        else if (!PlanFieldWalk(target, corners)) return;
        Vector2 a = _hero;
        foreach (Vector2 b in corners)
        {
            int count = Mathf.Max(1, Mathf.RoundToInt(a.DistanceTo(b) / 31f));
            for (int i = 1; i <= count; ++i)
                _moonStones.Add(a.Lerp(b, i / (float)count));
            a = b;
        }
        _moonRoute = route;
    }

    private void CrossMoonStone(Vector2 from, Vector2 to)
    {
        if (_moonRoute == null || from == to) return;
        int first = _sung;
        while (_sung < _moonStones.Count)
        {
            Vector2 stone = _moonStones[_sung];
            if (stone.DistanceSquaredTo(Geometry2D.GetClosestPointToSegment(stone, from, to)) > 9 * 9) break;
            _sung++;
        }
        if (_sung > first)
            GameAudio.Play("bong_001", _sung == _moonStones.Count ? -6f : -15f, 180);
    }

    private bool MoonKey(InputEventKey key)
    {
        if (_way >= 0 || LocalFieldHero is null || key.Echo || key.CtrlPressed || key.AltPressed || key.MetaPressed)
            return false;
        if (_teaBirds.Count > 0 && !key.ShiftPressed)
        {
            if (key.Keycode == Key.Escape)
            {
                CancelFieldWalk();
                _teaBirds.Clear();
                return true;
            }
            if (key.Keycode is Key.E or Key.Enter or Key.KpEnter) return true;
            if (key.Keycode is Key.Key1 or Key.Key2)
            {
                int i = key.Keycode == Key.Key1 ? 0 : 1;
                if (i < _teaBirds.Count) _retryPerch = WalkToFieldPoint(_teaBirds[i].Feet);
                return true;
            }
        }
        if (key.Keycode != Key.E || !key.ShiftPressed || _sung >= _moonStones.Count) return false;
        FollowMoonTrail();
        return true;
    }

    private bool MoonClick(Vector2 point)
    {
        if (_way >= 0 || LocalFieldHero is null) return false;
        foreach (TeaBird bird in _teaBirds)
        {
            if (!bird.Label.HasPoint(point) && FieldPoint(bird.Feet, -_camera).DistanceTo(point) > 14) continue;
            _retryPerch = WalkToFieldPoint(bird.Feet);
            return true;
        }
        if (_sung >= _moonStones.Count || FieldPoint(_moonStones[_sung], -_camera).DistanceTo(point) > 14)
            return false;
        FollowMoonTrail();
        return true;
    }

    private void FollowMoonTrail()
    {
        if (_moonRoute is not { } route || !WalkToFieldPoint(_moonStones[_sung])) return;
        for (int i = _sung + 1; i < _moonStones.Count; i++) _exitSteps.Enqueue(_moonStones[i]);
        // At the border the bird waits. E or a separate click still owns the travel decision.
        if (route.Next == _region && route.Flag != null)
            _fieldArrival = () =>
            {
                if (_moonRoute == route && _sites.Find(s => s.Id == route.Site) is { } site
                    && _hero.DistanceTo(site.Feet) < Reach && (route.Revisit || _run?.Explorer?.Sites[route.Site] == SiteKnowledge.Found))
                    OpenCard(site);
            };
    }

    private void DrawMoonTrail(Vector2 offset)
    {
        if (_postcardFrame || _way >= 0) return;
        float scale = SpatialActive ? Mathf.Clamp(_spatial!.FieldZoom, 0.85f, 1.4f) : 1f;
        for (int i = Math.Max(0, _sung - 3); i < Math.Min(_sung + 4, _moonStones.Count); i++)
        {
            Vector2 ground = _moonStones[i];
            Vector2 foot = ground + offset;
            if (SpatialActive && !_spatial!.TryProjectFieldGround(ground, out foot)) continue;
            Vector2 next = i + 1 < _moonStones.Count ? FieldPoint(_moonStones[i + 1], offset) - foot : Vector2.Up;
            DrawMoonStone(foot, next.Normalized(), scale, i, i < _sung, i == _sung, _time);
        }
        if (!InteractionOpen) DrawTeaGuests(offset, scale);
    }
}
