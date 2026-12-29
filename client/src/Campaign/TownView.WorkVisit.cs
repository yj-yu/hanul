using Godot;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // A local post borrows the street actor, never a second copy of that
    // person. Keep the outdoor feet in place so another duty can take over.
    private sealed record WorkVisit(Npc Person, Placed Door, int Day, List<Vector2I> Route)
    {
        public float Elapsed;
        public bool BroughtLamp;
    }

    private readonly List<WorkVisit> _workVisits = new();

    private WorkVisit? WorkAt(Placed? place)
    {
        foreach (var job in _workVisits)
            if (job.Door == place) return job;
        return null;
    }

    private float VisitorWorkTime => WorkAt(_inside)?.Elapsed ?? 0f;
    private Npc? VisitingWorker(Placed? place) => WorkAt(place)?.Person;

    // A shared meal, rice or an existing delivery belongs to the original
    // guest. An ordinary tavern visit should still lead to the supper bench.
    private bool CanLendHand(Npc person) => person.Id < 0
        ? _run?.SearchHousehold(_region) is { } hand && person.Serial == hand.Serial && person.Look == hand.Look
            && FreeToSearch(person) && !person.AtWork && OnOrdinaryRoute(person)
        : _run is { } run
        && person != _innBreak?.Person && person.Id != _roomPartner?.Person.Id
        && person != _rice?.Neighbour && person != _unloader && !HasBasket(person)
        && !HasWarmBowl(person) && !DueAtWork(person) && OnOrdinaryRoute(person) && FreeForLocalLead(person)
        && ResidentForStop(person) != null && !SharedTableToday(person)
        && run.RecentRiceHandoff(_region)?.Receiver != person.Id;

    private Placed? WorkStop(Npc person)
    {
        if (person.Indoors || person.Path.Count != 0 || _run is not { } run) return null;
        string? venue;
        if (_searchShift is { Working: true } shift && shift.Person == person
            && RestingAfterWork(person) && run.FinishedSearchHand(_region, shift.Key))
        {
            if ((shift.Entering ?? shift.LampPost) is { } sill)
                return _townDoors.Contains(sill) && VisitingWorker(sill) == null && CanLendHand(person) ? sill : null;
            venue = person.AfterWorkVenue;
        }
        else if (_hostTrip is { Rice: false, Returning: false, NextStop: null } trip
            && trip.Walker == person && person.Path == trip.Path
            && run.RecentHost(_region) is { FirstBowl: null, SecondBowl: null } stop
            && stop.Day == run.World.Day && stop.Layout == _signature && stop.Person == person.Id
            && stop.Venue == trip.Venue && TileOf(person.Position) == new Vector2I(stop.X, stop.Y)
            && (trip.Venue is "school" or "temple" or "market" or "office"
                || trip.Venue == "tavern" && run.FinishedSearchHand(_region, person.Id)))
        {
            venue = trip.Venue;
        }
        else return null;

        if (venue == null || !GuestAisles.ContainsKey(venue) || !CanLendHand(person)) return null;
        var tile = TileOf(person.Position);
        return _townDoors.Find(p => p.Venue == venue && VisitingWorker(p) == null && Doorsteps(p).Contains(tile));
    }

    private Placed? WorkDoorWith(Npc person) => CanOpenTownGuide && _pausedContact == null
        && _pausedSortie == null && WithinMeetingGap(person) ? WorkStop(person) : null;

    private void FollowThroughDoor(Placed door)
    {
        var table = _nearNpc is { } guest && TavernWith(guest) == door ? _hostTrip : null;
        if (!TryGuidedDoor(door, useFoodStall: false)) ReportGuideWalkFailure();
        else _tableEntry = table;
    }

    // If we walk away, the neighbour still enters on their own. Do not
    // skip a blocked doorway or drop the target on the last half tile.
    private bool StepToWorkDoor(SearchShift shift, float delta)
    {
        var npc = shift.Person;
        if ((shift.Entering ?? WorkStop(npc)) is not { } door || !_townDoors.Contains(door)
            || VisitingWorker(door) != null || !CanLendHand(npc)) return false;
        var sill = VenueDoor(door);
        if (!OpenHostLane(npc.Position, sill, stayInside: true)) return false;
        shift.Entering = door;
        shift.LampPost = door;
        var step = npc.Position.MoveToward(sill, SearchWalkSpeed * Mathf.Min(delta, .1f));
        npc.FaceAlong(sill - npc.Position);
        npc.Walked += npc.Position.DistanceTo(step);
        npc.Position = step;
        npc.Moving = true;
        if (step == sill) BeginWorkVisit(door, npc);
        return true;
    }

    private void BeginWorkVisit(Placed door, Npc person, bool resumed = false)
    {
        // Returning to a different job later today must not move the pennant.
        bool fromSearch = resumed || _searchShift is { Working: true } shift && shift.Person == person;
        if (person == _hostTrip?.Walker) _hostTrip = null;
        if (person == _searchShift?.Person) _searchShift = null;
        if (person == _afterMeeting) _afterMeeting = null;
        if (person == _restPartner) _restPartner = null;
        person.InWorkshop = true;
        person.AfterWorkRoute = null;
        person.AfterWorkVenue = null;
        person.Wait = 0;
        _boardEdition = null;
        _workVisits.Add(new(person, door, _run!.World.Day, person.Path)
        {
            Elapsed = resumed ? VisitorAisleSeconds : 0f,
            BroughtLamp = fromSearch,
        });
    }

    private void ReceiveWorker(Placed place)
    {
        if (VisitingWorker(place) == null)
        {
            var person = _searchShift is { Working: true } shift && WorkStop(shift.Person) == place
                ? shift.Person : _hostTrip is { } trip && WorkStop(trip.Walker) == place ? trip.Walker : null;
            if (person == null) return;
            BeginWorkVisit(place, person);
        }
        if (VisitingWorker(place) is { } worker && _followedWorker == null && _roomPartner == null
            && _innBreak == null && _pendingKeeper == null && TableGuest == null && AtOurDoor == null)
            WelcomeRoomHand(worker);
    }

    private void StepWorkVisit(float delta)
    {
        for (int i = _workVisits.Count - 1; i >= 0; --i)
        {
            var job = _workVisits[i];
            var person = job.Person;
            if (_run!.World.Day != job.Day || !_townDoors.Contains(job.Door)
                || person.Path != job.Route || !CanLendHand(person))
            {
                person.InWorkshop = false;
                _workVisits.RemoveAt(i);
                _boardEdition = null;
                continue;
            }

            // Leaving the cutaway must not reset the walk to the bench.
            if (_inside != job.Door || _roomPresented || _spatialDetails == null)
                job.Elapsed += Mathf.Min(delta, .1f);
        }
    }
}
