using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    // The street assigns this same resident on entry. The field owns only the
    // pose, so cancelling a walk never consumes the watch or changes the save.
    private GateWalker? _returningPorter;
    private bool _porterChecked;
    private Vector2? ReturningPorterFeet => _returningPorter?.Feet;

    private void ClearReturningPorter()
    {
        _returningPorter = null;
        _porterChecked = false;
    }

    private bool UpdateReturningPorter(CampaignRun run, bool refresh)
    {
        var old = _returningPorter;
        if (_rallyCart is not { } cart || _rallyReport is not { Won: true } report
            || run.ReturningPorters(_region) != report)
        {
            ClearReturningPorter();
            return old != null;
        }

        // Selecting the willing resident scans the population. Also remember
        // an empty result until the clock advances or eligibility changes.
        if (refresh || !_porterChecked)
        {
            _porterChecked = true;
            var person = run.World.GrainWatchLeader(_region);
            if (person == null || person == _gateGuide?.Person || person == _stranded?.Person || run.DayPay(person.Id) is { Left: true }
                || person.Id == _traveller?.Id) _returningPorter = null;
            else if (person != old?.Person) _returningPorter = MeetReturningPorter(person, cart);
        }

        if (_crossingPorters && _returningPorter is { Moving: true } walker && _localRouteTravelled > 0
            && _exitSteps.Count == 0 && _walkTo is { } end && _hero.DistanceTo(end) < 16f)
        {
            // Match the final steps into the gate, even when clicked from the
            // far side of the cart. Keep the current footing on interruption.
            float step = Mathf.Min(_localRouteTravelled, 16f - _hero.DistanceTo(end));
            var feet = walker.Feet.MoveToward(walker.Goal, step * 1.3f);
            if (Walkable(feet) && !CrowdsEscort(feet) && feet.DistanceSquaredTo(_hero) >= 12 * 12)
                _returningPorter = walker with { Feet = feet };
        }
        return old != _returningPorter;
    }

    private GateWalker? MeetReturningPorter(Character person, Vector2 cart)
    {
        float side = Mathf.Sign(cart.X - _gate.X);
        var goal = ClosestFieldFooting(_gate + new Vector2(side * 14, 14), 8);
        if (!Walkable(goal) || IsWater(goal)) return null;
        ReadOnlySpan<int> offsets = [0, 9, -7, 17];
        foreach (int y in offsets)
        {
            var feet = _gate + new Vector2(side * 36, 23 + y);
            if (!Walkable(feet) || IsWater(feet) || CrowdsEscort(feet)
                || feet.DistanceSquaredTo(cart) < 26 * 26 || feet.DistanceSquaredTo(_hero) < 16 * 16
                || !CanWalkStraight(feet, goal) || !CanWalkStraight(cart, feet)) continue;
            return new GateWalker(person, feet, goal, feet);
        }
        return null;
    }

    private RoadPose PorterPose(GateWalker walker)
    {
        var target = _crossingPorters ? walker.Moving ? walker.Goal : _gate : _hero;
        var dir = FieldScreenDirection((target - walker.Feet).Normalized());
        return new RoadPose(dir, dir.X < 0, dir.Y < -.1f, walker.Walked,
            _crossingPorters && walker.Moving && _moving && _exitSteps.Count == 0
            && _walkTo is { } end && _hero.DistanceSquaredTo(end) < 16 * 16 && !UiFx.Still);
    }

    private void StageReturningPorter(TownSpatialView view, Color tint)
    {
        if (_returningPorter is not { } walker || !InView(walker.Feet, 36f)) return;
        var pose = PorterPose(walker);
        var (sheet, frame) = RoadWalkerArt(_run!.World, walker.Person, pose);
        if (sheet == null) return;
        view.AddContact(walker.Feet, field: true, scale: PersonScale);
        view.AddSprite(sheet, frame, walker.Feet, PersonSpriteOffset, tint.Lerp(new Color("#ffdfae"), .35f),
            pose.Left, pixelSize: PersonScale);
        view.ShowPorter(walker.Feet, grain: true, lead: true);
    }

    private void OrderReturningPorter(List<(float Y, Action Draw)> order)
    {
        if (_returningPorter is not { } walker) return;
        order.Add((FieldDepth(walker.Feet), () =>
        {
            var at = walker.Feet - _camera;
            DrawRoadWalker(_run!.World, walker.Person, PorterPose(walker), at);
            var load = TownSpatialView.PorterTexture(true, true);
            DrawTexture(load, (at + TownSpatialView.PorterOffset(true, true) - load.GetSize() * .5f).Round());
        }));
    }

    private bool HitsReturningPorter(Vector2 screen)
    {
        if (ReturningPorterFeet is not { } feet || _paintedWorldTick < 0 || _postcardFrame
            || screen.Y < FieldHeaderHeight || _captionClockBounds.HasPoint(screen)
            || FieldActionOverlaps(new Rect2(screen, Vector2.One))
            || SpatialActive && (_spatialDirty || _spatial!.OrbitDragging)) return false;
        var body = new Vector2(22, 33) * PersonScale;
        var centre = Vector2.Up * (16.5f * PersonScale);
        if (SearchHit(screen, FieldCommanderPose.Feet, body, centre)) return false;
        if (SearchHit(screen, feet, body, centre)) return true;
        var load = TownSpatialView.PorterTexture(true, true);
        var offset = TownSpatialView.PorterOffset(true, true);
        Vector2 pixel;
        if (SpatialActive)
        {
            if (!_spatial!.TrySpritePixel(screen, feet, load.GetSize(), offset, out pixel, out _)) return false;
        }
        else pixel = screen - FlatRallyBounds(feet, load.GetSize(), offset).Position;
        return TownSpatialView.RallyInk(load, pixel);
    }
}
