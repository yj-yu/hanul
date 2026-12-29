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
        private ulong? _firstRoad;

        internal void RememberFirstRoad(Vector2? press)
        {
            ulong frame = Engine.GetProcessFrames();
            _entryPress = press is { } at ? (at, frame) : null;
            _firstRoad = frame;
        }

        private bool RepeatsMapEntry(InputEvent input)
        {
            // Confirming an opening choice and stopping the walk share a
            // key. Discard confirmations queued during the crossing, without
            // delaying steering, Escape, saves or an unrelated pointer press.
            if (_firstRoad is { } road && input is InputEventKey { Pressed: true } key)
            {
                if (key is { Keycode: Key.E or Key.B or Key.Enter or Key.KpEnter,
                    CtrlPressed: false, ShiftPressed: false, AltPressed: false, MetaPressed: false }
                    && _scene.ExploringLocally && !_scene.CampaignOverlayOpen
                    && Engine.GetProcessFrames() - road <= 1)
                    return true;
                _firstRoad = null;
            }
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
        // Use the same placement as DrawHero even on the first frame of a
        // zoom, before the ink layer has drawn the traveller again.
        ResolveMarchMarkers();
        if (CanReopenPersonalField && !ExploringLocally && !_dragging && _selectedArmy < 0
            && _pickingMarchArmy < 0 && _pickingWaypointArmy < 0 && !_marchWaypoint.HasValue
            && MapFrame.HasPoint(point) && _run!.Hero is { } rider)
        {
            int from = World.LocationOf(rider);
            if ((uint)from < (uint)_regionPixels.Length && rider.TravelTo < _regionPixels.Length)
            {
                bool anchored = rider.TravelTo < 0;
                Vector2 feet = anchored ? StandingFeet(Screen(_regionPixels[from]))
                    : Screen(MapTravelPoint(from, rider.TravelTo, HeroLinkProgress(rider, from)));
                // The whole-map traveller has no overhead sign. A close tap
                // still resumes the road or ship without taking a nearby army.
                if (anchored || !ShowArmyBanners ? AtTraveller(feet, point) : RoadHeroBounds(feet).HasPoint(point))
                    return ReopenPersonalField();
            }
        }
        int here = MapWalkOrigin();
        if (here < 0 || !CanClickMapRoad(point)) return false;
        int to = PointedRoadTown(here, point);
        // The traveller can stand outside the settlement's pick radius.
        if (to < 0)
        {
            Vector2 feet = StandingFeet(_projectedRegions[here]);
            if (!AtTraveller(feet, point)) return false;
            to = here;
        }
        if (to != here && !KnownMapRoad(here, to)) return false;
        WalkFromAtlas(to == here ? -1 : to);
        return true;
    }

    // Sample the pin once. The atlas stops accepting picks as soon as the
    // field is visible, even in the frame that accepted the keystroke.
    private int PointedWalkDestination() =>
        !_waitingForMapPointer && !_swallowPerched && _swallowInk is { Visible: true }
        && _swallowTo == HoveredSwallowRoad() ? _swallowTo : -1;

    private void WalkFromAtlas(int destination)
    {
        if (_run is not { CanResumeWalk: true } run || _selectedArmy >= 0)
        {
            EnterMapFields(-1);
            return;
        }
        // An ordinary stop has no pin of its own. Keep an arriving tip or
        // market handoff on normal entry unless the player picked a road.
        if (_fieldView?.MapWaypost(run) is { } step && (step.Waypost != null || step.Escort != null || destination >= 0
            || (run.NewsArrival ?? run.TrackedMarketRoad)?.To != step.Region))
        {
            bool redirect = destination >= 0 && (step.Waypost is { } post && (post.Returning || post.Region != destination)
                || step.Escort is { } file && file.Offer.To != destination);
            ResumeLocalStep(redirect ? step with { Waypost = null, Escort = null } : step);
            if (WalkingField)
            {
                // Pinning this convoy's road can lead back to the file, but
                // cannot confirm its battle. V with no pin leaves it stopped.
                if (destination >= 0 && (step.Escort is not { } escort || escort.Offer.To != destination
                    || !_fieldView.BeginRallyWalk(escort.Offer))) _fieldView.FollowMapRoad(destination);
                return;
            }
        }
        EnterMapFields(destination);
    }

    // A directed exit from town owns the gate crossing until EnterFields returns.
    private bool _enteringMapFields;

    private void EnterMapFields(int destination)
    {
        _enteringMapFields = true;
        try { EnterFields(destination: destination); }
        finally { _enteringMapFields = false; }
    }
}
