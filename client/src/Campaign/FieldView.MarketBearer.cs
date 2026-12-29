using Godot;
using Hanul.Shared.Presentation;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    // Keep the walking planner's actual bends, including any detour over a bridge.
    // Only the last few steps diverge, onto a clear verge beside this particular sign.
    private sealed class VergeWalk(RoadGuide guide, Vector2[] path, float turn, Vector2 bend, Vector2 verge)
    {
        public readonly RoadGuide Guide = guide;
        public readonly Vector2[] Path = path;
        public readonly float Turn = turn;
        public readonly Vector2 Bend = bend, Verge = verge;
        public readonly float Stop = turn + bend.DistanceTo(verge);
        public float Distance;
        public Vector2 Feet, Heading;
        public bool Moving;

        public void AdvanceTo(float distance)
        {
            Distance = Mathf.Min(Stop, distance);
            if (Distance < Turn)
                Feet = ApproachLane(Path, Distance, out Heading);
            else
            {
                Feet = Bend.MoveToward(Verge, Distance - Turn);
                Heading = Bend.DirectionTo(Verge);
            }
        }
    }

    private VergeWalk? _marketWalk;
    private bool _marketLeft, _marketRear;
    private Rect2 _marketBody;

    private VergeWalk PlanVergeWalk(RoadGuide guide, Vector2[] path)
    {
        float length = 0f;
        for (int i = 1; i < path.Length; ++i) length += path[i - 1].DistanceTo(path[i]);

        VergeWalk? narrow = null;
        ReadOnlySpan<int> setbacks = [42, 55, 32, 67];
        ReadOnlySpan<int> shoulders = [24, -24, 17, -17, 11, -11];
        foreach (int back in setbacks)
        {
            if (length <= back) continue;
            float turn = Mathf.Max(0f, length - back - 30f);
            var bend = ApproachLane(path, turn, out _);
            var centre = ApproachLane(path, length - back, out var heading);
            var side = heading.Orthogonal();
            if (side.Y > 0f) side = -side;
            foreach (int shift in shoulders)
            {
                var at = centre + side * shift;
                if (at.Y < FieldHeaderHeight + 25 || at.Y > FieldHeight - 14 || at.X < 15 || at.X > FieldWidth - 15
                    || at.DistanceSquaredTo(path[^1]) < 36 * 36 || IsWater(at) || !CanWalkStraight(bend, at)
                    || _decor.Exists(d => d.Feet.DistanceSquaredTo(at) < 14 * 14)
                    || _sites.Exists(s => s.Feet.DistanceSquaredTo(at) < 24 * 24)
                    || _townLights.Exists(l => l.Feet.DistanceSquaredTo(at) < 14 * 14)
                    || _exits.Exists(e => e.Point.DistanceSquaredTo(at) < 32 * 32)) continue;
                if (!NearRoad(at, 12f)) return new VergeWalk(guide, path, turn, bend, at);
                narrow ??= new VergeWalk(guide, path, turn, bend, at);
            }
        }
        if (narrow != null) return narrow;

        // On a ledge with no shoulder, stay on the tested lane itself.
        float stop = Mathf.Max(0, length - 45f);
        var foot = ApproachLane(path, stop, out _);
        return new VergeWalk(guide, path, stop, foot, foot);
    }

    private bool UpdateMarketBearer()
    {
        var old = _marketWalk;
        // Moving independently releases the invitation. Merely stopping
        // the walk with the swallow leaves it available for the next step.
        if (old != null && _guide == old.Guide && !JourneyHeader && !_followingSwallow
            && !_guide.Returning && (_walkTo != null || _moving && !(_guide.Landed && _nearExit == _guide.Exit)))
        {
            if (_guide.Personal) _guide.Directions = null;
            else _guide = null;
        }
        if (JourneyHeader || Peek || _sea || _guide is not { Returning: false, Directions: { Market: true } tip } guide
            || tip.Hero != _run!.HeroId || tip.From != _region || tip.To != guide.Exit.Region
            || !_followingSwallow && (_walkTo != null || _moving && !(guide.Landed && _nearExit == guide.Exit)))
        {
            _marketWalk = null;
            return old != null;
        }

        // Pausing the swallow leaves the bearer on the same step. A new guide
        // or a manual detour releases that position even when time is paused.
        if (old == null || old.Guide != guide || _followingSwallow && old.Path != _litSteps && old.Distance < old.Turn)
            _marketWalk = _followingSwallow && _litSteps is { Length: > 1 } path ? PlanVergeWalk(guide, path) : null;
        if (_marketWalk is not { } walk) return old != null;
        var before = (walk.Feet, walk.Heading, walk.Moving);
        const float lead = 76f;
        walk.AdvanceTo(guide.Landed ? walk.Stop : (old == walk ? walk.Distance : lead) + _localRouteTravelled);
        walk.Moving = _followingSwallow && _moving && walk.Distance < walk.Stop;
        if (walk.Distance >= walk.Stop || !_followingSwallow) walk.Heading = walk.Feet.DirectionTo(_hero);
        return old != walk || before != (walk.Feet, walk.Heading, walk.Moving);
    }

    private void StageMarketBearer(TownSpatialView? view, Color tint, List<(float Y, Action Draw)>? order)
    {
        _marketBody = default;
        if (OnWay)
        {
            if (TryRoadMarketBearer(out int from, out var feet, out var heading, out float walked, out bool moving))
                StageMarketBearer(view, tint, order, from, feet, heading, walked, moving);
        }
        else if (_guide is { Returning: false, Directions.Market: true } && _marketWalk is { } walk
            && walk.Guide == _guide && walk.Feet.DistanceSquaredTo(_hero) > 16 * 16)
            StageMarketBearer(view, tint, order, _region, walk.Feet, walk.Heading, walk.Distance, walk.Moving);
    }

    private void StageMarketBearer(TownSpatialView? view, Color tint, List<(float Y, Action Draw)>? order,
        int from, Vector2 feet, Vector2 heading, float walked, bool moving)
    {
        if (_sprites == null || !InView(feet, 36f)) return;
        var direction = FieldScreenDirection(heading);
        (_marketLeft, _marketRear) = ProjectedSpriteFacing.Resolve(direction.X, direction.Y, _marketLeft, _marketRear);
        var culture = _run!.World.RegionData(from).Culture;
        var (sheet, frame) = MarketBearerArt.Pose(_sprites, culture, _marketRear, moving, walked);
        if (sheet == null) return;
        if (view != null)
        {
            view.AddContact(feet, field: true, scale: PersonScale);
            view.AddSprite(sheet, frame, feet, PersonSpriteOffset, MarketBearerArt.Light(tint), _marketLeft, pixelSize: PersonScale);
            var corner = (PersonSpriteOffset - frame.Size / 2f) * PersonScale;
            var top = view.StandardCentre(feet, corner);
            _marketBody = new(top, view.StandardCentre(feet, corner + frame.Size * PersonScale) - top);
            return;
        }
        var at = feet - _camera;
        var destination = MarketBearerArt.Destination(at);
        _marketBody = destination;
        if (_marketLeft) frame = MirrorFrame.Horizontal(frame);
        order!.Add((FieldDepth(feet), () =>
        {
            WorldContactShadow.Draw(this, at, PersonScale);
            DrawTextureRectRegion(sheet, destination, frame);
        }));
    }
}
