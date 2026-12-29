using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    // A save records where the file stands. It never queues a walk, spends
    // the day's watch or agrees to a battle on the traveller's behalf.
    private SavedEscortPost? CaptureEscortPost(CampaignRun run)
    {
        if (run.RoadPlan != null || _gateGuide != null || _rallyCart is not { } cart
            || (_waitingCart?.Offer ?? _rallyWalk) is not { } offer || offer != _rallyOffer
            || !run.CanLeadRally(offer)) return null;

        Vector2I? Mark(Vector2 point) => point.IsFinite() ? LocalFoot.Quantise(point, Walkable) : null;
        if (Mark(_waitingCart?.Stop ?? _hero) is not { } head || Mark(cart) is not { } axle
            || Mark(_rallyFlag) is not { } flag || Mark(_cartJoin) is not { } join) return null;
        var trail = new (int, int)[RallyTrail.Count];
        for (int i = 0; i < trail.Length; i++)
        {
            if (Mark(RallyTrail[i]) is not { } foot) return null;
            trail[i] = (foot.X, foot.Y);
        }
        return new(offer, RallyReady, head.X, head.Y, axle.X, axle.Y, flag.X, flag.Y, join.X, join.Y,
            Mathf.RoundToInt(_cartProgress * 16f), trail);
    }

    private void RestoreEscortPost(SavedLocalStep step, SavedEscortPost post)
    {
        static Vector2 Feet(int x, int y) => new(x / 16f, y / 16f);
        var offer = post.Offer;
        if (_run is not { RoadPlan: null } run || !OnTownGround || _gateGuide != null || _guide != null
            || _hero != Feet(step.X16, step.Y16) || !run.CanLeadRally(offer)
            || !_exits.Exists(exit => exit.Region == offer.To) || _roads.Count != _exits.Count
            || post.Ready && _nearExit?.Region != offer.To) return;

        var head = Feet(post.HeadX16, post.HeadY16);
        var join = Feet(post.JoinX16, post.JoinY16);
        var cart = Feet(post.CartX16, post.CartY16);
        var flag = Feet(post.FlagX16, post.FlagY16);
        if (!Walkable(head) || !Walkable(join) || !Walkable(cart) || !Walkable(flag)
            || !CanWalkStraight(_hero, head) && !PlanFieldWalk(_hero, head, new Queue<Vector2>())) return;
        var trail = new List<Vector2>(SavedEscortPost.MaxTrail);
        foreach (var (x, y) in post.Trail)
        {
            var foot = Feet(x, y);
            if (!Walkable(foot)) return;
            trail.Add(foot);
        }

        // Recreate the initial approach before moving the parked cart. A
        // leader returning from a detour need not be standing at the head.
        UpdateRally(run.World);
        if (_rallyReport is { Local: true } old && old.Offer.Day < offer.Day) ReplaceOldWatch(offer);
        if (_rallyOffer != offer || _rallyCart == null) return;
        PlanCartApproach(join);
        ClearCartColumn();
        _cartProgress = post.Travel16 / 16f;
        _rallyTrail = trail;
        _rallyHalt = head;
        _rallyCart = cart;
        _rallyFlag = flag;
        _rallyHit = default;
        if (post.Ready) _rallyWalk = offer;
        else _waitingCart = (offer, head);
        if (_hero == head)
        {
            var last = trail.FirstOrDefault(foot => foot != head, head);
            if (last != head) FaceTravel(head - last);
        }
        UpdateCartColumn();
        UpdateEscort(restoring: true);
    }
}
