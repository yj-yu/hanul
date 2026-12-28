using Godot;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // An explicit stop retains only the target, never an order, companion,
    // or path. Steering, selecting a different goal and leaving clear it.
    private readonly record struct DoorPause(Placed? Destination, Placed? Room, int Hero,
        SquareStop Square = SquareStop.None, Vector2? Location = null);
    private DoorPause? _pausedDoor;

    private DoorPause? PausableDoor()
    {
        if (_run is not { } run || _walkPath.Count == 0 || WalkingHomeToRest || _outboundRoad != null
            || _exitCrossing.Resident != null || _exitCrossing.Contact.HasValue || _doorWorker != null || _walkingToBench != null)
            return null;
        if (SquareDestination(SquareWalk) is { } at)
            return new DoorPause(null, _inside, run.HeroId, SquareWalk, at);
        Placed? door = Inside ? WalkingToInnKeeper ? _inside : NeighbourTarget
            : ApproachingDoor && (_pendingDoor == _streetNeighbour || _meetOnArrival && _pendingDoor?.Venue == "tavern")
                ? _pendingDoor : null;
        return door == null ? null : new DoorPause(door, _inside, run.HeroId);
    }

    private bool CanResumeDoor(DoorPause pause) =>
        _run?.HeroId == pause.Hero && _inside == pause.Room && _walkPath.Count == 0
        && !Building && !InnOpen && !Chatting && !_settled.HasValue && AcceptsWorldInput
        && (pause.Room == null || _townDoors.Contains(pause.Room))
        && (pause.Destination is { } door ? CanEnterNeighbour(door)
            : pause.Location is { } at && at == SquareDestination(pause.Square) && (Inside || CanOpenTownGuide));

    private bool HandleDoorPauseKey(InputEventKey key)
    {
        if (EarlyInnOrder(key)) return true;
        if (CameraPointerKey(key)) return false;
        if (key.CtrlPressed || key.AltPressed || key.MetaPressed || key.ShiftPressed
            || key.Keycode is not (Key.E or Key.Enter or Key.KpEnter or Key.Escape))
        {
            if (!key.Echo) _pausedDoor = null;
            return false;
        }
        if (key.Echo) return _pausedDoor.HasValue || PausableDoor() != null;
        return ToggleDoorPause(cancel: key.Keycode == Key.Escape);
    }

    private bool HandleDoorPauseClick(Vector2 pointer, MouseButton button)
    {
        if (button == MouseButton.Left && TownActionBounds()?.HasPoint(pointer) == true)
            return ToggleDoorPause(cancel: false);
        if (_pausedDoor.HasValue)
        {
            _pausedDoor = null;
            _townActionCaption?.Hide();
        }
        return false;
    }

    private bool ToggleDoorPause(bool cancel)
    {
        if (_pausedDoor is { } pause)
        {
            _pausedDoor = null;
            _townActionCaption?.Hide();
            if (!cancel && CanResumeDoor(pause)) ResumeDoor(pause);
            return true;
        }
        if (!AcceptsWorldInput || Chatting || PausableDoor() is not { } goal)
            return false;
        ClearWalk();
        _townActionCaption?.Hide();
        if (!cancel) _pausedDoor = goal;
        return true;
    }

    private void ResumeDoor(DoorPause pause)
    {
        Placed? goal = pause.Destination;
        // On the very first tread E would otherwise head back out.
        if (Inside && _inside == goal) WalkToRoomKeeper();
        else if (!Inside && goal != null) WalkToNeighbour(goal);
        else if (!Inside) WalkOnSquare(pause.Square);
        else if (WalkDownSteps() && (_hero.Y >= RoomHeight
            || _walkPath.Count >= 2 && _walkPath[^2] == RoomExitPoint))
            _exitCrossing = new DoorTurn(0, Neighbour: goal,
                Board: pause.Square == SquareStop.Board, Stall: pause.Square == SquareStop.Stall);
        else ClearWalk();
    }

    private void ShowPausedDoor()
    {
        if (_pausedDoor is not { } pause) return;
        if (!CanResumeDoor(pause))
        {
            _pausedDoor = null;
            _townActionCaption?.Hide();
            return;
        }
        bool en = Loc.IsEnglish;
        string? goal = pause.Destination == null ? SquareName(pause.Square)
            : _inside == pause.Destination ? en ? "Innkeeper" : "주막 주인"
            : TownDoorName(pause.Destination);
        ShowTownAction(en ? $"E Resume    {goal}" : $"E 계속 걷기    {goal}",
            ToView(_hero) + Vector2.Down * 10f, below: true);
    }
}
