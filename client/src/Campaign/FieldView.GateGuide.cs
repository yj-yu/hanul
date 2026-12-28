using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private const float GuidePostDistance = 155f;
    private const float GuideWaitingDistance = 76f;

    // The walk is local choreography. Only receiving the directions at the post writes to the world.
    private sealed class GuideWalk(Character person, Exit exit, Vector2[] lane, Vector2[] walk, Vector2 post)
    {
        public readonly Character Person = person;
        public readonly Exit Exit = exit;
        public readonly Vector2[] Lane = lane;
        public readonly Vector2[] Walk = walk;
        public readonly Vector2 Post = post;
        public GateGuide? Offer;
        public bool Planted;
        public bool HeadingHome;
        public bool Met;
        public float Farewell;
        public float Distance;
        public float Stride;
        public bool Moving;
        public Vector2 Feet;
        public Vector2 Heading = Vector2.Down;
        public bool Visible => !Planted || HeadingHome;
        public Vector2 Knot => Planted ? Post : Feet;
    }

    private GuideWalk? _gateGuide;
    private bool _walkingWithGuide;
    private int _guideChecked = -1;
    private FieldCaption? _guideGreeting;

    private void ResetGateGuide()
    {
        if (_walkingWithGuide) CancelFieldWalk();
        _gateGuide = null;
        _guideChecked = -1;
        _guideGreeting?.Line.Dispose();
        _guideGreeting = null;
    }

    private bool FieldApproachClear => LocalFieldHero is { TravelTo: < 0 }
        && _archive == null && _grain == null && _vein == null && _sealScene == null
        && !AtPotWithLetter && _teaBirds.Count == 0;

    private bool GuideInput => FieldApproachClear && _run is { Sleeping: false };

    private bool AtGuideKnot => _gateGuide is { Planted: true } g && GuideInput && !_walkingWithGuide
        && _hero.DistanceSquaredTo(g.Post) <= 30f * 30f;

    private bool CanFollowGateGuide => _gateGuide is { Met: false } g && GuideInput && !_walkingWithGuide && !AtGuideKnot
        && (_hero.DistanceSquaredTo(_gate) < 72f * 72f || _hero.DistanceSquaredTo(g.Knot) < 110f * 110f);

    private string FollowGuidePrompt() => _gateGuide!.Planted
        ? Loc.T("Shift+E  잉어 매듭 찾아가기")
        : Loc.F("Shift+E  {0} 따라가기", _run!.PersonName(_gateGuide.Person.Id));

    private string GuideRoadPrompt() => Loc.F("E {0} 가는 길목까지 걷기", _run!.RegionName(_gateGuide!.Exit.Region));

    private bool ClickGateGuide(Vector2 click)
    {
        if (_gateGuide is not { } g || !GuideInput || _walkingWithGuide) return false;
        if (RackPoint(g.Knot, 9f).DistanceSquaredTo(click) > 18f * 18f
            && !GuideGreetingBounds(g).HasPoint(click)) return false;
        if (AtGuideKnot) WalkToGuidedExit();
        else FollowGateGuide();
        return true;
    }

    private void FollowGateGuide()
    {
        if (_gateGuide is not { } g || !WalkAlongLane(g.Walk)) return;
        _walkingWithGuide = true;
        _fieldArrival = () =>
        {
            _walkingWithGuide = false;
            if (g != _gateGuide || !GuideInput) return;
            FaceTravel(g.Post - _hero);
            if (g.Offer != null) g.Met = true;
        };
        if (!g.Planted)
            Toast(Loc.F("“잘 먹었어요. {0} 길은 이쪽이에요.”", _run!.RegionName(g.Exit.Region)));
        GameAudio.Play("cloth2", -10f, 120);
    }

    private void WalkToGuidedExit()
    {
        if (_gateGuide is not { Planted: true } g || !WalkAlongLane(g.Lane)) return;
        // The post points the way. E at the actual exit remains a separate decision.
        _walkingWithGuide = true;
        _fieldArrival = () => _walkingWithGuide = false;
    }

    private GuideWalk? PlanGuideWalk(CampaignWorld world, int who, int destination)
    {
        int index = _exits.FindIndex(e => e.Region == destination && !e.ToSea);
        if (index < 0 || index >= _roads.Count || world.CharacterById(who) is not { } person) return null;
        Vector2[] lane = BranchLane(index);
        // Stand on firm ground beside the chosen branch, beyond the last shared stretch.
        var steps = new List<Vector2> { lane[0] };
        float remaining = GuidePostDistance;
        for (int i = 1; i < lane.Length; i++)
        {
            Vector2 from = lane[i - 1];
            Vector2 to = from.MoveToward(lane[i], remaining);
            if (!CanWalkStraight(from, to)) return null;
            steps.Add(to);
            remaining -= from.DistanceTo(to);
            if (remaining > 0.01f && i < lane.Length - 1) continue;
            if (to.DistanceTo(lane[^1]) < 35f || to.DistanceTo(_gate) < 60f) return null;
            Vector2 side = (to - from).Normalized().Orthogonal();
            foreach (float shift in new[] { 19f, -19f, 14f, -14f })
            {
                Vector2 post = to + shift * side;
                if (!CanWalkStraight(to, post) || IsWater(post) || _sites.Exists(s => s.Feet.DistanceTo(post) < 24f))
                    continue;
                return new GuideWalk(person, _exits[index], lane, steps.ToArray(), post) { Feet = lane[0] };
            }
            break;
        }
        return null;
    }

    private bool RefreshGateGuide(CampaignWorld world, Character hero)
    {
        if (_guideChecked == world.Tick) return false;
        _guideChecked = world.Tick;
        // Also honour directions earned on the open road. The same journal supplies the sign on reload.
        JournalEntry? known = null;
        if (_run!.Explorer is { } explorer)
        {
            for (int i = explorer.Journal.Count - 1; i >= 0 && explorer.Journal[i].Day == world.Day; i--)
            {
                JournalEntry note = explorer.Journal[i];
                if (note.Kind == JournalKind.RoadFoodDirections && note.Value == _region)
                {
                    known = note;
                    break;
                }
            }
        }
        GuideWalk? previous = _gateGuide;
        if (known is { } entry)
        {
            if (previous != null && previous.Person.Id == entry.Site && previous.Exit.Region == entry.Region)
            {
                if (previous.Planted) return false;
                previous.Planted = true;
                previous.Met = false;
                if (previous.Offer is { Beyond: >= 0 } lead)
                    Toast(Loc.F("“{0} 지나면 {1} 가는 길도 보여요.”", PeopleText.Object(_run.RegionName(lead.Destination)), _run.RegionName(lead.Beyond)));
                previous.HeadingHome = !UiFx.Still;
                previous.Farewell = 2.5f;
                previous.Offer = null;
                GameAudio.Play("drop_002", -7f, 150);
                return true;
            }
            _gateGuide = PlanGuideWalk(world, entry.Site, entry.Region);
            if (_gateGuide is { } marked) marked.Planted = true;
        }
        else
        {
            GateGuide? offer = world.GateGuideFor(hero);
            if (offer is { } candidate && (candidate.Guide == WaitingSearcher
                || _run.OnSearchShift(_region, candidate.Guide))) offer = null;
            if (previous is not { Planted: true } && previous?.Offer == offer) return false;
            _gateGuide = offer is { } next ? PlanGuideWalk(world, next.Guide, next.Destination) : null;
            if (_gateGuide is { } walk) walk.Offer = offer;
        }
        if (_walkingWithGuide) CancelFieldWalk();
        return previous != null || _gateGuide != null;
    }

    private bool TendGateGuide(CampaignWorld world, Character hero, float delta)
    {
        if (_way >= 0 || !_hasTown || _sea || Peek || _guide != null || hero.TravelTo >= 0 || hero.Region != _region)
        {
            bool present = _gateGuide != null;
            if (present || _guideChecked >= 0) ResetGateGuide();
            return present;
        }
        bool changed = RefreshGateGuide(world, hero);
        if (_gateGuide is not { Visible: true } g || !GuideInput) return changed;
        Vector2 before = g.Feet;
        bool moving = g.Moving;
        float pace = 69f * _run!.Time.LocalWalkMultiplier * delta;
        if (g.HeadingHome)
        {
            g.Farewell -= delta;
            // Step away from the post, turn back for a moment, then retrace the lane.
            float stop = g.Farewell > 0 ? GuidePostDistance - 23f : 0f;
            g.Distance = Math.Max(stop, g.Distance - pace);
            if (g.Distance <= 0 || UiFx.Still) g.HeadingHome = false;
        }
        else if (g.Met || (_walkingWithGuide && (_hero.DistanceTo(g.Feet) < 70f || _hero.DistanceTo(g.Post) < g.Feet.DistanceTo(g.Post))))
            g.Distance = Math.Min(GuidePostDistance + g.Post.DistanceTo(g.Walk[^1]), g.Distance + pace);
        else if (g.Distance < GuideWaitingDistance)
            g.Distance = UiFx.Still ? GuideWaitingDistance : Math.Min(GuideWaitingDistance, g.Distance + pace);

        // Keep a lead on bends without cutting diagonally through a house or river.
        float remaining = g.Distance;
        Vector2 at = g.Walk[0];
        for (int i = 1; i <= g.Walk.Length && remaining > 0; i++)
        {
            Vector2 next = i == g.Walk.Length ? g.Post : g.Walk[i];
            remaining -= at.DistanceTo(next);
            at = remaining >= 0 ? next : next.MoveToward(at, -remaining);
        }
        g.Feet = at;
        float step = before.DistanceTo(at);
        g.Moving = step > 0.01f && !UiFx.Still;
        g.Stride = g.Moving ? g.Stride + step : 0f;
        g.Heading = (step > 0.01f ? at - before : _hero - at).Normalized();
        if (g.Met && g.Offer is { } offer)
        {
            if (_hero.DistanceTo(g.Post) > 30f) g.Met = false;
            else if (at.DistanceTo(g.Post) < 1f)
            {
                g.Met = false;
                _run.TakeGateDirections(offer);
                _guideChecked = -1;
            }
        }
        return changed || moving || g.Moving || step > 0.01f;
    }

    private Rect2 GuideGreetingBounds(GuideWalk g)
    {
        if (_postcardFrame || _walkingWithGuide || !GuideInput || !InView(g.Knot, 8f)) return default;
        Vector2 point = RackPoint(g.Knot, g.Planted ? 26f : 0f);
        if (point.X < 0 || point.X > Width || point.Y < 0 || point.Y > Height) return default;
        string text = g.Planted ? (CanFollowGateGuide ? FollowGuidePrompt() : _run!.RegionName(g.Exit.Region))
            : g.Met ? _run!.PersonName(g.Person.Id) : FollowGuidePrompt();
        if (_guideGreeting is not { } caption || caption.Text != text || caption.Language != Loc.Language)
        {
            _guideGreeting?.Line.Dispose();
            _guideGreeting = caption = ShapeFieldCaption(text, Loc.Language, PixelFont.Bold, UiTheme.JourneyLandmarkSize);
        }
        if (!g.Planted)
            point.Y += 6f + Mathf.Max(15f, caption.Size.Y + UiTheme.Space2) / Scale.Y;
        Rect2 area = FieldTagBounds(caption, point);
        return FieldActionOverlaps(area) ? default : area;
    }

    private void DrawGuideGreeting()
    {
        if (_gateGuide is not { } g) return;
        Rect2 bounds = GuideGreetingBounds(g);
        if (bounds.HasArea()) DrawFieldTag(_guideGreeting!, bounds, new Color("#ffe1a0"));
    }

    private void StageGateGuide(TownSpatialView view, CampaignWorld world, Color tint)
    {
        if (_gateGuide is not { } g)
        {
            view.ShowGuideKnot(null, false, false, _time);
            return;
        }
        Vector2 heading = FieldScreenDirection(g.Heading);
        bool left = heading.X < -0.1f;
        view.ShowGuideKnot(g.Knot, g.Planted, g.Planted ? FieldScreenDirection(g.Post - g.Walk[^1]).X < 0 : left, _time);
        if (!g.Visible || !InView(g.Feet, 44f)) return;
        var (sheet, frame) = RoadWalkerArt(world, g.Person, new RoadPose(heading, left, heading.Y < -0.1f, g.Stride, g.Moving));
        if (sheet == null) return;
        view.AddContact(g.Feet, field: true, scale: PersonScale);
        view.AddSprite(sheet, frame, g.Feet, PersonSpriteOffset, tint, left, pixelSize: PersonScale);
    }

    private void OrderFlatGateGuide(List<(float Y, Action Draw)> order)
    {
        if (SpatialActive || _gateGuide is not { } g) return;
        if (g.Visible)
            order.Add((g.Feet.Y, () => DrawRoadWalker(_run!.World, g.Person,
                new RoadPose(g.Heading, g.Heading.X < -0.1f, g.Heading.Y < -0.1f, g.Stride, g.Moving), g.Feet - _camera)));
        order.Add((g.Knot.Y + 0.1f, () => DrawGuideKnot(this, g.Knot - _camera, g.Planted, g.Planted ? g.Post.X < g.Walk[^1].X : g.Heading.X < -0.1f)));
    }
}
