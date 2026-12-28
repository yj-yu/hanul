using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    // Only the building itself accepts a click. A title is centred on a
    // visible patch of roof so it cannot open a private house behind it.
    private void PaintNeighbourSigns(Node2D canvas)
    {
        RefreshPointerCaption();
        if (!_roomPresented || !AcceptsWorldInput || InnOpen || Chatting || Building || _settled.HasValue
            || _inside?.Door == null || CameraView is not { } room || !_townDoors.Contains(_inside)) return;
        bool survey = room.FieldZoom < .70f;
        Placed? goal = NeighbourTarget;
        var hover = _pointedNeighbour;
        if (!survey && goal == null && hover == null) return;

        float top = Mathf.Max(13f, Mathf.Ceil(HeaderHeight / Scale.Y + 2f));
        Rect2 space = new(2, top, Width - 4, Height - 15 - top);
        _visibleVenueSigns.Clear();
        if (CaptionClock?.CaptionBoundsIn(this) is { } clock && clock.HasArea()) _visibleVenueSigns.Add(clock);
        if (TownActionBounds() is { } action) _visibleVenueSigns.Add(action);
        if (_courtBoard.HasValue) room.ReserveNotice(_visibleVenueSigns);
        canvas.DrawSetTransform(-canvas.Position / canvas.Scale, 0f, Vector2.One / canvas.Scale);
        if (hover != null) Mark(hover, true);
        if (goal != null && goal != hover) Mark(goal, true);
        if (survey)
            foreach (var place in _townDoors)
                if (place != _inside && place != goal && place != hover) Mark(place, false);
        canvas.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);

        void Mark(Placed place, bool focused)
        {
            if (place.Lot is not { } lot || TownDoorName(place) is not { } name) return;
            if (!room.TryRoomRoof(lot.Id, out var anchor) || !space.HasPoint(anchor))
            {
                // At the edge of a view only a sliver of the eave may remain.
                if (place != hover || _townPointer is not { } edge) return;
                anchor = edge;
            }
            if (!focused && !CanEnterNeighbour(place)) return;
            var caption = TownSignText(name);
            Vector2 size = new(Mathf.Ceil(caption.Width) + 10f, 13f);
            Vector2 origin = (anchor - size * .5f).Round().Clamp(space.Position, space.End - size);
            Rect2 bounds = new(origin, size);
            foreach (Rect2 avoid in _visibleVenueSigns)
                if (avoid.Intersects(bounds)) return;
            _visibleVenueSigns.Add(bounds.Grow(2f));
            var style = focused ? (_activeVenueSign ??= SignStyle(true)) : (_venueSign ??= SignStyle(false));
            canvas.DrawStyleBox(style, bounds);
            caption.Line.Draw(canvas.GetCanvasItem(), origin + new Vector2(5f, 9f - caption.Ascent),
                focused ? UiPalette.GoldHi : UiPalette.Cream);
        }
    }

    private void ShowNeighbourWalk(Placed destination)
    {
        string? name = TownDoorName(destination);
        if (name == null || CameraView is not { } room) return;
        ShowTownAction(Loc.IsEnglish ? $"E Stop  ·  {name}" : $"E 멈춤  ·  {name}",
            room.ProjectRoomSpeech(_hero, TownActorAtlasSize * RoomPersonScale) - Vector2.Down * 2f);
    }
}
