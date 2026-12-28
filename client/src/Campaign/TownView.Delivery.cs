using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // The hall and the doorstep show the same consignment. Keep one per
    // market, with the visitor's own shift taking precedence over town news.
    private const int UnloadingTime = CampaignRun.UnloadingTime;
    private MarketDelivery? _delivery;
    private bool _personalLoad;
    private (int Tick, ulong Layout, Vector2I Door)? _loadStamp;
    private Vector2? _deliveryAt;
    private Vector2I _deliveryStand;
    private Npc? _unloader;
    private List<Vector2I>? _unloadPath;
    private const float SetDownTime = .85f;
    private float _unloadWait;
    private float _atDelivery;
    private bool CompletedDelivery => _delivery is { } load && _run?.FinishedUnloading(load) == true;
    private Color DeliveryBand => CampaignRun.SackBand(_delivery?.Partner ?? -1);

    private MarketDelivery? DeliveryAtCart(CampaignWorld world, Character hero)
    {
        if (world.RecentMarketDelivery(hero, _region) is { Working: false } last
            && world.Tick - last.Until < UnloadingTime) return last;
        return world.ReturningMarketDelivery(hero, _region);
    }

    private MarketDelivery? FindDelivery(CampaignWorld world, Character hero)
    {
        _returnLoad = world.ReturningMarketDelivery(hero, _region);
        _personalLoad = true;
        if (_returnLoad != null) return _returnLoad;
        if (world.RecentMarketDelivery(hero, _region) is { } ours) return ours;
        _personalLoad = false;
        // Town news is transient. The crew and both pay records survive a
        // reload, so use those first when these sacks came through the gate.
        if (_run?.MarketGrain(_region) is { } crew && world.Tick >= crew.Until
            && world.CharacterById(crew.Giver) is { } lead
            && world.RecentMarketDelivery(lead, _region) is { Working: false } grain
            && grain.Partner == crew.Receiver && grain.Until == crew.Until)
            return grain;
        var news = world.TownNewsOf(_region);
        for (int i = news.Count - 1; i >= 0; --i)
        {
            var note = news[i];
            if (note.Kind == LifeNoteKind.Activity && note.Other >= 0 && note.Person != hero.Id && note.Other != hero.Id
                && (uint)note.Def < (uint)world.ActivityList.Count
                && world.ActivityList[note.Def].Id == CampaignWorld.MarketShiftActivity
                && world.CharacterById(note.Person) is { } porter
                && world.RecentMarketDelivery(porter, _region) is { Working: false } pair
                && pair.Partner == note.Other && pair.Day == note.Tick / CampaignWorld.TicksPerDay && note.Success)
                return pair;
        }
        return null;
    }

    private void RefreshDelivery(bool entering = false)
    {
        if (_run is not { HeroMode: true, Hero: { IsAlive: true } hero } run || _marketDoor is not { } door)
        {
            ResetHallCargo();
            _loadStamp = null;
            _returnLoad = null;
            _delivery = null;
            _deliveryAt = null;
            ReleaseUnloader();
            return;
        }

        var stamp = (run.World.Tick, _signature, door);
        if (entering || _loadStamp != stamp)
        {
            var delivery = FindDelivery(run.World, hero);
            if (entering || delivery != _delivery || _loadStamp?.Layout != _signature || _loadStamp?.Door != door)
            {
                ResetHallCargo();
                ReleaseUnloader();
                _delivery = delivery;
                _deliveryAt = null;
                if (delivery is { Working: false }) PlaceDelivery(door);
            }
            if (delivery is { Working: false } finished)
            {
                _sackOpened = run.World.MarketSackOpened(finished);
                if (_sackOpened || (_cartPorter == null && _unloader == null && run.CargoInHall(finished)))
                    run.StoreMarketSack(finished);
            }
            _loadStamp = stamp;
        }
        if (_showingCart)
        {
            if (_unloader is { } guide && AvailableToUnload(guide)) return;
            ReleaseUnloader();
        }
        if (_unloader == null && (CompletedDelivery || CartLift > 0f)) return;
        if (_delivery is not { Working: false } load || _deliveryAt is not { } at
            || run.World.Tick - load.Until >= UnloadingTime
            || _npcs.Find(n => n.Id == load.Partner) is not { } worker || !AvailableToUnload(worker))
        {
            ReleaseUnloader();
            return;
        }

        if (worker == _unloader) return;
        ReleaseUnloader();
        if (CompletedDelivery || WaitingForDeliveryTalk(worker) || worker == _lastVisitor) return;

        // Only stage the last step before the first frame. A shift ending
        // in view continues from the worker's feet, including the hall exit.
        List<Vector2I> path;
        if (entering)
        {
            worker.Position = DeliveryStart(worker, at);
            worker.FaceAlong(TileCentre(_deliveryStand) - worker.Position);
            path = [_deliveryStand];
        }
        else
        {
            var from = TileOf(worker.Position);
            if (from == _deliveryStand) path = [_deliveryStand];
            else if (CartPath(from, _deliveryStand, TileOf(at)) is { Count: > 0 } route)
            {
                path = route;
                if (worker.Position != TileCentre(from)) path.Insert(0, from);
            }
            else return;
        }
        worker.Wait = 0;
        worker.Jitter = Vector2.Zero;
        _unloadWait = 16f;
        _unloader = worker;
        _unloadPath = worker.Path = path;
    }

    private bool WaitingForDeliveryTalk(Npc npc) => npc == _pendingNpc || npc == _exitCrossing.Resident
        || npc == _chatNpc || npc == _streetSpeaker;

    private bool AvailableToUnload(Npc npc)
    {
        if (_run is not { } run || !CanWaitForVisitor(npc) || npc == _parted?.Person
            || !_personalLoad && run.WorkMeeting(_region)?.Contact == npc.Id
            || npc == _approachingLead?.Speaker || run.World.CharacterById(npc.Id) is not { } person
            || !run.CanFinishDelivery(person, _region, _personalLoad)) return false;
        if (person.Follows < 0) return CanGiveLocalLead(npc);
        return CanShowResident(person) && !IsPassGuest(npc.Id) && FirstHomecomingGreeting(npc) == null;
    }

    private Vector2 DeliveryStart(Npc worker, Vector2 at)
    {
        Vector2 stand = TileCentre(_deliveryStand);
        Vector2I away = _deliveryStand - TileOf(at);
        Vector2I side = new(away.Y, -away.X);
        foreach (var direction in new[] { away, side, -side })
        {
            var tile = _deliveryStand + direction;
            var feet = TileCentre(tile);
            if (!StallShoulder(tile) || IsWorkplaceDoor(tile) || IsTownExit(tile)
                || _board?.DistanceTo(feet) < 20f || _stall != null && feet == _stallStep
                || _hero.DistanceTo(feet) < 13f || !OpenHostLane(stand, feet)
                || _npcs.Exists(n => n != worker && (n.PaidMarketStand == tile
                    || !n.Indoors && n.Position.DistanceTo(feet) < 13f))) continue;
            return feet;
        }
        // A crowded shoulder still leaves room for a step on the same tile.
        return stand + (Vector2)away * 3f;
    }

    private void ReleaseUnloader()
    {
        if (_unloader != null && _unloader.Path == _unloadPath) _unloader.Path.Clear();
        _showingCart = false;
        _unloader = null;
        _unloadPath = null;
        _atDelivery = 0f;
    }

    private void PlaceDelivery(Vector2I door)
    {
        if (_plan == null || _stallHall == null) return;
        Vector2I forward = (Vector2I)DoorOutward(_stallHall);
        Vector2I side = new(forward.Y, -forward.X);
        bool Clear(Vector2I tile) => StallShoulder(tile) && IsLocalStop(tile) && !IsWorkplaceDoor(tile)
            && _board?.DistanceTo(TileCentre(tile)) is not < 20f && !_npcs.Exists(n => n.PaidMarketStand == tile)
            && !_stallShoppers.Exists(shopper => shopper.Stand == tile);
        bool Place(Vector2I tile, Vector2I stand)
        {
            if (!Clear(tile) || !Clear(stand) || !_street[Index(stand)] || CartPath(stand, door, tile).Count == 0) return false;
            _deliveryAt = TileCentre(tile);
            _deliveryStand = stand;
            return true;
        }

        // The stall has a continuous ring of paving. Prefer its free side to
        // the hall's back wall, which can be hidden by the next row of roofs.
        if (_stall != null)
        {
            var front = TileOf(_stallStep);
            foreach (int offset in new[] { 2, 3, -3, -2 })
            {
                var tile = front + Vector2I.Right * offset;
                if (Place(tile, tile + Vector2I.Right * Math.Sign(offset))
                    || Place(tile, tile - Vector2I.Right * Math.Sign(offset))) return;
            }
        }
        foreach (int depth in new[] { 1, 0, 2 })
        foreach (int offset in new[] { -2, 2, -3, 3 })
        {
            var tile = door + forward * depth + side * offset;
            var stand = tile - side * Math.Sign(offset);
            if (_stall?.DistanceTo(TileCentre(tile)) is < 26f || _stall?.DistanceTo(TileCentre(stand)) is < 23f
                || _stall != null && (_stallStep.DistanceTo(TileCentre(tile)) < 18f || TileOf(_stallStep) == stand)) continue;
            if (Place(tile, stand)) return;
        }
    }

    private string? DeliveryGreeting(Npc npc)
    {
        if (!_personalLoad || npc != (_unloader ?? NearbyDeliveryPartner()) || npc.Talked != 0 || !AvailableToUnload(npc)
            || _run is not { Hero: { } hero } run || _delivery is not { } delivery) return null;
        if (_showingCart)
            return _sackOpened
                ? Loc.IsEnglish ? "I kept the tie from our sack." : "우리 자루에서 푼 끈, 제가 챙겨 뒀어요."
                : Loc.IsEnglish ? "Our sack is inside, by the wall." : "우리 짐은 안쪽 벽에 붙여 뒀어요.";
        if (!CompletedDelivery)
            return Loc.IsEnglish ? "I'm tying up the last sack." : "마지막 자루를 묶고 있어요.";
        var last = run.ConversationsWith(hero.Id, npc.Id).FirstOrDefault();
        if (last.Tick >= delivery.Until && run.World.CharacterById(npc.Id) is { } worker
            && run.World.OpinionOf(worker, hero) >= 0 && run.RecalledStreetNews(last) is { } news)
            return news;
        return Loc.IsEnglish ? "I tied our sacks together. They won't slip off the cart now."
            : "우리 짐은 제가 묶어 뒀어요. 이젠 수레에서 안 미끄러질 거예요.";
    }

    private float DeliveryLift(Npc npc)
    {
        if (_showingCart || npc != _unloader || npc.Path != _unloadPath || !OnOrdinaryRoute(npc)) return 0f;
        if (UiFx.Still) return _atDelivery < SetDownTime ? 1f : 0f;
        return 1f - Mathf.SmoothStep(.1f, SetDownTime, _atDelivery);
    }

    private bool StepDelivery(Npc npc, float delta)
    {
        if (npc != _unloader || _deliveryAt is not { } at || _delivery is not { } load) return false;
        if (npc.Path != _unloadPath || !OnOrdinaryRoute(npc)) { ReleaseUnloader(); return false; }
        if (Building || InnOpen || Chatting || _arrivalPending
            || !AcceptsWorldInput || WaitingForDeliveryTalk(npc)) return true;

        // Use local walking time. A paused calendar must not pin the worker
        // here, and a conversation must leave both the path and grip intact.
        float step = Math.Min(delta, .1f) * _run!.Time.LocalWalkMultiplier;
        if (_unloadWait > 0f && !IsTownExit(TileOf(npc.Position)))
        {
            // Give the gate walk time to reach the cart. If the hero takes
            // another road, the worker still finishes and goes on their way.
            _unloadWait -= step;
            var street = new Rect2(8f, HeaderHeight + 12f, Width - 16f, Height - HeaderHeight - 20f);
            if (!Inside && _unloadWait > 0f && ((_returningToLoad == npc && _walkPath.Count > 0)
                || _hero.DistanceSquaredTo(at) > 52f * 52f || !street.HasPoint(ToView(at))))
                return true;
            _unloadWait = 0f;
        }
        if (_showingCart)
        {
            npc.FaceAlong(!Inside && _hero.DistanceTo(at) <= 52f ? _hero - npc.Position : at - npc.Position);
            _atDelivery += step;
            if (_atDelivery >= 5f) LeadToShelf();
            return true;
        }
        if (npc.Path.Count > 0)
        {
            WalkNpcRoute(npc, 34f * step);
            return true;
        }
        if (npc.Position != TileCentre(_deliveryStand)) { ReleaseUnloader(); return false; }
        npc.FaceAlong(at - npc.Position);
        _atDelivery += step;
        if (_atDelivery >= SetDownTime && !CompletedDelivery)
        {
            _run.SetDownSack(load);
            _deliveryFocusUntil = _time + 2.2f;
        }
        if (_atDelivery >= SetDownTime + .7f)
        {
            RejoinAfterWork(npc, at);
            ReleaseUnloader();
        }
        return true;
    }

    private bool CanVisitLoad(Vector2 pointer) =>
        _delivery is { Working: false } && (!Inside || _inside?.Venue == "market" && _roomPartner == null)
        && CameraView?.HitsDelivery(pointer) == true;

    private void VisitLoad()
    {
        if (!Inside && !SackOnShelf && (_unloader ?? (_cartPorter == null ? NearbyDeliveryPartner() : null)) is { } worker && AvailableToUnload(worker))
        {
            var destination = StreetDestination;
            var sortie = StreetSortie;
            ClearWalk();
            ApproachResident(worker);
            (_detour, _detourKeeper) = destination;
            _pausedSortie = sortie;
        }
        else if (Inside) WalkToRoomKeeper();
        else if (_personalLoad && SackOnShelf)
        {
            if (_showingCart) LeadToShelf();
            WalkIntoMarketHall(allowRoad: false);
        }
        else if (_stallHall != null) WalkToGuidedDoor(_stallHall);
    }
}
