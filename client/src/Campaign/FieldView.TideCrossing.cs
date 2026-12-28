using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public sealed partial class CampaignRun
{
    internal void TakeTideStones()
    {
        if (!HeroMode || Hero is not { } hero || !World.CanTakeTideStones(hero)
            || World.TidalDepartureTick(hero) is not int start) return;
        _simulation.Submit(new TakeTideStonesCommand
        {
            Tick = World.Tick, PlayerId = PlayerId, Sequence = _sequence++,
            From = hero.Region, Region = hero.TravelTo, Departure = start,
        });
        if (!Time.Running) StepOnce(wait: false);
    }
}

public partial class FieldView
{
    // Both branches share the recorded journey's longitudinal progress.
    // The first step is where the decision closes. No jump on a late choice.
    internal sealed class TideFork
    {
        internal const float Start = .39f, Split = .45f, End = .81f;
        internal readonly Vector2[] Dry = new Vector2[49];
        internal readonly Vector2[] Flats = new Vector2[49];

        internal static float Separation(float p) =>
            Mathf.SmoothStep(Split, .54f, p) * (1f - Mathf.SmoothStep(.72f, End, p));

        internal bool NearStones(Vector2 feet, float radius)
        {
            if (feet.X < Dry[0].X - radius || feet.X > Dry[^1].X + radius) return false;
            for (int i = 9; i < Dry.Length; i++)
            {
                if (Geometry2D.GetClosestPointToSegment(feet, Dry[i - 1], Dry[i]).DistanceSquaredTo(feet) <= radius * radius)
                    return true;
            }
            return false;
        }
    }

    private TideFork? _tideFork;

    private TideFork BuildTideFork()
    {
        var path = new TideFork();
        for (int i = 0; i < path.Dry.Length; i++)
        {
            float t = Mathf.Lerp(TideFork.Start, TideFork.End, i / (path.Dry.Length - 1f));
            path.Flats[i] = RoadAt(t);
            path.Dry[i] = path.Flats[i] + Vector2.Up * (65f * TideFork.Separation(t));
        }
        return path;
    }

    private Vector2 WalkingPoint(float p)
    {
        var point = RoadAt(p);
        return _tideFork != null && p is > TideFork.Split and < TideFork.End
            && _run?.Hero is { } hero && _run.World.OnTideStones(hero)
            ? point + Vector2.Up * (60f * TideFork.Separation(p)) : point;
    }

    // A companion steps ahead to signal the fork. Their actual journey clock
    // keeps running, even if the player's feet are held up below the stones.
    private Vector2 TideGuideFeet(float p)
    {
        float ahead = Mathf.SmoothStep(.30f, .43f, p) * (1f - Mathf.SmoothStep(.48f, .72f, p));
        float t = p + .042f * ahead;
        return RoadAt(t) + Vector2.Up * Mathf.Lerp(18f, 72f, TideFork.Separation(t));
    }

    private bool CanChooseStones => _tideFork != null && CanUseRoadControls && _run is
        { Autoplay: false, AutoResolvingBattle: null, Hero: { } hero } run && run.World.CanTakeTideStones(hero);

    private bool StoneKey(InputEventKey key)
    {
        if (key is not { Pressed: true, Keycode: Key.B, CtrlPressed: false, ShiftPressed: false,
            AltPressed: false, MetaPressed: false } || _tideFork == null || !CanUseRoadControls) return false;
        // A second press as the sign vanishes must not recruit back at the departure town.
        if (!key.Echo && CanChooseStones) _run!.TakeTideStones();
        return true;
    }

    private bool PickStones(Vector2 screen)
    {
        if (_tideFork is not { } path || !CanChooseStones) return false;
        bool guide = _roadRiders is [{ Shared: true } rider, ..] && StillOnThisRoad(rider, _run!.World)
            && HitsShownTraveller(screen, rider.Person.Id, RoadRiderFeet(rider, _run.World));
        if (!guide && !path.NearStones(FieldWorld(screen), 15f)
            && !HitPennant(path.Dry[12], screen) && !HitPennant(path.Dry[40], screen)) return false;
        _run!.TakeTideStones();
        return true;
    }

    private bool HitPennant(Vector2 tile, Vector2 screen)
    {
        Vector2 foot = tile + Vector2.Up * 15.5f;
        Vector2 pole = SpatialActive ? _spatial!.RackPoint(foot, 18f) : tile - _camera + Vector2.Up * 37f;
        Vector2 tip = SpatialActive ? _spatial!.RackPoint(foot + Vector2.Right * 17f, 18f) : pole + Vector2.Right * 16f;
        return Geometry2D.GetClosestPointToSegment(screen, pole, tip).DistanceSquaredTo(screen) <= 11f * 11f;
    }

    private void DrawFlatTideFork(TideFork path, Vector2 offset, int tide)
    {
        float reach = Mathf.SmoothStep(340f, 730f, tide);
        for (int i = 9; i < path.Dry.Length; i++)
        {
            var low = path.Flats[i] + offset;
            if (reach > 0f && i is >= 17 and <= 38)
            {
                float lip = low.Y + 80f - 96f * reach * Mathf.SmoothStep(16, 21, i) * (1f - Mathf.SmoothStep(34, 39, i));
                DrawRect(new Rect2(low.X - 7f, lip, 14f, 315f + offset.Y - lip), new Color(.18f, .50f, .58f, .65f * reach));
                DrawRect(new Rect2(low.X - 6f, lip, 11f, 2f), new Color(.75f, .93f, .90f, reach));
            }
            Vector2 tile = (path.Dry[i] + offset).Round();
            DrawRect(new Rect2(tile.X - 6, tile.Y - 11, 13, 25), new Color("#534a3f"));
            DrawRect(new Rect2(tile.X - 6, tile.Y - 12, 12, 22), new Color(i % 3 == 0 ? "#c1b395" : "#a09c86"));
            DrawRect(new Rect2(tile.X - 5, tile.Y - 11, 10, 2), new Color("#eedaaa"));
            if (i is 12 or 40)
            {
                DrawRect(new Rect2(tile.X, tile.Y - 43, 3, 29), new Color("#653927"));
                DrawRect(new Rect2(tile.X + 2, tile.Y - 41, 14, 7), new Color("#ed532a"));
                DrawRect(new Rect2(tile.X + 6, tile.Y - 41, 2, 7), new Color("#fbe0a5"));
            }
        }
    }
}
