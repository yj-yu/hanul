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

    // The street takes over only the sacks the resident didn't shoulder.
    private bool PullingCart => _rallyOffer != null ||
        _rallyReport is { Won: true, Grain: > 1 } && _returningPorter != null;

    private void ClearCartColumn()
    {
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

        var before = ColumnCartFeet;
        var heading = ColumnCartHeading;
        if (_rallyWalk != null)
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
