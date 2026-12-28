using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private Vector2? _foxFeet;
    private bool _foxLeft, _foxRunning, _foxCarrying;
    private int _foxFrame;
    private Exit? _foxPost;
    private FoxRoadOffer? _foxOffer;
    private Rect2 _foxHint;

    private bool FoxAtGate => _surveyRoads && _postedSortie == null && _foxSign != null
        && _rallyWalk == null && _nearExit == null && AtCrossroads;

    private bool AtFoxPost => _rallyWalk == null && TownWalkAllowed && _nearSite == null && _nearExit != null && _walkTo == null
        && (!_moving || _guide is { Landed: true } guide && guide.Exit == _nearExit)
        && !_onTownRoad && !CanCallCarp && !CanFollowGateGuide && _run is
            { Autoplay: false, AwaitingBattle: null, Hero: { Army: < 0 } };

    private bool UpdateMoonFox(CampaignWorld world, Character hero)
    {
        var before = (_foxFeet, _foxLeft, _foxRunning, _foxCarrying, _foxFrame, _foxPost, _foxOffer);
        _foxPost = null;
        _foxOffer = null;
        _foxFeet = null;
        _foxRunning = _foxCarrying = false;
        if (OnWay && world.OnFoxRoad(hero) && _wayRoad.Length > 1)
        {
            _foxCarrying = true;
            // Follow the actual bend and wait on the road if the rider steps off it.
            float t = WayProgress();
            float ahead = Mathf.Min(1, t + 66f / Mathf.Max(1f, _wayRoad[^1].X - _wayRoad[0].X));
            _foxFeet = RoadAt(ahead);
            _foxRunning = _run!.Time.Running && !world.IsHalted(hero) && !_resuming && !world.IsBusy(hero)
                && world.RoadRestUntil(hero) == null && world.WayfarerOf(hero.Id) is not { Held: true };
            Vector2 facing = _foxRunning
                ? RoadAt(Mathf.Min(1, ahead + .01f)) - RoadAt(Mathf.Max(0, ahead - .01f))
                : _hero - _foxFeet.Value;
            _foxLeft = FieldScreenDirection(facing).X < 0;
            if (_foxFeet.Value.DistanceSquaredTo(_hero) < 24f * 24f) _foxFeet = null;
        }
        else if (AtFoxPost && _nearExit is { } post && world.FoxWaitsAt(hero, post.Region))
        {
            _foxPost = post;
            _foxOffer = world.QuoteFoxRoad(hero, post.Region);
            _foxFeet = FoxShoulder(post);
        }
        else if (FoxAtGate && _foxSign is { Lane.Length: > 1 } sign)
        {
            Vector2 lead = ApproachLane(sign.Lane, 67f, out Vector2 heading);
            Vector2 shoulder = lead + heading.Orthogonal() * 20f;
            if (Walkable(lead))
                _foxFeet = Walkable(shoulder) && CanWalkStraight(lead, shoulder) ? shoulder : lead;
        }
        else if (_followingSwallow && _guide is { Returning: false } guide && _walkTo is { } first
            && world.HourOfDay is >= 6 and < 18 && world.FoxWaitsAt(hero, guide.Exit.Region))
        {
            LeadToFoxPost(first, guide.Exit);
        }
        else if (!OnWay && !Peek && _hasTown && hero.TravelTo < 0 && world.RecentRoadLegs(hero.Id) is
            [{ FoxRoad: true } last, ..] && last.To == _region && world.Tick - last.Arrival < CampaignWorld.TicksPerHour
            && _exits.Find(p => p.Region == last.From) is { } back && back.Point.DistanceTo(_hero) < 148f)
        {
            // The fox is still at the arrival post when the traveller looks back.
            _foxFeet = FoxShoulder(back);
        }
        if (!OnWay && !_foxRunning && _foxFeet is { } feet) _foxLeft = FieldScreenDirection(_hero - feet).X < 0;
        _foxFrame = _foxFeet == null || UiFx.Still || GameOptions.LowGraphics
            ? 0 : (int)(_time * (_foxRunning ? 11f : 2.8f)) & 3;
        return before != (_foxFeet, _foxLeft, _foxRunning, _foxCarrying, _foxFrame, _foxPost, _foxOffer);
    }

    // Follow the actual planned steps, including a detour round a bank or ledge.
    // Move clear of the departure prompt on reaching the last stretch.
    private void LeadToFoxPost(Vector2 first, Exit post)
    {
        Vector2 at = _hero.MoveToward(first, 67f);
        float left = 67f - _hero.DistanceTo(at);
        Vector2 heading = _hero.DirectionTo(first);
        foreach (var next in _exitSteps)
        {
            if (left <= .01f) break;
            heading = at.DirectionTo(next);
            Vector2 step = at.MoveToward(next, left);
            left -= at.DistanceTo(step);
            at = step;
        }
        Vector2 shoulder = at + heading.Orthogonal() * 20f;
        if (!Walkable(shoulder) || !CanWalkStraight(at, shoulder)) shoulder = at;
        if (FoxShoulder(post) is { } end)
        {
            Vector2 point = shoulder.Lerp(end, 1f - Mathf.SmoothStep(0, 90, at.DistanceTo(post.Point)));
            if (Walkable(point) && CanWalkStraight(shoulder, point)) shoulder = point;
        }
        _foxFeet = shoulder;
        _foxRunning = !UiFx.Still && left <= .01f;
        _foxLeft = FieldScreenDirection(heading).X < 0;
    }

    private Vector2? FoxShoulder(Exit post)
    {
        float side = post.Point.X > FieldWidth * .5f ? -1 : 1;
        for (int dx = 1; dx >= -1; dx -= 2)
        {
            Vector2 desired = post.Point + new Vector2(dx * side * 89f, post.Point.Y > FieldHeight * .5f ? -35 : 9);
            Vector2 at = ClosestFieldFooting(desired);
            if (Walkable(at) && at.DistanceSquaredTo(_hero) >= 26 * 26) return at;
        }
        return null;
    }

    private void OrderMoonFox(List<(float Y, Action Draw)> order)
    {
        if (SpatialActive || _foxFeet is not { } at) return;
        order.Add((FieldDepth(at), () =>
        {
            Vector2 feet = (at - _camera).Round();
            WorldContactShadow.Draw(this, feet, 1.08f);
            Texture2D fox = TownSpatialView.MoonFoxTexture(_foxLeft, _foxRunning, _time, UiFx.Still, _foxCarrying);
            DrawTexture(fox, feet + TownSpatialView.MoonFoxOffset(_foxLeft) - fox.GetSize() / 2);
        }));
    }

    private static string CampTime(RoadCampForecast camp)
    {
        int hour = camp.Bedtime % CampaignWorld.TicksPerDay / CampaignWorld.TicksPerHour;
        return Loc.IsEnglish ? $"  Camp {hour:00}:00" : $"  {hour}시 야영";
    }

    private void DrawFoxOffer()
    {
        _foxHint = default;
        if (_foxPost == null || !AtFoxPost) return;
        string action = _foxOffer is { } q
            ? (Loc.IsEnglish ? "Fox trail  1 ration  " : "달여우길  한 끼  ") + RoadFare(q.Road)
            : Loc.IsEnglish ? "Fetch a ration for the fox" : "달여우에게 줄 한 끼 사러 가기";
        if (_foxOffer is { } offer && _run is { Hero: { } hero } run)
        {
            if (run.World.ForecastFoxCamp(hero, offer.To) is { } camp)
                action += CampTime(camp);
            else if (run.World.ForecastRoadCamp(hero, offer.To) != null)
                action += Loc.IsEnglish ? "  No camp" : "  야영 없이";
        }
        string words = "Shift+E  " + action;
        Vector2 top = _foxFeet is { } fox ? RackPoint(fox, 32) : FieldPoint(_hero, -_camera);
        Vector2 centre = top + Vector2.Up * 14f;
        float w = PixelFont.Small.GetStringSize(words, fontSize: PixelFont.SmallSize).X + 16;
        centre.X = Mathf.Clamp(centre.X, w / 2 + 6, Width - w / 2 - 6);
        Rect2 bounds = new(centre - new Vector2(w / 2, 12), new Vector2(w, 24));
        if (bounds.Position.Y < FieldHeaderHeight + 3 || bounds.End.Y > Height - 44
            || FieldActionOverlaps(bounds) || _captionClockBounds.Intersects(bounds)
            || bounds.Grow(16).HasPoint(FieldPoint(_hero, -_camera)) || SwallowOverlaps(bounds))
            centre = new Vector2(Width / 2f, Height - 49);
        _foxHint = BirdCaption(centre, words);
        _regionalPlaques.Add(_foxHint.Grow(3));
    }

    private bool FoxKey(InputEventKey key)
    {
        if (key is not { Pressed: true, Keycode: Key.E, ShiftPressed: true, CtrlPressed: false,
            AltPressed: false, MetaPressed: false } || !AtFoxPost) return false;
        if (_foxPost == null) return false;
        if (!key.Echo) VisitFox();
        return true;
    }

    private bool ClickFox(Vector2 pointer)
    {
        bool gate = FoxAtGate;
        if (!gate && (_foxPost == null || !AtFoxPost || !_foxHint.HasArea())) return false;
        if (gate || !_foxHint.HasPoint(pointer))
        {
            if (_foxFeet is not { } feet) return false;
            Vector2 size = new(40, 28);
            Vector2 offset = TownSpatialView.MoonFoxOffset(_foxLeft);
            if (SpatialActive ? !_spatial!.TrySpritePixel(pointer, feet, size, offset, out _, out _)
                : !new Rect2(feet - _camera + offset - size * .5f, size).HasPoint(pointer)) return false;
        }
        if (gate) return PointedSign(pointer) == null && TakeRoad(_foxSign);
        VisitFox();
        return true;
    }

    private void VisitFox()
    {
        if (_foxPost is not { } post || post != _nearExit || _run is not { Hero: { } hero } run) return;
        if (!run.World.FoxWaitsAt(hero, post.Region) || run.World.QuoteFoxRoad(hero, post.Region) != _foxOffer)
        {
            Toast(Loc.IsEnglish ? "The trail has changed." : "달여우가 길을 바꿨다.");
            return;
        }
        if (_foxOffer is not { } offer)
        {
            var back = (_guide?.Exit == post ? _guide.Directions : null) ?? new TownDirections(_region, post.Region, hero.Id, "", -1, null);
            WalkToTownGate(square: true, venue: "market", back: back);
            return;
        }

        StartDirectRide(post, () => run.RequestTravel(post.Region, foxRoad: offer,
            afterSubmit: () => AwaitFieldDeparture(run, hero, post)));
    }

    private void ConfirmFoxRoad(CampaignWorld world, Character hero)
    {
        GameAudio.Play("bong_001", -8f, 180);
        int left = world.DailyOf(hero.Id)?.Rations ?? 0;
        AddDepartureNotice(Loc.IsEnglish ? $"The fox took a meal. Rations left  {left}" : $"달여우가 한 끼를 물고 앞장선다. 남은 길양식 {left}끼");
    }

    private static string RideRemaining(CampaignWorld world, Character hero)
    {
        long minutes = ((long)Math.Max(0, hero.ArriveTick - world.Tick) * 60 + CampaignWorld.TicksPerHour - 1) / CampaignWorld.TicksPerHour;
        return Loc.IsEnglish ? $"{minutes / 60}h {minutes % 60:00}m left" : $"{minutes / 60}시간 {minutes % 60:00}분 남음";
    }
}
