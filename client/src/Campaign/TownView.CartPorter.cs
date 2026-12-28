using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private const float CartPickupTime = .8f;
    private Npc? _cartPorter;
    private List<Vector2I>? _cartRoute, _cartHallPath;
    private float _cartPickup, _cartRetryAt;

    private float CartLift => _cartPickup >= CartPickupTime ? 1f
        : UiFx.Still ? 0f : Mathf.SmoothStep(0f, CartPickupTime, _cartPickup);

    // A walk can outlast the start of a shift. Leave every other trade
    // free to turn towards its own door, even while the calendar is paused.
    private bool FreeForCart(Npc npc) =>
        npc.Id < 0 && (!npc.Work.HasValue || npc.Work == _marketDoor)
        && !WalkingAfterWork(npc) && !RestingAfterWork(npc)
        && Collecting(npc) == null && npc != _rice?.Neighbour && npc != _hostTrip?.Walker
        && !InStallQueue(npc) && npc.Trip == null && CanWaitForVisitor(npc) && !HasBasket(npc) && !WaitingForDeliveryTalk(npc)
        && npc != _errandWalk?.Leader && npc != _lastVisitor && npc != _caller?.Speaker
        && npc != _approachingLead?.Speaker && npc != _roadTalk?.Speaker && npc.SaidFor <= 0f;

    // The porter and the returning guide can cross the gate on the way to
    // the hall. Both need a clear stop and a way around the parked cart.
    private List<Vector2I> CartPath(Vector2I from, Vector2I to, Vector2I load) =>
        IsLocalStop(to) ? PathTo(from, to, streetsOnly: false, avoid: Index(load), local: true) : [];

    private void DispatchCartPorter()
    {
        if (_cartPorter != null || _time < _cartRetryAt
            || _plan == null || _marketDoor is not { } door || _deliveryAt is not { } cart
            || Building || InnOpen || Chatting || _arrivalPending || !AcceptsWorldInput
            || Daylight.IsNight(Hour)) return;

        // Find both walks before taking anyone off their ordinary route.
        // Keep the cart out of both paths, including the hero's shared turns.
        _cartRetryAt = _time + 1f;
        if (_stallShoppers.Exists(shopper => shopper.Stand == _deliveryStand)) return;
        var load = TileOf(cart);
        var hall = CartPath(_deliveryStand, door, load);
        if (hall.Count == 0) return;
        var stand = TileCentre(_deliveryStand);
        foreach (var npc in _npcs.Where(FreeForCart).OrderBy(n => n.Position.DistanceSquaredTo(stand)))
        {
            var from = TileOf(npc.Position);
            if (from == load || IsTownExit(from) || !OpenHostLane(npc.Position, TileCentre(from), true)) continue;
            var path = CartPath(from, _deliveryStand, load);
            if (from != _deliveryStand && path.Count == 0) continue;
            // The last step is reserved while the first worker unloads.
            // Try again once it is free if the queue would block the gate.
            if (_unloader != null && path.Count > 1 && IsTownExit(path[^2])) continue;
            if (npc.Position != TileCentre(from)) path.Insert(0, from);
            _cartPorter = npc;
            _cartHallPath = hall;
            _cartRoute = npc.Path = path;
            npc.Jitter = Vector2.Zero;
            npc.Wait = 0f;
            return;
        }
    }

    private bool StepCartPorter(Npc npc, float delta)
    {
        if (npc != _cartPorter) return false;
        if (npc.Indoors) return true;
        if (npc.Path != _cartRoute || _cartHallPath == null || _deliveryAt is not { } cart
            || _marketDoor is not { } door)
        {
            ReleaseCartPorter();
            return false;
        }
        if (Building || InnOpen || Chatting || _arrivalPending || !AcceptsWorldInput
            || WaitingForDeliveryTalk(npc)) return true;

        float step = Math.Min(delta, .1f) * _run!.Time.LocalWalkMultiplier;
        bool carrying = npc.Path == _cartHallPath;
        // Approach during the first handoff, but leave the last tile for
        // the named worker until they have actually put the sack down.
        if (!carrying && _unloader != null && npc.Path.Count <= 1)
        {
            npc.FaceAlong(cart - npc.Position);
            return true;
        }
        if (npc.Path.Count != 0)
        {
            // An empty-handed guide keeps ahead of the visitor. A laden
            // worker still takes the slower route at the usual pace.
            float pace = _checkingShelf ? HeroSpeed * 1.22f : carrying ? 31f : 40f;
            WalkNpcRoute(npc, pace * step);
            return true;
        }

        // A cleared route is not an arrival. Only the exact last step can
        // take the sack from the cart or pass it through the hall door.
        if (npc.Position != TileCentre(carrying ? door : _deliveryStand))
        {
            ReleaseCartPorter();
            return false;
        }
        if (carrying) ReceiveCartPorter(npc);
        else
        {
            if (!CompletedDelivery && _delivery is { } load) _run.SetDownSack(load);
            npc.FaceAlong(cart - npc.Position);
            _cartPickup += step;
            if (_cartPickup >= CartPickupTime) _cartRoute = npc.Path = _cartHallPath;
        }
        return true;
    }

    private void ReleaseCartPorter()
    {
        if (_cartPorter != null && _cartPorter.Path == _cartRoute) _cartPorter.Path.Clear();
        _checkingShelf = false;
        _cartPorter = null;
        _cartRoute = _cartHallPath = null;
        _cartPickup = _cartRetryAt = 0f;
    }
}
