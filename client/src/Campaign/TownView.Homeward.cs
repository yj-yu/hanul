using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private Npc? _returningToLoad;
    private float _deliveryFocusUntil;
    private (Npc Worker, Vector2 Hero, Vector2 Place)? _rejoining;

    // Join the traveller on this side of the pallet. Reserve one open
    // shoulder until the next step, even if someone else walks past.
    private void RejoinAfterWork(Npc worker, Vector2 cart)
    {
        if (!_personalLoad || !JoinsStreetWalk(worker) || _moving || _walkPath.Count != 0
            || _hero.DistanceSquaredTo(cart) > 52 * 52) return;
        var front = _spatial?.ReliefForeground ?? TownSpatialView.DefaultReliefForeground;
        float best = float.NegativeInfinity;
        for (int i = 0; i < 16; i++)
        {
            var offset = Vector2.FromAngle(i * Mathf.Tau / 16f) * MeetingGap;
            var place = _hero + offset;
            if (Geometry2D.GetClosestPointToSegment(cart, worker.Position, place).DistanceSquaredTo(cart) < 13 * 13
                || !OpenHostLane(_hero, place, true) || !OpenHostLane(worker.Position, place, true)
                || _stall?.DistanceTo(place) < 19 || FindNearbyDoor(place) != null
                || _npcs.Exists(n => n != worker && !n.Indoors && n.Position.DistanceTo(place) < 12f)) continue;
            float separation = Math.Min(Math.Abs(offset.Cross(front)), Math.Abs((place - cart).Cross(front)));
            float score = separation - .21f * worker.Position.DistanceTo(place);
            if (score <= best) continue;
            _rejoining = (worker, _hero, place);
            best = score;
        }
    }

    // The gate walk still ends on public paving. On a return to work, use
    // the open edge of the square where we can see both hands and the cart.
    // A post, escort or requested contact always owns their own walk.
    private bool WalkBackToLoad(bool followGrain = false)
    {
        if (!(_personalLoad || followGrain && DeliveredGrain && _unloader != null)
            || _deliveryAt is not { } goods || _plan == null || !CanOpenTownGuide
            || WatchSpeaker != null && !LocalDelivery)
            return false;
        var porter = _unloader ?? ReturningWorker();
        if (porter == null) return false;
        var from = TileOf(_hero);
        var stand = TileCentre(_deliveryStand);
        var load = TileOf(goods);
        var front = _spatial?.ReliefForeground ?? TownSpatialView.DefaultReliefForeground;
        var square = TileCentre(new Vector2I(_plan.CenterX, _plan.CenterY));
        var stops = new List<(float Cost, Vector2I Tile)>();
        for (int y = -2; y <= 2; y++)
        for (int x = -2; x <= 2; x++)
        {
            var tile = _deliveryStand + new Vector2I(x, y);
            if (tile == load || tile == _deliveryStand || tile == from || !StallShoulder(tile)
                || !_street[Index(tile)] || IsTownExit(tile) || IsWorkplaceDoor(tile)) continue;
            Vector2 at = TileCentre(tile);
            Vector2 gap = at - stand;
            if ((at - goods).Dot(stand - goods) < 0 || gap.LengthSquared() > ChatReach * ChatReach || !OpenHostLane(stand, at)
                || FindNearbyDoor(at) != null || _board?.DistanceTo(at) < 16f
                || _stall?.DistanceTo(at) < 25f || _npcs.Exists(n => !n.Indoors && TileOf(n.Position) == tile)) continue;
            float separation = Math.Min(Math.Abs(gap.Cross(front)), Math.Abs((at - goods).Cross(front)));
            float cost = Math.Abs(gap.Length() - 1.7f * Tile) + .16f * at.DistanceTo(square)
                + .35f * at.DistanceTo(_hero) - Math.Min(separation, MeetingGap);
            stops.Add((cost, tile));
        }
        foreach (var stop in stops.OrderBy(s => s.Cost))
        {
            if (FolkPath(from, stop.Tile) is not { } path || path.Contains(load) || path.Contains(_deliveryStand)) continue;
            if (_unloader == null) MeetAtCart(porter, goods);
            ClearWalk();
            foreach (var tile in path) _walkPath.Add(TileCentre(tile));
            _walkingToPlaza = true;
            _returningToLoad = porter;
            LightStreetWalk();
            return true;
        }
        return false;
    }

    private MarketDelivery? _returnLoad;
    private (CampaignRun Run, MarketDelivery Load, int Arrival)? _metAtCart;
    private bool _showingCart, _checkingShelf;

    private bool BesideOurCart => !Inside && !Chatting && !_moving && _walkPath.Count == 0 && CanOpenTownGuide
        && _personalLoad && SackOnShelf && _stallHall != null && _deliveryAt is { } at
        && _hero.DistanceSquaredTo(at) <= 49 * 49 && !AtFoodStall && OpenHostLane(_hero, at);

    // A real round trip can outlast the shop's sale window. Stage only the
    // first unscheduled gate walk of this arrival, never replay the unloading.
    private Npc? ReturningWorker()
    {
        if (_run is not { } run || _returnLoad is not { } load || !SackOnShelf
            || _cartPorter != null || _metAtCart == (run, load, run.World.RecentRoadLegs(run.HeroId)[0].Arrival)
            || _npcs.Find(n => n.Id == load.Partner) is not { } worker
            || !AvailableToUnload(worker) || InStallQueue(worker) || HasBasket(worker)
            || _npcs.Exists(n => n != worker && !n.Indoors && TileOf(n.Position) == _deliveryStand)) return null;
        return worker;
    }

    private void MeetAtCart(Npc worker, Vector2 goods)
    {
        var run = _run!;
        _metAtCart = (run, _returnLoad!.Value, run.World.RecentRoadLegs(run.HeroId)[0].Arrival);
        _unloader = worker;
        _showingCart = true;
        _unloadWait = 16f;
        _unloadPath = worker.Path = [];
        worker.Wait = 0;
        worker.Jitter = Vector2.Zero;
        worker.Position = TileCentre(_deliveryStand);
        worker.FaceAlong(goods - worker.Position);
    }

    // Same door, street steps and aisle as the original delivery. This
    // time the worker walks empty-handed and pauses beside the shelf.
    private void LeadToShelf()
    {
        var guide = _unloader;
        ReleaseUnloader();
        if (guide == null || !AvailableToUnload(guide) || _marketDoor is not { } door
            || _deliveryAt is not { } cart || guide.Position != TileCentre(_deliveryStand)
            || JoinsStreetWalk(guide)) return;
        var hall = CartPath(_deliveryStand, door, TileOf(cart));
        if (hall.Count == 0) return;
        _cartPorter = guide;
        _checkingShelf = true;
        _cartRoute = _cartHallPath = guide.Path = hall;
    }

    // A click on the bundle can still reach the person we just saw tie it.
    // Once they leave the square, the market keeper handles the consignment.
    private Npc? NearbyDeliveryPartner()
    {
        if (!_personalLoad || !CompletedDelivery || _deliveryAt is not { } goods
            || _delivery is not { Working: false } last || _run == null
            || _run.World.Tick - last.Until >= UnloadingTime) return null;
        var worker = _npcs.Find(n => n.Id == last.Partner);
        return worker is { Talked: 0 } && worker.Position.DistanceSquaredTo(goods) <= 25 * Tile * Tile
            && ResidentStillHere(worker) && AvailableToUnload(worker) ? worker : null;
    }

    private Vector2? DeliveryFocus()
    {
        if (!_personalLoad || _deliveryAt is not { } load
            || (_unloader ?? _cartPorter ?? (_time < _deliveryFocusUntil ? NearbyDeliveryPartner() : null)) is not { Indoors: false } porter
            || Building || Inside || _gateHost != null || _chatNpc != null || HasDetour
            || (_returningToLoad != porter && (_moving || _walkPath.Count != 0))
            || _hero.DistanceSquaredTo(load) > 72 * 72 || porter.Position.DistanceSquaredTo(load) > 48 * 48)
            return null;
        return porter.Position.Lerp(load, .45f);
    }
}
