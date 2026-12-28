using Godot;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // Keep at most the one cutaway already attached to the room viewport.
    // Its anonymous seating chart never includes visitors from a live shift.
    private sealed class PreparedRoom(Placed door, RoomLayout layout)
    {
        public readonly Placed Door = door;
        public readonly RoomLayout Layout = layout;
        public readonly bool Compact = GameOptions.LowGraphics;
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

    private void AdvanceRoomPreview(TownLayer details, float hour)
    {
        if (_visitedRoom) return;
        Placed? target = Building || _walkingToStall ? null :
            _walkPath.Count != 0 ? _pendingDoor : !_moving ? _atDoor : null;
        if (_preparedRoom is { } cached && (cached.Door != target || cached.Compact != GameOptions.LowGraphics))
            DiscardRoomPreview();
        if (target is not { Door: { } tile } || _plan == null) return;
        if (_preparedRoom == null)
        {
            _preparedRoom = new PreparedRoom(target, PlanRoom(target));
            return;
        }
        var ahead = _preparedRoom;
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
