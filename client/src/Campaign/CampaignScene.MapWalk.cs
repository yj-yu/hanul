using Godot;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    // The clipped map receives unhandled events after the HUD and before its parent
    // processes army selection and direct travel. Resolve only direct pin gestures here.
    private sealed partial class MapLayer
    {
        // A second press on the pin must not become a ground order on the
        // other side of the gate. Only examine the very next press, in
        // viewport coordinates shared by the map, field and street.
        private (Vector2 Position, ulong Frame)? _entryPress;

        private bool RepeatsMapEntry(InputEvent input)
        {
            if (_entryPress is not { } pin) return false;
            if (input is InputEventKey { Pressed: true }) _entryPress = null;
            if (input is not InputEventMouseButton { Pressed: true } next) return false;
            _entryPress = null;
            return next.ButtonIndex == MouseButton.Left && _scene.ExploringLocally && !_scene.CampaignOverlayOpen
                && (next.DoubleClick || Engine.GetProcessFrames() - pin.Frame <= 1)
                && next.Position.DistanceSquaredTo(pin.Position) <= 16f;
        }

        public override void _UnhandledInput(InputEvent @event)
        {
            if (@event is InputEventKey { Pressed: true, Keycode: Key.Backspace, ShiftPressed: false,
                    CtrlPressed: false, AltPressed: false, MetaPressed: false } key && IsVisibleInTree()
                && _scene.ToggleAtlasReturn(key.Echo))
            {
                GetViewport().SetInputAsHandled();
                return;
            }
            if (@event is not InputEventMouseButton { Pressed: true, ShiftPressed: false, CtrlPressed: false,
                    AltPressed: false, MetaPressed: false } click || !IsVisibleInTree()) return;
            _scene.ResolveMarchMarkers();
            Vector2 point = GetGlobalTransformWithCanvas().AffineInverse() * click.Position;
            if (click.ButtonIndex is MouseButton.Left or MouseButton.Right && _scene.TryCommandSign(point, click.ButtonIndex)
                || click.ButtonIndex == MouseButton.Right && _scene.TryMarchAtPin(point))
                GetViewport().SetInputAsHandled();
            else if (click.ButtonIndex == MouseButton.Left && _scene.TryMapWalk(point))
            {
                _entryPress = (click.Position, Engine.GetProcessFrames());
                GetViewport().SetInputAsHandled();
            }
        }
    }

    // The broad pursuit radius also finds neutral companies beside a town.
    // On a direct hit on the town, honour the preview instead of sending an
    // invalid pursuit. Leave real pursuits and waypoint gestures to the map.
    private bool TryMarchAtPin(Vector2 point)
    {
        if (_selectedArmy < 0 || _dragging || _pickingMarchArmy >= 0 || _pickingWaypointArmy >= 0
            || _marchWaypoint.HasValue || ExploringLocally || CampaignOverlayOpen || CampaignHandoff.Active
            || _run is not { AwaitingBattle: null, AutoResolvingBattle: null } || !MapFrame.HasPoint(point))
            return false;

        int region = RegionAt(point);
        if (region < 0 || _projectedRegions[region].DistanceSquaredTo(point) > 25f || !MapKnowsRegion(region)
            || World.ArmyById(_selectedArmy) is not { } own || region == MarchOrigin(own)
            || World.ArmyById(ArmyAt(point, hostile: true)) is not { } other || World.Hostile(own, other))
            return false;
        OrderMapMarch(own.Id, region);
        return true; // A rejected march must not fall through to a second order.
    }

    private bool CanClickMapRoad(Vector2 point) => _selectedArmy < 0 && MapFrame.HasPoint(point)
        && _run is { Autoplay: false, Hero: { Army: < 0 } } && ArmyAt(point) < 0;

    private bool TryMapWalk(Vector2 point)
    {
        // Match DrawHero. At anchor the figure is above the region pin,
        // while a travelling rider is on the curve itself.
        if (CanReopenPersonalField && !ExploringLocally && !_dragging && _selectedArmy < 0
            && _pickingMarchArmy < 0 && _pickingWaypointArmy < 0 && !_marchWaypoint.HasValue
            && MapFrame.HasPoint(point) && _fitScale * _zoom >= 0.3f && _run!.Hero is { } rider)
        {
            int from = World.LocationOf(rider);
            if ((uint)from < (uint)_regionPixels.Length && rider.TravelTo < _regionPixels.Length)
            {
                bool anchored = rider.TravelTo < 0;
                Vector2 feet = anchored ? Screen(_regionPixels[from]) + Vector2.Up * 16
                    : Screen(MapTravelPoint(from, rider.TravelTo, HeroLinkProgress(rider, from)));
                Rect2 bounds = anchored ? new Rect2(feet.X - 8, feet.Y - 18, 16, 24) : RoadHeroBounds(feet);
                if (bounds.HasPoint(point)) return ReopenPersonalField();
            }
        }
        int here = MapWalkOrigin();
        if (here < 0 || !CanClickMapRoad(point)) return false;
        int to = PointedRoadTown(here, point);
        // The hero is drawn above the gate. Prefer an actual town pin on dense maps.
        if (to < 0)
        {
            Vector2 feet = _projectedRegions[here] + Vector2.Up * 16;
            if (!new Rect2(feet.X - 8, feet.Y - 18, 16, 24).HasPoint(point)) return false;
            to = here;
        }
        if (to != here && !KnownMapRoad(here, to)) return false;
        EnterMapFields(to == here ? -1 : to);
        return true;
    }

    // A click may precede the hover update by a frame. Only the synchronous entry
    // may use its destination. A value of -1 explicitly requests the local gate.
    private int? _clickedMapRoad;

    private void EnterMapFields(int destination)
    {
        _clickedMapRoad = destination;
        try { EnterFields(); }
        finally { _clickedMapRoad = null; }
    }
}
