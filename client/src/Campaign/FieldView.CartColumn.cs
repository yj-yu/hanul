using Godot;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    // _rallyCart remains the meeting place. The last steps onto the sill
    // belong only to the visible cart and never extend the player's walk.
    private const float CartShaft = 18f;
    private Vector2? ColumnCartFeet { get; set; }
    private Vector2 ColumnCartHeading { get; set; }
    private float ColumnCartRoll { get; set; }

    // Until the first halt the whole company shares the leader's footprints.
    // Only the levy keeps the old bends when the hero walks off with companions.
    private List<Vector2>? _rallyTrail;
    private Vector2? _rallyHalt;
    private List<Vector2> RallyTrail => _rallyTrail ?? _trail;
    private Vector2 ColumnHead => _rallyHalt ?? _hero;

    private void CaptureRallyTrail()
    {
        // A second halt retains the *column's* path, including any turns since
        // it rejoined. The normal recorder bounds each trail to forty points.
        _rallyTrail ??= new List<Vector2>(_trail);
        _rallyHalt = _hero;
    }

    // Keep the halt until the first outgoing step. The detour's final step
    // must not turn the guards or advance the cart a second time.
    private bool RallyTrailMatchesStop => _rallyTrail != null && _rallyHalt is { } stop && AtFileHead(stop);

    private void RecordRallyLeg(Vector2 from, Vector2 to, bool corner)
    {
        if (_rallyWalk == null || _rallyTrail == null) return;
        _rallyHalt = null;
        RecordFieldTrailLeg(_rallyTrail, from, to, corner);
    }

    private Vector2 RallyHeading(int index)
    {
        if (_rallyTrail == null) return FollowerHeading(index);
        if (index > 0) return _rallyTrail[index - 1] - _rallyTrail[index];
        Vector2 latest = ColumnHead - _rallyTrail[0];
        return latest.LengthSquared() > 0.000001f ? latest : _fieldHeading;
    }

    private void ClearRallyTrail()
    {
        _rallyTrail = null;
        _rallyHalt = null;
    }

    // Walk round the bed and both handles, leaving the parked unit in the
    // same place for picking. These are field distances, independent of zoom.
    private const float WheelRoom = 19f;
    private Vector2 Hub(Vector2 axle) => axle + ColumnCartHeading * 4f;

    private Vector2 PassHaltedCart(Vector2 from, Vector2 next)
    {
        if (_waitingCart == null || ColumnCartFeet is not { } axle || from == next) return next;
        var forward = from.DirectionTo(next);
        var offset = Hub(axle) - from;
        float ahead = offset.Dot(forward);
        var side = forward.Orthogonal();
        float across = offset.Dot(side);
        if (ahead <= 0f || ahead > WheelRoom * 2.3f || Mathf.Abs(across) >= WheelRoom) return next;
        if (across > 0) side = -side;
        // Only assist the stick while heading into the wheels. The shoulder
        // consumes some of the same stride, never an extra step.
        float step = from.DistanceTo(next);
        float gap = WheelRoom - Mathf.Abs(across);
        float lateral = Math.Min(gap, step * Mathf.Clamp(gap / Math.Max(1f, ahead - WheelRoom), 0f, 1f));
        float along = Mathf.Sqrt(Math.Max(0f, step * step - lateral * lateral));
        var around = from + forward * along + side * lateral;
        if (CanWalkStraight(from, around)) return around;
        var other = from + forward * along - side * lateral;
        return Mathf.Abs(across) < 1f && CanWalkStraight(from, other) ? other : next;
    }

    private void PlanPastHaltedCart(Vector2 target)
    {
        if (_waitingCart == null || ColumnCartFeet is not { } axle || target == _hero) return;
        var hub = Hub(axle);
        var foot = Geometry2D.GetClosestPointToSegment(hub, _hero, target);
        if (foot == _hero || foot == target || foot.DistanceSquaredTo(hub) >= WheelRoom * WheelRoom) return;
        var forward = _hero.DirectionTo(target);
        var side = forward.Orthogonal();
        if ((foot - hub).Dot(side) < 0) side = -side;
        // Take the nearer shoulder first. On a narrow bridge keep the
        // original, already checked path rather than stepping into the river.
        if (!TryShoulder(side)) TryShoulder(-side);

        bool TryShoulder(Vector2 outward)
        {
            Vector2 bypass = hub + outward * (WheelRoom + 3f);
            var before = bypass - forward * Math.Min(WheelRoom, _hero.DistanceTo(foot) * .65f);
            var after = bypass + forward * Math.Min(WheelRoom, target.DistanceTo(foot) * .65f);
            if (!CanWalkStraight(_hero, before) || !CanWalkStraight(before, after)
                || !CanWalkStraight(after, target)) return false;
            _exitSteps.Enqueue(before);
            _exitSteps.Enqueue(after);
            _exitSteps.Enqueue(target);
            return true;
        }
    }

    // The street takes over only the sacks the resident didn't shoulder.
    private bool PullingCart => _rallyOffer != null ||
        _rallyReport is { Won: true, Grain: > 1 } && _returningPorter != null;

    private void ClearCartColumn()
    {
        ClearRallyTrail();
        ColumnCartFeet = null;
        ColumnCartHeading = default;
        ColumnCartRoll = 0f;
        _escortCount = 0;
        Array.Clear(_escort);
    }

    private bool UpdateCartColumn()
    {
        if (_rallyCart is not { } axle)
        {
            if (ColumnCartFeet == null) return false;
            ClearCartColumn();
            return true;
        }

        // The walk back ends at the head of the file. Do not turn the shafts
        // toward that walk, or toward the gate, while the wheels stand still.
        if (_rallyHalt.HasValue && ColumnCartFeet.HasValue) return false;

        var before = ColumnCartFeet;
        var heading = ColumnCartHeading;
        if (_rallyWalk != null || _rallyHalt.HasValue)
        {
            // Look along the same trail as the axle so the shafts turn
            // into a bend before the wheels, including the approach leg.
            var ahead = ColumnFoot(CartGap - CartShaft, axle);
            if (!ahead.IsEqualApprox(axle)) heading = (ahead - axle).Normalized();
        }
        else if (_waitingCart == null)
        {
            heading = (_gate - axle).Normalized();
            if (PullingCart && _returningPorter is { } lead && _rallyReport is { } report
                && report.Offer.Guards > report.Losses)
            {
                // The porter already checked the whole path to Start.
                // Keep the handles on that stretch and stop on interruption.
                heading = (lead.Start - axle).Normalized();
                float room = Mathf.Max(0f, axle.DistanceTo(lead.Start) - CartShaft);
                var next = axle.MoveToward(lead.Start, Mathf.Min(room, lead.Walked));
                axle = before ?? axle;
                if (_crossingPorters && _escortFront != null && next != axle
                    && next.DistanceSquaredTo(_hero) >= 23 * 23 && CanHoldShaft(next, heading))
                    axle = next;
            }
        }
        if (heading.IsZeroApprox()) heading = (_gate - axle).Normalized();
        if (before is { } previous && previous != axle)
            ColumnCartRoll += TownSpatialView.FieldWheelTravel(axle - previous);
        bool changed = before != axle || heading != ColumnCartHeading;
        ColumnCartFeet = axle;
        ColumnCartHeading = heading;
        return changed;
    }

    private bool CanHoldShaft(Vector2 cart, Vector2 heading)
    {
        var feet = cart + heading * CartShaft;
        return feet.DistanceSquaredTo(_rallyFlag) >= 18 * 18
            && !CrowdsColumn(feet) && CanWalkStraight(cart, feet);
    }

    private bool CrowdsColumn(Vector2 feet)
    {
        if (feet.DistanceSquaredTo(_hero) < 14 * 14 ||
            ReturningPorterFeet is { } porter && feet.DistanceSquaredTo(porter) < 13 * 13) return true;
        foreach (var place in _companyFile)
        {
            ref var follower = ref _followerMotion[place.Slot];
            if (follower.Gait.Person == place.Person.Id && feet.DistanceSquaredTo(follower.Feet) < 13 * 13)
                return true;
        }
        return false;
    }
}
