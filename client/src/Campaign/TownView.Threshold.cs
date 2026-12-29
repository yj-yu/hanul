using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // The door can face any street and either side of the room can face
    // the camera. Only carry the current press across that turn.
    private Vector2 _crossingKey;
    private Vector2 _crossingDirection;
    private Vector2 _doorApproach;

    // This request lives only for the current approach. A detour may
    // remember the route, but resuming it must not also start a conversation.
    private bool _meetOnArrival;

    private bool NearGuidedDoor
    {
        get
        {
            if (!CanOpenTownGuide || _doorWorker != null || _carryingToHall || _firstWalkCaption != null || _walkingToStall || _joinedWatch
                || _streetNeighbour != null && !_meetOnArrival
                || _pendingDoor is not { Venue: not null, Door: not null } door || door == _homeDoor
                || _walkPath.Count == 0 || _walkPath[^1] != VenueDoor(door)) return false;

            // Follow the same turns as the feet, including for plain building
            // clicks without guide marks. Stop measuring after three tiles.
            float remaining = 3 * Tile;
            Vector2 from = _hero;
            foreach (Vector2 at in _walkPath)
            {
                remaining -= from.DistanceTo(at);
                if (remaining < 0) return false;
                from = at;
            }
            return true;
        }
    }

    private bool OnSill(Vector2 pointer) => NearGuidedDoor && !_meetInstructor
        && ToView(_walkPath[^1]).DistanceTo(pointer) <= 8f * _zoom;

    private bool KeeperWalkCaptionAt(Vector2 pointer) =>
        TownActionBounds()?.HasPoint(pointer) == true
        && (_pausedDoor.HasValue || (Inside ? _pendingKeeper.HasValue : NearGuidedDoor && !_meetInstructor));

    private void ShowKeeperWalk(string? venue, bool walking)
    {
        string action = walking ? (Loc.IsEnglish ? "Stop" : "멈춤") : KeeperWalkAction(venue);
        Vector2 feet = ToView(_hero);
        // Keep the lit step available to a second click when the entrance
        // faces away from the camera and projects below the walker.
        bool above = SpatialActive && feet.Y > 64f && _pendingDoor is { } house
            && ToView(VenueDoor(house)).Y >= feet.Y - 2f;
        var anchor = feet + Vector2.Down * (above ? -(SpriteSize + 3f) : 10f);
        PlaceTownAction(action, anchor, keyed: true, below: !above);
    }

    private static string KeeperWalkAction(string? venue) => venue switch
    {
        null => Loc.IsEnglish ? "Go to bed" : "잠자리로 가기",
        "market" => Loc.IsEnglish ? "Go to the merchant" : "상인에게 가기",
        "tavern" => Loc.IsEnglish ? "Go to the innkeeper" : "주막 주인에게 가기",
        _ => Loc.IsEnglish ? "Walk over and talk" : "다가가서 말 걸기",
    };

    private bool ConfirmDoorWalk(bool toggle = true, bool keeper = false)
    {
        if (!NearGuidedDoor || _meetInstructor) return false;
        if (GuestAtSill != null)
        {
            if (_seatOnArrival && toggle) StopGateWalk();
            else if (keeper) _meetOnArrival = true;
            else _seatOnArrival = true;
            return true;
        }
        if (_meetOnArrival && toggle) StopGateWalk();
        else _meetOnArrival = true;
        return true;
    }

    private static Vector2 DoorOutward(Placed place) => DoorOutward(place.Lot?.Facing);

    private static Vector2 DoorOutward(Facing? facing) => facing switch
    {
        Facing.North => Vector2.Up,
        Facing.East => Vector2.Right,
        Facing.West => Vector2.Left,
        _ => Vector2.Down,
    };

    private bool FinishingDoorApproach(Vector2 direction)
    {
        if (!ApproachingDoor || _firstWalkCaption != null || _walkPath.Count != 1
            || _pendingDoor is not { } door || direction.Dot(-DoorOutward(door)) < .7f)
            return false;
        var offset = _walkPath[0] - _hero;
        return offset.LengthSquared() <= Tile * Tile
            && (offset.LengthSquared() < 4f || direction.Dot(offset.Normalized()) >= .7f);
    }

    private void TakeThreshold(Placed door)
    {
        Vector2 outward = DoorOutward(door);
        _doorApproach = -(CameraView?.FieldDirection(outward) ?? outward).Normalized();
        _crossingKey = HeldDirection();
        if (_crossingKey.Normalized().Dot(_doorApproach) < .7f) _crossingKey = Vector2.Zero;
        _crossingDirection = Vector2.Up;
    }

    private Vector2 ThroughDoor(Vector2 input)
    {
        if (input == Vector2.Zero || input != _crossingKey)
            _crossingKey = Vector2.Zero;

        // A press delivered on the first indoor frame can still have been
        // aimed at the last visible street frame.
        if (_doorApproach != Vector2.Zero && input.Normalized().Dot(_doorApproach) >= .7f)
            _crossingKey = input;
        _doorApproach = Vector2.Zero;
        return _crossingKey == Vector2.Zero ? Vector2.Zero : _crossingDirection;
    }

    // The cutaway, the pointer and the first outdoor steps all use the same
    // short stretch of street. Scan again on exit in case the town changed.
    private readonly record struct DoorTurn(int Steps, bool Stall = false, Npc? Resident = null,
        bool Accompany = false, bool AfterWork = false, Placed? Neighbour = null, bool Board = false,
        int? Contact = null);
    private DoorTurn _exitCrossing;
    private Vector2? _laneStall;

    private (Vector2I Bend, int Steps) FindLane(Vector2I door, Vector2 outward, int side)
    {
        if (_plan is not { } plan) return (door, 0);
        const int requested = TownSpatialView.LaneLimit;
        Vector2I forward = (Vector2I)outward;
        Vector2I across = (Vector2I)(outward.Orthogonal() * side);
        bool Open(Vector2I at) => plan.InBounds(at.X, at.Y) && !_blocked[Index(at)] && !IsTownExit(at);
        int best = 0;
        Vector2I bend = door;
        for (int step = 0; step <= 2 && best < requested; step++)
        {
            Vector2I start = door + step * forward;
            if (!Open(start)) break;
            for (int i = 1; i <= requested; i++)
            {
                Vector2I next = start + across * i;
                if (!Open(next) || !_street[Index(next)]) break;
                if (i <= best) continue;
                bend = start;
                best = i;
            }
        }
        return (bend, best);
    }

    // Only the static lane lengths are needed for the cutaway mesh.
    // Bring the residents, posts and market route in at the actual crossing.
    private void SetLaneLengths(TownSpatialView view, Vector2I door, Vector2 outward)
    {
        int Reach(int side) => FindLane(door, outward, side).Steps;
        view.SetLanes(Reach(-1), Reach(1));
    }

    private void PrepareLanes(TownSpatialView view)
    {
        _courtBoard = _laneStall = null;
        _openSquare = false;
        _windowHasPosts = false;
        _windowCrowd.Clear();
        view.SetMarketPath([]);
        view.SetLanes(0, 0);
        if (_inside is not { Door: { } tile } place || _plan == null) return;
        Vector2I door = new(tile.X, tile.Y);
        Vector2 outward = DoorOutward(place);
        SetLaneLengths(view, door, outward);
        PrepareWindowWatch();
        SurveySquare(place, door, outward);

        // Do not offer a view through another building, or route the player
        // round the block just to reach the front of a nearby awning.
        if (place != _stallHall || _stall is not { } stall || !TryLanePoint(stall, out var at)) return;
        var path = PathTo(door, TileOf(_stallStep), streetsOnly: false);
        if (path.Count is < 1 or > 9 || path.Exists(IsTownExit)) return;
        _laneStall = at;
        PrepareMarketWalk(view, door, outward, path);
    }

    private bool TryLanePoint(Vector2 streetFeet, out Vector2 roomFeet)
    {
        roomFeet = default;
        if (_inside is not { Door: { } door } place || _roomSpatial == null) return false;
        Vector2 outward = DoorOutward(place);
        Vector2 offset = (streetFeet - TileCentre(door)) / Tile;
        return _roomSpatial.ProjectLane(RoomExitPoint, offset.Dot(outward.Orthogonal()),
            offset.Dot(outward), out roomFeet);
    }

    private void TurnOntoStreet(Vector2 outward, DoorTurn turn)
    {
        if (_plan == null) return;
        if (turn.Contact is int contact)
        {
            // Recheck the street after walking through the door. The
            // person may have left while we were crossing the room.
            ResumeContact(contact);
            return;
        }
        if (turn.Resident is { } person)
        {
            if (turn.AfterWork)
            {
                if (WalkingAfterWork(person)) TryFollowResident(person);
            }
            else if (turn.Accompany && HasWarmBowl(person))
            {
                if (!TryFollowResident(person)) ApproachResident(person);
            }
            else if (turn.Accompany && _hostTrip?.Walker == person)
            {
                // The hero may reach the bottom a step before the guest.
                if (person.Dining) StepDinnerBreak(0f);
                if (CarriesDishes(person) && !TryFollowResident(person)) ApproachResident(person);
            }
            else if (turn.Accompany) BeginErrandWalk(person);
            else ApproachResident(person);
            return;
        }
        if (turn.Board || turn.Stall)
        {
            WalkOnSquare(turn.Board ? SquareStop.Board : SquareStop.Stall);
            return;
        }
        if (turn.Neighbour is { } destination)
        {
            WalkToNeighbour(destination);
            return;
        }
        if (turn.Steps == 0) return;

        Vector2I door = TileOf(_hero);
        int side = Math.Sign(turn.Steps);
        var (bend, reach) = FindLane(door, outward, side);
        int steps = Math.Min(Math.Abs(turn.Steps), reach);
        if (steps == 0) return;
        if (bend != door) _walkPath.Add(TileCentre(bend));
        _walkPath.Add(TileCentre(bend + (Vector2I)outward.Orthogonal() * (side * steps)));
        LightStreetWalk();
    }

    private bool WalkDownSteps()
    {
        if (_hero.Y < RoomHeight && !WalkInsideTo(RoomExitPoint, null)) return false;
        // WalkStep consumes waypoints within two pixels. Aim beyond
        // the last tread even when the player turns on the very first frame.
        float run = _spatialDetails == null ? 0f : TownSpatialView.RoomStreetEdge;
        _walkPath.Add(RoomExitPoint + Vector2.Down * (run + 2.25f));
        return true;
    }
}
