using Godot;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private Vector2? _townPointer;
    private Placed? _pointerRoom, _pointedNeighbour, _pointedSign;
    private TownSpatialView.PointerSample? _pointerSample;
    private (int Slot, float Depth)? _pointerInk;
    private int _firstMovingSprite;
    private bool _pointerOnAction, _pointerOnSpeech;

    private static bool CameraPointerKey(InputEventKey key) =>
        !key.CtrlPressed && !key.AltPressed && !key.MetaPressed &&
        (key.Keycode is Key.Home or Key.Pageup or Key.Pagedown or Key.Bracketleft or Key.Bracketright or Key.F7 or Key.Shift
            || key.PhysicalKeycode is Key.Bracketleft or Key.Bracketright);

    // Changing Input's *default* cursor generates a synthetic mouse move,
    // which can resurrect a cancelled hover. Set only this displayed cursor.
    private static void TownCursor(bool hand) =>
        DisplayServer.CursorSetShape(hand ? DisplayServer.CursorShape.PointingHand : DisplayServer.CursorShape.Arrow);

    private void ClearStreetPreview(bool resetCursor = true)
    {
        if (resetCursor && _townPointer.HasValue) TownCursor(false);
        _townPointer = null;
        _pointerSample = null;
        _pointerInk = null;
        _pointerRoom = _pointedNeighbour = _pointedDoor = _pointedSign = null;
        _pointedBoard = false;
        _hoverNpc = null;
    }

    // Only unhandled world motion can arm a hover. In particular a HUD
    // may consume motion between _Input and _UnhandledInput. Orbit and
    // zoom change the ray, but do not themselves grant a new hover.
    private void ObserveTownPointer(InputEvent input)
    {
        if (!_townPointer.HasValue) return;
        if (input is InputEventKey { Pressed: true } key)
        {
            if (!CameraPointerKey(key) && !(key.Keycode == Key.Alt && CanOpenTownGuide
                && !key.CtrlPressed && !key.ShiftPressed && !key.MetaPressed)) ClearStreetPreview();
        }
        else if (input is InputEventMouse and not InputEventMouseButton
            { ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown })
            ClearStreetPreview(resetCursor: input is not InputEventMouseMotion);
    }

    private bool InTownHeader(Vector2 pointer) =>
        pointer.Y < 0 || pointer.Y < (HeaderHeight + 1f) / Scale.Y && !KeeperOfferAtPointer(pointer);

    private bool TownPointerOnHud(Vector2 pointer) =>
        InTownHeader(pointer) || CaptionClock?.CaptionBoundsIn(this).HasPoint(pointer) == true
        || GetViewport().GuiGetHoveredControl() is { MouseFilter: Control.MouseFilterEnum.Stop };

    private void PreviewTownPointer(Vector2 pointer, bool inView)
    {
        if (!inView || TownPointerOnHud(pointer))
        {
            TownCursor(false);
            return;
        }
        _townPointer = pointer;
        _pointerRoom = _inside;
        _pointerSample = CameraView?.SamplePointer(pointer);
        _pointerInk = null;
        PickTownPointer(pointer, SignedDoorAt(pointer));
    }

    // Reuse the last hit while the same pixel sees the same geometry.
    // A scene change or modal UI forgets intent until a fresh motion.
    private void RefreshTownPointer(TownSpatialView view, bool staged = true, bool layoutChanged = false)
    {
        if (_townPointer is not { } pointer) return;
        if (!Active || !Visible || !AcceptsWorldInput || _arrivalPending || InnOpen || Building
            || _pointerRoom != _inside || TownPointerOnHud(pointer))
        {
            ClearStreetPreview();
            return;
        }
        if (!staged && !layoutChanged) return;
        var sign = SignedDoorAt(pointer);
        if (sign != null && sign == _pointedSign) return;
        var sample = view.SamplePointer(pointer);
        if (!layoutChanged && _pointerSample == sample && sign == _pointedSign)
        {
            // While orbiting, the actual pick already checks the sprites.
            // A stationary camera only needs the nearest opaque ink.
            var ink = view.PointerInk(sample, Inside ? 0 : _firstMovingSprite);
            if (_pointerInk == ink) return;
            _pointerInk = ink;
        }
        else _pointerInk = null;
        _pointerSample = sample;
        PickTownPointer(pointer, sign);
    }

    // The prompt and the sign layout are placed after the actors. Check
    // their final screen bounds without picking the whole street again.
    private void RefreshPointerCaption()
    {
        if (_townPointer is not { } pointer) return;
        var sign = SignedDoorAt(pointer);
        if (sign != _pointedSign || _pointerOnAction != (TownActionBounds()?.HasPoint(pointer) == true)
            || _pointerOnSpeech != PointerOverSpeech(pointer))
            PickTownPointer(pointer, sign);
    }

    private bool PointerOverSpeech(Vector2 point) => !Inside && (AtSpeech(point)
        || (_callBounds.HasPoint(point) || _followBounds.HasPoint(point)) && CanHearCall);

    private void PickTownPointer(Vector2 point, Placed? sign)
    {
        _pointedDoor = _pointedSign = sign;
        _pointedNeighbour = null;
        _pointedBoard = false;
        _hoverNpc = null;
        _pointerOnAction = TownActionBounds()?.HasPoint(point) == true;
        _pointerOnSpeech = PointerOverSpeech(point);
        if (_pointerOnAction && (WalkingHomeToRest || _pausedDoor.HasValue || PausableDoor() != null))
        {
            TownCursor(true);
            return;
        }
        if (!Inside && sign == null)
        {
            _hoverNpc = NpcAtView(point);
            if (CanOpenTownGuide && !_pointerOnAction)
            {
                _pointedBoard = BoardAtView(point);
                if (!_pointedBoard && !_pointerOnSpeech && !HitsStall(point)
                    && (_hoverNpc == null || NpcAtView(point, direct: true) == null))
                    _pointedDoor = VenueAtView(point);
            }
        }
        DoorTurn exit = default;
        bool roomExit = Inside && RoomExitAtPointer(point, ToWorld(point), out exit);
        if (roomExit) _pointedNeighbour = exit.Neighbour;
        bool live = _pointedDoor != null || _pointedBoard || roomExit || _hoverNpc != null
            || _pointerOnSpeech || CanVisitLoad(point) || BasketAt(point) != null || HaltCaptionAt(point)
            || KeeperWalkCaptionAt(point) || StreetActionAt(point) || OnSill(point) || (Inside
                ? TablePointer(point, click: false) || AtHallOrder(point) || KeeperOfferAtPointer(point)
                    || KeeperAtPointer(point) != null || RoomHandAt(point) != null
                    || _roomPartner is { } partner && OverKeeper(point, partner.Feet)
                : TradeChoiceAt(point) || WatchBearerAt(point) || RoadTalkHit(point) || HouseTrackAt(point) >= 0
                    || WatchTraceAt(point) || AtFoodStall && (HitsWatchSite(point) || HitsLocalCartAtStall(point))
                    || GatePostAt(point) >= 0 || AtStandard(point) || AtDetourMark(point) || HitsStall(point)
                    || FishAtPointer(point) || PointsToLantern(point) || TideStaffAtPointer(point)
                    || CityWorkAtPointer(point)
                    || _streetSurvey is { } gate && GateCartAt(point) && CanTakeGateRally(gate)
                    || PointedGateRack(point) is { } rack && CanTakeGateRally(rack.Survey)
                    || PickRoadBeyondGate(point) != null);
        TownCursor(live);
    }
}

internal sealed partial class TownSpatialView
{
    internal readonly record struct PointerSample(Transform3D Pose, float Lens, int Density,
        float Wall, float Gallery, Vector3 Eye, Vector3 Ray);

    // Use staged sprites, not the simulation's next positions. Only a
    // change on this ray warrants re-running the interaction priorities.
    internal PointerSample SamplePointer(Vector2 point)
    {
        var (pixel, camera, ray) = StreetRay(point);
        Vector3 eye = RoomView ? _camera.ProjectRayOrigin(pixel) : camera.Origin;
        var (wall, gallery) = RoomView ? (0f, 0f) : StreetCutaway(camera, ray, pixel);
        return new(camera, RoomView ? _camera.Size : _viewFov, _renderDensity, wall, gallery, eye, ray);
    }

    // With the same projection, static decorations cannot become a new
    // occluder. Only inspect the moving tail of the rendered sprite list.
    internal (int Slot, float Depth) PointerInk(in PointerSample sample, int first) =>
        PointerInk(sample.Eye, sample.Ray, sample.Pose.Basis, first, _visibleBillboards);

    private (int Slot, float Depth) PointerInk(Vector3 eye, Vector3 ray, Basis axes, int first, int end)
    {
        int front = -1;
        float nearest = CameraFar;
        for (int i = first; i < end; ++i)
        {
            var sprite = _billboards[i];
            float depth = (eye - sprite.Feet).Dot(axes.Z);
            bool hero = !RoomView && _heroSilhouetteUsed && i == _visibleBillboards - 1;
            if (depth <= 0f || (!hero && depth - sprite.Attachment.Bias >= nearest) || sprite.Sheet == null) continue;
            Vector3 gap = eye + ray * depth - sprite.Feet;
            float x = gap.Dot(axes.X) / sprite.PixelSize - sprite.Offset.X + sprite.Source.Size.X * .5f;
            if ((x < 0f || x >= sprite.Source.Size.X) && sprite.Attachment.Dots == null) continue;
            float y = -gap.Dot(axes.Y) / sprite.PixelSize - sprite.Offset.Y + sprite.Source.Size.Y * .5f;
            if (StreetInk(sprite, new Vector2(x, y), out float bias) && (hero || depth - bias < nearest))
                (front, nearest) = (i, depth - bias);
        }
        return (front, nearest);
    }
}
