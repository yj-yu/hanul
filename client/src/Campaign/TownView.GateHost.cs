using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // Borrow the resident already in the street. The escort belongs to this
    // crossing alone, so reopening the atlas never moves a person in the sim.
    private Npc? _gateHost;
    private Npc? _waitingWelcome;
    private Npc? SquareHost => _gateHost ?? _waitingWelcome;
    private PatrolWalk? _hostPath;
    private float _hostPause, _hostReturn;
    private int _hostTick;
    private static string SquareCaption => Loc.IsEnglish ? "E Stop    Town square" : "E 멈춤    마을 광장";

    private void BeginGateWalk(int id)
    {
        if (!_walkingToPlaza || _streetWalk == null || _streetDistances == null) return;
        _firstWalkCaption = _returningToLoad != null
            ? Loc.IsEnglish ? "E Stop    Market cart" : "E 멈춤    장터 수레"
            : SquareCaption;
        if (id < 0 || _walkPath.Count < 2 || _streetDistances[^1] < HostLead
            || _npcs.Find(n => n.Id == id) is not { } npc || !CanGiveLocalLead(npc))
        {
            if (_returningToLoad == null && _stall != null && _spatialDetails != null
                && _run is { WalkToContactId: null, ReturnToPost: null })
            {
                var lane = _streetWalk;
                Callable.From(() => FinishPlazaWalk(lane)).CallDeferred();
            }
            return;
        }

        _gateHost = npc;
        LeadToSquare(npc, MeetingPath());
    }

    private void LeadToSquare(Npc npc, PatrolWalk path)
    {
        path.Step(HostLead);
        _hostPath = path;
        _hostTick = _run!.World.Tick;
        _hostPause = 12;
        _hostReturn = 0;
        _hostErrand = npc.Path.Count > 0 ? npc.Path[^1] : TileOf(npc.Position);
        npc.Path.Clear();
        npc.Position = path.Feet;
        npc.FaceAlong(_hero - npc.Position);
    }

    // Save a destination only after the lens has picked the two standing
    // places. A normal click, a stopped walk and a departing host have none.
    private SavedSquareWalk? CaptureSquareWalk()
    {
        if (Inside || !_walkingToPlaza || _firstWalkCaption == null || _gateCrossing != null
            || _pendingDoor != null || _pendingNpc != null || _returningToLoad != null
            || _gateHost is not { Id: >= 0 } host || _hostPath == null || !CanGiveLocalLead(host)
            || _streetWalk == null || _hostPath.Points.Length != _streetWalk.Length + 1
            || StreetProgress() < 0f || _walkPath[^1] != _streetWalk[^1]) return null;
        var stop = TileOf(_streetWalk[^1]);
        var foot = _hostPath.Points[^1] * 16f;
        return new(host.Id, stop.X, stop.Y, Mathf.RoundToInt(foot.X), Mathf.RoundToInt(foot.Y));
    }

    // Rebuild the remaining street only. Never re-enter the gate, summon a
    // different resident, start a job or move the traveller to catch up.
    private void ResumeSquareWalk(SavedSquareWalk saved)
    {
        if (_plan is not { } plan || !CanOpenTownGuide || _hostTrip != null || _gateHost != null
            || _walkPath.Count != 0 || _pausedContact != null || _returningToLoad != null
            || _showingCart || _checkingShelf || WatchHasPriority
            || _npcs.Find(n => n.Id == saved.Host) is not { } host || !CanGiveLocalLead(host) || BusyAtStop(host)
            || !plan.InBounds(saved.X, saved.Y)) return;
        var from = TileOf(_hero);
        var to = new Vector2I(saved.X, saved.Y);
        Vector2 stop = TileCentre(to);
        Vector2 meet = new Vector2(saved.MeetX16, saved.MeetY16) / 16f;
        if (_blocked[Index(to)] || IsTownExit(to) || !StallShoulder(TileOf(meet))
            || !OpenHostLane(stop, meet, stayInside: true) || !Free(stop) || !Free(meet)) return;

        // Local paths admit a walkable arch, never an exit at the map edge.
        var route = PathTo(from, to, local: true);
        if (from != to && route.Count == 0) route = PathTo(from, to, streetsOnly: false, local: true);
        if (from != to && route.Count == 0) return;
        // The saved feet can be inside the next tile but short of its turn.
        // Round that corner before proceeding, without retracing a straight.
        var centre = TileCentre(from);
        if (from == to || _hero.DistanceSquaredTo(centre) > 4f
            && (_hero - centre).Dot(TileCentre(route[0]) - centre) <= 0f)
            _walkPath.Add(centre);
        foreach (var tile in route) _walkPath.Add(TileCentre(tile));
        if (_watchCart is { Resting: true } parked) PassParkedCart(parked);
        _walkingToPlaza = true;
        LightStreetWalk();
        _firstWalkCaption = SquareCaption;
        _gateHost = host;
        LeadToSquare(host, new PatrolWalk([.. _streetWalk!, meet]));
        if (_loadedStreetTurn == 0) _manualFocus = false;

        bool Free(Vector2 feet) => FindNearbyDoor(feet) == null
            && !_npcs.Exists(n => n != host && !n.Indoors && n.Position.DistanceSquaredTo(feet) < 12 * 12);
    }

    // The harbour may face a different way from the previous street. Start
    // on the common path, then choose the turn once PresentArrival has set
    // this town's lens. A stop or a new destination cancels that choice.
    private PatrolWalk MeetingPath(PatrolWalk? approach = null)
    {
        var lane = _streetWalk!;
        if (approach == null && _arrivalPending && _spatialDetails != null)
        {
            var walk = new PatrolWalk(lane);
            Callable.From(() =>
            {
                if (_hostPath == walk && _streetWalk == lane && _firstWalkCaption != null)
                    _hostPath = MeetingPath(walk);
            }).CallDeferred();
            return walk;
        }

        // Leave up to two pixels for WalkStep's arrival tolerance inside
        // the 22px invitation. The bundle hangs 14px towards the traveller.
        const float reach = 20f;
        var lens = SpatialActive ? _spatial : null;
        float passed = approach?.Travel ?? 0f;
        int stop = lane.Length - 2;
        Vector2 meet = lane[^1];
        float best = float.NegativeInfinity;
        bool bestClear = false;
        for (int i = lane.Length - 1; i >= Math.Max(2, lane.Length - 4); i--)
        {
            var at = lane[i];
            if (_streetDistances![i] < passed || !Free(at)) continue;
            // Project at the focus where the pair will stop. At gate entry
            // the actual square can still be far across the perspective view.
            Vector2? counter = lens != null && _stall is { } stand
                ? lens.FieldDirection(stand - at) / lens.ActorZoom : null;
            for (int k = 0; k < 16; k++)
            {
                var offset = Vector2.FromAngle(k * (Mathf.Tau / 16)) * reach;
                var guest = at + offset;
                if (!StallShoulder(TileOf(guest)) || !Free(guest) || !OpenHostLane(at, guest, stayInside: true)) continue;
                var gap = lens == null ? offset : lens.FieldDirection(offset) / lens.ActorZoom;
                // Prefer level faces and the forward shoulder. Keep the
                // outside lantern and the bundle clear of the awning.
                float score = 2f * Math.Abs(gap.X) - Math.Abs(gap.Y) - 4f * (lane.Length - 1 - i)
                    - Math.Max(0, offset.Dot(at.DirectionTo(lane[i - 1])));
                if (_stall is { } cart)
                    score += Math.Min(38, Math.Min(guest.DistanceTo(cart), at.DistanceTo(cart)));
                // Keep a clear meeting within the square's two-step work
                // invitation. In a tight lane retain the usual best shoulder.
                bool clear = counter is { } stall && i >= lane.Length - 3 && ClearOfAwning(stall, gap);
                if (clear == bestClear ? score <= best : !clear) continue;
                (bestClear, best, stop, meet) = (clear, score, i, guest);
            }
        }

        // In a single-file alley keep the last two existing stones.
        int trim = lane.Length - stop - 1;
        _walkPath.RemoveRange(_walkPath.Count - trim, trim);
        SetStreetWalk(lane[..(stop + 1)]);
        var path = new PatrolWalk([.. _streetWalk!, meet]);
        path.Step(passed);
        return path;

        bool Free(Vector2 feet) => !IsTownExit(TileOf(feet)) && FindNearbyDoor(feet) == null
            && _board?.DistanceTo(feet) is not < 16 && _deliveryAt?.DistanceTo(feet) is not < 16
            && (_stall == null || feet.DistanceTo(_stallStep) >= 12f)
            && !_npcs.Exists(n => n != _gateHost && !n.Indoors && n.Position.DistanceSquaredTo(feet) < 12 * 12);
    }

    // A lone arrival can come to rest directly behind the awning. Try the
    // continuation of the same street, then its approach and open shoulders.
    // Only the original gate walk can change, after its lens is ready.
    private void FinishPlazaWalk(Vector2[] lane)
    {
        if (_streetWalk != lane || _firstWalkCaption == null || lane.Length < 3 || !SpatialActive
            || _stall is not { } stand || _plan is not { } plan) return;
        var square = lane[^1];
        if (TileOf(square) != new Vector2I(plan.CenterX, plan.CenterY) || Clear(square)) return;

        var ahead = square - lane[^2];
        if (Continue(ahead)) return;
        for (int trim = 1; trim <= 2 && trim < _walkPath.Count; trim++)
        {
            if (!Open(lane[^(trim + 1)])) continue;
            _walkPath.RemoveRange(_walkPath.Count - trim, trim);
            SetStreetWalk(lane[..^trim]);
            return;
        }
        if (!Continue(ahead.Orthogonal())) Continue(-ahead.Orthogonal());

        bool Clear(Vector2 at) => ClearOfAwning(_spatial!.FieldDirection(stand - at) / _spatial.ActorZoom);
        bool Open(Vector2 at) => Clear(at) && ClearPost(at) && FindNearbyDoor(at) == null
            && _deliveryAt?.DistanceTo(at) is not < 16 && _tideStaff?.Approach.DistanceTo(at) is not < 15
            && at != _stallStep && ClearOfResidents(at);

        bool Continue(Vector2 step)
        {
            for (int count = 1; count <= 2; count++)
            {
                Vector2 feet = square + step * count;
                var tile = TileOf(feet);
                if (!plan.InBounds(tile.X, tile.Y) || !_street[Index(tile)] || !OpenHostLane(square, feet, stayInside: true)) break;
                if (!Open(feet)) continue;
                if (count == 2) _walkPath.Add(square + step);
                _walkPath.Add(feet);
                LightStreetWalk();
                return true;
            }
            return false;
        }
    }

    private static bool ClearOfAwning(Vector2 stall, Vector2? guest = null)
    {
        // The 34px canopy rises 23px above the paving and projects forward
        // from its back posts. Leave the outside hand free for the lantern.
        var canopy = new Rect2(stall - new Vector2(19, 28), new Vector2(38, 37));
        return !canopy.Intersects(new Rect2(-7, -19, 14, 24)) && (guest is not { } host
            || Math.Abs(host.X) >= 14f && !canopy.Intersects(new Rect2(host - new Vector2(14, 20), new Vector2(28, 23))));
    }

    private bool OpenHostLane(Vector2 start, Vector2 end, bool stayInside = false)
    {
        int steps = Mathf.CeilToInt(start.DistanceTo(end) / 3f);
        for (int i = 1; i <= steps; i++)
        {
            var p = start.Lerp(end, (float)i / steps);
            var tile = TileOf(p);
            if (!_plan!.InBounds(tile.X, tile.Y) || HeroBlocked(p) || stayInside && IsTownExit(tile)) return false;
        }
        return true;
    }

    // A completed walk is a meeting place even if we never open a dialogue.
    // An interrupted escort has not got there yet. Later, StartHostTrip
    // replaces this stop with the resident's actual errand, if any.
    private void RememberWelcome()
    {
        if (!_walkingToPlaza || _firstWalkCaption == null || _gateHost is not { Id: >= 0 } npc
            || _run is not { } run || run.RecentHost(_region) != null || !CanGiveLocalLead(npc)
            || npc.Position.DistanceSquaredTo(_hero) > 24 * 24 || !OpenHostLane(_hero, npc.Position, true)) return;
        var stop = TileOf(npc.Position);
        if (!StallShoulder(stop) || IsTownExit(stop) || !ClearPost(TileCentre(stop))) return;
        run.LastHostStop = new(run.HeroId, npc.Id, _region, run.World.Day, _signature, stop.X, stop.Y, null);
    }

    private void ReleaseHost()
    {
        _gateHost = null;
        _hostPath = null;
        _hostErrand = null;
    }

    // A street save remembers the guide's stop, not their escort or dialogue.
    // A stop with no public venue can also be a trip home. Recognise only
    // neighbours already waiting on an open stretch of the original square.
    private void RecogniseSquareHost()
    {
        if (_plan is not { } plan || _gateHost != null || _pausedContact != null || _walkPath.Count != 0
            || _hostTrip is not { Walker: var npc, Venue: null, Path.Count: 0, Rice: false, Returning: false } trip
            || npc.Id < 0 || npc.Path != trip.Path || npc.Wait <= 0f || npc.Talked != 0
            || _showingCart || _checkingShelf || BusyAtStop(npc) || !CanGiveLocalLead(npc)
            || !WithinMeetingGap(npc) || FindNearbyDoor(_hero) != null || FindNearbyDoor(npc.Position) != null)
            return;
        // MeetingPath may finish up to three stones before the centre.
        var here = TileOf(_hero);
        // WalkStep accepts the last stone within 2px. Allow one extra
        // sixteenth for the save grid, but not a passing manual walk.
        if (Math.Abs(here.X - plan.CenterX) + Math.Abs(here.Y - plan.CenterY) > 3
            || _hero.DistanceTo(TileCentre(here)) > 2f + 1f / 16f
            || !_street[Index(here)] || IsTownExit(here)
            || _homeDoor is { } home && Doorsteps(home).Contains(TileOf(npc.Position)))
            return;
        _waitingWelcome = npc;
        npc.FaceAlong(_hero - npc.Position);
        // RestoreLocalFeet centres the view with ZoomTo. That is not a wheel
        // gesture. Keep a saved bearing, and let StreetFocus own the lens.
        if (_loadedStreetTurn == 0) _manualFocus = false;
    }

    private void CheckGateHost()
    {
        CheckHostTrip();
        if (_waitingWelcome is { } guest && (guest != _hostTrip?.Walker || guest.Path.Count != 0
            || _run is not { LastHostStop: { Venue: null } stop } run
            || stop.Day != run.World.Day || stop.Region != _region || stop.Person != guest.Id
            || stop.Layout != _signature || TileOf(guest.Position) != new Vector2I(stop.X, stop.Y)
            || guest.Wait <= 0f || guest.Talked != 0 || Building || _moving || _walkPath.Count != 0
            || _showingCart || _checkingShelf || BusyAtStop(guest) || !WithinMeetingGap(guest)))
            _waitingWelcome = null;
        if (_gateHost is not { } npc) return;
        if (_run!.World.Tick != _hostTick)
        {
            _hostTick = _run.World.Tick;
            if (!CanGiveLocalLead(npc) || _run.World.CharacterById(npc.Id) is not { Follows: < 0 } host
                || _run.World.IsOfficer(host) || _run.World.MissionOf(npc.Id) != null) ReleaseHost();
        }
        if (npc.Indoors || npc.PaidMarketShift || Building || InWatch(npc)) ReleaseHost();
        else if (_gateHost == npc && ((_walkPath.Count > 0 && _firstWalkCaption == null && _pendingNpc != npc)
            || npc.Position.DistanceSquaredTo(_hero) > 80 * 80)) FinishWelcome(npc);
    }

    // When the player asks to stop, the host doubles back along the
    // last bend. A directional key or a click always takes precedence.
    private void StopGateWalk()
    {
        float passed = StreetProgress();
        if (_gateHost != null && _hostPath != null && passed >= 0)
            _hostReturn = Mathf.Max(0, _hostPath.Travel - passed - 18);
        PauseVenueWalk();
    }

    private void LeadGateWalk(Npc npc, float delta)
    {
        var path = _hostPath!;
        float passed = StreetProgress();
        float step = 0;
        if (_firstWalkCaption != null && passed >= 0)
        {
            // Stay ahead by distance along the street at any clock speed.
            step = Mathf.Max(0, passed + HostLead - path.Travel);
        }
        else if (_pendingNpc != npc && CanOpenTownGuide && AcceptsWorldInput)
        {
            // Some conversations, including the flat view, have no cutaway.
            if (npc == _afterMeeting && PartAtSquare(npc)) return;
            if (_moving) _hostReturn = 0;
            step = -Mathf.Min(_hostReturn, HeroSpeed * Mathf.Min(delta, .1f));
            _hostReturn += step;
            if ((_hostPause -= delta) <= 0) { FinishWelcome(npc); return; }
        }

        path.Step(step);
        if (path.Stride > 0)
        {
            npc.Position = path.Feet;
            npc.Moving = true;
            npc.Walked = path.Travel;
            npc.FaceAlong(path.Heading);
        }
        else npc.FaceAlong(_hero - npc.Position);
    }

    private bool MeetGateHost(Vector2 local)
    {
        if (_gateHost is not { } npc || NpcAtView(local) != npc || !CanGiveLocalLead(npc)) return false;
        ClearWalk();
        if (_hero.DistanceSquaredTo(npc.Position) < 22 * 22 && OpenHostLane(_hero, npc.Position))
        {
            InteractOnStreet(npc);
            _lastVisitor = npc;
            return true;
        }
        _pendingNpc = npc;
        WalkTo(MeetingPoint(npc.Position, null));
        LightResidentWalk();
        return true;
    }
}
