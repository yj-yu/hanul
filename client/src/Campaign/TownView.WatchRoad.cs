using Godot;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // Only the chosen guide walks to the gate. The other party stays
    // in the square. Commitment still happens at the milestone.
    private TownDirections? _streetTrip, _tradeTrip;
    private PatrolWalk? _secondTrader;
    private bool FollowingTrader => _outboundRoad is { Market: true } && _secondTrader != null;
    private Rect2 _tradeCall;
    private int _marketOrigin = -1;
    private bool IsMarketGuide => _marketOrigin >= 0 || _streetTrip is { Market: true };
    private int _squareGuideTick = -1;
    private Vector2I? _watchSearch;
    private PatrolWalk? _vanguard;
    private float _vanguardPace;
    private int _bearerStart, _bearerEnd;
    private Rect2 _squareCall;
    private bool OnSquareRoad => _outboundRoad is { Watch: not null } or { Market: true };
    private bool CanJoinSquareGuide => _streetTrip != null && NearGuide(_vanguard);
    private bool CanJoinTrader => _tradeTrip != null && NearGuide(_secondTrader);
    private bool NearGuide(PatrolWalk? walker) => !OnSquareRoad && walker != null
        && _hero.DistanceSquaredTo(walker.Feet) < 86 * 86 && CanHearCall
        && !HasDetour && _pausedContact == null && _pausedSortie == null && !MayArrange();

    private void ClearSecondTrader()
    {
        _secondTrader = null;
        _tradeTrip = null;
        _tradeCall = default;
        _traderFacing = null;
        ClearTraderHit();
    }

    private void ClearSquareGuide()
    {
        _squareGuideTick = -1;
        _streetTrip = null;
        _localGateWatch = null;
        ClearSecondTrader();
        _marketOrigin = -1;
        _unloadingPack = false;
        _watchSearch = null;
        _vanguard = null;
        _squareCall = default;
        _bearerStart = _bearerEnd = 0;
    }

    // The notice by the inn and the actual people on the street must
    // agree, even when the player has not stepped outside this morning.
    private (TownDirections? Guide, TownDirections? Trader) SquareOffers(CampaignRun run)
    {
        if (!run.HeroMode || run.Autoplay || run.Sleeping || MayArrange()
            || run.Hero is not { IsAlive: true, Army: < 0, TravelTo: < 0 } hero
            || run.StationaryTownOf(hero) != _region || run.World.IsBusy(hero)
            || run.World.IsWorkingMarketShift(hero)) return default;
        var trader = LocalDelivery || WatchSpeaker == null && _watchTrail == null
            ? run.MarketRoad(_region) : null;
        if (run.World.QuoteRally(hero) is { } watch && watch.Town == _region && run.CanLeadRally(watch))
            return (new TownDirections(_region, watch.To, hero.Id, run.RegionName(watch.To), -1, null)
                { Watch = watch }, trader);
        return (trader, null);
    }

    private void UpdateSquareGuide(float delta)
    {
        if (_run is not { HeroMode: true, Autoplay: false, Hero: { Army: < 0, TravelTo: < 0 } } run
            || Inside || Building || _plan is not { } plan)
        {
            ClearSquareGuide();
            return;
        }
        if (_marketOrigin >= 0 && _vanguard is { } trader)
        {
            if (_unloadingPack && (_walkingToStall || AtFoodStall))
            {
                if (_walkingToStall)
                    trader.Step(Mathf.Max(0f, StreetProgress() + 2 * Tile - trader.Travel));
                else UnloadAtStall(trader, delta);
                return;
            }
            // Share the final lane to the awning. Leave the last two paving
            // stones clear for the buyer, then turn to face them at the stall.
            if (_walkingToStall && _streetWalk == trader.Points && _streetDistances != null)
            {
                float goal = Mathf.Min(StreetProgress() + Tile * 2f, _streetDistances[^1] - Tile * 1.5f);
                trader.Step(Mathf.Max(0f, goal - trader.Travel));
                return;
            }
            if (AtFoodStall) { trader.Step(0); return; }
            ClearSquareGuide();
        }
        // Don't exchange an accepted walk for a different destination or
        // a fresh muster halfway down the street. CanContinue checks it.
        if (!OnSquareRoad && _squareGuideTick != run.World.Tick)
        {
            _squareGuideTick = run.World.Tick;
            var (trip, trade) = SquareOffers(run);
            // A ruler can lead the local watch without a guide in the
            // square. Keep B for construction and allow the physical cart.
            _localGateWatch = trip == null && MayArrange() && _streetSurvey is { } gate
                && GateField?.ParkedGateCart(run, gate) is { } cart && run.CanLeadRally(cart.Offer)
                ? cart.Offer : null;
            if (trip != _streetTrip)
            {
                _vanguard = null;
                _watchSearch = null;
                _squareCall = default;
                _bearerStart = _bearerEnd = 0;
                _flatBearer = null;
                ClearSecondTrader();
            }
            else if (trade != _tradeTrip)
            {
                // A merchant may take their place after the flag bearer
                // has set out. Keep the stopped file on its own stones.
                ClearSecondTrader();
                if (trade != null && _vanguard != null && _watchSearch is { } square)
                    _secondTrader = TraderStand(TileCentre(square), _vanguard.Feet);
            }
            _streetTrip = trip;
            _tradeTrip = trade;
        }
        if (_streetTrip == null) return;
        if (OnSquareRoad && (FollowingTrader ? _secondTrader : _vanguard) is { } guide)
        {
            float passed = StreetProgress();
            if (passed >= 0) guide.Step(Mathf.Max(0, passed * _vanguardPace - guide.Travel));
            return;
        }
        // Wait by the road before the traveller arrives. Use the square's
        // actual last stone after the camera and host have settled the route.
        bool inbound = _firstWalkCaption != null && _returningToLoad == null && _walkPath.Count > 0;
        if (inbound && StreetProgress() < Tile) return;
        var stop = inbound ? _walkPath[^1] : _hero;
        if ((!inbound && !CanHearCall)
            || stop.DistanceSquaredTo(TileCentre(new Vector2I(plan.CenterX, plan.CenterY))) > 52 * 52) return;
        // After a cancelled trip, leave the guide where the player last
        // saw them. Restore a distant post only once it is out of sight.
        bool LeftBehind(PatrolWalk walker) => walker.Feet.DistanceSquaredTo(stop) >= 86 * 86
            && !new Rect2(-18, 0, Width + 36, Height + 36).HasPoint(ToView(walker.Feet));
        if (_vanguard is { } old && LeftBehind(old))
        {
            _vanguard = null;
            _watchSearch = null;
        }
        else if (_vanguard != null && _secondTrader is { } waiting && LeftBehind(waiting))
        {
            _secondTrader = TraderStand(stop, _vanguard.Feet);
            _tradeCall = default;
            ClearTraderHit();
        }
        if (_vanguard != null || _watchSearch == TileOf(stop)) return;
        _watchSearch = TileOf(stop);
        if (GateRoute(TileOf(stop)) is not { Count: > 1 } route) return;
        if (GuidePost(stop, route) is not { } post) return;
        _vanguard = new PatrolWalk([post]);
        if (_tradeTrip != null) _secondTrader = TraderStand(stop, post);
    }

    private Vector2? GuidePost(Vector2 stop, List<Vector2I> route, bool atBoard = false)
    {
        // Stand on the actual road home, on a stone clear of the host and
        // awning. Orbiting the camera afterwards must not move the guard.
        float best = float.NegativeInfinity;
        Vector2? post = null;
        for (int i = 0; i < Math.Min(5, route.Count); i++)
        {
            Vector2 feet = TileCentre(route[i]);
            float distance = feet.DistanceTo(stop);
            if (distance is < 22 or > 75 || IsTownExit(route[i]) || _deliveryAt?.DistanceTo(feet) < 18
                || _stall?.DistanceTo(feet) < 22) continue;
            if (atBoard && (!OpenBoardPost(route[i], feet) || IsWorkplaceDoor(route[i]) || !ClearOfResidents(feet))) continue;
            Vector2 gap = CameraView is { } lens ? lens.FieldDirection(feet - stop) / lens.ActorZoom : feet - stop;
            float score = Mathf.Abs(gap.X) - Mathf.Abs(distance - 44f) * 1.25f;
            if (Mathf.Abs(gap.X) < 20 && Mathf.Abs(gap.Y) < WatchBearerHeight) score -= 48;
            foreach (var npc in _npcs)
                if (!npc.Indoors && npc.Position.DistanceSquaredTo(feet) < 15 * 15) score -= 60;
            if (score <= best) continue;
            best = score;
            post = feet;
        }
        return post;
    }

    private bool OpenBoardPost(Vector2I tile, Vector2 feet)
    {
        if (!_street[Index(tile)] || IsTownExit(tile) || !ClearPost(feet)
            || _vanguard?.Feet.DistanceTo(feet) < 18 || _secondTrader?.Feet.DistanceTo(feet) < 18) return false;
        for (int i = 0; i < _squareRanks; i++)
            if (_squareGuards[i].Feet.DistanceSquaredTo(feet) < 12 * 12) return false;
        return true;
    }

    // Pick a walkable stone across the square from the pennant. Score
    // once at arrival, so turning the camera cannot slide people around.
    private PatrolWalk? TraderStand(Vector2 stop, Vector2 standard) =>
        SidePost(stop, standard) is { } feet ? new PatrolWalk([feet]) : null;

    private Vector2? SidePost(Vector2 stop, Vector2 standard, bool atBoard = false)
    {
        var centre = TileOf(stop);
        var view = CameraView;
        Vector2 Project(Vector2 p) => view != null ? view.FieldDirection(p - stop) / view.ActorZoom : p - stop;
        Vector2 flag = Project(standard);
        Vector2? best = null;
        float score = float.NegativeInfinity;
        for (int y = -4; y <= 4; ++y)
        for (int x = -4; x <= 4; ++x)
        {
            var tile = centre + new Vector2I(x, y);
            Vector2 feet = TileCentre(tile);
            float range = feet.DistanceTo(stop);
            if (range is < 26 or > 65 || feet.DistanceSquaredTo(standard) < 32 * 32
                || !_plan!.InBounds(tile.X, tile.Y) || !_street[Index(tile)] || _blocked[Index(tile)]
                || !CompanyLane(feet) || IsWorkplaceDoor(tile) || !ClearOfResidents(feet)
                || _stall?.DistanceTo(feet) < 23 || _deliveryAt?.DistanceTo(feet) < 20) continue;
            if (atBoard && !OpenBoardPost(tile, feet)) continue;
            Vector2 point = Project(feet);
            float rank = Mathf.Min(96f, Mathf.Abs(point.X - flag.X)) - Mathf.Abs(range - 43f)
                - Mathf.Abs(point.Y) * .55f - (_stall?.DistanceTo(feet) ?? 0f) * .24f;
            if (Mathf.Abs(point.X) < 20 && Mathf.Abs(point.Y) < 23) rank -= 40;
            if (_stall is { } stall && Mathf.Abs(Project(stall).X - point.X) < 22) rank -= 32;
            if (rank <= score) continue;
            score = rank;
            best = feet;
        }
        return best;
    }

    private bool CanJoinPostedGuide(TownDirections trip) =>
        FreeAtNotice && FollowTownRoad != null
        && _run is { HeroMode: true, Autoplay: false, Sleeping: false,
            Hero: { IsAlive: true, TravelTo: < 0, Army: < 0 } hero } run
        && !run.World.IsBusy(hero) && !run.World.IsWorkingMarketShift(hero)
        && trip.Mission == null && trip.News == null && trip.Sortie == null
        && (trip.Market ? trip.Watch == null && (LocalDelivery || WatchSpeaker == null && _watchTrail == null)
            : trip.Watch is { } watch && watch.Town == _region && watch.To == trip.To)
        && CanContinue(trip);

    private bool JoinPostedGuide(TownDirections trip)
    {
        if (!CanJoinPostedGuide(trip)) return false;
        bool trader = trip.Market && _streetTrip?.Watch != null && _vanguard != null;
        var scout = trip.Market ? _secondTrader ?? (_streetTrip is { Market: true } ? _vanguard : null)
            : _streetTrip?.Watch != null ? _vanguard : null;
        return WalkWithSquareGuide(trip, scout, trader);
    }

    private void JoinSquareGuide(bool trader = false)
    {
        if (!(trader ? CanJoinTrader : CanJoinSquareGuide)
            || (trader ? _tradeTrip : _streetTrip) is not { } trip
            || (trader ? _secondTrader : _vanguard) is not { } scout) return;
        if (CanContinue(trip) && WalkWithSquareGuide(trip, scout, trader)) return;
        _squareGuideTick = -1;
        DispatchChanged();
    }

    private bool WalkWithSquareGuide(TownDirections trip, PatrolWalk? scout, bool trader)
    {
        if (_run is not { } run || _plan == null || !CanReachGate(trip)
            || GateRoute() is not { Count: > 0 } route) return false;

        // The notice can be read before the first square update. Only in
        // that case find a new post. A stopped guide keeps their own feet.
        var feet = scout?.Feet ?? GuidePost(_hero, route, atBoard: true)
            ?? SidePost(_hero, _vanguard?.Feet ?? _hero, atBoard: true);
        if (feet is not { } start || !CompanyGround(start)) return false;

        // Rejoin the very same street after a stop, including partway round
        // a bend. Never cut diagonally through lots to catch up to the hero.
        Vector2I from = TileOf(start), gate = route[^1];
        var road = ClearRoute(from, gate);
        if (road.Count == 0 && from != gate) return false;
        if (start != TileCentre(from) && (road.Count == 0 ||
            (TileCentre(road[0]) - start) is { X: not 0, Y: not 0 })) road.Insert(0, from);
        var lane = new Vector2[road.Count + 1];
        lane[0] = start;
        float length = 0;
        for (int i = 0; i < road.Count; i++)
        {
            lane[i + 1] = TileCentre(road[i]);
            length += lane[i].DistanceTo(lane[i + 1]);
        }
        // Commit only once both paths to this exact gate are open.
        if (!WalkOutToRoad(trip, route)) return false;
        run.Time.Pause();
        if (trader)
        {
            _tradeTrip = trip;
            _secondTrader = new PatrolWalk(lane);
        }
        else
        {
            if (trip.Watch != null && _streetTrip is { Market: true } market && _vanguard != null)
            {
                _tradeTrip = market;
                _secondTrader = _vanguard;
                _traderFacing = _watchBearerFacing;
                _watchBearerFacing = null;
            }
            else if (trip.Market && _tradeTrip != null) ClearSecondTrader();
            _streetTrip = trip;
            _vanguard = new PatrolWalk(lane);
            if (scout == null) _watchSearch = TileOf(_hero);
        }
        _vanguardPace = Mathf.Clamp(length / Mathf.Max(1f, _streetDistances![^1] - Tile), .9f, 1.35f);
        return true;
    }

    private void DrawVanguard(TownSpatialView? view, Node2D? canvas, Color tint)
    {
        if (_vanguard is not { } guard || Building || guard.Feet.DistanceSquaredTo(_hero) < 13 * 13) return;
        bool walking = (OnSquareRoad && !FollowingTrader || _marketOrigin >= 0) && guard.Stride > 0;
        DrawWatchBearer(view, canvas, guard.Feet, walking ? guard.Heading :
            (_unloadingPack && _stall.HasValue ? _stall.Value : _hero) - guard.Feet,
            walking, guard.Travel, tint);
    }

    private bool TradeChoiceAt(Vector2 screen) => CanJoinTrader
        && (_tradeCall.HasPoint(screen) || !_squareCall.HasPoint(screen) && SquareTraderAt(screen));

    private bool WatchBearerAt(Vector2 screen)
    {
        if (!CanJoinSquareGuide) return false;
        if (_squareCall.HasPoint(screen)) return true;
        if (_hero.DistanceSquaredTo(_vanguard!.Feet) < 13 * 13) return false;
        if (StreetCaptionAt(screen)) return false;
        if (CameraView is { } view)
        {
            if (_bearerStart >= _bearerEnd) return false;
            int slot = view.StreetSpriteAt(screen, direct: true);
            return slot >= _bearerStart && slot < _bearerEnd && !view.HitsDelivery(screen);
        }
        Vector2 at = (screen - _world!.Position) / _zoom - _vanguard!.Feet;
        return FlatWatchBearerAt(at);
    }

    private void PaintSquareCall(Node2D canvas)
    {
        if (CanJoinTrader && _secondTrader is { } trader && _tradeTrip is { } market)
        {
            if (CanJoinSquareGuide && _vanguard is { } guard && _streetTrip is { } escort)
                PaintBothSquareCalls(canvas, guard.Feet, trader.Feet, _run!.RegionName(escort.To), _run.RegionName(market.To));
            else PaintTradeCall(canvas, trader.Feet, _run!.RegionName(market.To));
            return;
        }
        if (!CanJoinSquareGuide || _streetTrip is not { } trip || _hero.DistanceSquaredTo(_vanguard!.Feet) < 13 * 13) return;
        Vector2 feet = _vanguard.Feet;
        float height = IsMarketGuide ? 24f : WatchBearerHeight;
        Vector2 tip = (CameraView?.ProjectRoomSpeech(feet, height)
            ?? ToView(feet) - Vector2.Down * (height * _zoom)).Round();
        if (!new Rect2(6, 23, Width - 12, Height - 44).HasPoint(tip)) return;
        string road = _run!.RegionName(trip.To);
        string label = trip.Market
            ? Loc.IsEnglish ? $"To {road} market" : $"{road} 장터 동행"
            : Loc.IsEnglish ? $"Grain escort · {road}" : $"수레 호위 · {road} 방면";
        PaintCallAt(canvas, tip, label, false, squareCall: true);
    }
}
