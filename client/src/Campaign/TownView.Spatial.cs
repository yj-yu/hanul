using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private float? _beforeSpeechZoom;

    private float _focusBlend;
    private bool _manualFocus;
    private Vector2 _focusCentre;
    private Vector2 _streetLook;
    private Placed? _bearingDoor;
    private Vector2? _bearingMarket;
    private float _bearingPace;

    private bool ApproachingDoor => _walkingToPlaza && _pendingDoor?.Door != null && _walkPath.Count > 0;

    private float StreetDistanceLeft()
    {
        float progress = StreetProgress();
        return progress >= 0f && _streetDistances is { } distances
            ? distances[^1] - progress : _hero.DistanceTo(_walkPath[^1]);
    }

    private void FollowStreetDoor(TownSpatialView view, float delta)
    {
        var following = _streetNeighbour ?? (_pausedDoor is { Room: null } pause ? pause.Destination
            : ApproachingDoor && _firstWalkCaption == null && _pendingDoor is { Venue: not null } ? _pendingDoor : null);
        Vector2? goal = following?.Door is { } doorstep ? TileCentre(doorstep) : null;
        if (!goal.HasValue && _walkingToStall && _walkPath.Count > 0 && _stall is { } stall)
        {
            goal = _walkPath[^1];
            if (_bearingMarket != goal && !view.ArrivingOnStreet)
            {
                _bearingMarket = goal;
                if (!_manualFocus && !HasDetour && view.CanGuideGate)
                {
                    var time = _run!.Time;
                    _bearingPace = (_joinedWatch ? 41f : HeroSpeed) * (time.Running ? time.LocalWalkMultiplier : 1.28f);
                    var share = _joinedWatch ? _rice : null;
                    Vector2 giver = share != null && WatchSpeaker is { } leader
                        ? leader.Path.Count > 0 ? TileCentre(leader.Path[^1]) : leader.Position : goal.Value;
                    view.ApproachCounter(_hero, goal.Value, stall, giver, share?.Place, StreetDistanceLeft(), _bearingPace);
                }
            }
        }
        else _bearingMarket = null;
        // The same door survives an explicit stop and resume. Decide only
        // once, so Home or a drag cannot restart the pan on the next frame.
        if (following != _bearingDoor)
        {
            _bearingDoor = following;
            _bearingPace = 0f;
            if (following != null && goal is { } end && _streetNeighbour == null && !_pausedDoor.HasValue
                && !_manualFocus && !HasDetour && _walkPath[^1] == end)
            {
                var time = _run!.Time;
                _bearingPace = HeroSpeed * (time.Running ? time.LocalWalkMultiplier : 1.28f);
                view.ApproachStreetDoor(_hero, end, DoorOutward(following), StreetDistanceLeft(), _bearingPace);
            }
        }
        // If time speeds up mid-walk, keep the original camera speed.
        if (_bearingPace > 0f)
            view.FollowNextDoor(_hero, _manualFocus ? null : goal, _bearingPace * Mathf.Clamp(delta, 0f, .1f));
        else
            view.FollowNextDoor(_hero, goal);
    }

    // Read the paving the player can actually reach. A direct line to the
    // destination can run straight through a house on the inside of a bend.
    private Vector2 StreetAhead(float remaining)
    {
        Vector2 at = _hero;
        foreach (Vector2 step in _walkPath)
        {
            float distance = at.DistanceTo(step);
            if (distance >= remaining) return at.MoveToward(step, remaining);
            remaining -= distance;
            at = step;
        }
        return at;
    }

    // Only the unguided walk in from the gate may frame a guest who
    // reached a new doorstep while we were away. New input drops the look.
    private Npc? _servingInView;

    // Aim along the actual turns of a planned walk. Ease back to the feet
    // before dialogue. The same camera transform drives picking and signs.
    private Vector2 StreetLook(float delta, bool enabled)
    {
        if (!enabled)
        {
            _streetLook = Vector2.Zero;
            return _hero;
        }
        // Keep the near file in sight as the lane beyond the turn comes into view.
        Vector2 centre = ApproachingDoor
            ? _hero.Lerp(StreetAhead(2 * Tile).Lerp(StreetAhead(6 * Tile), 0.5f), 0.56f)
            : _hero.Lerp(StreetAhead(3 * Tile), 0.48f);
        if (_servingInView is { } cook && _zoom == StreetZoom && !Inside
            && ServingBowls(cook) && BowlsGiven(cook) < 2)
        {
            float glimpse = _walkPath.Count == 0 ? 1f
                : 1f - Mathf.SmoothStep(0f, 6 * Tile, StreetDistanceLeft());
            centre += ((cook.Position - centre) * .30f).LimitLength(3 * Tile) * glimpse;
        }
        // Keep the new watch in sight from the barracks steps. Actual
        // player movement and any other destination take priority.
        if (!_moving && !_walkingToPlaza && _walkPath.Count == 0 && !HasDetour)
        {
            foreach (var patrol in _patrols)
                if (patrol is { Relief: true, Travel: > 0 })
                {
                    centre = _hero.Lerp(patrol.Feet, .48f);
                    centre = _hero + (centre - _hero).LimitLength(36f);
                    break;
                }
        }
        // Before the first spatial frame the viewport is still hidden.
        // Start on the bend instead of panning into it from the flat map.
        _streetLook = SpatialActive
            ? _streetLook.Lerp(centre - _hero, 1f - Mathf.Exp(-6f * delta))
            : centre - _hero;
        return _hero + _streetLook;
    }

    // Use the same lens for sprites, signs and pointer hits throughout a conversation.
    // Manual zoom remains under player control until the next stop.
    private Vector2 StreetFocus(float delta)
    {
        Vector2? subject = MeasureFocus ?? (AtFoodStall ? _stall : _chatNpc?.Position);
        if (subject == null && SquareHost is { } host && !_moving && _walkPath.Count == 0
            && _hero.DistanceSquaredTo(host.Position) < 22 * 22 && !Building) subject = host.Position;
        if (subject == null && _hostTrip is { Walker: var neighbour } && !_moving && !Building
            && _walkPath.Count == 0 && (neighbour == _lastVisitor || neighbour.Path.Count > 0)
            && WithinMeetingGap(neighbour)) subject = neighbour.Position;
        if (subject == null && !Building && VisitedSill is { } bowl)
            subject = OnPorch(_houseVisit) is { } owner ? bowl.Lerp(owner.Position, .5f) : bowl;
        subject ??= DeliveryFocus();
        var walking = StreetPartner ?? WatchCompanion;
        // Leave room for the next turn and let a far traveller catch up
        // before moving in. Don't pull the hero off the bottom of the screen.
        if (subject == null && walking != null)
        {
            Vector2 gap = walking.Position - _hero;
            if (walking == WatchSpeaker && _watchCart is { Remaining: > 0 } convoy)
                gap = walking.Position.Lerp(convoy.Feet, .44f) - _hero;
            subject = _hero + gap.LimitLength(54f);
        }
        bool guided = ApproachingDoor || _houseWalk >= 0 || _walkPath.Count > 0
            && (_returningToLoad != null || _gateHost != null && _firstWalkCaption != null);
        if (!subject.HasValue && !guided) _manualFocus = false;
        bool auto = _spatialDetails != null && !TownSpatialView.SteadyCamera && !_manualFocus;
        bool leavingDoor = _focusBlend <= 0 && _beforeSpeechZoom.HasValue && !guided;
        float targetBlend = !subject.HasValue ? 0f : walking == null ? 1f : .68f;
        // The first town frame may come from either the deferred arrival
        // presentation or the ordinary movement pass. Avoid a second push-in.
        if (auto && (_arrivalPending || delta == 0f) && _waitingWelcome is { } waiting && subject == waiting.Position)
            _focusBlend = targetBlend;
        _focusBlend = auto ? Mathf.MoveToward(_focusBlend, targetBlend, delta * (walking == null ? 3.5f : 1.65f)) : 0;
        if (_focusBlend <= 0)
        {
            // Street and interior share the same saved player zoom. Never
            // carry a close approach into the next room or override the wheel.
            if (auto && (guided || leavingDoor) && (_beforeSpeechZoom ?? _zoom) == StreetZoom)
            {
                _beforeSpeechZoom ??= _zoom;
                // Walking away or pausing clears the path immediately. Relax
                // only the lens; leave the player free to turn on this frame.
                float near = guided ? 1f - Mathf.SmoothStep(2 * Tile, 8 * Tile, StreetDistanceLeft()) : 0f;
                _zoom = Mathf.Lerp(_zoom, StreetZoom * (1f + 0.25f * near), 1f - Mathf.Exp(-5f * delta));
                if (guided || _zoom - StreetZoom > 0.003f) return StreetLook(delta, true);
            }
            if (_beforeSpeechZoom.HasValue) _zoom = _beforeSpeechZoom.Value;
            _beforeSpeechZoom = null;
            return StreetLook(delta, auto);
        }

        _streetLook = Vector2.Zero;
        _beforeSpeechZoom ??= _zoom;
        float ease = _focusBlend * _focusBlend * (3f - 2f * _focusBlend);
        _zoom = Mathf.Min(2f, _beforeSpeechZoom.Value * (1f + 0.56f * ease));
        if (subject is { } focus) _focusCentre = focus;
        return _hero.Lerp(_focusCentre, 0.5f * ease);
    }

    private Npc? WatchCompanion => _joinedWatch && _walkingToPlaza && _walkPath.Count > 0 ? WatchSpeaker : null;

    private TownLayer? _spatialDetails;
    private readonly Dictionary<int, TownSpatialView.Building> _spatialBuildings = new();
    private readonly List<TownBillboard> _townBillboards = new();
    private readonly record struct TownBillboard(TownSprite Sprite, Rect2 Bounds, Vector2 Feet, Vector2 Offset);
    private bool _townSpatialDirty;
    private bool SpatialActive => Active && !Inside && _spatial is { Visible: true };

    internal TownSpatialView? ExplorationView => Visible ? CameraView : null;
    internal bool HasPostcardViewport => _spatial is { Visible: true };
    internal Image? PostcardImage() => HasPostcardViewport ? _spatial!.PostcardImage() : null;

    private static Vector2 BillboardFeet(Placed placed) => new(placed.Position.X + placed.Sprite.Width / 2f, placed.FeetY);

    private bool IsSpatialMesh(Placed placed) => placed.Fortification || placed.SpatialTree || placed.SpatialProp is not null
        || (placed.Lot is { } lot && _spatialBuildings.ContainsKey(lot.Id));

    // Both overlay canvases retain the original translation and scale; project positions before drawing.
    private Vector2 VisualPoint(Vector2 feet, Vector2 offset = default) =>
        (SpatialActive ? (_spatial!.GroundToView(feet) - _world!.Position) / _zoom : feet) + offset;

    private Vector2 PlacedVisualPoint(Placed placed, Vector2 point)
    {
        Vector2 feet = BillboardFeet(placed);
        if (SpatialActive && placed.Lot is { } lot && _spatialBuildings.TryGetValue(lot.Id, out var building))
        {
            return (_spatial!.ProjectHeight(building.Bounds.GetCenter(), building.RoofHeight) - _world!.Position) / _zoom;
        }
        return VisualPoint(feet, point - feet);
    }

    private Placed? VenueAtView(Vector2 screen)
    {
        // The nearest opaque surface owns this pixel. In particular a
        // private roof cannot pass a click on to the inn behind it.
        if (SpatialActive)
        {
            var front = _spatial!.StreetBuildingAt(screen, out bool covered);
            if (front is { } surface)
            {
                foreach (Placed door in _townDoors)
                    if (door.Lot is { } lot && _spatialBuildings.TryGetValue(lot.Id, out var house)
                        && house == surface)
                        return door;
                return null;
            }
            if (covered) return null;
        }

        Vector2 ground = ToWorld(screen);
        Placed? nearest = null;
        float bestDepth = float.MinValue;
        foreach (Placed placed in _townDoors)
        {
            var door = placed.Door!.Value;
            if (!SpatialActive)
            {
                if (new Rect2(placed.Position, placed.Sprite.Source.Size).HasPoint(ground))
                {
                    return placed;
                }
                continue;
            }

            Vector2 feet = BillboardFeet(placed);
            Vector2 projected = ToView(feet);
            bool hit;
            if (placed.Lot is { } lot && _spatialBuildings.ContainsKey(lot.Id))
            {
                // The threshold can lie outside the wall mesh. Keep its
                // target on the paving at the foot of the actual door.
                projected = ToView(TileCentre(door));
                hit = projected.DistanceTo(screen) <= 8f * _zoom;
            }
            else if (placed.Flat && placed.SpatialProp is not null && placed.Lot is { } flatLot)
            {
                Rect2 bounds = SpatialLotBounds(flatLot);
                projected = ToView(bounds.GetCenter());
                hit = bounds.HasPoint(ground) || ToView(TileCentre(door)).DistanceTo(screen) <= 10f * _zoom;
            }
            else
            {
                hit = new Rect2(projected + (placed.Position - feet) * _zoom, placed.Sprite.Source.Size * _zoom).HasPoint(screen);
            }
            if (hit && projected.Y > bestDepth)
            {
                nearest = placed;
                bestDepth = projected.Y;
            }
        }
        return nearest;
    }

    private Npc? NpcAtView(Vector2 screen, bool direct = false) => NpcAtView(screen, direct, out _);

    private Npc? NpcAtView(Vector2 screen, bool direct, out int slot)
    {
        slot = -1;
        if (StreetCaptionAt(screen)) return null;
        if (!SpatialActive)
        {
            if (_searchShift is { Person: var hand } && _workGear.TryGetValue(hand, out var gear)
                && gear.Slot < 0 && ShowsWorkGear(hand) && BowlInk(gear, ToWorld(screen))
                && FlatGearVisible(hand, ToWorld(screen), screen)) return hand;
            if (_hostTrip is { Walker: var walker } && (RoadBundleAt(walker, screen) || HostLanternAt(walker, screen)))
                return walker;
            if (FlatBowlOwner(screen) is { } walkerWithBowl) return walkerWithBowl;
            if (FlatRiceOwner(screen) is { } carrier) return carrier;
            if (direct) return null;
            return TryPurseOwner(screen, out var owner) ? owner : NpcAt(ToWorld(screen));
        }
        if (_streetNpcSlots.Count == 0) return null;
        slot = _spatial!.StreetSpriteAt(screen, direct);
        return _streetNpcSlots.TryGetValue(slot, out var npc) && !npc.Indoors && _npcs.Contains(npc)
            && !_conversationCutaway.Contains(npc) ? npc : null;
    }

    // Keep the gate landing clear of decorative canopies. Planted lots retain their own geometry.
    private static bool GatePlanter(Placed tree, Vector2? landing)
    {
        const float radius = 2.5f * Tile;
        return landing is { } gate && BillboardFeet(tree).DistanceSquaredTo(gate) < radius * radius;
    }

    private IEnumerable<TownSpatialView.Prop> SpatialProps(Vector2? landing)
    {
        foreach (var placed in _placed)
        {
            if (placed.SpatialProp is not { } name || placed.SpatialTree && !GatePlanter(placed, landing))
                continue;
            var prop = new TownSpatialView.Prop(placed.SpatialTree ? "sq_planter" : name, BillboardFeet(placed));
            if (placed.Lot is { } lot)
            {
                Rect2 bounds = SpatialLotBounds(lot);
                prop = new(name, new Vector2(bounds.GetCenter().X, bounds.End.Y - 2f), bounds);
            }
            if (_streetSurvey is { } approach)
            {
                // A loose handcart must not replace a measured stall on the verge.
                if (placed.Lot == null && name == "ok_ox_cart" && approach.RackFoot is { } rack
                    && approach.ToField(prop.Feet).DistanceSquaredTo(rack) < 32 * 32) continue;
                // Reuse the measured bed, including the seed determined by
                // its new corners. A missing patch was entirely on the road.
                if (prop.IsCrop && approach.RoadsideBeds != null
                    && approach.RoadsideBeds.TryGetValue(prop, out var bed))
                {
                    if (bed.HasValue) yield return bed.Value;
                    continue;
                }
                if (placed.Lot == null && approach.ApproachesGate(prop.Feet)
                    && name is "ok_shrine" or "ok_field_hut" or "sq_pergola")
                {
                    if (!approach.HasGateFurniture(prop)) continue;
                }
                else if (placed.Lot == null && (approach.Fork.Overlaps(prop.Feet, prop.IsCrop ? 21f : 9f)
                    || approach.NearGatePost(prop.Feet, 12f)))
                    continue;
            }
            yield return prop;
        }
    }

    private Rect2 SpatialLotBounds(Hanul.Sim.Campaign.TownLot lot)
    {
        StructureDef def = _defs[lot.Structure];
        (int width, int depth) = Hanul.Sim.Campaign.TownPlan.Footprint(def.Width, def.Depth, lot.Facing);
        return new Rect2(lot.X * Tile, lot.Y * Tile, width * Tile, depth * Tile);
    }

    private IReadOnlyList<TownSpatialView.Building> SpatialBuildings(string roofStyle, Vector2? landing,
        List<(TownLot? Lot, string? Venue)>? lots = null)
    {
        _spatialBuildings.Clear();
        var buildings = new List<TownSpatialView.Building>();
        foreach (Placed placed in _placed)
        {
            if (placed.SpatialTree)
            {
                if (GatePlanter(placed, landing))
                {
                    continue;
                }
                Vector2 feet = BillboardFeet(placed);
                if (_streetSurvey is { } approach
                    && (approach.Fork.Overlaps(feet, 11f) || approach.NearGatePost(feet, 12f))) continue;
                buildings.Add(new TownSpatialView.Building(new Rect2(feet, Vector2.Zero), StructureShape.Tree,
                    Hanul.Sim.Campaign.Facing.South, roofStyle));
                lots?.Add((null, null));
                continue;
            }
            if (placed.Lot is not { } lot || placed.SpatialProp is not null)
            {
                continue;
            }
            StructureDef def = _defs[lot.Structure];
            if ((def.Decor || placed.Flat) && def.Shape is not (StructureShape.Tree or StructureShape.Garden or StructureShape.Pavilion))
            {
                continue;
            }
            var building = new TownSpatialView.Building(SpatialLotBounds(lot), def.Shape, lot.Facing, roofStyle);
            _spatialBuildings.Add(lot.Id, building);
            buildings.Add(building);
            lots?.Add((lot, placed.Venue));
        }
        return buildings;
    }

    private IReadOnlyList<TownSpatialView.Chimney> SpatialChimneys()
    {
        var sources = new List<TownSpatialView.Chimney>();
        foreach (Placed placed in _placed)
        {
            if (placed.Lot is not { } lot || !_spatialBuildings.TryGetValue(lot.Id, out var building) ||
                building.Open || building.Civic || building.RoofStyle is "felt" or "palm")
            {
                continue;
            }

            TownSpatialView.ChimneyKind? kind = placed.Venue switch
            {
                "smithy" => TownSpatialView.ChimneyKind.Forge,
                "tavern" => TownSpatialView.ChimneyKind.Kitchen,
                _ when building.Shape is
                    StructureShape.House or StructureShape.Townhouse or StructureShape.Mansion => TownSpatialView.ChimneyKind.Home,
                _ => null,
            };
            if (kind is { } sourceKind)
            {
                sources.Add(new TownSpatialView.Chimney(building.Bounds.GetCenter(), building.RoofHeight, sourceKind));
            }
        }

        Vector2 plaza = new Vector2(_plan!.CenterX * Tile, _plan.CenterY * Tile);
        return sources.OrderByDescending(source => source.Kind != TownSpatialView.ChimneyKind.Home)
            .ThenBy(source => source.Feet.DistanceSquaredTo(plaza)).Take(8).ToArray();
    }

    private float _headerRight = Width - 1f;

    internal void PlaceHeader(float right)
    {
        _headerRight = right;
        DockBuilderNote();
        PlaceTownGuide();
        FitTownHeader();
    }

    private TownStyleDef? PresentStreetGeometry(TownSpatialView view, bool prepare = false)
    {
        CampaignWorld world = _run!.World;
        Region region = world.RegionData(_region);
        TownStyleDef? style = world.Content.TownStyleOf(region.Culture);
        TownPlan plan = _plan!;
        Vector2? landing = plan.Walled ? RoadLanding(2) : null;
        view.Present(plan, _ground!, Tile, SpatialBuildings(style?.Roof ?? "curved_tile", landing), SpatialProps(landing),
            GroundAtlas?.Tile(region.Terrain.ToString().ToLowerInvariant()), style, _light, region.Terrain, _region,
            _streetSurvey, prepare);
        if (!prepare) view.ShowGateFork(_streetSurvey);
        return style;
    }

    private void PresentSpatialTown(TownSpatialView view)
    {
        var style = PresentStreetGeometry(view);
        view.ShowGatePosts(_streetSurvey);
        view.ShowTownFloodPools(_floodPools);
        view.PresentTownChimneys(SpatialChimneys());
        view.PresentTideStaff(_tideStaff?.Foot);
        if (_gateFlags.Count > 0)
        {
            var buildings = new List<TownSpatialView.Building>();
            var gates = new List<Vector2>();
            foreach (GateFlag flag in _gateFlags)
            {
                if (_spatialBuildings.TryGetValue(flag.Lot, out TownSpatialView.Building building))
                {
                    buildings.Add(building);
                }
                else if (flag.Gate is { } gate)
                {
                    gates.Add(gate);
                }
            }
            view.PresentTownCrests(TownHeraldry(), buildings, gates, style?.Wall == "wagon");
        }
        // Live work-yard and relief props have spatial meshes. The sprite-only set changes with the town layout.
        _townBillboards.Clear();
        foreach (Placed placed in _placed)
        {
            if (IsSpatialMesh(placed))
            {
                continue;
            }

            TownSprite sprite = placed.Sprite;
            Vector2 feet = BillboardFeet(placed);
            _townBillboards.Add(new TownBillboard(sprite, new Rect2(placed.Position, sprite.Source.Size), feet,
                new Vector2(0f, placed.Position.Y + sprite.Height / 2f - feet.Y)));
        }
        _townSpatialDirty = false;
        _streetReady = true;
    }

    private TownSpatialView AttachSpatialTown(TownLayer details)
    {
        var view = new TownSpatialView { Visible = false };
        AddChild(view);
        MoveChild(view, _roomSpatial?.GetIndex() ?? details.GetIndex());
        return view;
    }

    private TownSpatialView CreateSpatialTown(TownLayer details)
    {
        var view = AttachSpatialTown(details);
        view.ShowCityWorkYard(_cityWorkNotice is null ? null : _cityWorkSite, _yardStage, _yardLacking < 0);
        view.ShowReliefCargo(_reliefSite, ReliefSceneCrisis);
        PresentSpatialGarlands(view);
        return view;
    }

    private void UpdateSpatialTown(Vector2 offset, float hour, float delta)
    {
        if (_streetSpeaker == null) PlaceTownGuide();
        else _townGuideButton?.Hide();
        if (_spatialDetails is not { } details)
        {
            return;
        }

        bool roomActive = Inside;
        bool active = !roomActive;
        bool layoutChanged = false;
        if (roomActive && _roomPresented && _townSpatialDirty)
            PrepareStreetOutside(details);
        if (roomActive && !_roomPresented)
        {
            PrepareSpatialRoom(details);
            if (_loadedRoomTurn != 0)
            {
                _roomSpatial!.RestoreLocalTurn(_loadedRoomTurn);
                _loadedRoomTurn = 0;
            }
        }
        if (active)
        {
            EndStreetOutside();
            _spatial ??= CreateSpatialTown(details);
            layoutChanged = _townSpatialDirty;
            if (layoutChanged)
            {
                PresentSpatialTown(_spatial);
            }
            if (_loadedStreetTurn != 0)
            {
                _spatial.RestoreLocalTurn(_loadedStreetTurn);
                _loadedStreetTurn = 0;
            }
            // Only a real step outside places the returning camera, even
            // if the street was already built while the player slept.
            if (_doorExitView is { } step)
            {
                _doorExitView = null;
                if (_roomSpatial is { } room && IncomingGate == null && !TownSpatialView.SteadyCamera)
                {
                    _spatial.AlignRoomExit(step.Door, step.Outward, room, NextDoorView(step.Door));
                    _spatial.ReturnFromRoom(step.Door, step.Pixel, step.PixelsPerUnit);
                }
            }
            UpdateLetterTable(_spatial, layoutChanged);
            _spatial.ShowWardLights(_shownTestimony, _spatialBuildings, layoutChanged,
                Daylight.IsNight(hour) && !GameOptions.LowGraphics, Building);
        }
        _spatial?.SetActive(active, insideBuilding: roomActive);
        _roomSpatial?.SetActive(roomActive);
        details.Visible = true;
        if (roomActive)
        {
            _bearingDoor = null;
            ReleaseStreetFrame();
            DrawSpatialRoom(_roomSpatial!, hour, delta);
            RefreshTownPointer(_roomSpatial!);
            details.Position = offset;
            details.Scale = new Vector2(_zoom, _zoom);
            details.QueueRedraw();
            return;
        }
        if (!active || _spatial is not { } view)
        {
            return;
        }

        AdvanceRoomPreview(details, hour);
        view.ShowFoodStall(_stall, _basket.Filled, _basket.Shortage, cargo: MarketDisplay,
            raised: _watchTrail is { Report: { Won: true, Grain: > 0 } });
        view.ExchangeFoodParcel(AtFoodStall ? _stall : null, _hero, _givingParcel, _parcelTime);
        view.SetTownSeason(_snowGround, _snow, _wetness, _puddles);
        view.UpdateNightMarket(_hero, hour, _wetness, Building);
        view.SetTownSmokeHour(hour);
        view.UpdateTideStaff(_run!.World.Tide);
        string? season = SeasonOverride ?? _run?.World.CurrentSeason?.Id;
        view.UpdateAutumnLeaves(season);
        view.SetRegionalBackdropSeason(season);
        view.SetStreetNorth(-90f * (_landGate?.Inward.X ?? 0));
        var sun = TownSpatialView.LightOnStreet(hour, _grade);
        float moon = sun.Moon;
        view.SetGateLights(moon, hour);
        Vector2 walk = _walkPath.Count > 0 && !InnOpen ? _walkPath[0] - _hero : Vector2.Zero;
        view.UpdateWayfinder(_hero, walk, moon, Building || _settled.HasValue);
        view.ShowBedding(_settled.HasValue ? _hero : null, outside: true);
        ShowBoard(view, moon);
        ShowPointedSill(view, moon);
        view.SetOutdoorNightAmbient(moon);
        view.SetMarketMoon(moon);
        view.SetSkyMoon(_run!.World.MoonCycleDay, hour);
        if (IncomingGate is { } frame)
        {
            IncomingGate = null;
            if (_watchCart is { } arriving) arriving.Roll += frame.WheelTravel;
            view.ContinueThroughGate(_hero, AlignEntrance(frame));
        }
        view.TrackQuietGate(_hero);
        FollowStreetDoor(view, delta);
        float lens = FrameStreetConversation(view, delta);
        FrameStreetMarket(view, delta);
        // Look over the eaves gradually on a shared walk. Keep the lane
        // visible as the two walkers turn to speak in the same place.
        var partner = StreetPartner ?? WatchCompanion ?? _framedSpeaker;
        float cover = 0f;
        if (partner != null && !_manualFocus && !Building && !TownSpatialView.SteadyCamera)
        {
            Vector2 front = view.StreetForeground;
            Vector2 centre = _hero.Lerp(partner.Position, .5f);
            foreach (var house in _spatialBuildings.Values)
            {
                if (house.Open) continue;
                var obstruction = house.Bounds.Grow(6f);
                for (int steps = 1; steps <= 4; steps++)
                {
                    if (!obstruction.HasPoint(centre + front * (steps * 10f))) continue;
                    cover = Math.Max(cover, (5 - steps) * .25f);
                    break;
                }
            }
        }
        view.LiftOverEaves(cover, delta);
        StageWatchTrail(view);
        view.ShowHouseTracks(VisibleHousePath(0), VisibleHousePath(1));
        bool moving = _moving || partner is { Moving: true } || (_unloadingPack && _unpack < 1f)
            || WatchSpeaker is { Moving: true } || _searchShift is { Person.Moving: true }
            || _watchCart is { Resting: false } || _fishVisit is { Carrying: true };
        // Only the overlay canvases need the rounded translation. Follow the
        // continuous street position, including at a fractional walking speed.
        Vector2 cameraOffset = Building ? offset : -_camera * _zoom;
        bool staged = view.BeginFrame(cameraOffset, lens, sun.Paving, hour, delta, _wetness, moving, stageOnIdle: Building);
        if (staged)
        {
            StageNewsWing(view, delta);
            StageSpatialStreet(view, sun.Tint, sun.People, moon);
        }
        var previousDoor = _pointedDoor;
        bool previousBoard = _pointedBoard;
        RefreshTownPointer(view, staged, layoutChanged);
        if (_pointedDoor != previousDoor) ShowPointedSill(view, moon);
        if (_pointedBoard != previousBoard) ShowBoard(view, moon);
        details.Position = offset;
        details.Scale = new Vector2(_zoom, _zoom);
        details.QueueRedraw();
    }

    private void ShowPointedSill(TownSpatialView view, float moon)
    {
        var entrance = _pendingDoor ?? _pointedDoor ?? InvitedEntrance ?? (_walkPath.Count == 0 ? _atDoor : null);
        if (!Building && entrance is { Lot: { } lot, Door: not null } && _spatialBuildings.TryGetValue(lot.Id, out var facade))
            view.ShowSill(facade, VenueDoor(entrance), DoorOutward(entrance), moon);
        else
            view.ShowSill(null);
    }

    private void StageSpatialStreet(TownSpatialView view, Color tint, Color actorTint, float moon)
    {
        view.SetSideGateOwner(_run!.World, _run.World.Regions[_region].Owner);
        Vector2? subject = _fishVisit is { Carrying: true } dinner ? dinner.Cook!.Position
            : _fishVisit is { Empty: false } table && table.Centre.DistanceTo(_hero) < 52f ? table.Centre
            : _chatNpc?.Position ?? _lanternWalk?.Bearer.Position;
        float radius = subject == _fishVisit?.Centre ? 38f : 22f;
        bool standard = false;
        Vector2? waitingTrader = null;
        Npc? watchHand = null;

        // The gate and the two ends of the file can be on different depth
        // planes. Aim at the actual bearer, even when the hero turns first.
        void FrameWatch(Npc bearer)
        {
            subject = bearer.Position;
            standard = HasWatchLoad(bearer);
            radius = standard ? 33f : 24f;
            if (_watchParty.Count > 1) watchHand = _watchParty[^1];
        }

        if (_framedSpeaker is { } speaker)
        {
            subject = speaker.Position;
            radius = 25f;
        }
        else if (!Building && WalkingToContact && _pendingNpc is { Indoors: false } contact
            && contact.Position.DistanceSquaredTo(_hero) < 96f * 96f)
        {
            subject = contact.Position;
            radius = 30f;
        }
        else if (_errandWalk is { Leader.Indoors: false } errand && !Building)
        {
            // Keep the carrier's hand visible one bend ahead of the hero.
            subject = errand.Leader.Position;
            radius = 24f;
        }
        else if ((_companyDeparting || _companyEntering || (subject == null && _returnPost != null))
            && _companySize > 0 && !Building)
        {
            // Anchor the cutaway to the bearer even when a narrow lane
            // stretches the tail around a corner or out of the gate.
            standard = true;
            Vector2 bearer = _companyFile[0].Feet;
            subject = bearer;
            radius = Math.Min(48f, 41f + bearer.DistanceTo(_companyFile[_companySize - 1].Feet) * .25f);
        }
        else if (!Building && MeasureFocus is { } rice)
        {
            // The last bend can pass a different house. Keep the opening
            // over the hands once the last sack has reached the counter.
            subject = rice;
            radius = 37f;
            if (_watchParty.Count > 1) watchHand = _watchParty[^1];
            if (_watchTrail?.Depot is { } bay && rice.DistanceTo(bay) < 54f)
            {
                subject = rice.Lerp(bay, .4f);
                radius = 32f + rice.DistanceTo(bay) * .4f;
            }
        }
        else if (subject == null && !Building && WatchCompanion is { } watchLeader)
        {
            FrameWatch(watchLeader);
        }
        else if (subject == null && !Building && VisitedSill is { } bowl)
        {
            subject = OnPorch(_houseVisit) is { } owner ? bowl.Lerp(owner.Position, .5f) : bowl;
            radius = 35f;
        }
        else if (subject == null && !Building && NearWatchTrace(out var paving))
        {
            // Keep the turn at the gate open when the last walker is
            // already around the corner and the roof would hide the prints.
            subject = paving;
            radius = 34f;
            watchHand = WatchSpeaker;
            // The last searcher walks towards the arch. The lamps are
            // on its inner shoulder, often behind a different eave.
            if (_watchTrail is { Report.Won: false, Depot: { } lamps } && lamps.DistanceTo(_hero) < 60f)
            {
                subject = lamps.Lerp(paving, .35f);
                radius = Math.Min(54f, 31f + lamps.DistanceTo(paving) * .4f);
            }
        }
        else if (WatchSpeaker is { } lead && (subject == null || _chatNpc == lead) && !AtFoodStall)
        {
            FrameWatch(lead);
        }
        else if (subject == null && !Building && _board is { } board && (_pendingBoard || _atBoard && _walkPath.Count == 0))
        {
            // Only open the eave after a choice. Hovering must never
            // move the surface the player is about to click.
            subject = board;
            radius = 26f;
        }
        else if (_stall is { } counter && (AtFoodStall || _walkingToStall))
        {
            subject = counter;
            radius = 28f;
            var freight = (_unloader ?? _cartPorter) is { Indoors: false } porterAtStall ? porterAtStall.Position : _deliveryAt;
            if (_personalLoad && freight is { } goods && counter.DistanceSquaredTo(goods) < 92 * 92)
            {
                subject = counter.Lerp(goods, .5f);
                radius = Math.Min(60f, 22f + counter.DistanceTo(goods) * .5f);
            }
        }
        else if (subject == null && !Building && _pendingDoor == null && InvitedEntrance is { Door: not null } invited)
        {
            // The host waits beside the entrance. Reveal the real last step
            // before the choice, using the same opening as the walk inside.
            subject = VenueDoor(invited);
            radius = 34f;
        }
        else if (subject == null && !Building && _vanguard is { } guard && (OnSquareRoad || CanJoinSquareGuide || CanJoinTrader))
        {
            // Roof cuts depend on depth. A midpoint can be behind both
            // eaves, so keep each waiting party in its own opening.
            bool traderOnly = FollowingTrader || !OnSquareRoad && !CanJoinSquareGuide;
            subject = traderOnly ? _secondTrader!.Feet : guard.Feet;
            standard = !traderOnly && !IsMarketGuide;
            radius = standard ? 44f : 27f;
            if (!traderOnly && CanJoinTrader) waitingTrader = _secondTrader!.Feet;
        }
        else if (subject == null && ApproachingDoor)
        {
            // Open only foreground roofs. The standard crosses the arch
            // first, then the sentries and threshold come into view.
            float left = StreetDistanceLeft();
            if (left <= 4 * Tile)
            {
                subject = _walkPath[^1];
                radius = 34f * (1f - Mathf.SmoothStep(2 * Tile, 4 * Tile, left));
            }
            else if (_companySize > 0)
            {
                subject = _companyFile[0].Feet;
                radius = 34f * Mathf.SmoothStep(4 * Tile, 6 * Tile, left);
            }
        }
        else if (subject == null && HasDetour && _companySize > 0 && !Building)
        {
            // A pause at the arch should not drop the standard behind its roof.
            subject = _companyFile[0].Feet;
            radius = 34f;
        }
        if (subject == null && !Building && (_pendingNpc ?? _approachingLead?.Speaker) is { Indoors: false } onFoot)
        {
            subject = onFoot.Position;
            radius = 22f;
        }
        if (subject == null && !Building && _searchShift is { Person: var searcher }
            && searcher.Position.DistanceSquaredTo(_hero) < 86 * 86)
        {
            subject = searcher.Position;
            radius = 26f;
        }
        if (_searchShift is { Working: false } returning && subject == returning.Person.Position)
        {
            // The pennant rises above the hat, including around a bend.
            standard = true;
            radius = Math.Max(radius, 31f);
        }
        var lunchStand = PrepareLunchTool();
        var workLamp = PrepareWorkLamp();
        // Let the foreground eave open over the nearest item by the sill.
        if (subject == null && !Building)
        {
            float nearest = 46f * 46f;
            if (lunchStand?.Feet is { } peg && peg.DistanceSquaredTo(_hero) < nearest)
            {
                nearest = peg.DistanceSquaredTo(_hero);
                subject = peg;
                radius = 24f;
            }
            if (workLamp?.Feet is { } lampAt && lampAt.DistanceSquaredTo(_hero) < nearest)
            {
                nearest = lampAt.DistanceSquaredTo(_hero);
                subject = lampAt;
                radius = 24f;
            }
            foreach (var doorstep in _doorBowls)
            {
                if (doorstep is not { } sill) continue;
                float distance = sill.DistanceSquaredTo(_hero);
                if (distance >= nearest) continue;
                nearest = distance;
                subject = sill;
                radius = 24f;
            }
        }
        // Keep the hands clear of foreground roofs once the follow ends.
        if (subject == null && !Building && _hostTrip is { Walker: var server }
            && ServingBowls(server) && server.Position.DistanceSquaredTo(_hero) < 88 * 88)
        {
            subject = _passing == null ? server.Position : server.Position.Lerp(_passing.Walker.Position, .5f);
            radius = 33f;
        }
        if (subject == null && !Building && SquareHost is { Indoors: false } host)
            subject = host.Position;
        if (subject == null && DeliveryFocus() is { } handoff)
        {
            subject = handoff;
            radius = 33f;
        }
        // Match the invitation on screen. Once follow starts the errand
        // walk above keeps the same shoulder clear around the next corner.
        if (subject == null && !Building && CanHearCall && DepartingHost is { } departing)
            subject = departing.Position;
        if (subject == null && !Building && _caller is { Watch: null, Speaker.Indoors: false } call
            && !_heardCall && CanHearCall && _npcs.Contains(call.Speaker))
        {
            subject = call.Speaker.Position;
            radius = 20f;
        }
        if (subject == null && !Building && WaitingByGate is { } former)
            subject = former.Position;
        if (subject == null && !Building && NearbyGateWatch() is { } post)
        {
            subject = post;
            radius = 41f;
        }
        Vector2? wagon = _watchCart is { } cart && cart.Feet.DistanceSquaredTo(_hero) < 100 * 100
            ? cart.Feet : null;
        float spareRadius = 23f;
        Vector2? spare = waitingTrader;
        // A square can have two guides calling from different streets. Keep
        // the person we just met in sight, including their hand and the pause
        // at the next door. Never take the opening from a moving cart or file.
        if (!Building && wagon == null && !OnSquareRoad && !_moving && _walkPath.Count == 0
            && _framedSpeaker == null && !Chatting && CanHearCall)
        {
            var neighbour = _gateHost ?? DepartingHost ?? _nearNpc;
            if (neighbour is { Indoors: false } && neighbour.Position != subject
                && (neighbour == _gateHost || neighbour == _hostTrip?.Walker || neighbour == _lastVisitor)
                && neighbour.Position.DistanceSquaredTo(_hero) < 88 * 88)
            {
                spare = neighbour.Position;
                spareRadius = 24f;
            }
        }
        if (spare == null && wagon == null)
            spare = MarketHandsInSight(out spareRadius) ?? WaitingHandInSight(subject, out spareRadius);
        // The axle already has its own opening. When the street admits
        // porters instead, use that same slot for the last sack or lamp.
        if (!Building && wagon == null && spare == null)
        {
            // From one tile outside the gate the three searchers can be
            // three, five and seven tiles away. Reveal the middle lamp
            // until the last one enters the same range.
            if (watchHand != null && _watchParty.Count > 2 && watchHand == _watchParty[^1]
                && watchHand.Position.DistanceSquaredTo(_hero) >= 100 * 100)
                watchHand = _watchParty[^2];
            if (watchHand is { Indoors: false } hand && hand.Position.DistanceSquaredTo(_hero) < 100 * 100)
            {
                spare = hand.Position;
                spareRadius = HasWatchLoad(hand) ? 28f : 23f;
            }
            else if (_watchCart is { } convoy && _chatNpc == null && subject is { } centre
                && centre.DistanceSquaredTo(convoy.Feet) < 92 * 92
                && (WatchCompanion != null || MeasureFocus != null || NearWatchTrace(out _)))
                wagon = convoy.Feet;
        }
        view.RevealStreet(Building ? null : _hero, -PersonSpriteOffset.Y * PersonScale, subject, radius, standard, wagon, spare, spareRadius);
        Rect2 visible = view.VisibleGround(110f);
        StageTownBillboards(view, visible, tint);
        _firstMovingSprite = view.StreetSpriteCount;
        _basketHits.Clear();
        _purseHits.Clear();
        _streetNpcSlots.Clear();
        _offeredMeasureSlot = -1;
        _stackSlot = -1;
        Array.Fill(_sillSlots, -1);
        _roadBundleSlot = -1;
        _hostLanternFrame = null;
        _riceCarrierSlot = -1;
        _warmBowls.Clear();
        ClearWorkGear();
        int partnerSlot = -1;
        view.BeginMarketLoads();
        PrepareConversationCutaway(view);
        bool HiddenForConversation(Npc npc) => npc != _framedSpeaker && CoversConversation(view, npc.Position)
            && npc.Role == NpcRole.Folk && !npc.PaidMarketStand.HasValue && OnOrdinaryRoute(npc);
        float lift = !Building && !SackOnShelf && _unloader is { } worker ? DeliveryLift(worker) : CartStreetLift;
        bool CarryingDelivery(Npc npc) => npc == (_unloader ?? _cartPorter) && !SackOnShelf && lift > 0f;

        // Resolve the projected hand once, before either the guide or the
        // traveller is drawn. Both now sample the same lamp on the same step.
        Npc? lightOwner = _gateHost ?? (_showingCart ? _unloader : _checkingShelf ? _cartPorter : _hostTrip?.Walker);
        Vector2? flame = null;
        (bool Left, bool Rear) litFacing = default;
        (ImageTexture? Sheet, Rect2 Source) litArt = default;
        if (!Building && moon > 0 && lightOwner is { Indoors: false } holder && visible.HasPoint(holder.Position)
            && !InWatch(holder) && (HoldingHostLight(holder) || CartLamp(holder))
            && !HiddenForConversation(holder) && !CarryingDelivery(holder))
        {
            litFacing = StreetFacing(holder);
            litArt = SpatialStreetArt(holder, litFacing.Rear);
            if (litArt.Sheet != null)
            {
                bool hand = LampHand(view, holder, litFacing.Left);
                flame = view.SetHandLight(holder.Position, HostLanternOffset(holder, hand).X);
            }
        }
        float warmth = 0f;
        if (_shownTestimony is { } shift && !Building && view.MarketMoon > 0)
        {
            int missing = shift.Hands - shift.Diverted;
            warmth = view.MarketMoon * (0.64f - 0.07f * missing);
        }

        if (!Building)
            for (int i = 0; i < _doorBowls.Length; i++)
                if (_doorBowls[i] is { } at && visible.HasPoint(at))
                {
                    var pottery = DoorBowlArt(i);
                    view.ShowRiceMeasure(pottery, at, pottery.GetHeight() * .5f, 1f,
                        HandLoadTint(ByLamplight(at, actorTint)), null, false, 1f);
                    if (i == 2) _stackSlot = view.StreetSpriteCount - 1;
                    else _sillSlots[i] = view.StreetSpriteCount - 1;
                }

        int residents = view.StreetSpriteCount;
        StageStand(lunchStand);
        StageStand(workLamp);
        void StageStand(DoorStand? stand)
        {
            if (stand is not { Feet: { } standAt, Art: var tool } || !visible.HasPoint(standAt)) return;
            stand.Slot = view.StreetSpriteCount;
            view.ShowRiceMeasure(tool, standAt, tool.GetHeight() * .5f, 1f,
                HandLoadTint(ByLamplight(standAt, actorTint)), null, false, 1f);
        }
        DrawShiftSign(view, null);
        view.HideSearchLeadGlow();
        bool hostLit = false;
        TownSpatialView.DeliveryGrip? deliveryHand = null;
        foreach (Npc npc in _npcs)
        {
            if (!npc.Indoors && visible.HasPoint(npc.Position))
            {
                if (HiddenForConversation(npc))
                {
                    _conversationCutaway.Add(npc);
                    continue;
                }
                if (npc.PaidMarketStand.HasValue)
                {
                    Npc? partner = MarketCoworker(npc);
                    if (partner is null || npc.Id < partner.Id || partner.Indoors || !visible.HasPoint(partner.Position))
                    {
                        Vector2 at = MarketLoadPosition(npc, partner, out Vector2 outward);
                        view.PlaceMarketLoad(at, outward, MarketSackLift(npc, partner), SharedGrainLoad(npc, partner));
                    }
                }

                bool holding = flame.HasValue && npc == lightOwner;
                var (left, rear) = holding ? litFacing : StreetFacing(npc);
                var (sheet, source) = holding ? litArt : SpatialStreetArt(npc, rear);
                Color lit = ByLamplight(npc.Position, actorTint);
                if (_framedSpeaker != null)
                    lit = npc == _framedSpeaker ? lit.Lerp(new Color(1.18f, 1.04f, .89f), .47f * moon)
                        : lit.Darkened(.25f);
                if (_fishVisit is { Dining: true } meal && (npc == meal.Cook || npc == meal.Guest) && _run!.World.IsNight)
                    lit = lit.Lerp(new Color("#ffe0bd"), 0.36f);
                bool porter = InWatch(npc);
                bool lanternGuide = CartLamp(npc);
                bool carriesLantern = (HoldingHostLight(npc) || lanternGuide) && !Building && !porter && sheet != null;
                bool carrying = CarriesTablewareOrRice(npc);
                if (porter || npc == _rice?.Neighbour || carrying || Collecting(npc) != null || npc == _searchShift?.Person)
                    lit = lit.Lerp(new Color("#ffe1b4"), 0.35f * moon);
                StageSpatialPerson(view, sheet, source, npc.Position, left, lit);
                if (sheet != null)
                {
                    int slot = view.StreetSpriteCount - 1;
                    _streetNpcSlots[slot] = npc;
                    if ((StreetPartner ?? WatchCompanion) == npc) partnerSlot = slot;
                }
                if (CarryingDelivery(npc) && sheet != null)
                {
                    deliveryHand = new(npc.Position, left, npc.Walked, npc.Moving);
                    continue;
                }
                bool basket = sheet != null && HasBasket(npc);
                if (basket) StageBasket(view, npc, npc.Position, left, rear);
                if (porter && sheet != null && HasWatchLoad(npc))
                {
                    // Pick visible sacks and lanterns with their owner, even on
                    // the last displayed frame in low graphics mode.
                    int loadSlot = view.StreetSpriteCount;
                    view.ShowPorter(npc.Position, CarryGrain, npc == WatchSpeaker);
                    if (view.StreetSpriteCount > loadSlot) _streetNpcSlots[loadSlot] = npc;
                }
                else if (carriesLantern)
                {
                    // Raise the light in the outside hand when facing the traveller.
                    bool hand = LampHand(view, npc, left);
                    view.ShowHostLantern(HostLantern, npc.Position, HostLanternOffset(npc, hand), hand);
                    // The lamp and bundle are separate visible surfaces. A
                    // cart light or the initial greeting still belongs to talk.
                    int lampSlot = view.StreetSpriteCount - 1;
                    _streetNpcSlots[lampSlot] = npc;
                    if (!lanternGuide && npc != _gateHost && _hostTrip is { } trip && trip.Walker == npc)
                        _hostLanternFrame = new(trip, lampSlot);
                    if (npc == _gateHost && _run!.ArrivedTogether(npc.Id, _region) || CarriesRoadBundle(npc))
                    {
                        FieldView.ShowTravelPack(view, this, npc.Position, hand);
                        _roadBundleSlot = view.StreetSpriteCount - 1;
                        _streetNpcSlots[_roadBundleSlot] = npc;
                    }
                    else if (!lanternGuide && HasSupperBowl(npc))
                    {
                        ShowSupperBowl(view, this, npc.Position, hand, npc.Position.DistanceTo(_hero));
                        _streetNpcSlots[view.StreetSpriteCount - 1] = npc;
                    }
                    hostLit = true;
                }
                else if (sheet != null && !Building && !porter && CarriesRoadBundle(npc))
                {
                    // After the greeting the pack follows the walker's projected turn.
                    FieldView.ShowTravelPack(view, this, npc.Position, left);
                    _roadBundleSlot = view.StreetSpriteCount - 1;
                    _streetNpcSlots[_roadBundleSlot] = npc;
                }
                else if (sheet != null && !Building && carrying)
                    StageRiceCarrier(view, null, npc, left, rear, lit);
                else if (sheet != null && !Building && HasWarmBowl(npc))
                    StageWarmBowl(view, null, npc, left, rear, lit);
                else if (sheet != null && !Building && ShowsWorkGear(npc))
                    StageWorkGear(view, null, npc, left, rear, lit);
                else if (sheet != null && StreetReceipt(npc) is { } pay)
                {
                    Vector2 hand = view.ShowCompanyPurse(_hero, npc.Position, pay, PayElapsed(npc));
                    _purseHits.Add((npc, npc.Position, hand));
                    if (hand.LengthSquared() <= 15 * 15) _streetNpcSlots[view.StreetSpriteCount - 1] = npc;
                }
                else if (sheet != null && !Building && !basket)
                    StagePatrolLight(view, npc, left);
            }
        }
        if (!hostLit) view.HideHostLantern();
        view.ShowDelivery(Building ? null : _deliveryAt, DeliveryBand, TileCentre(_deliveryStand), lift, deliveryHand,
            opened: _sackOpened, grain: DeliveredGrain);
        view.EndMarketLoads();
        StageFishSupper(view, actorTint);
        if (!Building && _lanternWalk is { } walk && visible.HasPoint(walk.Bearer.Position))
        {
            Npc bearer = walk.Bearer;
            var (left, rear) = bearer.ProjectFacing(view.FieldDirection(bearer.Heading));
            var (sheet, source) = PersonArt(bearer.Culture, null, -1, rear, bearer.Moving, bearer.Walked,
                trade: "watch", unit: walk.Report.GuardReturn!.Value.Unit);
            StageSpatialPerson(view, sheet, source, bearer.Position, left, actorTint.Lerp(Colors.White, 0.38f * view.MarketMoon));
        }
        if (_watchCart is { Guard: var puller } && visible.HasPoint(puller.Position))
            StageWatchGuard(view, ByLamplight(puller.Position, actorTint).Lerp(Colors.White, .38f * moon));
        ShowRiceTransfer(view, null);
        int escort = view.StreetSpriteCount;
        int sentries = escort;
        ClearTraderHit();
        _bearerStart = _bearerEnd = 0;
        // Carry the gate's warm night light through the street on the
        // commander, standard and troops, leaving the town's grade intact.
        if (_companyDeparting || _companyEntering) actorTint = actorTint.Lerp(new Color(1.13f, 1.04f, 0.97f), moon);
        Color companyLight = actorTint.Lerp(Colors.White, 0.4f * moon);
        if (!Building)
        {
            for (int i = 0; i < _companySize; ++i)
            {
                Vector2 feet = _companyFile[i].Feet;
                if (!CoversConversation(view, feet))
                {
                    Color light = ByLamplight(feet, companyLight);
                    DrawTownSoldier(i, view, null, _framedSpeaker == null ? light : light.Darkened(.32f));
                }
            }
            sentries = view.StreetSpriteCount;
            DrawStreetDuty(view, companyLight);
        }
        else HideStreetFires(view);
        StageGateCart(view);
        if (Building || _streetSurvey is not { RackFoot: not null } survey || GateField == null
            || !GateField.StageGateRack(view, survey, _run!, _region, visible))
            view.HideGateRack();
        if (!Building)
        {
            _bearerStart = view.StreetSpriteCount;
            if (_vanguard is { } scout && visible.HasPoint(scout.Feet) && !CoversConversation(view, scout.Feet))
                DrawVanguard(view, null, ByLamplight(scout.Feet, companyLight));
            _bearerEnd = view.StreetSpriteCount;
            if (_secondTrader is { } trader && visible.HasPoint(trader.Feet) && !CoversConversation(view, trader.Feet))
                DrawSquareTrader(view, null, ByLamplight(trader.Feet, companyLight));
            DrawMarketPack(view, null, actorTint);
        }
        int traveller = view.StreetSpriteCount;
        if (!Building && !_settled.HasValue && _run!.Hero is { } hero)
        {
            // Lift the player silhouette separately from the background and townsfolk.
            Color heroLight = actorTint.Lerp(Colors.White, 0.47f * moon);
            AddSpatialHero(view, hero, ByLamplight(_hero, heroLight));
        }
        else view.HideWorkBundle();
        view.EndFrame();
        view.CaptureStreetSilhouettes(residents, escort, sentries, traveller, _companyPole, _shiftSignArt, partnerSlot);
        view.ReserveWatchDepot();
        view.ReserveWatchCart();
        view.ReserveDelivery((_unloader ?? _cartPorter) is { Indoors: false } carrier ? carrier.Position : null);

        (bool Left, bool Rear) StreetFacing(Npc npc)
        {
            // A cross-screen exchange should show the speaker's face.
            Vector2 facing = view.FieldDirection(npc.Heading);
            return npc == _framedSpeaker ? FacingAlong(facing, npc.FaceLeft, false) : npc.ProjectFacing(facing);
        }

        // Cloth and gear share the warm spill. The person shader adds the
        // directional glint on the lit shoulder from the same point.
        Color ByLamplight(Vector2 at, Color colour)
        {
            if (flame is { } source)
            {
                float light = 1f - at.DistanceSquaredTo(source) / (34f * 34f);
                if (light > 0) colour = colour.Lerp(new Color(1.21f, 1.02f, .82f), .54f * light * light * moon);
            }
            if (warmth == 0 || _meetingSite is not { } place) return colour;
            float spill = 1f - at.DistanceSquaredTo(place) / (42 * 42);
            return spill <= 0 ? colour : colour.Lerp(new Color(1.15f, .92f, .74f), warmth * spill * spill);
        }
    }

    private void StageTownBillboards(TownSpatialView view, Rect2 visible, Color tint)
    {
        foreach (TownBillboard billboard in _townBillboards)
        {
            if (visible.Intersects(billboard.Bounds))
            {
                TownSprite sprite = billboard.Sprite;
                view.AddSprite(sprite.Sheet, sprite.Source, billboard.Feet, billboard.Offset, tint, sprite.Mirrored);
            }
        }
    }

    private void PaintSpatialDetails(Node2D canvas)
    {
        if (Inside)
        {
            PaintSpatialRoomDetails(canvas);
            return;
        }
        if (Building)
        {
            PaintBuilderUnder(canvas);
            PaintBuilderOver(canvas);
            return;
        }

        if (_streetSpeaker != null) return;
        if (StreetPartner == null && DeliveryFocus() == null) PaintScheduleTalk(canvas);
        if (_walkPath.Count > 0 && !InnOpen)
        {
            float pulse = Ui.UiFx.Still ? 3f : 3f + Mathf.Sin(_time * 6f) * 1.5f;
            canvas.DrawArc(VisualPoint(_walkPath[^1]), pulse, 0, Mathf.Tau, 12, new Color(Ui.UiPalette.GoldHi, 0.8f), 1f);
        }
    }

    private readonly record struct StreetArt(UnitSprites Sprites, string? Trade, ImageTexture? Sheet, Rect2 Idle);

    private (ImageTexture? Sheet, Rect2 Source) SpatialStreetArt(Npc npc, bool rear)
    {
        bool moving = npc.Moving;
        int workPose = StreetMarketWorkPose(npc);
        int paletteSeed = npc.Id >= 0 ? npc.Id : npc.Serial;
        string? trade = StreetCostume(npc);
        if (_sprites is not { } sprites || (uint)npc.Look >= (uint)sprites.FolkLooks.Count || trade == "watch")
        {
            Character? person = npc.Id >= 0 && npc.Look < 0 ? _run!.World.CharacterById(npc.Id) : null;
            return PersonArt(npc.Culture, person, npc.Look, rear, moving, npc.Walked, trade, workPose, paletteSeed);
        }

        // A resident's civilian palette is a row in a directional sheet. Only the column changes with motion.
        ref StreetArt? saved = ref (rear ? ref npc.RearStreetArt : ref npc.FrontStreetArt);
        if (saved is not { } art || !ReferenceEquals(art.Sprites, sprites) || art.Trade != trade)
        {
            var person = npc.Id >= 0 ? _run!.World.CharacterById(npc.Id) : null;
            var (sheet, idle) = PersonArt(npc.Culture, person, npc.Look, rear, moving: false, 0f, trade, paletteSeed: paletteSeed);
            art = new StreetArt(sprites, trade, sheet, idle);
            saved = art;
        }

        if (art.Sheet is null)
        {
            return default;
        }

        int frame = moving ? UnitSprites.WalkFrame(npc.Walked, directional: true) : workPose >= 0 ? 9 + workPose : 0;
        Rect2 source = art.Idle;
        source.Position += new Vector2(frame * source.Size.X, 0f);
        return (art.Sheet, source);
    }

    private void AddSpatialHero(TownSpatialView view, Character hero, Color tint)
    {
        _framedHero = _hero;
        Vector2 facing = view.FieldDirection(_heroHeading);
        var (left, rear, beltLeft) = HeroFacingAtThreshold(facing);
        StageTownSatchel(view, null, beltLeft);
        AddSpatialPerson(view, hero.Culture, _hero, left, _walked, _framedWalking, tint, -1, hero, rear, markOcclusion: true);
    }

    private void AddSpatialPerson(TownSpatialView view, ContentId culture, Vector2 feet, bool left, float walked,
        bool moving, Color tint, int look, Character? person, bool rear, string? trade = null, bool markOcclusion = false, int workPose = -1, int? paletteSeed = null)
    {
        var (sheet, source) = PersonArt(culture, person, look, rear, moving, walked, trade, workPose, paletteSeed);
        StageSpatialPerson(view, sheet, source, feet, left, tint, markOcclusion);
    }

    private void StageSpatialPerson(TownSpatialView view, ImageTexture? sheet, Rect2 source, Vector2 feet,
        bool left, Color tint, bool markOcclusion = false)
    {
        if (sheet is null)
        {
            return;
        }
        float scale = view.RoomView ? RoomPersonScale : PersonScale;
        view.AddContact(feet, scale: scale);
        view.AddSprite(sheet, source, feet, PersonSpriteOffset, tint, left, markOcclusion, pixelSize: scale,
            light: markOcclusion ? view.TravellerLight(feet) : view.PersonLight(feet));
    }
}
