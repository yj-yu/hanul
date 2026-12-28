using Godot;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // A visit can begin in a bedroom. Use the same hidden geometry and
    // material passes as a walk to the gate, one step per indoor frame.
    // Never walk the hero, advance residents or publish a street camera.
    private enum OutsidePass { Start, Masonry, Surfaces, Done }
    private OutsidePass _outsidePass;

    private void PrepareStreetOutside(TownLayer details)
    {
        if (_outsidePass == OutsidePass.Done || _inside?.Door is not { } door || _plan == null) return;
        try
        {
            var view = _spatial ??= CreateSpatialTown(details);
            if (_outsidePass == OutsidePass.Start)
            {
                if (_streetReady && view.StreetReadyFor(_region, _ground, _streetSurvey))
                {
                    _outsidePass = OutsidePass.Done;
                    return;
                }
                PresentStreetGeometry(view, prepare: true);
                _outsidePass = OutsidePass.Masonry;
                return;
            }
            if (_outsidePass == OutsidePass.Masonry)
            {
                if (!view.AdvanceStreetBuild()) return;
                if (!view.StreetBuilt)
                {
                    _outsidePass = OutsidePass.Done;
                    return;
                }
                view.ShowGateFork(_streetSurvey);
                _outsidePass = OutsidePass.Surfaces;
                FrameFirstStreet(view, TileCentre(door));
                view.BeginFirstView();
                return;
            }
            if (!view.DrawFirstViewSlice()) return;
            view.PrepareStreetPickIndex();
            _outsidePass = OutsidePass.Done;
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            EndStreetOutside();
            _spatial?.CancelStreetBuild();
            _outsidePass = OutsidePass.Done;
            GD.PushWarning($"Could not prepare the street outside: {failure}");
        }
    }

    private void EndStreetOutside()
    {
        // An early exit finishes any pending geometry in Present. Restore
        // every layer before it rechecks the live plan and attached pieces.
        if (_outsidePass == OutsidePass.Surfaces) _spatial?.EndFirstView();
        _outsidePass = OutsidePass.Start;
    }

    // Keep at most the one cutaway already attached to the room viewport.
    // Its anonymous seating chart never includes visitors from a live shift.
    private sealed class PreparedRoom(Placed door, RoomLayout layout)
    {
        public readonly Placed Door = door;
        public readonly RoomLayout Layout = layout;
        public readonly bool Compact = GameOptions.LowGraphics;
        public Vector2I? CompanionTile;
        public int Submitted = Engine.GetFramesDrawn();
        public bool Built, Posed, Done;
    }

    private PreparedRoom? _preparedRoom;
    private bool _visitedRoom;

    private RoomLayout TakeRoomLayout(Placed place)
    {
        if (_preparedRoom is { } ahead && ahead.Door == place && ahead.Compact == GameOptions.LowGraphics)
            return ahead.Layout;
        DiscardRoomPreview();
        var layout = PlanRoom(place);
        if (_spatialDetails != null) _preparedRoom = new PreparedRoom(place, layout);
        return layout;
    }

    private void DiscardRoomPreview()
    {
        if (_preparedRoom is { Posed: true, Done: false }) _roomSpatial?.EndFirstView();
        _preparedRoom = null;
    }

    // A resident stops beside a door, not on its threshold. Let the walk
    // warm the room and keep it while the visitor decides whether to enter.
    private Placed? CompanionRoom(out Vector2I? doorstep)
    {
        doorstep = null;
        if (_hostTrip is not { Venue: { } venue, Walker: var person, NextStop: null } trip
            || person.Path != trip.Path || person.Indoors || person.PaidMarketShift
            || _run?.LastHostStop is not { } stop || stop.Day != _run.World.Day
            || stop.Region != _region || stop.Person != person.Id || stop.Venue != venue) return null;
        var tile = new Vector2I(stop.X, stop.Y);
        if (FollowingResident && _errandWalk!.Leader == person)
        {
            if (trip.Path.Count > 0 && trip.Path[^1] != tile) return null;
        }
        else if (_walkPath.Count > 0 || trip.Path.Count > 0 || TileOf(person.Position) != tile
            || person.Position.DistanceSquaredTo(_hero) > ChatReach * ChatReach) return null;
        if (_preparedRoom is { } room && room.Door.Venue == venue && room.CompanionTile == tile)
            return room.Door;
        foreach (var door in _townDoors)
        {
            if (door.Venue != venue || !Doorsteps(door).Contains(tile)) continue;
            doorstep = tile;
            return door;
        }
        return null;
    }

    private void AdvanceRoomPreview(TownLayer details, float hour)
    {
        if (_visitedRoom) return;
        Vector2I? doorstep = null;
        Placed? target = Building || _walkingToStall ? null :
            _pendingDoor ?? CompanionRoom(out doorstep) ?? (_walkPath.Count == 0 && !_moving ? _atDoor : null);
        if (_preparedRoom is { } cached && (cached.Door != target || cached.Compact != GameOptions.LowGraphics))
            DiscardRoomPreview();
        if (target is not { Door: { } tile } || _plan == null) return;
        if (_preparedRoom == null)
        {
            _preparedRoom = new PreparedRoom(target, PlanRoom(target)) { CompanionTile = doorstep };
            return;
        }
        var ahead = _preparedRoom;
        if (doorstep.HasValue) ahead.CompanionTile = doorstep;
        if (ahead.Done) return;
        // Keep at least one normal street frame between hidden submissions.
        // The simulation can run several times without a new displayed frame.
        int frame = Engine.GetFramesDrawn();
        if (frame - ahead.Submitted < 2) return;
        ahead.Submitted = frame;
        var view = RoomViewFor(details);
        if (!ahead.Built)
        {
            SetLaneLengths(view, new Vector2I(tile.X, tile.Y), DoorOutward(target));
            var layout = ahead.Layout;
            PresentRoomShell(view, target, layout.Furniture, layout.Adornments, layout.Keeper, null);
            ahead.Built = true;
            return;
        }
        if (!ahead.Posed)
        {
            view.BeginRoomPreview(hour, _grade, _spatial);
            ahead.Posed = true;
        }
        // Leaving early never waits for this work. FinishRoomPreview restores
        // all surfaces, then the normal frame uses the hero's real position.
        ahead.Done = view.DrawFirstViewSlice();
    }
}
