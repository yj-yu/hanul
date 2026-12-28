using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // Use the people already in town. Only the walking animation lives in the view.
    private readonly List<Npc> _watchParty = new(3);
    private RallyReport? WatchReport { get; set; }
    private Npc? WatchSpeaker => _watchParty.Count == 0 ? null : _watchParty[0];
    private const float WatchRestSeconds = 24f;
    private float _watchPause, _watchRest;
    // A lone lantern waiting at the gate no longer takes the street
    // call away from a worker or a host elsewhere in town.
    private bool LocalDelivery => _watchTrail is { Report: { Local: true, Won: true } };
    private bool WatchHasPriority => WatchSpeaker != null && !LocalDelivery
        && (_watchRest <= WatchRestSeconds || _watchTrail is not { Searcher: not -1 });
    private int _watchTick;
    private int _watchExitTiles;
    private bool _watchRearFree;
    private float _watchSpacing, _watchStride;
    private int WatchSlot(int index) => index * 2 + (_watchRearFree && index > 0 ? 1 : 0);
    private bool _joinedWatch, _watchStopped;
    private bool InWatch(Npc npc) => _watchParty.Count != 0 && _watchParty.Contains(npc);
    // A cart delivered in our absence does not reserve the player's market job.
    private bool CarryGrain => WatchReport is { Won: true, Local: false };
    private Npc? MarketWatchPartner => CarryGrain && WatchSpeaker is { Id: >= 0, Path.Count: 0 } lead
        && lead.Position.DistanceTo(_stallStep) <= 26f ? lead : null;

    // A lunch and a followed worker have already claimed their street
    // actors. The bowl bearers are restored just after the watch assembles.
    private bool SearchDutyFree(Npc npc) =>
        !DueAtWork(npc) && npc != _innBreak?.Person && npc != TableGuest
        && !HasBasket(npc) && Collecting(npc) == null
        && (!npc.Householder || ReturningRound() is not { } round
            || round.First.Serial != npc.Serial && round.Second?.Serial != npc.Serial);

    private bool CanCarrySearchLamp(Npc npc) =>
        !npc.Indoors && !npc.Homeward && !npc.AtWork && !npc.PaidMarketShift
        && npc != RememberedWalker && npc != _searchShift?.Person && npc != _hostTrip?.Walker
        && npc.AfterWorkRoute == null && SearchDutyFree(npc);

    private void AssembleWatch(CampaignRun run)
    {
        if (_plan is null || !run.HeroMode || run.Autoplay || run.Hero is not { Army: < 0, TravelTo: < 0 } hero
            || run.World.IsWorkingMarketShift(hero)
            || run.World.RallyAt(_region) is not { } report || run.World.Day - report.Offer.Day is < 0 or > 1
            || !report.Won && (run.SearchWatchFinished(_region)
                || run.World.Ways[report.Offer.Way].Remains < CampaignWorld.SpentStock)
            || _marketDoor is not { } market || _sprites == null) return;
        // E now takes the guided road through the gate. Keep the player's own
        // convoy on that road, without diverting a journey to another venue.
        bool visitingTable = run.WalkToVenue == "tavern" && run.RecentHost(_region) is { Venue: "tavern" } visit
            && run.RecentRiceHandoff(_region)?.Receiver == visit.Person;
        if (run.WalkThroughGate == _region && (!report.Local && report.Offer.Hero != hero.Id
            || run.WalkToVenue is not (null or "market") && !visitingTable || run.ReturnToPost != null)) return;

        // A paid crew has already brought in this town's load for the day.
        // An earlier shift must never cancel a new day's cart or a missing-person search.
        if (!report.Local && report.Won && report.Offer.Hero == hero.Id
            && (run.MarketGrain(_region) != null || UnloadedOn(run, hero) >= report.Offer.Day)) return;

        // This is the same gate that a traveller uses when following a resident's directions.
        // Walk both groups on the same road, reversing it for the lantern search.
        var entry = TileOf(_hero);
        // If the player is one step outside, muster just inside the arch.
        // Reversing the approach from outside would walk through it twice.
        if (_roadGate is { } road && entry == road.Arch - road.Inward)
            entry = road.Arch + road.Inward;
        var counter = _stall.HasValue ? TileOf(_stallStep) : market;
        var street = ClearRoute(entry, counter);
        if (street.Count < 3) return;
        var gate = TownGates().FirstOrDefault(entry);
        var approach = ClearRoute(entry, gate);
        if (approach.Count > 5) return;
        approach.Reverse();
        int origin = approach.Count;
        List<Vector2I> route = [.. approach, entry, .. street];

        // A local captain checks the delivery in person. A lantern, however,
        // belongs to the same volunteer who offers to search outside the gate.
        var resident = report is { Local: true, Won: true }
            ? run.World.CharacterById(report.Offer.Hero) : run.World.GrainWatchLeader(_region);
        if (report.Local && report.Won && resident != null && !FreeToReceiveCart(run, resident.Id)) resident = null;
        Npc? lead = _npcs.Find(n => n.Id == resident?.Id);
        if (lead == null && resident != null && CanShowResident(resident) && HasVisitorSpace())
        {
            AddNamedResident(resident);
            lead = _npcs[^1];
        }
        if (lead != null && (!CanGiveLocalLead(lead) || !report.Won && !CanCarrySearchLamp(lead))) lead = null;
        // Do not pull a resident away from news, a named meeting, or a paid shift.
        var available = AvailableHands(report).ToList();
        lead ??= available.FirstOrDefault();
        if (lead == null) return;

        WatchReport = report;
        _watchTick = run.World.Tick;
        _watchRest = 0f;
        _watchPause = 6f;
        bool settled = report.Local || report.Offer.Day < run.World.Day || run.RecentRiceHandoff(_region) != null
            || run.ArrivedWatches.GetValueOrDefault(_region) == report;
        if (settled) _watchPause = 0;
        // Leave a stone for the player in the file. If their own followers
        // occupy the gate, put the second sack ahead instead of on their feet.
        _watchRearFree = report.Won && !settled && origin > 0 && !_npcs.Exists(n => n.Id >= 0 && n != lead
            && !n.Indoors && n.Position.DistanceTo(TileCentre(route[origin - 1])) < 15);
        int offset = !report.Won ? 1 : _watchRearFree ? 2 : 3;
        int first = Math.Min(origin + offset, route.Count - 2);
        int dir = report.Won ? 1 : -1;
        int end = report.Won ? route.Count - 2 : 0;
        var front = _spatialDetails == null ? Vector2.Down
            : TownSpatialView.ArrivalForeground(_plan, Tile, run.World.RegionData(_region).Terrain, _region);
        PutInLine(lead);
        bool wagon = report.Won && (report.Grain > 1 || report.Local) && report.Offer.Guards > report.Losses;
        // Leave the other townsfolk on their own routes when one of the
        // returning guards can take the cart all the way to the square.
        if (!wagon) AddPorters();
        StartWatchTrail(report, route, first, end);
        // A parked cart and a neighbour collecting grain are separate events.
        // Keep the load at the market while the recipient walks to the captain.
        PrepareRiceHandoff(lead, report, settled, wagon
            ? available.FirstOrDefault(n => n != lead && !HasBasket(n)) : null);
        if (!settled) lead.Position = TileCentre(route[first]) + lead.Jitter;
        PrepareWatchCart(lead, first, settled);
        if (report.Local) UpdateWatchTrail();

        if (wagon && !settled && _watchCart == null) AddPorters();

        void AddPorters()
        {
            foreach (Npc porter in available)
            {
                if (_watchParty.Count == 3 || report.Won && !settled && !_watchRearFree && _watchParty.Count == 2) break;
                if (porter != lead && porter != _rice?.Neighbour) PutInLine(porter);
            }
        }

        void PutInLine(Npc npc)
        {
            int gap = WatchSlot(_watchParty.Count) * dir;
            int at = (settled ? end : first) - gap;
            int to = end - gap;
            if ((uint)at >= (uint)route.Count || (uint)to >= (uint)route.Count) return;
            if (at == origin && npc != lead) return;
            // A harbour can face either way. Lean away from the player's
            // silhouette, but keep the feet inside the original paving stone.
            float across = (TileCentre(route[at]) - _hero).Cross(front);
            var shoulder = front.Orthogonal() * (across < 0f ? -6f : 6f);
            npc.Jitter = settled ? new Vector2(dir * 4, -2) : new Vector2(shoulder.X, Math.Min(3, shoulder.Y)).Round();
            npc.Position = TileCentre(route[at]) + npc.Jitter;
            npc.Path.Clear();
            for (int i = at; i != to;) { i += dir; npc.Path.Add(route[i]); }
            npc.FaceAlong(_hero - npc.Position);
            npc.Wait = 0;
            _watchParty.Add(npc);
        }
    }

    private List<Vector2I> ClearRoute(Vector2I from, Vector2I to)
    {
        var path = PathTo(from, to);
        return path.Count == 0 || path.Exists(tile => _blocked[Index(tile)])
            ? PathTo(from, to, streetsOnly: false) : path;
    }

    private bool FreeToReceiveCart(CampaignRun run, int id) =>
        run.World.CharacterById(id) is { IsAlive: true, Army: < 0 } captain && CanShowResident(captain)
        && !IsOurCompanion(captain) && !run.World.IsAsleep(captain) && !run.World.IsBusy(captain)
        && !run.World.IsWorkingMarketShift(captain) && run.World.MissionOf(id) == null;

    private void DismissWatch(bool keepTrace = false)
    {
        ReleaseRice();
        if (!keepTrace || !LocalDelivery) _watchCart = null;
        if (!keepTrace) _watchTrail = null;
        foreach (var npc in _watchParty)
        {
            if (!npc.PaidMarketShift)
            {
                npc.Path.Clear();
                npc.Jitter = Vector2.Zero;
            }
        }
        _watchParty.Clear();
        _joinedWatch = false;
        WatchReport = null;
    }

    private void UpdateWatch(float delta)
    {
        UpdateWatchTrail();
        if (_run is not { } run) return;
        if (WatchSpeaker is not { } lead || WatchReport is not { } report)
        {
            _watchTick = run.World.Tick;
            return;
        }
        _watchStopped = !AcceptsWorldInput || Building || InnOpen || TalkingToWatch(lead)
            || _chatNpc != null && (InWatch(_chatNpc) || _chatNpc == _rice?.Neighbour);
        StepWatchCart(lead, delta);
        if (_watchTick != run.World.Tick)
        {
            if (run.World.RallyAt(_region) != report || run.World.Day - report.Offer.Day > 1
                || !_npcs.Contains(lead) || lead.PaidMarketShift || lead.BringingNews
                || lead == _hearthNeighbour || lead == _streetMeeting?.Left || lead == _streetMeeting?.Right
                || !report.Won && !CanCarrySearchLamp(lead)
                || LocalDelivery && lead.Id < 0 && DueAtWork(lead)
                || lead.Id >= 0 && (report.Local && report.Won ? !FreeToReceiveCart(run, lead.Id)
                    : run.World.GrainWatchLeader(_region)?.Id != lead.Id))
            {
                // Expiry is handled in UpdateWatchTrail. When the captain goes
                // back on duty, the parked cart and its cargo stay at the stall.
                DismissWatch(keepTrace: LocalDelivery);
                return;
            }
        }

        StepRice(delta);
        _watchTick = run.World.Tick;
        if (_watchStopped) return;
        _watchStride = WatchStride(lead, delta);
        if (lead.Path.Count == 0)
        {
            if (_rice is { Served: false } || _watchCart is { Remaining: > 0 }) return;
            run.ArrivedWatches[_region] = report;
            if (!LocalDelivery && !_joinedWatch && !AtFoodStall && (_watchRest += delta) > WatchRestSeconds)
            {
                // Leave one light at the end of the search tracks. The
                // same volunteer can answer there until their next duty.
                if (_rice == null && _watchTrail is not { Searcher: not -1 }) DismissWatch(keepTrace: true);
                else if (_watchParty.Count > 1)
                {
                    for (int i = 1; i < _watchParty.Count; i++) _watchParty[i].Jitter = Vector2.Zero;
                    _watchParty.RemoveRange(1, _watchParty.Count - 1);
                }
            }
            return;
        }
        // Stop for a greeting near the gate. If nobody answers, get on with the work.
        if (lead.Position.DistanceTo(_hero) < 62f && (_watchPause -= delta) > 0f)
            _watchStopped = true;
    }

    private bool WalkWithWatch(Npc npc)
    {
        if (!InWatch(npc)) return false;
        if (!_watchStopped && npc.Path.Count > 0)
            WalkNpcRoute(npc, _watchStride);
        else if (npc == WatchSpeaker && _rice is { } share && npc.Path.Count == 0 && npc != _chatNpc)
        {
            // Follow the actual recipient, then turn back to the remaining
            // sacks. The neighbour stays available to talk at the counter.
            var target = share.Served && _watchCart is { Resting: false } cart
                ? cart.Guard.Position : share.Neighbour.Position;
            npc.FaceAlong(target - npc.Position);
        }
        else if (npc == WatchSpeaker && npc.Position.DistanceTo(_hero) < 65f)
            npc.FaceAlong(_hero - npc.Position);
        return true;
    }

    private void JoinWatch()
    {
        if (_walkPath.Count == 0 || _watchTrail is not { } trail) return;
        _watchPause = 0f;
        _joinedWatch = true;
        _watchExitTiles = -1;
        if (trail.Settled)
        {
            // A fresh shortest path can run down the other side of a wall.
            // Stay on the porters' street so stopping leaves a way to resume.
            WalkSettledTrail(trail);
            return;
        }
        if (WatchSpeaker is not { } lead || lead.Path.Count == 0) return;

        // Keep the original final action (shop / road sign), but follow the same
        // bends as the walkers, even where cutting across a yard would be shorter.
        Vector2 goal = _walkPath[^1];
        var from = TileOf(_hero);
        // Already beside the arch on the outer road. Keep the final step to
        // the sign instead of walking past it to catch the outbound leader.
        if (!trail.Report.Won && _roadGate is { } road && from == road.Arch - road.Inward
            && TileOf(goal) == road.Arch) return;
        // A search walks towards the gate. If we are already on its road,
        // let the lanterns fall in behind instead of doubling back through them.
        int passed = lead.Path.IndexOf(from);
        var beside = passed >= 0 ? from : TileOf(lead.Position - lead.Jitter);
        var entry = PathTo(from, beside, streetsOnly: false);
        if (from != beside && entry.Count == 0) return;
        var exit = PathTo(lead.Path[^1], TileOf(goal), streetsOnly: false);
        if (lead.Path[^1] != TileOf(goal) && exit.Count == 0) return;
        if (entry.Count > 0 && entry[^1] == lead.Path[0]) entry.RemoveAt(entry.Count - 1);
        if (entry.Count + lead.Path.Count - passed - 1 + exit.Count == 0) return;
        _walkPath.Clear();
        foreach (var p in entry) _walkPath.Add(TileCentre(p));
        for (int i = passed + 1; i < lead.Path.Count; i++) _walkPath.Add(TileCentre(lead.Path[i]));
        foreach (var p in exit) _walkPath.Add(TileCentre(p));
        _walkPath[^1] = goal;
        _watchExitTiles = exit.Count;
        _watchSpacing = passed >= 0 ? -Tile : 2 * Tile;
        // Resume behind a porter who has already passed us, not through them.
        if (passed < 0 && _watchParty.Count > 1)
        {
            float gap = WatchGap(lead);
            for (int i = 1; i < _watchParty.Count; i++)
            {
                float behind = WatchSlot(i) * Tile;
                if (gap >= behind) _watchSpacing = behind + Tile + 4;
                else { _watchSpacing = Math.Min(_watchSpacing, behind - Tile); break; }
            }
        }
        if (passed < 0 && _watchCart is { Distance: > 0 } cart && WatchGap(lead) > 3 * Tile
            && cart.Road.HasPassed(cart.Distance, _hero))
        {
            _watchSpacing = 5.5f * Tile;
            PassParkedCart(cart);
        }
        LightStreetWalk();
    }

    private void WalkSettledTrail(WatchTrail trail)
    {
        Vector2 goal = _walkPath[^1];
        var route = trail.Route;
        int nearest = 0;
        for (int i = 1; i < route.Length; i++)
            if (_hero.DistanceSquaredTo(route[i]) <= _hero.DistanceSquaredTo(route[nearest])) nearest = i;
        var from = TileOf(_hero);
        var join = TileOf(route[nearest]);
        var last = TileOf(route[^1]);
        var entry = PathTo(from, join, streetsOnly: false);
        var exit = PathTo(last, TileOf(goal), streetsOnly: false);
        if ((from != join && entry.Count == 0) || (last != TileOf(goal) && exit.Count == 0)
            || entry.Count + exit.Count + route.Length - nearest <= 1) return;
        _walkPath.Clear();
        foreach (var p in entry) _walkPath.Add(TileCentre(p));
        for (int i = nearest + 1; i < route.Length; i++) _walkPath.Add(route[i]);
        foreach (var p in exit) _walkPath.Add(TileCentre(p));
        _walkPath[^1] = goal;
        if (_watchCart is { } cart) PassParkedCart(cart);
        LightStreetWalk();
    }

    // The hero and walkers share cardinal paving until the last turn to
    // the counter. Compare progress on that road, not across a roof or bend.
    private float WatchGap(Npc npc)
    {
        return (_walkPath.Count - _watchExitTiles - npc.Path.Count) * Tile
            + _hero.DistanceTo(_walkPath[0]) - npc.Position.DistanceTo(TileCentre(npc.Path[0]) + npc.Jitter);
    }

    private bool SharingWatchRoad(Npc lead) => _joinedWatch && _watchExitTiles >= 0
        && _walkPath.Count > _watchExitTiles && lead.Path.Count > 0 && _watchTrail is { Settled: false };

    private float WatchPace(float speed)
    {
        if (WatchSpeaker is not { } lead || !SharingWatchRoad(lead)) return speed;
        return Math.Min(speed, Math.Clamp(41f + 2f * (WatchGap(lead) - _watchSpacing), 14f, 62f));
    }

    private float WatchStride(Npc lead, float delta)
    {
        if (!SharingWatchRoad(lead)) return 28f * delta;
        // Match WalkOnTownFloor's step and time scale. It can stop on a
        // corner mid-frame, so keep the whole party within a step of its place.
        float step = Math.Min(delta, .1f) * _run!.Time.LocalWalkMultiplier;
        float pace = 41f;
        if (lead.Path.Count > 1)
        {
            Vector2 turn = TileCentre(lead.Path[0]) + lead.Jitter - lead.Position;
            Vector2 onward = lead.Path[1] - lead.Path[0];
            if (Math.Abs(turn.Cross(onward)) > .1f) pace = 34f;
        }
        return Math.Clamp(_watchSpacing - WatchGap(lead), 12f * step, pace * step);
    }

    private bool HitsFlatWatchLoad(Vector2 screen)
    {
        foreach (var npc in _watchParty)
        {
            if (!HasWatchLoad(npc)) continue;
            bool lead = npc == WatchSpeaker;
            var size = TownSpatialView.PorterTexture(CarryGrain, lead).GetSize();
            var offset = TownSpatialView.PorterOffset(CarryGrain, lead);
            if (new Rect2(npc.Position + offset - size * .5f, size).HasPoint(ToWorld(screen))) return true;
        }
        return false;
    }

    private void DrawFlatLoad(Node2D canvas, Npc npc)
    {
        bool lead = npc == WatchSpeaker;
        var texture = TownSpatialView.PorterTexture(CarryGrain, lead);
        var offset = TownSpatialView.PorterOffset(CarryGrain, lead);
        canvas.DrawTexture(texture, (npc.Position + offset - texture.GetSize() * .5f).Round());
    }
}

public sealed partial class CampaignRun
{
    internal Dictionary<int, RallyReport> ArrivedWatches { get; } = new();
}
