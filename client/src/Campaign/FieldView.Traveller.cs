using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    // A walk up to the post is local. Only a confirmed departure can move either
    // traveller on the world map. The same road guide owns the turns and the walk back.
    private sealed class TravellerWalk(GateTraveller offer, RoadGuide road, float length)
    {
        public readonly GateTraveller Offer = offer;
        public readonly RoadGuide Road = road;
        public readonly float Length = length;
        public int Id => Offer.Person;
        public Vector2 Feet, Heading;
        public float Stride, Distance, Invitation;
        public bool Moving, Waiting, Visible, Joined, WatchingTide;
    }

    private TravellerWalk? _traveller;
    private (CampaignWorld World, int Tick, int Hero, int Town)? _travellerStamp;
    private Rect2 _travellerHint;

    private void ReleaseTraveller()
    {
        if (_traveller is { WatchingTide: true } old && _run?.RoadEbbDestination == old.Offer.To)
            _run.ClearRoadEbb();
        _traveller = null;
        _travellerStamp = null;
        _travellerHint = default;
    }

    private TravellerWalk? MeetTraveller(GateTraveller offer)
    {
        int i = _exits.FindIndex(e => e.Region == offer.To && !e.ToSea);
        if (i < 0 || i >= _roads.Count || _run!.StrandedAt(_region) == offer.Person
            || _run.Explorer?.Regions[offer.To] == RegionKnowledge.Unknown) return null;
        var lane = BranchLane(i);
        float length = 0;
        for (int j = 1; j < lane.Length; j++)
        {
            if (!CanWalkStraight(lane[j - 1], lane[j])) return null;
            length += lane[j - 1].DistanceTo(lane[j]);
        }
        if (length < 90f) return null;
        return new TravellerWalk(offer, new RoadGuide(_exits[i], lane), length) { Feet = lane[0] };
    }

    private bool TendTraveller(CampaignWorld world, Character hero, float delta)
    {
        var old = _traveller;
        if (OnWay || !_hasTown || _sea || Peek || _postcardFrame || _run is not { Autoplay: false, HeroMode: true }
            || hero.Region != _region || hero.Army >= 0 || hero.TravelTo >= 0 || _gateGuide != null
            || _guide != null && (_guide != old?.Road || _guide.Returning)
            || old is not { Joined: true } && (!_surveyRoads || _rallyCart != null || _missionSign != null || _foxSign != null)
            || old is { Joined: true } && !_followingSwallow
                && (_walkTo != null || _moving && !(old.Road.Landed && old.Road.Exit == _nearExit)))
        {
            ReleaseTraveller();
            return old != null;
        }

        var stamp = (world, world.Tick, hero.Id, _region);
        if (stamp != _travellerStamp)
        {
            var offer = world.GateTravellerFor(hero);
            if (offer is { } candidate && (_searchLead?.Id == candidate.Person
                || _run.OnSearchShift(_region, candidate.Person))) offer = null;
            if (old?.Offer != offer)
            {
                ReleaseTraveller();
                if (old is { Joined: true })
                {
                    if (_followingSwallow) CancelFieldWalk();
                    Toast(Loc.IsEnglish ? $"{_run.PersonName(old.Id)} has other plans." : $"{_run.PersonName(old.Id)}의 사정이 달라졌다.");
                }
                else if (offer is { } q) _traveller = MeetTraveller(q);
            }
            _travellerStamp = stamp;
        }
        if (_traveller is not { } walk) return old != null;

        var before = (walk.Feet, walk.Moving, walk.Waiting, walk.Visible, walk.Heading);
        walk.Visible = true;
        walk.Waiting = walk.Road.Landed;
        // Finish the greeting on the same footprint as the prologue. The
        // hero can already move or cancel. Never hold the wayfarer in their path.
        bool greeted = walk.Invitation > 0f;
        if (greeted)
        {
            float held = Mathf.Min(walk.Invitation, delta);
            walk.Invitation -= held;
            if (walk.Invitation > 0f && !walk.Waiting
                && (!walk.Joined || walk.Feet.DistanceSquaredTo(_hero) > 28f * 28f)) return false;
            walk.Invitation = 0f;
            delta -= held;
        }
        // Stop on the near shoulder at the sign. Advance by travelled arc, so
        // the walker cannot cut diagonally over the water on bends.
        float post = walk.Length - 50f;
        float lead = Mathf.Min(142f, post);
        if (!walk.Joined)
            walk.Distance = UiFx.Still ? lead : Mathf.Min(lead, walk.Distance + 102f * delta);
        else if (walk.Waiting) walk.Distance = post;
        else if (_followingSwallow)
            walk.Distance = Mathf.Min(post, walk.Distance + _localRouteTravelled);

        Vector2 at = ApproachLane(walk.Road.Lane, walk.Distance, out var heading);
        float offset = Mathf.SmoothStep(post - 60f, post, walk.Distance) * 23f;
        if (offset > 0f)
        {
            var side = heading.Orthogonal() * offset;
            if (CanWalkStraight(at, at + side) && !IsWater(at + side)) at += side;
            else if (CanWalkStraight(at, at - side) && !IsWater(at - side)) at -= side;
        }
        float step = at.DistanceTo(walk.Feet);
        walk.Feet = at;
        walk.Moving = step > .01f && !UiFx.Still;
        walk.Stride = walk.Moving ? walk.Stride + step : 0f;
        walk.Heading = walk.Moving ? heading : at.DirectionTo(_hero);
        return greeted || old != walk || before != (walk.Feet, walk.Moving, walk.Waiting, walk.Visible, walk.Heading);
    }

    private bool TravellerAtPost(TravellerWalk walk) =>
        walk.Joined && walk.Road == _guide && walk.Road.Landed && !walk.Road.Returning
        && _nearSite == null && _nearExit?.Region == walk.Offer.To && _walkTo == null;

    private string? TravellerAction()
    {
        if (_traveller is not { Joined: true } walk || _run is not { Hero: { } hero } run
            || walk.Road != _guide || walk.Road.Returning) return null;
        bool en = Loc.IsEnglish;
        string name = run.PersonName(walk.Id);
        if (_followingSwallow) return en ? $"E Stop  ·  {name}" : $"E 멈춤  ·  {name}";
        if (!walk.Road.Landed)
            return en ? $"E Follow {name}  ·  Esc Part ways" : $"E {name} 다시 따라가기  ·  Esc 헤어지기";
        if (!TravellerAtPost(walk)) return null;
        int to = walk.Offer.To;
        if (walk.WatchingTide && run.RoadEbbDestination == to && run.RoadEbbOpensAt is int opens)
        {
            string time = run.Clock(opens);
            return run.Time.PlayerPaused
                ? en ? $"E Resume wait  ·  {time}" : $"E 기다리기 계속  ·  {time}"
                : en ? $"E Stop waiting  ·  Low tide {time}" : $"E 기다리기 중단  ·  썰물 {time}";
        }
        if (run.World.QuoteRoadDeparture(hero, to, initialClaim: run.AwaitingInitialClaim) is not { } ride) return null;
        string where = run.RegionName(to);
        if (!run.World.GateTravellerReady(walk.Offer))
            return en ? $"E Wait with {name} for low tide\n{where}  ·  Esc Go alone"
                : $"E {PeopleText.With(name)} 썰물 기다리기\n{where} 방면  ·  Esc 혼자 가기";
        var way = run.World.WayBetween(walk.Offer.From, to);
        bool floods = way >= 0 && run.World.FloodOvertakes(run.World.Ways[way], run.World.Tick, run.World.Tick + ride.TravelTicks);
        string? risk = floods ? Loc.T("도중 밀물 가능") : null;
        return (en ? $"E Set out with {name} for {where}" : $"E {PeopleText.With(name)} {where} 방면 출발")
            + "\n" + QuoteText(ride, risk) + (en ? "  ·  Esc Go alone" : "  ·  Esc 혼자 가기");
    }

    private bool TravellerKey(InputEventKey key)
    {
        if (!key.Pressed || key.CtrlPressed || key.ShiftPressed || key.AltPressed || key.MetaPressed
            || !TownWalkAllowed || _traveller is not { } walk) return false;
        if (walk.Joined && key.Keycode == Key.Escape)
        {
            if (!key.Echo)
            {
                if (_followingSwallow) CancelFieldWalk();
                else ReleaseTraveller();
            }
            return true;
        }
        if (walk.Road.Landed && !TravellerAtPost(walk)) return false;
        if (key.Keycode != Key.B && !(walk.Joined && key.Keycode is Key.E or Key.Enter or Key.KpEnter)) return false;
        if (!key.Echo) FollowTraveller(walk);
        return true;
    }

    private bool ClickTraveller(Vector2 point)
    {
        if (!TownWalkAllowed || _traveller is not { } walk || (!_travellerHint.HasPoint(point) && !HitsTraveller(point)))
            return false;
        FollowTraveller(walk);
        return true;
    }

    private void FollowTraveller(TravellerWalk walk)
    {
        if (_run is not { Hero: { } hero, AwaitingBattle: null, AutoResolvingBattle: null } run
            || SceneFade.Busy) return;
        if (run.World.GateTravellerFor(hero) != walk.Offer)
        {
            if (walk.Joined && _followingSwallow) CancelFieldWalk();
            ReleaseTraveller();
            return;
        }
        if (!walk.Joined)
        {
            if (!AtCrossroads || _guide != null || !FollowSwallow(walk.Road)) return;
            run.Time.Pause();
            _guide = walk.Road;
            walk.Joined = true;
            if (_waitingHost is { } host && _waitingFeet is { } feet && host.Id != walk.Id)
                _farewell = (walk.Road, host.Id, walk.Id, feet);
            UpdateWaySwallow();
            return;
        }
        if (walk.Road != _guide || walk.Road.Returning) return;
        if (!walk.Road.Landed) { ToggleSwallowWalk(); return; }
        if (!TravellerAtPost(walk)) return;
        int to = walk.Offer.To;
        if (walk.WatchingTide && run.RoadEbbDestination == to)
        {
            if (run.Time.PlayerPaused) run.ResumeRoadEbb(to);
            else { run.ClearRoadEbb(); walk.WatchingTide = false; }
            return;
        }
        if (!run.World.GateTravellerReady(walk.Offer))
        {
            if (run.WaitForRoadEbb(to))
            {
                walk.WatchingTide = true;
                run.Time.SetLevel(3);
            }
            return;
        }
        if (walk.WatchingTide) run.ClearRoadEbb();
        int stops = run.Time.Stops;
        bool resume = run.Time.PlayerPaused;
        run.RequestTravel(to, fellow: walk.Offer, afterSubmit: () =>
        {
            StepPausedField(run);
            if (resume && hero.TravelTo == to && run.Time.Stops == stops
                && run.Time.Holds == Hanul.Shared.Time.ClockHold.None && run.AwaitingBattle == null) run.Time.SetLevel(3);
        });
    }

    private void DrawTraveller()
    {
        _travellerHint = default;
        if (_traveller is not { Joined: false } walk || !_surveyRoads || !TownWalkAllowed || _run is not { } run) return;
        string name = run.PersonName(walk.Id), town = run.RegionName(walk.Offer.To);
        string call = Loc.IsEnglish ? $"B  Follow {name}  ·  {town}" : $"B  {name} 따라가기  ·  {town} 방면";
        var point = FieldPoint(walk.Feet, -_camera);
        var centre = point + Vector2.Down * 27;
        float half = PixelFont.Small.GetStringSize(call, fontSize: PixelFont.SmallSize).X / 2f + 9;
        var bounds = new Rect2(centre - new Vector2(half, 13), new Vector2(half * 2, 26));
        if (bounds.End.Y > Height - 10 || FieldActionOverlaps(bounds)
            || bounds.Grow(12).HasPoint(FieldPoint(_hero, -_camera)) || _captionClockBounds.Intersects(bounds))
            centre = point + Vector2.Up * 40;
        _travellerHint = BirdCaption(centre, call);
        _regionalPlaques.Add(_travellerHint.Grow(3));
    }
}
