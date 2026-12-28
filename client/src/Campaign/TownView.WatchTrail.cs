using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // The trace belongs to the road, not the person. Once the last sack
    // is down, letting the porters get back to work must not erase it.
    private sealed class WatchTrail(RallyReport report, Vector2[] route, int searcher)
    {
        internal readonly RallyReport Report = report;
        internal readonly Vector2[] Route = route;
        internal readonly int Searcher = searcher;
        internal readonly List<Vector2> Steps = new(route.Length);
        internal Vector2? Depot, Bay;
        internal bool Settled;
        internal bool Served;
        internal Vector2I[]? BeyondMarket;
        internal int DishStart = -1;
    }

    private WatchTrail? _watchTrail;
    private bool _trailCall;

    private void StartWatchTrail(RallyReport report, List<Vector2I> road, int first, int end)
    {
        // The market crew came through the gate. The search turns back
        // from inside the walls, so its tracks must point out of town.
        var route = new Vector2[report.Won ? end + 1 : first + 1];
        for (int i = 0; i < route.Length; i++)
            route[i] = TileCentre(road[report.Won ? i : first - i]);
        int searcher = !report.Won && (report.Local || report.Offer.Hero == _run!.HeroId) && WatchSpeaker is { } lead
            ? LanternBearerKey(lead) : -1;
        _watchTrail = new(report, route, searcher);
        _watchTrail.Served = _run!.World.WatchMealServed(report);
    }

    // An ordinary neighbour's Id is always -1. Keep the very same street
    // actor across the conversation, the tracks and the last step at the gate.
    private static int LanternBearerKey(Npc npc) => npc.Householder
        ? new SearchNeighbour(npc.Serial, npc.Look).Key : npc.Id;

    private int SearcherOnTrail(int to)
    {
        if (_watchTrail is not { Searcher: not -1 } trail || WatchSpeaker is not { } lead
            || _run is not { } run || trail.Report != WatchReport || trail.Report.Offer.To != to
            || run.World.RallyAt(_region) != trail.Report || run.World.Day - trail.Report.Offer.Day is < 0 or > 1
            || run.World.Ways[trail.Report.Offer.Way].Remains < CampaignWorld.SpentStock
            || trail.Searcher != LanternBearerKey(lead) || !_npcs.Contains(lead) || !CanCarrySearchLamp(lead)
            || lead.Id >= 0 && run.World.GrainWatchLeader(_region)?.Id != lead.Id) return -1;
        return trail.Searcher;
    }

    // Record only paving already crossed. On re-entry the saved destination
    // is authoritative, so rebuild the short connection on this town layout.
    private void TraceRiceWalk(Npc walker)
    {
        if (_watchTrail is not { Report.Won: true } trail) return;
        // The walk back out of the inn can replace an outbound leg before
        // the first outdoor frame. Never draw both paths over one another.
        if (trail.Steps.Count > trail.Route.Length)
            trail.Steps.RemoveRange(trail.Route.Length, trail.Steps.Count - trail.Route.Length);
        trail.DishStart = -1;
        var counter = TileOf(trail.Route[^1]);
        var start = TileOf(walker.Position);
        List<Vector2I>? extension;
        if (walker.Path.Count == 0 && _stall.HasValue)
        {
            // A loaded game remembers the stop, not every intermediate
            // stone. Use the customer's approach through open courtyards.
            var step = TileOf(_stallStep);
            extension = PathTo(step, start, streetsOnly: false, local: true);
            if (step != start && extension.Count == 0) extension = null;
            else if (step != counter) extension.Insert(0, step);
        }
        else extension = counter == start ? new List<Vector2I>() : FolkPath(counter, start);
        if (extension == null)
        {
            // A disconnected start must not leave marks through buildings.
            trail.BeyondMarket = null;
            return;
        }
        // During a live departure the walk to the inn was made with rice.
        // A restored stop has only the destination, so show the connection
        // to that door without suggesting a particular kitchen was visited.
        if (CarriesDishes(walker))
            trail.DishStart = trail.Route.Length - 1 + (walker.Path.Count == 0 ? 0 : extension.Count);
        extension.AddRange(walker.Path);
        trail.BeyondMarket = extension.ToArray();
    }

    private bool TraceResidentStop(Npc person)
    {
        // A live walker may have taken a longer way around a wall. Rejoin
        // on the last crossing of our stone, without doubling back to the inn.
        if (person == RiceWalker && _watchTrail?.BeyondMarket is { Length: > 0 } path
            && path[^1] == TileOf(person.Position))
        {
            int here = Array.LastIndexOf(path, TileOf(_hero));
            if (here >= 0 && here < path.Length - 1)
            {
                for (int i = here + 1; i < path.Length; i++)
                {
                    var feet = TileCentre(path[i]);
                    if (!IsLocalStep(path[i]) || HeroBlocked(feet))
                    {
                        _walkPath.Clear();
                        return TraceWalk(person.Position, _walkPath);
                    }
                    _walkPath.Add(feet);
                }
                _walkPath[^1] = person.Position;
                return true;
            }
        }
        return TraceWalk(person.Position, _walkPath);
    }

    private void UpdateWatchTrail()
    {
        if (_watchTrail is not { } trail || _run is not { Hero: { } hero } run) return;
        var report = trail.Report;
        if (_watchTick != run.World.Tick && (run.World.RallyAt(_region) != report
            || run.World.Day - report.Offer.Day is < 0 or > 1 || run.World.IsWorkingMarketShift(hero)
            || !report.Local && report.Won && report.Offer.Hero == hero.Id && UnloadedOn(run, hero) >= report.Offer.Day))
        {
            if (_joinedWatch) ClearWalk();
            DismissWatch();
            return;
        }
        if (_watchTick != run.World.Tick && !trail.Served && report.Local)
            trail.Served = run.World.WatchMealServed(report);
        if (trail.Settled && trail.BeyondMarket is { } route)
        {
            int start = trail.Route.Length;
            if (RiceWalker is { } walker)
            {
                int passedTiles = route.Length - walker.Path.Count;
                while (trail.Steps.Count - start < passedTiles)
                    trail.Steps.Add(TileCentre(route[trail.Steps.Count - start]));
            }
            else
            {
                trail.Steps.RemoveRange(start, trail.Steps.Count - start);
                trail.BeyondMarket = null;
                trail.DishStart = -1;
            }
        }
        if (WatchSpeaker is not { } lead)
        {
            _watchTick = run.World.Tick;
            return;
        }
        if (trail.Settled) return;
        int passed = Math.Max(0, trail.Route.Length - lead.Path.Count);
        while (trail.Steps.Count < passed) trail.Steps.Add(trail.Route[trail.Steps.Count]);
        if (lead.Path.Count > 0) return;
        trail.Settled = true;
        // With an unloaded cart, the team has already carried its sacks
        // off the shafts. Keep them in view, clear of the empty cart.
        trail.Depot = LocalDelivery && _watchCart is { Resting: true } parked
            ? WatchDepotSite(trail, spot => spot.DistanceTo(parked.Feet) >= 19f
                && spot.DistanceTo(parked.Guard.Position) >= 14f) ?? trail.Bay
            : trail.Bay ?? WatchDepotSite(trail);
        if (trail.Depot is not { } at) return;
        foreach (Npc npc in _watchParty) npc.FaceAlong(at - npc.Position);
        // Leave the customer's step open. Use the other side of the load
        // if the last bend would hide the worker behind the customer.
        if (!report.Won || _stall == null || _rice != null) return;
        var front = _spatial?.ReliefForeground ?? TownSpatialView.DefaultReliefForeground;
        float best = Separation(lead.Position);
        foreach (var (dx, dy) in Steps)
        {
            Vector2I side = TileOf(lead.Position) + new Vector2I(dx, dy);
            Vector2 place = TileCentre(side) + lead.Jitter;
            if (place.DistanceTo(_stallStep) is < 14 or > 26 || place.DistanceTo(at) is < 13 or > 30
                || _watchCart is { Resting: true } cart && (place.DistanceTo(cart.Feet) < 16 || place.DistanceTo(cart.Guard.Position) < 12)
                || !StallShoulder(side) || IsTownExit(side) || FindNearbyDoor(place) != null
                || _deliveryAt?.DistanceTo(place) < 13 || _npcs.Exists(n => n != lead && !n.Indoors && TileOf(n.Position) == side))
                continue;
            float score = Separation(place);
            if (score <= best) continue;
            best = score;
            lead.Path = [side];
        }

        float Separation(Vector2 pos) => Math.Min(Math.Abs((pos - _stallStep).Cross(front)),
            Math.Abs((pos - at).Cross(front)));
    }

    private Vector2? WatchDepotSite(WatchTrail trail, Func<Vector2, bool>? fits = null)
    {
        var anchor = trail.Route[^1];
        var centre = TileOf(anchor);
        Vector2? best = null;
        float score = float.NegativeInfinity;
        Vector2 front = _spatial?.ReliefForeground ?? TownSpatialView.DefaultReliefForeground;
        for (int y = -2; y <= 2; y++)
        for (int x = -2; x <= 2; x++)
        {
            var tile = centre + new Vector2I(x, y);
            if (x * x + y * y is 0 or > 5 || !StallShoulder(tile) || IsTownExit(tile)
                || IsWorkplaceDoor(tile)) continue;
            Vector2 spot = TileCentre(tile);
            if (_rice is { } share && (spot.DistanceTo(share.Place) < 14 || spot.DistanceTo(share.Stop) < 14)) continue;
            if (FindNearbyDoor(spot) != null || _board?.DistanceTo(spot) < Tile
                || _stall?.DistanceTo(spot) < Tile || _stallStep.DistanceTo(spot) < Tile
                || _deliveryAt?.DistanceTo(spot) < Tile || _deliveryStand == tile
                || trail.Route.Contains(spot) || _npcs.Exists(n => !n.Indoors && TileOf(n.Position) == tile))
                continue;
            var gap = spot - anchor;
            float rank = Math.Abs(gap.Cross(front)) - .88f * gap.Length() + .26f * gap.Dot(front)
                - (_street[Index(tile)] ? 5f : 0f);
            if (trail.Report is { Local: true, Won: true } && _stall is { } stall)
            {
                // The striped awning hides a load directly behind the stall.
                var counter = spot - stall;
                rank += .94f * gap.Dot(front);
                if (counter.Dot(front) < 12 && Mathf.Abs(counter.Cross(front)) < 24) rank -= 65;
            }
            if (rank <= score || fits != null && !fits(spot)) continue;
            score = rank;
            best = spot;
        }
        return best;
    }

    private bool HoldingLastSack => _rice is { Served: false, Time: < .25f };
    private bool HasWatchLoad(Npc npc)
    {
        int index = _watchParty.IndexOf(npc);
        if (index < 0 || WatchReport is not { } report) return false;
        if (!report.Won) return true;
        if (report.Local) return false;
        if (_watchCart != null && index > 0) return false;
        return index < report.Grain && (_watchTrail?.Depot == null
            || (npc == WatchSpeaker ? HoldingLastSack : npc.Path.Count > 0));
    }

    // A porter still rounding the corner cannot have laid down their sack.
    private int UnloadedSacks(WatchTrail trail)
    {
        int sacks = trail.Report.Grain - (_watchCart?.Remaining ?? 0);
        // Track the same portion from the rack to the table. The transfer
        // itself never debits the market. Only dinner makes the change last.
        if (trail.Report.Local && (trail.Served || _rice is { Served: true }
            || _hostTrip is { Rice: true, Returning: false } trip && CarriesRice(trip.Walker)))
            sacks--;
        foreach (Npc porter in _watchParty)
            if (HasWatchLoad(porter)) sacks--;
        return Math.Max(0, sacks);
    }

    private void StageWatchTrail(TownSpatialView view)
    {
        var trail = Building ? null : _watchTrail;
        bool grain = trail?.Report.Won == true;
        if (trail != null && _watchCart is { } cart)
            view.ShowWatchCart(cart.Feet, cart.Heading, cart.Aboard, cart.Roll);
        else view.ShowWatchCart(null, default, 0, 0);
        view.ShowWatchTrail(trail == null || _joinedWatch ? Array.Empty<Vector2>() : trail.Steps, grain, trail?.DishStart ?? -1);
        int sacks = grain ? UnloadedSacks(trail!) : 0;
        view.ShowWatchDepot(grain && sacks <= 0 ? null : trail?.Depot, grain,
            grain ? sacks : trail?.Report.Losses ?? 0);
    }

    private bool WatchTraceAvailable => _watchTrail != null && CanHearCall && !BesideOurCart
        && !HasDetour && _pausedContact == null && _marketReturn == null;

    private bool NearWatchTrace(out Vector2 tip)
    {
        tip = default;
        if (!WatchTraceAvailable || _watchTrail is not { } trail || trail.Steps.Count < 2) return false;
        // Prefer a person we can actually speak to. Past that bend the
        // same gesture picks up the trail, including after breaking off.
        if (!_heardCall && (!trail.Settled || trail.Report.Local) && WatchSpeaker is { } lead
            && _hero.DistanceSquaredTo(lead.Position) < 62 * 62
            && new Rect2(12, 45, Width - 24, Height - 61).HasPoint(ToView(lead.Position))) return false;
        if (RiceWalker is { } carrier && WithinMeetingGap(carrier)) return false;
        float nearest = 34 * 34;
        int next = -1;
        // The guest may retrace the kitchen lane. At equal distance point
        // along the most recent crossing, away from the kitchen.
        for (int i = trail.Steps.Count - 1; i >= 0; i--)
        {
            float d = trail.Steps[i].DistanceSquaredTo(_hero);
            if (d >= nearest) continue;
            next = i;
            nearest = d;
        }
        if (next == -1) return false;
        tip = trail.Steps[Math.Min(next + 2, trail.Steps.Count - 1)];
        return true;
    }

    private static Vector2 FlatDepotOrigin(Vector2 site, int i, int count) =>
        site - new Vector2(8, 12) + new Vector2((i - (count - 1) * .5f) * 5, i % 2 * 2);

    private bool HitsWatchSite(Vector2 point)
    {
        if (_watchTrail is not { Depot: { } site } trail) return false;
        if (SpatialActive) return _spatial!.HitsWatchDepot(point);
        bool grain = trail.Report.Won;
        int count = grain ? UnloadedSacks(trail) : 1;
        Vector2 world = ToWorld(point);
        Texture2D load = TownSpatialView.PorterTexture(grain, true);
        for (int i = 0; i < count; i++)
        {
            Vector2 pixel = world - FlatDepotOrigin(site, i, count);
            if (TownSpatialView.RallyInk(load, pixel)) return true;
        }
        return false;
    }

    private bool WatchTraceAt(Vector2 point)
    {
        if (_watchTrail is not { } trail) return false;
        // At the counter, the sacks and the cart still have their own
        // interactions. Only a print on the outgoing lane joins the walker.
        bool atCounter = AtFoodStall;
        if (atCounter)
        {
            if (trail.BeyondMarket == null || RiceWalker is not { } carrier || carrier != StallCompanion
                || !AcceptsWorldInput || HitsWatchSite(point) || HitsWatchCart(point)) return false;
        }
        else
        {
            if (!WatchTraceAvailable) return false;
            if (HitsWatchSite(point) || HitsWatchCart(point)) return true;
        }
        // VenueAtView includes a roof even through its cutaway. In a spatial
        // street, test actual occlusion at the print depth below instead.
        if (trail.Steps.Count < 2 || SignedDoorAt(point) != null || NpcAtView(point, direct: true) != null
            || HitsStall(point) || CanVisitLoad(point) || (!SpatialActive && VenueAtView(point) != null)
            || AtDetourMark(point))
            return false;
        var world = ToWorld(point);
        for (int i = atCounter ? trail.Route.Length : 1; i < trail.Steps.Count; i++)
        {
            var step = Geometry2D.GetClosestPointToSegment(world, trail.Steps[i - 1], trail.Steps[i]);
            if (step.DistanceSquaredTo(world) < 5.5f * 5.5f)
                return !SpatialActive || !_spatial!.BasketObscured(point, _spatial.BasketDepth(world));
        }
        return false;
    }

    private void FollowWatchTrace()
    {
        if (_watchTrail is not { } trail || _run is not { } run
            || run.World.RallyAt(_region) != trail.Report) return;
        if (AtFoodStall)
        {
            if (AcceptsWorldInput && trail.BeyondMarket != null && RiceWalker is { } guide && guide == StallCompanion)
                JoinStallCompanion(guide);
            return;
        }
        if (!WatchTraceAvailable) return;
        if (RiceWalker is { } carrier && trail.BeyondMarket != null)
        {
            // Following a trail is never consent to a conversation. Use
            // the same last shoulder as when the walker was still in sight.
            if (!WithinMeetingGap(carrier) || carrier.Path.Count != 0) TryFollowResident(carrier);
            return;
        }
        var report = trail.Report;
        var searcher = WatchSpeaker;
        bool walking = report.Won ? WalkWithPorters() :
            WalkOutToRoad(new TownDirections(_region, report.Offer.To, run.HeroId,
                searcher == null ? "" : searcher.Id >= 0 ? run.PersonName(searcher.Id) : FolkLabel(searcher), -1, null,
                Searcher: SearcherOnTrail(report.Offer.To)));
        if (!walking) { ReportGuideWalkFailure(); return; }
        _heardCall = true;
        _caller = null;
        _callBounds = _followBounds = default;
        JoinWatch();
        GameAudio.Play("select_001", -12f, 150);
    }

    private void DrawFlatWatchTrail(Node2D canvas)
    {
        if (_watchTrail is not { } trail || Building) return;
        bool grain = trail.Report.Won;
        if (!_joinedWatch)
        {
            var ink = grain ? new Color("#ffd56b") : new Color("#84edf4");
            int dishes = trail.DishStart;
            for (int i = 1; i < trail.Steps.Count; i++)
            {
                var start = trail.Steps[i - 1];
                var dir = start.DirectionTo(trail.Steps[i]);
                var mark = start.Lerp(trail.Steps[i], .5f) + dir.Orthogonal() * (i % 2 == 0 ? 2 : -2);
                if (dishes >= 0 && i > dishes)
                {
                    canvas.DrawLine(mark - dir * 3, mark - dir, new Color("#e34542"), 2);
                    canvas.DrawLine(mark, mark + dir * 2, new Color("#62c8ed"), 3);
                }
                else canvas.DrawLine(mark - dir * 2, mark + dir * 2, ink, 2);
            }
        }
        if (trail.Depot is not { } depot) return;
        int count = grain ? UnloadedSacks(trail) : 1;
        for (int i = 0; i < count; i++)
            canvas.DrawTexture(TownSpatialView.PorterTexture(grain, true), FlatDepotOrigin(depot, i, count));
    }
}
