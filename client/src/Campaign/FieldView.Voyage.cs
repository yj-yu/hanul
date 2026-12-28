using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private FieldVoyage? _voyage;
    private Exit? _returnMooring;
    private Exit? _pointedMooring;
    private Exit? _chosenMooring;
    private readonly List<(Exit Exit, Vector2 Foot, Vector2 Tip)> _drawnMoorings = new();

    private void LayOutMoorings(CampaignWorld world, Vector2 centre)
    {
        var origin = world.RegionData(_region).Position;
        var bearings = new System.Numerics.Vector2[_exits.Count];
        for (int i = 0; i < bearings.Length; i++)
        {
            var port = world.RegionData(_exits[i].Region).Position;
            bearings[i] = new(port.X - origin.X, port.Y - origin.Y);
        }
        int back = world.RecentRoadLegs(_run!.HeroId) is [{ } last, ..] && last.To == _region
            ? _exits.FindIndex(e => e.Region == last.From) : -1;
        _returnMooring = back >= 0 ? _exits[back] : null;
        var offsets = FieldVoyage.Moorings(bearings, back);
        for (int i = 0; i < offsets.Length; i++)
            _exits[i].Point = centre + new Vector2(offsets[i].X, offsets[i].Y);
    }

    // Hit the full projected mast, even under a steep or rotated camera.
    private Exit? PickMooring(Vector2 pointer)
    {
        if (!_sea || OnWay || _voyage.HasValue || _postcardFrame) return null;
        Exit? nearest = null;
        float best = 10f * 10f;
        foreach (var (exit, foot, tip) in _drawnMoorings)
        {
            Vector2 hit = foot == tip ? foot : Geometry2D.GetClosestPointToSegment(pointer, foot, tip);
            float distance = hit.DistanceSquaredTo(pointer);
            if (distance < best)
            {
                nearest = exit;
                best = distance;
            }
        }
        return nearest;
    }

    private bool CoversMooring(Rect2 tag)
    {
        foreach (var (exit, foot, tip) in _drawnMoorings)
        {
            float width = exit == _returnMooring ? 11f : 7f;
            Rect2 pole = new(foot.Min(tip) - new Vector2(width, 1),
                (foot - tip).Abs() + new Vector2(width * 2, 5));
            if (tag.Intersects(pole)) return true;
        }
        return false;
    }

    // Keep the tag touching its own mast even where several ports have
    // similar bearings. A displaced label over the next light invites a misclick.
    private bool PlaceMooringTag(Exit exit, Vector2 size, float top, Rect2 traveller, Rect2 clock,
        Rect2 notice, out Rect2 bounds)
    {
        foreach (var (mark, foot, tip) in _drawnMoorings)
        {
            if (exit != mark) continue;
            float above = tip.Y - size.Y - 3f, below = foot.Y + 7f;
            float middle = (foot.Y + tip.Y - size.Y) * .5f;
            float gap = mark == _returnMooring ? 13f : 9f;
            float x = foot.X - size.X / 2f;
            ReadOnlySpan<Vector2> places =
            [
                new(x, above), new(x, below),
                new(foot.X - gap - size.X, middle), new(foot.X + gap, middle),
                new(x - size.X * .35f, above), new(x + size.X * .35f, above),
                new(x - size.X * .35f, below), new(x + size.X * .35f, below),
            ];
            foreach (Vector2 at in places)
            {
                var candidate = new Rect2(at.Round(), size);
                if (candidate.Position.X < 3f || candidate.End.X > Width - 3f
                    || candidate.Position.Y < top || candidate.End.Y > Height - 4f
                    || candidate.Intersects(traveller) || candidate.Intersects(clock) || candidate.Intersects(notice)
                    || FieldActionOverlaps(candidate) || ExitTagCrowded(candidate) || CoversMooring(candidate))
                    continue;
                bounds = candidate;
                return true;
            }
            break;
        }
        bounds = default;
        return false;
    }

    private bool FocusMooring()
    {
        if (!_sea || _voyage.HasValue || OnWay) return false;
        var next = AcceptsWorldInput && !InteractionOpen ? ExitAtTag(GetLocalMousePosition()) : null;
        if (_walkTo == null) _chosenMooring = null;
        if (next == _pointedMooring) return false;
        _pointedMooring = next;
        return true;
    }

    private float MooringPriority(Exit exit)
    {
        if (exit == _chosenMooring) return -4;
        if (exit == _pointedMooring) return -3;
        if (exit == _nearExit) return -2;
        if (exit == _returnMooring) return -1;
        return exit.Point.DistanceSquaredTo(_hero);
    }

    private (int Place, int Hours, bool Resting, bool Sailing, bool Chart, string Language)? _seaHeading;

    private void ShowSeaHeading(CampaignWorld world, Character hero, bool sailing)
    {
        int place = sailing ? hero.TravelTo : _region;
        int hours = sailing ? world.TravelHoursLeft(hero) : 0;
        bool rest = world.SeaRestUntil(hero) is not null;
        bool chart = CanGlanceAtMap;
        var stamp = (place, hours, rest, sailing, chart, Loc.Language);
        if (_seaHeading == stamp) return;
        _seaHeading = stamp;
        string state = rest ? Loc.T("선상 휴식 중") : sailing ? Loc.T("항해 중") : Loc.T("정박 중");
        string facts = sailing ? Loc.F("{0}시간 남음", hours) : string.Empty;
        if (chart)
        {
            if (sailing) facts += UiTheme.JourneyFactSeparator;
            facts += Loc.F("{0} 해도", KeyMap.Hotkeys.Caption("hero.fields"));
        }
        SetFieldHeader(_run!.RegionName(place), state, facts, rest ? UiPalette.Gold : UiPalette.Cream, seaChart: chart);
    }

    private void BeginVoyage(CampaignWorld world, Character hero)
    {
        // The simulation keeps the last reached port while on the water. Stage the sea
        // separately and leave that location, its discovery and its saved orders alone.
        LayOut(world.IsSea(hero.Region) ? hero.Region : hero.TravelTo);
        _voyage = FieldVoyage.Begin(world, hero, FieldWidth, FieldHeight);
        _nearExit = null;
        _nearSite = null;
        _nearGate = false;
        _moving = false;
        _road!.Hide();
        _card!.Hide();
        SetFieldAction(null);
        ResetMoonTrail();
        ResetFieldTrail();
        _boatWakeStrength = 0f;
    }

    private void PlaceVoyage(CampaignWorld world, Character hero, FieldVoyage leg)
    {
        float progress = leg.Progress(hero.ArriveTick - world.Tick, world.RecordedRoadProgress(hero));
        var at = leg.Position(progress);
        var heading = leg.Heading(progress);
        _hero = new Vector2(at.X, at.Y);
        FaceTravel(new Vector2(heading.X, heading.Y));
        UpdateHeader(world, hero);
    }

    private void UpdateVoyage(CampaignWorld world, Character hero, bool onWay, bool held)
    {
        if (onWay || held)
        {
            _voyage = null;
            return;
        }

        if (FieldVoyage.OnLink(world, hero))
        {
            if (_voyage is not { } current || current.From != hero.Region || current.To != hero.TravelTo)
                BeginVoyage(world, hero);
            PlaceVoyage(world, hero, _voyage!.Value);
            return;
        }

        if (_voyage is not { } previous) return;
        _voyage = null;
        _boatWakeStrength = 0f;
        int at = world.LocationOf(hero);
        if (at < 0) return;
        int other = at == previous.From ? previous.To : previous.From;
        LayOut(at);
        // Return to the landing on cancellation. Out at sea the arrival is the open anchorage.
        _hero = RegionalArrival(_sea ? null : _exits.Find(e => e.Region == other));
        ResetFieldTrail();
        _moving = false;
    }
}
