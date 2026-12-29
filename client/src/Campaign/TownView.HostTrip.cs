using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private const float RicePickupSeconds = 2.4f;

    // Follow the actual resident's route. Replacing that route (a shift,
    // a watch, a new appointment) also ends the invitation and the luggage.
    private sealed record HostTrip(Npc Walker, List<Vector2I> Path, bool Packed, string? Venue,
        bool Rice = false, bool Returning = false)
    {
        // Only a live handoff has a measure to lift at the market.
        public Vector2? PickupFeet { get; init; }
        public float PickupLeft { get; set; } = RicePickupSeconds;
        public float MealLeft { get; set; }
        public float RetryAt { get; set; }
        public (List<Vector2I> Path, string? Venue)? NextStop { get; set; }
        public bool MeetingAtSquare { get; set; }
        public bool SayingGoodbye { get; set; }
    }
    private HostTrip? _trip;
    private HostTrip? _hostTrip
    {
        get => _trip;
        set
        {
            if (_trip != null) _trip.Walker.Dining = false;
            ResetBowlLine(keepDelivered: true);
            _riceRestRoute = null;
            _trip = value;
        }
    }
    private Npc? _afterMeeting;

    private bool CarriesRice(Npc npc) => _hostTrip is { Rice: true } trip && npc == trip.Walker
        && npc.Path == trip.Path && !npc.Indoors && !npc.PaidMarketShift && !SharedTableToday(npc);

    private Npc? RiceWalker => _hostTrip is { Rice: true, Walker: var npc } && CarriesTablewareOrRice(npc) ? npc : null;

    private void GreetHost(Npc npc)
    {
        if (npc == _gateHost) _hostPause = 1.4f;
        // A distant right click opens actions without a street encounter.
        if (npc.Id < 0 || npc.Position.DistanceTo(_hero) > ChatReach || !OpenHostLane(_hero, npc.Position)) return;
        if (_rice is { } share && share.Neighbour == npc) share.Greeted = true;
        else if (_hostTrip == null && _rice == null && !WatchHasPriority) _afterMeeting = npc;
        else if (npc == _waitingWelcome && _hostTrip is { } stop && stop.Walker == npc
            && _rice == null && !WatchHasPriority) stop.MeetingAtSquare = true;
    }

    private bool CarriesRoadBundle(Npc npc) => _hostTrip is { Packed: true } trip && trip.Walker == npc
        && trip.Path == npc.Path && !npc.Indoors && !npc.PaidMarketShift;

    // Choose the real route once, when the two people part. The farewell
    // belongs to the start of that walk: leaving or saving during it must
    // not undo the resident's choice or run an errand a second time.
    private bool PartAtSquare(Npc npc)
    {
        // A loaded square has a resting trip instead of a gate escort.
        // Consume only the meeting opened on that trip, never a replacement.
        if (_hostTrip is { } stop)
        {
            if (!stop.MeetingAtSquare || stop.Walker != npc) return false;
            stop.MeetingAtSquare = false;
            if (_gateHost != null || stop is not { Venue: null, Path.Count: 0, Rice: false, Returning: false, NextStop: null }
                || stop.Path != npc.Path || _showingCart || _checkingShelf || _pausedContact != null
                || _pendingNpc != null || _walkPath.Count != 0 || !WithinMeetingGap(npc)) return false;
        }
        else if (npc != _gateHost || npc != _afterMeeting) return false;
        if (!Active || Inside || Building
            || _walkingToPlaza || _firstWalkCaption != null || _rice != null
            || WatchHasPriority || BusyAtStop(npc) || !CanGiveLocalLead(npc)
            || _run is not { } run || ResidentForStop(run.World, npc.Id) == null
            || run.RecentHost(_region) is not { Venue: null } welcome
            || welcome.Person != npc.Id || welcome.Day != run.World.Day || welcome.Layout != _signature
            || TileOf(npc.Position) != new Vector2I(welcome.X, welcome.Y)
            || npc.Position.DistanceSquaredTo(_hero) > ChatReach * ChatReach || !OpenHostLane(_hero, npc.Position))
            return false;

        float farewell = Mathf.Max(0f, _hostPause);
        if (_hostTrip != null)
        {
            _waitingWelcome = null;
            _hostTrip = null;
            _afterMeeting = npc;
            farewell = 1.4f;
        }
        FinishWelcome(npc);
        // Even if all the doors are occupied, don't cut their goodbye short.
        if (_hostTrip is { } departure && departure.Walker == npc)
        {
            npc.Wait += farewell;
            departure.SayingGoodbye = true;
        }
        else npc.Wait = Mathf.Max(npc.Wait, farewell);
        npc.FaceAlong(_hero - npc.Position);
        return true;
    }

    private void FinishWelcome(Npc npc)
    {
        var goal = HostDestination(npc);
        var from = TileOf(npc.Position);
        var route = goal is { } stop ? FolkPath(from, stop) : null;
        if (route == null && goal != null && _hostErrand is { } errand && errand != goal
            && StallShoulder(errand) && !IsTownExit(errand) && FindNearbyDoor(TileCentre(errand)) == null)
        {
            route = FolkPath(from, errand);
            _hostVenue = null;
        }
        bool wandering = goal == _hostErrand && _hostVenue == null;
        ReleaseHost();
        // A personal appointment comes first. If all we have is a random
        // pre-welcome wander, give the resident a reason to cross the square.
        if (_afterMeeting == npc)
        {
            _afterMeeting = null;
            if ((route == null || wandering)
                && TryLeaveMeeting(npc, rice: false)) return;
        }
        if (route == null || !CanGiveLocalLead(npc) || npc == _unloader) return;
        // The conversation may have ended off-centre beside a wall.
        if (!OpenHostLane(npc.Position, TileCentre(route[0]), true)) route.Insert(0, from);
        StartHostTrip(npc, route, _hostVenue, rice: false);
    }

    private bool TryLeaveMeeting(Npc npc, bool rice)
    {
        if (_hostTrip != null && (!rice || _hostTrip.Path.Count != 0)
            || _gateHost != null || _run == null
            || ResidentStop(npc, rice) is not { } next) return false;
        Vector2? pickup = rice && _rice?.Neighbour == npc && _riceLanding is { } landing
            && landing.Share == _rice && landing.At == npc.Position ? landing.Feet : null;
        if (rice) ReleaseRice();
        StartHostTrip(npc, next.Path, next.Venue, rice, pickupFeet: pickup);
        return true;
    }

    private void StartHostTrip(Npc npc, List<Vector2I> route, string? venue, bool rice, bool returning = false,
        Vector2? pickupFeet = null)
    {
        var run = _run!;
        _hostTick = run.World.Tick;
        npc.Path = route;
        npc.Jitter = Vector2.Zero;
        npc.Wait = IsTownExit(TileOf(npc.Position)) ? 0f : rice || returning ? RicePickupSeconds : 1.25f;
        npc.FaceAlong(TileCentre(route[0]) - npc.Position);
        _hostTrip = new(npc, route, !returning && !rice && run.ArrivedTogether(npc.Id, _region), venue, rice, returning)
            { PickupFeet = pickupFeet };
        run.LastHostStop = new(run.HeroId, Math.Max(-1, npc.Id), _region, run.World.Day, _signature, route[^1].X, route[^1].Y, venue);
        if (rice) TraceRiceWalk(npc);
    }

    private void CheckHostTrip()
    {
        // The flat street can close a menu without a camera cutaway.
        if (_hostTrip is { MeetingAtSquare: true } meeting && !Chatting && _streetSpeaker == null && AcceptsWorldInput)
            PartAtSquare(meeting.Walker);
        if (_afterMeeting is { } guest && _gateHost == null && !Chatting && AcceptsWorldInput && !Inside)
        {
            _afterMeeting = null;
            if (!Building && _rice == null && !WatchHasPriority && _pendingNpc != guest)
                TryLeaveMeeting(guest, rice: false);
        }
        if (_hostTrip is not { Walker: var npc } trip) return;
        if (npc.Path != trip.Path || !OnOrdinaryRoute(npc) || npc.PaidMarketShift || npc.Indoors && !npc.Dining
            || npc == _unloader || !_npcs.Contains(npc))
        {
            _hostTrip = null;
            return;
        }
        if (trip.SayingGoodbye && (npc.Wait <= 0f || npc == _chatNpc || npc == _streetSpeaker))
            trip.SayingGoodbye = false;
        // Speaking can replace Wait with 999 seconds and then a short
        // farewell. It must never lower the measure back onto the street.
        if (trip.PickupFeet.HasValue && trip.PickupLeft > 0f)
            trip.PickupLeft = Mathf.Min(trip.PickupLeft, npc.Wait);
        if (_run!.World.Tick == _hostTick) return;
        _hostTick = _run.World.Tick;
        if (npc.Id < 0)
        {
            if (trip.Rice && (npc.Dining || CanWaitForVisitor(npc)) && FreeForLocalLead(npc)
                && _run.RecentHost(_region) is { Person: -1 } stop && stop.Venue == trip.Venue
                && _run.RecentRiceHandoff(_region) is { Receiver: -1 } receipt && receipt.Day == _run.World.Day) return;
        }
        else if ((!npc.Dining && !trip.Returning || SharedTableToday(npc))
            && (!trip.Rice || _run.RecentRiceHandoff(_region) is { } grain
                && grain.Receiver == npc.Id && grain.Day == _run.World.Day
                && _run.RecentHost(_region)?.Person == npc.Id)
            && FreeForLocalLead(npc) && _run.World.CharacterById(npc.Id) is { Follows: < 0 } host
            && !_run.World.IsOfficer(host) && _run.World.MissionOf(npc.Id) == null) return;
        npc.Path.Clear();
        npc.Wait = 0;
        _hostTrip = null;
    }

    private void RestAfterWalk(Npc npc)
    {
        npc.Wait = 18f;
        if (_errandWalk?.Leader == npc) npc.FaceAlong(_hero - npc.Position);
        else if (_hostTrip?.Venue is { } venue)
            foreach (var place in _workplaces)
                if (place.Venue == venue && TileCentre(place.Door).DistanceTo(npc.Position) <= Tile * 1.5f)
                {
                    npc.FaceAlong(TileCentre(place.Door) - npc.Position);
                    break;
                }
    }

    private void ResumeHostTrip(SavedHostStop visit, bool reentering)
    {
        var stop = new Vector2I(visit.X, visit.Y);
        if (visit.Layout != _signature || _run is not { } run
            || !StallShoulder(stop) || IsTownExit(stop)) return;
        Npc? npc;
        Placed? home = null;
        if (visit.Person == -1)
        {
            // The id is a role, never a lookup key for a random townsfolk.
            if (visit.Day != run.World.Day || _rice?.Neighbour is not { } porter
                || !IsRicePorter(porter) || !CanWaitForVisitor(porter) || HasBasket(porter)) return;
            npc = porter;
        }
        else
        {
            if (run.World.CharacterById(visit.Person) is not { } person
                || run.World.IsOfficer(person) || run.World.MissionOf(visit.Person) != null) return;
            npc = _npcs.Find(n => n.Id == visit.Person);
            if (visit.Venue == null) home = FamilyDoor(person);
        }
        if (npc == null || !CanGiveLocalLead(npc) || npc == _unloader || !OnOrdinaryRoute(npc)) return;
        var feet = TileCentre(stop);
        if (!ClearPost(feet) || _hero.DistanceTo(feet) < 12f
            || _npcs.Exists(n => n != npc && !n.Indoors && n.Position.DistanceTo(feet) < 12f)) return;
        // Earlier saves can name the same person twice: a pre-battle
        // street stop, then the handoff. Only restore rice at a doorstep.
        bool rice = (_watchTrail is { Report.Won: true } || run.World.RallyAt(_region) is { Local: true, Won: true })
            && run.RecentRiceHandoff(_region) is { } receipt
            && receipt.Receiver == visit.Person && receipt.Day == visit.Day && visit.Day == run.World.Day
            && _townDoors.Any(place => (visit.Venue != null ? place.Venue == visit.Venue : place == home)
                && Doorsteps(place).Contains(stop));
        if (_rice?.Neighbour == npc)
        {
            if (!rice || !_rice.Served) return;
            ReleaseRice();
        }
        npc.Position = feet;
        npc.Path.Clear();
        npc.Jitter = Vector2.Zero;
        _hostTick = run.World.Tick;
        if (reentering && !rice && visit.Venue == "tavern" && SharedTableToday(npc)
            && DestinationAfterAbsence(npc, stop) is { } away)
        {
            npc.Position = TileCentre(away.Feet);
            visit = visit with { X = away.Feet.X, Y = away.Feet.Y, Venue = away.Venue };
            run.LastHostStop = visit;
            if (_firstWalkCaption != null && _gateHost == null && _returningToLoad == null)
                _servingInView = npc;
        }
        bool returning = visit.Venue != "tavern" && SharedTableToday(npc);
        _hostTrip = new(npc, npc.Path, !returning && !rice && run.ArrivedTogether(npc.Id, _region), visit.Venue, rice, returning);
        if (rice) TraceRiceWalk(npc);
        RestAfterWalk(npc);
        if (!returning && SharedTableToday(npc)) StartDinnerBreak(_hostTrip);
    }

    // Once the guide stops, a different resident can call out immediately.
    // Reserve the guide's head and pack in screen space while choosing a slot.
    private Rect2? HostAtRest => _hostTrip is { Walker: var npc, Path.Count: 0 } && (CarriesRoadBundle(npc) || CarriesTablewareOrRice(npc))
        ? new Rect2(ToView(npc.Position) - new Vector2(18, 24) * _zoom, new Vector2(36, 27) * _zoom)
        : null;

    private Npc? DepartingHost => BowlCarrier ?? DepartingGuide;

    private Npc? DepartingGuide => _hostTrip is { Walker: var npc, Path.Count: > 0 } trip
        && npc.Path == trip.Path && npc.Position.DistanceSquaredTo(_hero) < 88 * 88
        && CanFollowResident(npc) && new Rect2(6, 27, Width - 12, Height - 40).HasPoint(ToView(npc.Position))
            ? npc : null;
}
