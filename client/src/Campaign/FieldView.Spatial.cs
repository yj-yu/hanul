using Godot;
using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private static readonly ContentId FujigamaLanternRoad = ContentId.Parse("core:landmark/lantern_road_fujigama");
    private static readonly ContentId ZaiganSaltMirror = ContentId.Parse("core:landmark/salt_mirror");
    private TownSpatialView? _spatial;
    private readonly HashSet<int> _stagedFieldActors = new(MaxVisualFollowers + 1);
    private readonly (int Person, (bool Left, bool Rear)? Facing)[] _fieldSpriteFacings = new
        (int, (bool, bool)?)[MaxVisualFollowers + 1];
    private FieldRelief? _mountainRelief;
    private readonly Dictionary<int, (MeshInstance3D Model, TownSpatialView.Threshold State)> _thresholds = new();
    private readonly Dictionary<int, Node3D> _pavilionLights = new();
    private readonly List<(FieldSite Site, Node3D Model, bool Visible)> _spatialLandmarks = new();
    private readonly Dictionary<int, Aabb?> _spatialLandmarkBounds = new();
    private readonly HashSet<int> _spatialExitRegions = new();
    private readonly List<Vector2> _spatialLandingBoats = new();
    private IEnumerator<bool>? _spatialWarmup;
    private bool _needsSpatialBuild = true;
    private bool _spatialDirty
    {
        get => _needsSpatialBuild;
        set
        {
            // A new layout, refreshed gate or cancelled departure invalidates
            // even an unfinished build, for which the flag is already true.
            if (value) CancelSpatialWarmup();
            _needsSpatialBuild = value;
        }
    }
    private MarchView _marchView;
    private readonly Dictionary<WayNode, Node3D> _spatialGatherModels = new();
    private readonly List<WayNode> _spatialGatherSprites = new();
    private const float RoadClearanceMargin = 29f;
    private const float TerrainBlendMargin = 45f;
    private const float TerrainRoadReach = RoadClearanceMargin + TerrainBlendMargin;
    private const float TerrainRoadCellSize = 128f;
    private readonly List<ClearanceSegment> _terrainRoadSegments = new();
    private readonly record struct ClearanceSegment(Vector2 Start, Vector2 Direction, float LengthSquared, Rect2 Bounds);
    private List<int>?[] _terrainRoadCells = Array.Empty<List<int>?>();
    private Vector2I _terrainRoadOrigin;
    private Vector2I _terrainRoadSize;
    private bool _spatialSupported;
    private bool UseSpatial => _spatialSupported;
    private bool SpatialActive => _spatial is { Visible: true };

    // Reuse the prologue's own tint when stepping back and forth. The live
    // panel's opaque pass would replace the illustration even at alpha zero.
    private ShaderMaterial? _openingColour;
    internal Material? OpeningColour => _openingColour = _spatial?.TransitionGrade(_openingColour);

    internal TownSpatialView? OutdoorView => Active && Visible && SpatialActive ? _spatial : null;
    internal bool HasPostcardViewport => SpatialActive;
    internal Image? PostcardImage() => HasPostcardViewport ? _spatial!.PostcardImage() : null;

    private bool _postcardFrame;

    internal void SetPostcardFrame(bool enabled)
    {
        _postcardFrame = enabled;
        if (enabled)
        {
            _fieldActionCaption!.Hide();
        }
        _fieldNotice!.Visible = !enabled && _toastLeft > 0;
        QueueRedraw();
    }

    internal void PlaceHeader(float right)
    {
        float headerRight = right - 6f;
        if (_headerRight == headerRight && _fieldHeader!.Scale == Vector2.One / Scale)
        {
            return;
        }
        _headerRight = headerRight;
        FitFieldHeader();
    }

    private TownSpatialView CreateSpatial()
    {
        var view = new TownSpatialView { Visible = false, ShowBehindParent = true };
        view.TreeExiting += CancelSpatialWarmup;
        AddChild(view);
        return view;
    }

    private readonly record struct FieldClockVisuals(float Hour, Color Tint, float Moon,
        Color GroundTint, Color ActorTint, string? Season, int Tide);

    private CampaignWorld? _fieldClockWorld;
    private int _fieldClockTick;
    private FieldClockVisuals _fieldClock;

    private ref readonly FieldClockVisuals FieldClock(CampaignWorld world)
    {
        int tick = world.Tick;
        if (!ReferenceEquals(_fieldClockWorld, world) || _fieldClockTick != tick)
        {
            // The camera and scenery still animate between simulation ticks. Their lighting inputs need only one sample.
            float hour = tick % CampaignWorld.TicksPerDay / (float)CampaignWorld.TicksPerHour;
            Color tint = Daylight.Tint(hour);
            float moon = TownSpatialView.OutdoorNightStrength(hour);
            _fieldClock = new FieldClockVisuals(hour, tint, moon, TownSpatialView.OutdoorGroundMoonlight(tint, moon),
                TownSpatialView.OutdoorActorMoonlight(tint, moon), world.CurrentSeason?.Id, world.TideAt(tick));
            _fieldClockTick = tick;
            _fieldClockWorld = world;
        }

        return ref _fieldClock;
    }

    private GateFrame? _roadFoot;

    private void MatchRoadFoot(bool land)
    {
        _roadFoot = land && SpatialActive && !_postcardFrame && !Peek && !_spatialDirty
            && _run is { Autoplay: false } && _spatial!.GateProjection(_hero) is { } foot
            ? foot with { Scale = foot.Scale * FieldActorScale / PersonScale } : null;
    }

    private void UpdateSpatial(CampaignWorld world, float delta, bool visualStateChanged, int initialTurn = 0)
    {
        bool active = UseSpatial && !InPassage;
        if (_spatial is null)
        {
            return;
        }

        _spatial.SetActive(active);
        if (!active)
        {
            return;
        }

        Way? way = _way >= 0 ? world.Ways[_way] : null;
        bool rebuilt = _spatialDirty;
        if (rebuilt)
        {
            _spatialDirty = false;
            _rankLines = null;
            BuildSpatial(world, _spatial);
            StampLandscape(world, _spatial);
        }
        else if (way == null && _hasTown && _reachSite != ReachSite.None)
        {
            _spatial.ShowReachSite(_townAt, _gate, (int)_reachSite, _reachAwake);
        }
        if (initialTurn != 0) _spatial.RestoreLocalTurn(initialTurn);
        if (way is not null)
        {
            _spatial.SetWayPaving(way.Paved, way.OldRoad);
        }

        ref readonly var clock = ref FieldClock(world);
        _spatial.SetOutdoorNightAmbient(clock.Moon);
        _spatial.SetGateLights(clock.Moon, clock.Hour);
        if (way == null && _hasTown) _spatial.SetFieldGateOwner(world, world.Regions[_region].Owner);
        var ribbon = OnGateMarch ? (ShowOutwardPath ? _gatePath : null) : LitRoad;
        if (WorkReturnActive)
        {
            StageWorkTrail(_spatial);
            ribbon = null;
        }
        else if (DrawReturnTrail(_spatial, ribbon)) ribbon = null;
        bool barred = ApproachingSeasonBar;
        _spatial.ShowRoadRibbon(_postcardFrame ? null : ribbon, _time, OnGateMarch ? GatePathPassed : -1f,
            barred, FieldRoadPassed(ribbon));
        _spatial.UpdateAutumnLeaves(clock.Season);
        string? visualSeason = TownView.SeasonOverride ?? clock.Season;
        _spatial.UpdateGateSeason(world, _region, visualSeason);
        _spatial.UpdateFieldGroundSeason(visualSeason);
        _spatial.SetRegionalBackdropSeason(visualSeason);
        _spatial.SetCoastalTide(clock.Tide);
        if (OnWay && _tideFork != null) _spatial.UpdateTideCrossing(clock.Tide);
        _spatial.SetSeaMist(_seaMist);
        _spatial.SetSkyMoon(world.MoonCycleDay, clock.Hour);
        float rain = visualSeason?.EndsWith("summer", StringComparison.Ordinal) == true ? 1f : 0f;
        Color groundTint = clock.GroundTint;
        if (_way >= 0 && _waySea && clock.Tint.R > clock.Tint.G)
        {
            // Let direct sunlight supply the warm edge while the ambient ground stays closer to neutral.
            float value = 0.2126f * groundTint.R + 0.7152f * groundTint.G + 0.0722f * groundTint.B;
            groundTint = groundTint.Lerp(new Color(value, value, value), 0.55f);
        }
        // Keep boat steering and position-dependent UI current even when the viewport reuses its last frame.
        bool moving = _moving || rebuilt || visualStateChanged;
        // Let distance from the gate drive the view. Taking a single step, opening
        // a sheet or pausing the guide must not zoom the whole landscape in and out.
        float lens = !OnWay && _hasTown && !_sea && !Peek && _gateGuide == null && _exits.Count > 0
            ? Mathf.Lerp(_spatial.HasScaledGate ? 1.04f : .79f, 1f, Mathf.SmoothStep(54f, 174f, _hero.DistanceTo(_gate))) : 1f;
        // At the gate keep both faces visible at the scale of the town street.
        // Keep the same framing as the rope falls and the companion rejoins.
        float together = !OnWay && _hasTown && !_sea && !Peek && MarchArmy == null && _gateGuide == null
            && (InCustody || _rescueFocus) ? 1f - Mathf.SmoothStep(45f, 120f, _hero.DistanceTo(_gate)) : 0f;
        lens = Mathf.Lerp(lens, 1.84f, together);
        if (_voyage.HasValue) lens = 1.39f;
        else if (_sea && _exits.Count > 9) lens = .83f;
        // Frame the home ranks, keeping the exits, commander and the
        // nearest stretch of road visible. No time-driven camera movement.
        if (!OnWay && _gateGuide == null && GateArmy() != null)
        {
            float near = 1f - Mathf.SmoothStep(52f, 155f, _hero.DistanceTo(_gate));
            lens = Mathf.Lerp(lens, _mountainRelief != null ? 1.32f : 1.16f, near);
        }
        RoadColumn? column = OnWay ? NearbyColumn() : null;
        if (OnGateMarch)
        {
            // Keep the gate and both ranks below the journey strip while
            // the commander is still close enough to turn around.
            float start = _mountainRelief != null ? 1.22f : 1.04f;
            lens = Mathf.Lerp(start, 1.4f, Mathf.SmoothStep(55f, GateSpan, GateDistance));
        }
        else if (MarchArmy != null)
        {
            // Reach the encounter lens before the card moves the armies to the left.
            float meeting = OnContact ? 1f : column is { } nearby && (nearby.Approaching || nearby.Behind) ? nearby.Framing : 0f;
            lens = _mountainRelief != null ? Mathf.Lerp(1.76f, 1.23f, meeting) : Mathf.Lerp(1.40f, 1.05f, meeting);
        }
        // Keep a lone traveller legible on the long stretches. Open out for
        // encounters and close on the resident waiting to meet the rider.
        if (OnWay && _march == null && !_waySea && !Peek && !OnContact && _tideFork == null
            && !SiteBesideCard && !WayCardOpen && _mountainRelief == null)
            lens = Mathf.Max(lens, 1.35f);
        // Release the street framing on the walk to the first road.
        float entry = SortieProgress is float phase ? 1f - Mathf.SmoothStep(0f, 1f, phase) : 0f;
        // Pin the actual feet at their terrain height in the clear part of the
        // viewport. A ground-plane offset drifts under the card on steep ground.
        if (SiteBesideCard && _cardSite is { } focus)
        {
            _spatial.SetScreenAnchor(focus.Feet, SiteScreenFoot, 1f);
            if (_thresholds.ContainsKey(focus.Id)) lens = Mathf.Max(lens, 1.62f);
        }
        else if (SleepingByFire(world) && _sleepCamp is { Fire: { } flame, Bedding: { } mat })
        {
            // Keep the pair together through camera turns and leave the
            // lower right for the wake controls. No time-driven zoom.
            lens = 2.16f;
            _spatial.SetScreenAnchor(mat.Lerp(flame, .43f), new Vector2(Width * .46f, Height * .52f), 1f);
        }
        else if (RoadWorkFraming(world) is { } work)
        {
            lens = Mathf.Lerp(lens, 2.05f, work.Weight);
            _spatial.SetScreenAnchor(work.Focus, new Vector2(Width * .5f, Height * .56f), work.Weight);
        }
        else if (OnWay && _tideFork != null && !Ui.UiFx.Still)
        {
            // Look into the fork while leaving both paths below the journey strip.
            float p = WayProgress();
            float weight = Mathf.SmoothStep(.14f, .32f, p) * (1f - Mathf.SmoothStep(.48f, .63f, p));
            _spatial.SetScreenAnchor(_hero, new Vector2(Width * .33f, Height * .55f), weight);
        }
        else if (OnGateMarch && !OnContact && _gateQuarry == null)
        {
            float gate = 1f - Mathf.SmoothStep(GateStart, GateSpan, GateDistance);
            if (ReturningOrder) FrameOrderReturn(ref lens, gate);
            else _spatial.SetScreenAnchor(_hero, new Vector2(Width * .5f, Height * .61f), gate);
        }
        else if (entry == 0f && (_rallyWalk ?? _waitingCart?.Offer) is { } patrol && ColumnCartFeet is { } axle
            && !OnWay && !Peek && !OnContact && _gateGuide == null && !TownSpatialView.SteadyCamera)
        {
            // On the last stretch reveal the escort on the same side as the
            // first battle frame. The road and axle stay under the pointer
            // while waiting for orders. No timer runs at the meeting point.
            var exit = _exits.Find(e => e.Region == patrol.To);
            // A halt at the last bend keeps the same lens. Ease back to the
            // walker only as they actually leave the front of the file.
            var front = _waitingCart?.Stop ?? _hero;
            float weight = exit == null ? 0f : (1f - Mathf.SmoothStep(8f, 220f, front.DistanceTo(exit.Point)))
                * (1f - Mathf.SmoothStep(0f, 105f, _hero.DistanceTo(front)));
            lens = Mathf.Lerp(lens, 1.66f, weight);
            _spatial.SetScreenAnchor(axle, new Vector2(Width * .31f, Height * .49f), weight);
        }
        else if (together > 0f && entry == 0f)
            _spatial.SetScreenAnchor(_hero, new Vector2(Width * .5f, Height * .56f), together);
        else if (entry == 0f && WalkingSearchHome && _spatial.CanGuideGate)
        {
            float door = 1f - Mathf.SmoothStep(13f, 124f, _hero.DistanceTo(_gate));
            _spatial.SetScreenAnchor(_hero, new Vector2(Width * .51f, Height * .57f), door, arch: true);
        }
        else
            _spatial.SetScreenAnchor(_hero, _gateScreenFoot, entry);
        lens = Mathf.Lerp(lens, Mathf.Max(lens, 1.68f), entry);
        Vector2 escortLook = Vector2.Zero;
        float streetWeight = 1f;
        if (entry == 0f && together == 0f && !OnWay && !Peek && MarchArmy == null
            && _gateGuide == null && ReturningPorterFeet is { } porter)
        {
            float near = 1f - Mathf.SmoothStep(46f, 144f, _hero.DistanceTo(_gate));
            lens = Mathf.Lerp(lens, 1.58f, near);
            escortLook = (porter - _hero).LimitLength(76f) * (.40f * near);
            streetWeight -= near;
        }
        else if (entry == 0f && together == 0f && !OnWay && !Peek && MarchArmy == null
            && _gateGuide == null && GateArmy() == null && !SiteBesideCard
            && _rallyReport is { Won: false } && ColumnCartFeet is { } wreck)
        {
            // Hold the gap between the gate and the broken axle while the
            // lantern crosses it. Following the bearer with the camera here
            // would slide the target away from the pointer. Only the hero's
            // own steps release the close view into the ordinary road look.
            float near = 1f - Mathf.SmoothStep(26f, 174f, _hero.DistanceTo(_gate));
            lens = Mathf.Lerp(lens, _mountainRelief != null ? 1.68f : 1.52f, near);
            escortLook = ((wreck - _hero).LimitLength(86f) * .35f - _townLook) * near;
            streetWeight -= near;
        }
        if (!OnWay && !Peek && _gateGuide == null && _searchLead is { Homeward: true } local
            && _march == null && !SiteBesideCard && !OnContact)
        {
            float near = 1f - Mathf.SmoothStep(46f, 126f, _hero.DistanceTo(local.Feet));
            lens = Mathf.Lerp(lens, 1.64f, near);
            Vector2 guide = local.Feet;
            if (TownSpatialView.SteadyCamera && _spatial.SurveyedGate is { } gate)
            {
                // The quiet frame persists across the threshold. Centre the
                // mouth of the road as the bearer steps through the arch so
                // their moving lantern cannot displace the clickable fork.
                float atDoor = 1f - Mathf.SmoothStep(20f, 76f, _hero.DistanceTo(gate.FieldFoot));
                Vector2 mouth = gate.FieldFoot + Vector2.Down * TownGround.Tile;
                guide = guide.Lerp(mouth, atDoor);
            }
            escortLook = escortLook.Lerp((guide - _hero) * .42f - _townLook, near);
            streetWeight *= 1f - near;
        }
        var half = new Vector2(Width, Height) / 2f;
        Vector2 offset = lens == 1f ? -_camera : half - (_camera + half) * lens;
        offset -= escortLook * lens;
        EaseOpeningLook(ref offset, lens);
        // A full-sized street can put its first public roof behind the
        // calendar. Share a little of the centre with that street. The
        // position depends on walking distance, never on hovering a roof.
        if (!OnWay && _hasTown && _gateGuide == null && !Peek && !OnContact && !SiteBesideCard
            && MarchArmy == null && together == 0f && streetWeight > 0f
            && _spatial.SurveyedGate is { } street && GateArmy() == null)
        {
            float near = 1f - Mathf.SmoothStep(22f, 136f, _hero.DistanceTo(street.FieldFoot));
            offset -= _spatial.StreetLook(street) * (lens * near * streetWeight);
        }
        // Give the upper roofs room under the signs. Bias toward the town
        // and ease the focus back to the hero on the open road.
        if (lens < 1f) offset.Y += (1f - lens) * 80f;
        if (OnContact)
        {
            var shift = _spatial.ViewToGround(half + new Vector2(OnWay ? 148 : 122, 0)) - _spatial.ViewToGround(half);
            offset -= shift * lens;
        }
        else if (OnGateMarch && _march is { } leg && GateQuarry(leg) is { } quarry)
        {
            // The first order can arrive while paused. Only moving past
            // the muster opens up the view towards the departing files.
            float open = Mathf.SmoothStep(GateStart, GateMinSpan, GateDistance);
            float station = GateQuarryDistance(quarry, out float gap);
            var front = GateFeet(Mathf.Clamp(station, 0f, _gateLengths[^1]));
            FrameForwardColumn(front, open * ForwardFraming(gap), ref lens, ref offset);
        }
        else if (column is { Separating: true, Framing: > 0 } departing)
        {
            // The camera already follows the two bearers. Keep the higher pole
            // clear of the route strip even when the player orbits the road.
            var lift = _spatial.ViewToGround(half + Vector2.Up * 14f) - _spatial.ViewToGround(half);
            // Count formation spacing as well as the campaign gap. A steeper
            // view can put the entire stretch of road on the short screen axis.
            float gap = RoadDistance(MarchProgress) - departing.Front;
            float span = gap * Mathf.Sin(Mathf.DegToRad(_spatial.CameraAngles.Tilt));
            float wide = Mathf.Clamp(145f / (span + 34f), .72f, _mountainRelief != null ? 1.16f : 1.04f);
            lens = Mathf.Lerp(lens, wide, departing.Framing);
            offset = half - (_camera + half + lift * departing.Framing) * lens;
        }
        else if (column is { Approaching: false, Behind: false, Framing: > 0 } ahead
            && ColumnPosition(ahead.Front, 0, out var flag, out _, ahead.Lane(0)))
        {
            FrameForwardColumn(flag, ahead.Framing, ref lens, ref offset);
        }
        float turn = ReturningOrder ? Mathf.SmoothStep(.18f, .91f, ReturnPhase) : 1f;
        _spatial.SetMarchLens(_marchView.Tangent, _marchView.Bearing, _marchView.Weight, delta, turn);
        if (_roadFoot is { } foot)
        {
            _roadFoot = null;
            if (rebuilt && !_sea && (!OnWay || !_waySea))
                _spatial.ContinueThroughGate(_hero, foot with { Scale = foot.Scale * PersonScale / FieldActorScale });
        }
        if (IncomingGate is { } frame)
        {
            IncomingGate = null;
            if (!OnWay && _hero.DistanceSquaredTo(_gate) < Reach * Reach)
                _spatial.ContinueThroughGate(_hero, frame);
        }
        _spatial.TrackQuietGate(_hero);
        if (!_spatial.BeginFrame(offset, lens, groundTint, clock.Hour, delta, rain, moving, stageOnIdle: _sea))
        {
            return;
        }
        StageColumn(_spatial, clock.ActorTint);
        StageGateGuests(_spatial, clock.ActorTint, null);
        if (_spatial.HasScaledGate)
        {
            // Carve the same small sightline under the lintel as the town.
            // Clear it when the party leaves. A turned camera may still
            // have this gate at its near edge.
            Vector2? guest = _searchLead is { Homeward: true } lead ? lead.Feet : ReturningPorterFeet ?? _waitingFeet;
            _spatial.RevealStreet(FieldCommanderPose.Feet, -PersonSpriteOffset.Y * PersonScale, guest, 22f, false, null);
        }
        StageFieldActors(_spatial, world, clock.ActorTint, delta);
        var footmark = FieldCommanderPose;
        bool hideMark = _sea || _run?.Hero is not { } leader || !_stagedFieldActors.Contains(leader.Id)
            || HasCaptiveCord(leader);
        // A field with no gate still has near branches. Aim at the actual
        // sprite, and stop opening foliage when it leaves the scene.
        if (!_spatial.HasScaledGate && _spatial.HasFieldCanopy)
            _spatial.RevealStreet(hideMark ? null : footmark.Feet, -PersonSpriteOffset.Y * FieldActorScale, null, 0f, false, null);
        Vector2 nextStep = _walkTo is { } next && !ReturningOrder ? next - footmark.Feet
            : footmark.Moving ? footmark.Heading : Vector2.Zero;
        _spatial.UpdateWayfinder(footmark.Feet, nextStep, clock.Moon, hideMark, field: true, barred: barred);
        StageWorkBundle(_spatial);
        _spatial.EndGateSack();
        StageFieldBeasts(_spatial, world, clock.Tint);
        StageSettledMonster(_spatial, clock.Tint);
        StageFieldWayNodes(_spatial);
        StageRoadPassers(_spatial, world, clock.ActorTint);
        StageTravelCamps(_spatial, world, clock.Tint, clock.Hour);
        StageMemorial(_spatial);
        StageWaySwallow(_spatial);
        StageSearchParty(_spatial, world, clock.ActorTint);
        StageRally(_spatial, clock.ActorTint);
        StageTraveller(_spatial, clock.ActorTint);
        StageMarketBearer(_spatial, clock.ActorTint, null);
        _spatial.ShowMoonFox(_foxFeet, _foxLeft, _foxRunning, _time, Ui.UiFx.Still, _foxCarrying);
        StageFordKeeper(_spatial, world, clock.ActorTint);
        StageFishRack(_spatial, world, clock.ActorTint);
        StageGateGuide(_spatial, world, clock.ActorTint);
        StageCarpTrail(_spatial);
        UpdateSpatialLandmarks();
        _spatial.EndFrame();
    }

    // Frame the two actual positions in ground space, including bends.
    // The player's orbit and optical zoom still act on the shared centre.
    private void FrameForwardColumn(Vector2 front, float weight, ref float lens, ref Vector2 offset)
    {
        var half = new Vector2(Width, Height) / 2f;
        // Leave space above the forward bearer's feet for the pole
        // and cloth under the progress strip, including end-on views.
        var focus = _hero.Lerp(front, .53f);
        var centre = (_camera + half).Lerp(focus, weight);
        lens = Mathf.Lerp(lens, _mountainRelief != null ? 1.2f : 1.04f, weight);
        offset = half - centre * lens;
    }

    private Vector2 SiteScreenFoot => new(_card!.Position.X * .5f, Height * .63f);

    private bool SiteBesideCard => CardOpen && _cardSite is { Cave: false } site
        && _run is { } run && run.World.KindOf(run.World.Sites[site.Id]).Id != CampaignWorld.AgeInscriptionKind;

    private void UpdateSpatialLandmarks()
    {
        Explorer? explorer = _spatialLandmarks.Count == 0 || Peek ? null : _run?.Explorer;
        for (int i = 0; i < _spatialLandmarks.Count; i++)
        {
            (FieldSite site, Node3D model, bool shown) = _spatialLandmarks[i];
            bool visible = Peek || (explorer is not null && explorer.Sites[site.Id] >= SiteKnowledge.Found);
            if (visible && explorer?.Sites[site.Id] == SiteKnowledge.Visited
                && _pavilionLights.TryGetValue(site.Id, out var lights) && !lights.Visible) lights.Show();
            if (visible && _thresholds.TryGetValue(site.Id, out var entrance))
            {
                var world = _run!.World;
                var state = world.IsEmptied(world.Sites[site.Id]) ? TownSpatialView.Threshold.Spent
                    : explorer?.Sites[site.Id] == SiteKnowledge.Visited ? TownSpatialView.Threshold.Entered
                    : TownSpatialView.Threshold.Found;
                if (state != entrance.State)
                {
                    entrance.Model.Mesh = _spatial!.DelveThreshold(state);
                    _thresholds[site.Id] = (entrance.Model, state);
                }
            }
            if (visible != shown)
            {
                model.Visible = visible;
                _spatialLandmarks[i] = (site, model, visible);
            }
        }
    }

    private void CancelSpatialWarmup()
    {
        // PresentField clears the old geometry at the next build. Do not
        // remove children on tree exit or undo a newer gate measurement.
        _spatialWarmup?.Dispose();
        _spatialWarmup = null;
    }

    // Only the hidden, paused atlas advances one pass at a time. Departure
    // validates the world, region, clock and graphics setting at each step.
    private bool AdvanceSpatialWarmup(CampaignWorld world, TownSpatialView spatial)
    {
        _spatialWarmup ??= BuildSpatialPasses(world, spatial);
        bool more = false;
        try
        {
            more = _spatialWarmup.MoveNext();
            return !more;
        }
        finally
        {
            if (!more) CancelSpatialWarmup();
        }
    }

    private void BuildSpatial(CampaignWorld world, TownSpatialView spatial)
    {
        // Entering early takes the same layout and finishes it in this call.
        // A fresh field, journey or voyage always starts from the first pass.
        using var passes = _spatialWarmup ?? BuildSpatialPasses(world, spatial);
        _spatialWarmup = null;
        while (passes.MoveNext()) { }
    }

    private IEnumerator<bool> BuildSpatialPasses(CampaignWorld world, TownSpatialView spatial)
    {
        PrepareTerrainRoadSegments();
        bool onWay = _way >= 0;
        Texture2D? fromTile = null;
        Texture2D? toTile = null;
        Terrain? fromBiome = null;
        Terrain? toBiome = null;
        Vector2 bearing = Vector2.Right;
        Terrain biome = onWay && _wayCliffDetour ? Terrain.Mountain : world.RegionData(_region).Terrain;
        bool riverWay = false;
        bool marshWay = false;
        if (onWay)
        {
            Region from = world.RegionData(_reverseFord ? _wayTo : _wayFrom);
            Region to = world.RegionData(_reverseFord ? _wayFrom : _wayTo);
            WildDef wild = world.WildOf(world.Ways[_way]);
            biome = Enum.TryParse(wild.Ground, ignoreCase: true, out Terrain terrain) ? terrain : Terrain.Plain;
            riverWay = _wayRiver;
            marshWay = wild.Id.Name == "marsh";
            bearing = new Vector2(to.Position.X - from.Position.X, to.Position.Y - from.Position.Y);
            fromBiome = from.Terrain;
            toBiome = to.Terrain;
            fromTile = _ground?.Tile(from.Terrain.ToString().ToLowerInvariant());
            toTile = _ground?.Tile(to.Terrain.ToString().ToLowerInvariant());
        }

        Vector2 size = new(FieldWidth, FieldHeight);
        _spatialLandmarks.Clear();
        _pavilionLights.Clear();
        _thresholds.Clear();
        _spatialLandmarkBounds.Clear();
        _spatialExitRegions.Clear();
        _spatialLandingBoats.Clear();
        _spatialGatherModels.Clear();
        _fordFlag = null;
        _spatialGatherSprites.Clear();
        _memorialModel = null;
        FieldRiverChannel? channel = _river ? new FieldRiverChannel(RiverX, RiverHalfAt) : null;
        FieldRelief? relief = _sea ? null :
            _mountainRelief ?? new FieldRelief(biome, Array.Empty<Vector2>(), 1f, TerrainClearance, channel,
                FindFujigamaRidge(world));
        Vector2 towardShore = !_sea && biome == Terrain.Coast && _seas.Count > 0
            ? _seas.MaxBy(bay => bay.Radii.LengthSquared()).Centre - size * 0.5f
            : Vector2.Zero;
        if (relief is not null && onWay && biome == Terrain.Forest)
        {
            ContentId fromId = world.RegionData(_reverseFord ? _wayTo : _wayFrom).Id;
            ContentId toId = world.RegionData(_reverseFord ? _wayFrom : _wayTo).Id;
            bool fromBirchwood = fromId == ForestTrailBank.Birchwood && toId == ForestTrailBank.Dawnwood;
            if (fromBirchwood || fromId == ForestTrailBank.Dawnwood && toId == ForestTrailBank.Birchwood)
            {
                relief.ForestBank = new ForestTrailBank(_wayRoad, fromBirchwood, WayWidth);
            }
        }
        if (relief is not null && riverWay)
        {
            relief.TravelBank = new FieldTravelBank(_seas[0].Centre, _seas[0].Radii, _wayRoad, _ford);
        }
        if (relief != null && onWay && _tideFork != null) relief.TideCauseway = _tideFork.Dry;
        spatial.ResetFishRack();
        spatial.ResetGateLights();
        spatial.PresentField(size, _tile, fromTile, toTile, bearing, _sea, biome, relief, fromBiome, toBiome, towardShore);
        var gatePreview = MeasureGate();
        spatial.SurveyField(gatePreview, world, _region,
            gatePreview == null ? null : ReadGateFloor?.Invoke(gatePreview, world));
        yield return true;

        if (_voyage is { } passage) spatial.BuildPassage(passage);
        else if (_sea) spatial.BuildMoorings(_exits.Select(e => (e.Point, e.ToSea, e == _returnMooring)));
        if (!onWay && !_sea)
        {
            if (_hasTown) spatial.PrepareGateSack();
            for (int i = 0; i < _roads.Count; i++)
            {
                Vector2[] road = _roads[i];
                DressFieldExit(spatial, _exits[i], (road[^1] - road[^2]).Normalized());
            }
        }

        for (int i = 0; i < _seas.Count; i++)
        {
            (Vector2 centre, Vector2 radii) = _seas[i];
            bool sideChannel = riverWay && i == 0;
            if (i > 0 && UnderMainChannel(centre, radii)) continue;
            bool shore = !sideChannel && (biome == Terrain.Coast || (radii.X >= 180f && !riverWay));
            Color water = sideChannel ? new Color("#406e67") : WaterColor;
            spatial.AddFieldPool(centre, radii, _waterTile, water, shore: shore, sideChannel: sideChannel, marsh: marshWay);
            if (shore)
            {
                Vector2 inland = (size * 0.5f - centre).Normalized();
                spatial.AddFieldSurf(centre, radii, coast: true);
                spatial.AddCoastalHeadland(centre, radii, inland, onWay, _spatialLandingBoats);
            }
        }
        if (onWay && _tideFork is { } stones)
            spatial.AddTideCrossing(stones.Dry, stones.Flats, _seas[0].Centre, _seas[0].Radii);
        if (riverWay)
        {
            var basin = _seas[0];
            spatial.AddTravelChannelRiffle(basin.Centre + new Vector2(-size.X * 0.25f, basin.Radii.Y * 0.70f),
                new Vector2(1f, 0.12f).Normalized(), 17f);
            spatial.AddTravelChannelRiffle(basin.Centre + new Vector2(size.X * 0.23f, basin.Radii.Y * 0.56f),
                Vector2.Right, 13f);
            spatial.AddTravelChannelBank(_seas, _wayRoad, size.X, point => !NearRoad(point, 28f) && _ford?.BankDistance(point) > 9f,
                point => Walkable(point) && _ford?.HidesLanding(point) != true && !NearRoad(point, 33f)
                    && !_nodes.Exists(node => node.Feet.DistanceSquaredTo(point) < 21f * 21f));
            spatial.AddWetlandReeds(basin.Centre, basin.Radii, size.X, point => !NearRoad(point, 20f) && _ford?.BankDistance(point) > 6f);
        }
        foreach ((Vector2 centre, Vector2 radii) in _mud)
        {
            spatial.AddFieldPool(centre, radii, _ground?.Tile("marsh"), new Color("#66513f"), muddy: true);
        }

        if (channel is not null)
        {
            var river = new Vector2[121];
            for (int i = 0; i < river.Length; i++)
            {
                float y = (i - 30) * 10f;
                river[i] = new Vector2(RiverX(y), y);
            }
            spatial.AddFieldRiver(river, channel, WaterColor, point => !NearRoad(point, 35f));
            if (!onWay && _roads.Count != 0)
                spatial.AddRiverRoadBed(channel, FieldHeight, TerrainRoadDistanceSquared);
            spatial.AddRiverBankGroundcover(channel, size.Y, point =>
                !NearRoad(point, 22f) && !_solid.Exists(rect => rect.Grow(7f).HasPoint(point)));
            spatial.AddRiverReeds(river, channel, point => !NearRoad(point, 31f));
            if (world.RegionData(_region).Culture.Name is "cheonwon" or "hanmoe" or "garam_thrones" or "amanagi")
            {
                spatial.AddRiverBamboo(river, channel, point => !NearRoad(point, 39f) && !_solid.Exists(rect => rect.Grow(9f).HasPoint(point)));
            }
            AddUpstreamRiffle(spatial);
            foreach (Vector2 bridge in _bridges)
            {
                spatial.AddFieldBridge(RiverBridgeAt(bridge));
            }
            spatial.AddFieldBridgeWakes(channel);
        }
        yield return true;

        if (onWay)
        {
            Way way = world.Ways[_way];
            float width = 4f + way.Worn * 0.009f;
            foreach (var fork in _marchForks.Values)
                spatial.AddFieldRoad(fork, 6f, highway: false, way: false, extend: false);
            spatial.AddFieldRoad(_wayRoad, width, world.IsRoad(_wayFrom, _wayTo), true, span: WayWidth);
            if (_ford is { } ford)
            {
                spatial.AddFordCrossing(ford, WayHeight);
            }
            DressFieldExit(spatial, _exits[0], (_wayRoad[0] - _wayRoad[1]).Normalized());
            DressFieldExit(spatial, _exits[1], (_wayRoad[^1] - _wayRoad[^2]).Normalized());
            if (_wayCliffs)
            {
                spatial.AddMountainPassScenery(_mountainRelief!, WayWidth);
            }
        }
        else
        {
            var style = _hasTown ? world.Content.TownStyleOf(world.RegionData(_region).Culture) : null;
            var paving = spatial.AddGatePaving(_gate, _gateApproach, style,
                point => !IsWater(point) && TerrainRoadDistanceSquared(point) >= 14f * 14f && Walkable(point));
            for (int i = 0; i < _roads.Count; i++)
            {
                bool highway = _roadIsHighway[i];
                Vector2[] road = RegionalRoadPath(i);
                Exit exit = _exits[i];
                Vector2 beyond = FieldRelief.ContinueRoad(road[^1], road[^2]);
                bool extend = !exit.ToSea && (_seas.Count == 0 || Shore(road[^1], beyond, bayOnly: true) == beyond);
                spatial.AddFieldRoad(road, highway ? 11f : 6f, highway, false, extend, gatePaving: paving,
                    gateWater: IsWater);
            }
            if (_hasTown)
            {
                yield return true;
                if (_roads.Count > 1 && paving is null)
                {
                    spatial.AddFieldGateApron(_gate);
                }
                if (_reachSite != ReachSite.None)
                    spatial.ShowReachSite(_townAt, _gate, (int)_reachSite, _reachAwake);
                if (spatial.SurveyedGate is { } survey) PlaceGateFurniture(survey);
                spatial.AddFieldTown(_townPieces, _townAt, _gate, style, ApronClearance);
                foreach (var light in _townLights) spatial.AddGateLight(light.Feet, light.Inward, light.Gate);
            }
        }
        yield return true;

        if (!onWay && biome == Terrain.Mountain)
        {
            spatial.AddMountainRidge(new Vector2(-100f, -8f), FieldWidth + 200f, foreground: false);
        }
        foreach (FieldSite site in _sites)
        {
            ContentId? landmark = world.LandmarkOf(world.Sites[site.Id])?.Id;
            Node3D? model = landmark?.Name == "heavenspire_pavilion"
                ? spatial.AddShardPavilion(site.Feet, TownGround.Hash(site.Id, _region, world.Seed))
                : site.Cave ? spatial.AddFieldCave(site.Feet, SiteFacingRoad(site.Feet),
                    world.KindOf(world.Sites[site.Id]).Id.Name, TownGround.Hash(site.Id, _region, world.Seed), keepMouthInView: true)
                : site.Cascade ? spatial.AddCascadeLandmark(site.Feet)
                : spatial.AddFieldSite(site.Piece, site.Feet, site.Hit.Size.X, SiteFacingRoad(site.Feet),
                    TownGround.Hash(site.Id, _region, world.Seed),
                    oldTower: site.OldTower,
                    fujigamaLanternRoad: landmark == FujigamaLanternRoad,
                    saltMirror: site.SaltMirror,
                    hermitage: world.KindOf(world.Sites[site.Id]).Id.Value == "core:sitekind/hermit_cell");
            if (model is not null)
            {
                if (landmark?.Name == "heavenspire_pavilion" && model.GetNodeOrNull<Node3D>("Awakened") is { } lights)
                    _pavilionLights[site.Id] = lights;
                if (world.RoomsOf(world.Sites[site.Id]) > 0)
                {
                    var entrance = spatial.AddDelveThreshold(model);
                    _thresholds.Add(site.Id, (entrance, TownSpatialView.Threshold.Found));
                }
                _spatialLandmarks.Add((site, model, model.Visible));
                _spatialLandmarkBounds.Add(site.Id, TownSpatialView.SiteClickVolume(model));
            }
        }
        foreach (WayNode node in _nodes)
        {
            uint key = TownGround.Hash((int)node.Feet.X, (int)node.Feet.Y, world.Seed);
            if (spatial.AddWayGatherModel(node.Look, node.Feet, key, node.Water) is { } model)
            {
                model.Visible = !node.Used;
                _spatialGatherModels.Add(node, model);
                if (node == _fordRod) _fordFlag = spatial.AddFordFlag(node.Feet);
            }
            else
            {
                _spatialGatherSprites.Add(node);
            }
        }
        yield return true;

        // The clearing belongs to the road. Its camp can appear or empty while the landscape stays in place.
        Vector2? campClearing = onWay && !_waySea ? CampPos : null;
        _roadWreckFoot = RoadWreckFoot(spatial);
        Rect2? courtyard = spatial.SurveyedGate?.GateWard.Grow(16f);
        Rect2? frontage = spatial.SurveyedGate?.GateFrontage.Grow(16f);

        bool ClearForDecoration(Vector2 at)
        {
            if (courtyard?.HasPoint(at) == true || frontage?.HasPoint(at) == true || _onBypass?.Contains(at) == true) return false;
            if (_roadWreckFoot is { } wreck && at.DistanceSquaredTo(wreck) < 28f * 28f) return false;
            if (_ford?.HidesLanding(at) == true || _tideFork?.NearStones(at, 22f) == true) return false;
            foreach (var light in _townLights)
                if (at.DistanceSquaredTo(light.Feet) < 16f * 16f) return false;
            if (spatial.SurveyedGate is { } entrance && entrance.NearGatePost(entrance.ToTown(at), 13f)) return false;
            if (campClearing is { } clearing)
            {
                Vector2 fromCamp = at - clearing;
                if (Mathf.Abs(fromCamp.X) < 59f && Mathf.Abs(fromCamp.Y) < 42f)
                {
                    return false;
                }
            }
            foreach (WayNode node in _spatialGatherModels.Keys)
            {
                if (node.Feet.DistanceSquaredTo(at) < 31f * 31f)
                {
                    return false;
                }
            }
            return true;
        }

        if (!_sea && (_waySea || !onWay && biome == Terrain.Coast))
        {
            Vector2[] route = onWay ? _wayRoad : Array.Empty<Vector2>();
            foreach ((Vector2 centre, Vector2 radii) in _seas)
            {
                if (radii.X >= 180f)
                {
                    spatial.AddCoastalGroundcover(centre, radii, (size * 0.5f - centre).Normalized(),
                        world.Seed, CanPlaceCoastalPlant);
                }
            }

            if (onWay && biome == Terrain.Coast)
            {
                spatial.AddCoastalPathGrass(route, world.Seed ^ (ulong)_way,
                    at => CanPlaceCoastalPlant(at) && !IsWater(at));
            }

            bool CanPlaceCoastalPlant(Vector2 at)
            {
                if (!Walkable(at) || !ClearForDecoration(at)
                    || _exits.Exists(exit => exit.Point.DistanceSquaredTo(at) < 38f * 38f))
                {
                    return false;
                }
                if (!onWay)
                {
                    return !NearRoad(at, 21f);
                }
                for (int i = 1; i < route.Length; i++)
                {
                    if (Geometry2D.GetClosestPointToSegment(at, route[i - 1], route[i]).DistanceSquaredTo(at) < 23f * 23f)
                    {
                        return false;
                    }
                }
                return true;
            }
        }

        var meadow = new List<(Vector2 Feet, float Height, uint Seed)>();
        if (!onWay || biome != Terrain.Mountain)
        {
            bool inlandOutcrop = !onWay && _hasTown && biome is (Terrain.Desert or Terrain.Hills or Terrain.Mountain);
            float landmarkTownMargin = inlandOutcrop ? 110f : 165f;
            spatial.AddBiomeLandmarks(biome, size, onWay ? _wayRoad : Array.Empty<Vector2>(), bearing,
                !onWay && _hasTown ? _townAt : null,
                point => TerrainClearance(point, landmarkTownMargin) >= 0.96f && !IsWater(point) && ClearForDecoration(point), meadow);
        }
        if (onWay && biome == Terrain.Hills)
        {
            spatial.AddFoothillVerges(_wayRoad, world.Seed ^ (ulong)_way, point =>
                Walkable(point) && !NearRoad(point, 24f) && ClearForDecoration(point));
        }
        // Apply the new footprint only to scenery. Keep the original placements
        // for route, cache and crowd decisions and the indices of small tufts.
        IReadOnlyList<GroundArt.Decoration> decor = courtyard.HasValue || _roadWreckFoot.HasValue || campClearing.HasValue || _spatialGatherModels.Count > 0
            ? _decor.Where(piece => ClearForDecoration(piece.Feet)).ToArray() : _decor;
        if (!onWay && _hasTown && biome is (Terrain.Hills or Terrain.Plain))
        {
            spatial.AddGateGroves(_townAt, biome, world.Seed ^ (ulong)_region, decor, meadow,
                at => TerrainClearance(at, 105f) >= 0.25f && Walkable(at) && !IsWater(at) && ClearForDecoration(at));
        }
        if (onWay && !_waySea && !_wayRiver && biome is (Terrain.Hills or Terrain.Plain))
        {
            spatial.AddWaysideGroves(_wayRoad, world.Seed ^ (ulong)_way, at =>
                Walkable(at) && !IsWater(at) && !NearRoad(at, 30f) && ClearForDecoration(at)
                && !_nodes.Exists(node => node.Feet.DistanceSquaredTo(at) < 31f * 31f)
                && !decor.Any(piece => piece.Feet.DistanceSquaredTo(at) < 14f * 14f), meadow);
        }
        if (spatial.HasScaledGate)
            spatial.PlanGateGrove(biome, _region, decor, meadow, at => ClearGatePlanting(at) && ClearForDecoration(at));
        yield return true;

        spatial.AddFieldNature(decor, biome, towardShore, meadow, at => NearRoad(at, 39f));
        yield return true;

        IReadOnlyList<Vector2[]> paths = onWay ? [_wayRoad] : _roads;
        bool VergeClear(Vector2 at) => Walkable(at) && !IsWater(at) && !NearRoad(at, 11f) && ClearForDecoration(at);
        spatial.AddFieldUnderstory(decor, paths, VergeClear);
        if (!onWay || (!_waySea && !_wayRiver))
        {
            spatial.PlantRoadBanks(paths, world.Seed ^ (ulong)(onWay ? _way : _region), VergeClear, at => !NearRoad(at, 40f) && VergeClear(at)
                && !_townLights.Exists(light => light.Feet.DistanceSquaredTo(at) < 52f * 52f)
                && !(spatial.SurveyedGate is { } gate && gate.NearGatePost(gate.ToTown(at), 45f))
                && !_exits.Exists(exit => exit.Point.DistanceSquaredTo(at) < 52f * 52f)
                && !_nodes.Exists(node => node.Feet.DistanceSquaredTo(at) < 29f * 29f)
                && !decor.Any(piece => piece.Feet.DistanceSquaredTo(at) < 16f * 16f));
        }
        spatial.AddTerrainDetails(biome, _decor, courtyard, frontage, _onBypass);
    }

    private void DressFieldExit(TownSpatialView view, Exit exit, Vector2 outward)
    {
        if (!exit.ToSea)
        {
            exit.Roost = view.AddFieldMilestone(exit.Point, outward,
                point => Walkable(point) && !NearRoad(point, 12f));
            _spatialExitRegions.Add(exit.Region);
            return;
        }
        // The command target stays on the dry path. Find an angle that fits
        // both ends of the moored boat inside the bay.
        for (float radius = 4f; radius <= 36f; radius += 4f)
        {
            for (int fan = 0; fan < 5; fan++)
            {
                float turn = (fan % 2 == 0 ? 1f : -1f) * ((fan + 1) / 2) * 0.26f;
                Vector2 direction = outward.Rotated(turn);
                Vector2 shore = exit.Point + direction * radius;
                if (!IsInBay(shore))
                {
                    continue;
                }
                if (!TownSpatialView.FitsLanding(exit.Point, shore, IsInBay)) continue;
                var landing = view.AddFieldLanding(exit.Point, shore);
                exit.Landing = landing;
                _spatialLandingBoats.Add(landing.Feet);
                _spatialExitRegions.Add(exit.Region);
                return;
            }
        }
    }

    private Exit? PointedLanding(Vector2 pointer)
    {
        if (!SpatialActive || _spatialLandingBoats.Count == 0) return null;
        var ray = _spatial!.FieldRayAt(pointer);
        float distance = ray.Far;
        Exit? best = null;
        foreach (var exit in _exits)
            if (exit.Landing is { } berth && berth.Nearer(ray, ref distance)) best = exit;
        return best;
    }

    private (TownSpatialView.GateTarget? Roof, FieldSite? Site, bool Hit) PointedFieldModel(Vector2 point)
    {
        var ray = _spatial!.FieldRayAt(point);
        float distance = ray.Far;
        var roof = TownWalkAllowed ? _spatial.GateRoofAt(ray, ref distance) : null;
        FieldSite? nearest = null;
        foreach (FieldSite site in _sites)
        {
            if (site.Shown(_run!, Peek) && _spatialLandmarkBounds.TryGetValue(site.Id, out var box)
                && box is { } solid && ray.Nearer(solid, ref distance))
                nearest = site;
        }
        // A foreground stall or lamp has no venue, but is not empty space
        // where the site's expanded touch target should catch the click.
        if (nearest != null) return (null, nearest, true);
        if (roof != null && _spatial.HitsGateLight(ray, distance)) return (null, null, true);
        return (roof, null, distance < ray.Far);
    }

    private FieldSite? PointedSite(Vector2 ground, Vector2 screen)
    {
        if (_sites.Count == 0) return null;
        if (SpatialActive)
        {
            var (_, site, hit) = PointedFieldModel(screen);
            if (hit) return site;
        }

        // Preserve the larger touch target in empty space and the original
        // flat map, without letting the rectangle reach through a building.
        foreach (FieldSite candidate in _sites)
        {
            if (!candidate.Shown(_run!, Peek)) continue;
            if (!SpatialActive)
            {
                if (candidate.Hit.Grow(4f).HasPoint(ground)) return candidate;
            }
            else if (_spatial!.TryProjectFieldGround(candidate.Feet, out Vector2 feet)
                && new Rect2(feet + candidate.Hit.Position - candidate.Feet, candidate.Hit.Size).Grow(4f).HasPoint(screen))
                return candidate;
        }
        return null;
    }

    private Vector2 SiteFacingRoad(Vector2 feet)
    {
        float nearest = 160f * 160f;
        Vector2 outward = Vector2.Down;
        foreach (Vector2[] road in _roads)
        {
            for (int i = 1; i < road.Length; i++)
            {
                Vector2 toward = Geometry2D.GetClosestPointToSegment(feet, road[i - 1], road[i]) - feet;
                if (toward.LengthSquared() < nearest && toward.LengthSquared() > 16f)
                {
                    nearest = toward.LengthSquared();
                    outward = toward.Normalized();
                }
            }
        }
        return outward;
    }

    private void PrepareTerrainRoadSegments()
    {
        _terrainRoadSegments.Clear();
        if (_gateApproach is { } approach)
        {
            for (int i = 1; i < approach.Length; i++)
            {
                Add(approach[i - 1], approach[i]);
            }
        }

        for (int index = 0; index < _roads.Count; index++)
        {
            Vector2[] road = _roads[index];
            for (int i = 1; i < road.Length; i++)
            {
                Add(road[i - 1], road[i]);
            }
            // Grade beyond walkable endpoints so the visible trail still meets the surrounding terrain.
            if (_way >= 0 && road == _wayRoad)
            {
                Add(road[0], FieldRelief.ContinueRoad(road[0], road[1]));
            }
            if (_way >= 0 ? road == _wayRoad : !_exits[index].ToSea)
            {
                Add(road[^1], FieldRelief.ContinueRoad(road[^1], road[^2]));
            }
        }

        IndexTerrainRoadSegments();

        void Add(Vector2 start, Vector2 end)
        {
            Vector2 direction = end - start;
            // Keep a small margin beyond the actual falloff so float rounding at the edge cannot alter grading.
            var bounds = new Rect2(start.Min(end), direction.Abs()).Grow(TerrainRoadReach + 1f);
            _terrainRoadSegments.Add(new ClearanceSegment(start, direction, direction.LengthSquared(), bounds));
        }
    }

    private void IndexTerrainRoadSegments()
    {
        if (_terrainRoadSegments.Count == 0)
        {
            _terrainRoadSize = Vector2I.Zero;
            return;
        }

        Rect2 firstBounds = _terrainRoadSegments[0].Bounds;
        Vector2I lower = TerrainRoadCell(firstBounds.Position);
        Vector2I upper = TerrainRoadCell(firstBounds.End);
        foreach (ClearanceSegment segment in _terrainRoadSegments)
        {
            lower = lower.Min(TerrainRoadCell(segment.Bounds.Position));
            upper = upper.Max(TerrainRoadCell(segment.Bounds.End));
        }

        _terrainRoadOrigin = lower;
        _terrainRoadSize = upper - lower + Vector2I.One;
        int count = _terrainRoadSize.X * _terrainRoadSize.Y;
        if (_terrainRoadCells.Length < count)
        {
            _terrainRoadCells = new List<int>?[count];
        }
        else
        {
            for (int i = 0; i < count; i++)
            {
                _terrainRoadCells[i]?.Clear();
            }
        }

        // Store the existing expanded bounds in each intersecting cell. Queries still test the exact bounds.
        for (int i = 0; i < _terrainRoadSegments.Count; i++)
        {
            Rect2 segment = _terrainRoadSegments[i].Bounds;
            Vector2I first = TerrainRoadCell(segment.Position) - _terrainRoadOrigin;
            Vector2I last = TerrainRoadCell(segment.End) - _terrainRoadOrigin;
            for (int y = first.Y; y <= last.Y; y++)
            {
                for (int x = first.X; x <= last.X; x++)
                {
                    (_terrainRoadCells[y * _terrainRoadSize.X + x] ??= new List<int>()).Add(i);
                }
            }
        }
    }

    private static Vector2I TerrainRoadCell(Vector2 point) =>
        new(Mathf.FloorToInt(point.X / TerrainRoadCellSize), Mathf.FloorToInt(point.Y / TerrainRoadCellSize));

    private float TerrainRoadDistanceSquared(Vector2 at)
    {
        const float maxDistance = TerrainRoadReach * TerrainRoadReach;
        Vector2I cell = TerrainRoadCell(at) - _terrainRoadOrigin;
        if ((uint)cell.X >= (uint)_terrainRoadSize.X || (uint)cell.Y >= (uint)_terrainRoadSize.Y
            || _terrainRoadCells[cell.Y * _terrainRoadSize.X + cell.X] is not { } candidates)
        {
            return maxDistance;
        }

        float search = maxDistance;
        foreach (int index in candidates)
        {
            ClearanceSegment segment = _terrainRoadSegments[index];
            if (!segment.Bounds.HasPoint(at))
            {
                continue;
            }

            Vector2 nearest = segment.LengthSquared > 0.0001f
                ? segment.Start + segment.Direction * Mathf.Clamp((at - segment.Start).Dot(segment.Direction) / segment.LengthSquared, 0f, 1f)
                : segment.Start;
            search = Mathf.Min(search, nearest.DistanceSquaredTo(at));
        }
        return search;
    }

    private float TerrainClearance(Vector2 at) => TerrainClearance(at, 165f);

    private float TerrainClearance(Vector2 at, float townMargin)
    {
        float clearance = _hasTown ? at.DistanceTo(_townAt) - townMargin : float.PositiveInfinity;
        // The terrain is sampled before SurveyField installs the new gate.
        // Cover a complete 14 by 16 grid diagonal outside the surveyed plots
        // so the interpolated floor, shoes and pointer ray meet at grade.
        if (clearance > 0f && _hasTown && !OnWay && !Peek && _landingSurvey is { } survey)
        {
            Rect2 ward = survey.GateWard;
            float toWard = at.DistanceTo(at.Clamp(ward.Position, ward.End));
            Rect2 frontage = survey.GateFrontage;
            float toWall = at.DistanceTo(at.Clamp(frontage.Position, frontage.End));
            clearance = Mathf.Min(clearance, Mathf.Min(toWard, toWall) - 22f);
        }
        if (_ford is { } ford)
        {
            clearance = Mathf.Min(clearance, ford.BankDistance(at) - 22f);
        }
        if (_river)
        {
            clearance = Mathf.Min(clearance, Mathf.Abs(at.X - RiverX(at.Y)) - RiverHalfAt(at.Y) - 16f);
        }
        foreach ((Vector2 centre, Vector2 radii) in _seas)
        {
            clearance = Mathf.Min(clearance, ShoreClearance(centre, radii));
        }
        foreach ((Vector2 centre, Vector2 radii) in _mud)
        {
            clearance = Mathf.Min(clearance, ShoreClearance(centre, radii));
        }
        foreach (FieldSite site in _sites)
        {
            clearance = Mathf.Min(clearance, at.DistanceTo(site.Feet) - (site.SaltMirror ? 84f : 49f));
        }
        foreach (Exit exit in _exits)
        {
            clearance = Mathf.Min(clearance, at.DistanceTo(exit.Point) - 32f);
        }
        if (clearance <= 0f)
        {
            return 0f;
        }

        clearance = Mathf.Min(clearance, Mathf.Sqrt(TerrainRoadDistanceSquared(at)) - RoadClearanceMargin);
        return Mathf.SmoothStep(0f, TerrainBlendMargin, clearance);

        float ShoreClearance(Vector2 centre, Vector2 radii)
        {
            float relativeDistance = ((at - centre) / radii).Length();
            return (relativeDistance - 1f) * Mathf.Min(radii.X, radii.Y) - 12f;
        }
    }

    private Action?[] _flatDecorationDrawers = Array.Empty<Action>();
    private Vector2 _flatDecorationOffset;

    private void OrderFlatDecorations(List<(float Y, Action Draw)> order, Vector2 offset)
    {
        if (SpatialActive || _ground is not { } ground)
        {
            return;
        }

        _flatDecorationOffset = offset;
        if (_flatDecorationDrawers.Length != _decor.Count)
        {
            _flatDecorationDrawers = new Action?[_decor.Count];
        }

        const float margin = 40f;
        float left = _camera.X - margin;
        float right = _camera.X + Width + margin;
        float top = _camera.Y - margin;
        float bottom = _camera.Y + Height + margin * 2f;
        // Both field layouts keep the list sorted by the feet of the decorations.
        int first = 0;
        int end = _decor.Count;
        while (first < end)
        {
            int middle = first + (end - first) / 2;
            if (_decor[middle].Feet.Y <= top)
            {
                first = middle + 1;
            }
            else
            {
                end = middle;
            }
        }

        for (int i = first; i < _decor.Count; i++)
        {
            GroundArt.Decoration piece = _decor[i];
            if (piece.Feet.Y >= bottom)
            {
                break;
            }
            if (piece.Feet.X <= left || piece.Feet.X >= right || _onBypass?.Contains(piece.Feet) == true)
            {
                continue;
            }
            order.Add((piece.Feet.Y, _flatDecorationDrawers[i] ??= PrepareFlatDecoration(ground, piece)));
        }
    }

    private void AddUpstreamRiffle(TownSpatialView spatial)
    {
        for (float y = FieldHeight * 0.38f; y > 40f; y -= 24f)
        {
            Vector2 plunge = new(RiverX(y), y);
            if (!NearRoad(plunge, 34f) && !_bridges.Exists(bridge => bridge.DistanceTo(plunge) < 58f))
            {
                var downhill = new Vector2(RiverX(y + 6f) - RiverX(y - 6f), 12f);
                spatial.AddRiverRiffle(plunge, downhill.Normalized(), RiverHalfAt(y));
                return;
            }
        }
    }

    private void StageFieldBeasts(TownSpatialView view, CampaignWorld world, Color tint)
    {
        if (_way < 0 || _wildArt is null)
        {
            return;
        }

        WildDef kind = world.WildOf(world.Ways[_way]);
        foreach (WayBeast beast in _beasts)
        {
            if (!TrySpatialBeastPiece(_wildArt, kind, beast, out TownPiece piece))
            {
                continue;
            }

            view.AddSprite(_wildArt.Sheet, piece.Source, beast.Pos, BeastSpriteOffset(beast, piece),
                tint * BeastTint(beast), beast.FaceLeft != _wildArt.FacesLeft);
        }
    }

    private void StageFieldActors(TownSpatialView view, CampaignWorld world, Color tint, float delta)
    {
        if (MarchArmy != null) tint = ColumnLight(tint);
        _stagedFieldActors.Clear();
        _purseOffsets.Clear();
        if (_run?.Hero is not { } hero)
        {
            return;
        }
        if (_sea)
        {
            Vector2? course = _voyage.HasValue ? _fieldHeading : null;
            Vector3 deck = view.MoveTravellerBoat(_hero, _time, delta, _boatWakeStrength * (world.IsNight ? 0.55f : 1f), course);
            var (sheet, source) = FieldPersonArt(world, hero.Culture, hero, walked: 0f, moving: false);
            if (sheet is not null)
            {
                view.AddBoatPassenger(sheet, source, deck, tint, ProjectFacing(hero.Id, 0, _fieldHeading).Left,
                    markOcclusion: true);
            }
            return;
        }

        if (_sprites is null)
        {
            return;
        }

        var commander = FieldCommanderPose;
        if (_stranded is { } guest)
            AddActor(guest.Person, StrandedPick, guest.Feet, StrandedHeading(guest), guest.Walked, guest.Moving);
        int follower = 0;
        foreach (Character person in VisualFollowers(world, hero))
        {
            var motion = _followerMotion[++follower];
            int index = motion.Index;
            if (motion.Gait.Person != person.Id)
            {
                continue;
            }

            Vector2 feet = motion.Feet;
            Vector2 heading = FollowerHeading(index);
            AddActor(person, follower, feet, heading, motion.Gait.Phase, motion.Gait.Moving);
        }
        DrawCompanyLosses(view, tint, null);
        if (!SleepingByFire(world))
            AddActor(hero, 0, commander.Feet, commander.Heading, commander.Walked, commander.Moving);

        void AddActor(Character person, int slot, Vector2 feet, Vector2 heading, float walked, bool moving)
        {
            (bool left, bool rear) = ProjectFacing(person.Id, slot, heading);
            var (sheet, source) = FieldPersonArt(world, person.Culture, person, walked, moving, rear);
            if (sheet is null)
            {
                return;
            }
            // Preserve the face at the wide gate lens. The foot remains on the
            // same projected ground point as the marker and contact shadow.
            float size = FieldActorScale;
            view.AddContact(feet, field: true, scale: size);
            // Keep the leader readable against the dark stone at night.
            Color coat = slot == 0 && MarchArmy == null ? tint.Lerp(Colors.White,
                .56f * FieldClock(world).Moon) : tint;
            view.AddSprite(sheet, source, feet, PersonSpriteOffset, coat, left,
                markOcclusion: person.Id == hero.Id, pixelSize: size,
                light: slot == 0 && MarchArmy == null ? view.TravellerLight(feet) : null);
            if (slot == 0 && SearchingAtWreck(world, hero)) ShowSearchProbe(view, feet, left);
            _stagedFieldActors.Add(person.Id);
            if (slot == StrandedPick && _rescue is { Price: > 0 })
            {
                float ratio = size / PersonScale;
                var hand = new Vector2(left ? -7f : 7f, -7f);
                view.ShowHandPurse(feet, hand, CompanyPurse.Pouch(true), ratio);
                _purseOffsets[person.Id] = hand * ratio;
            }
            else if (slot > 0 && _hasTown && !OnWay && !Peek && MarchArmy == null
                && !InCustody && _rescue == null && HasLastSack(person))
            {
                // Use the companion's staged scale, feet and facing. Their
                // purse is put away until the market handoff is complete.
                view.ShowGateSack(new(feet, left, walked, moving, size / PersonScale), CampaignRun.SackBand(person.Id));
            }
            else if (slot != 0 && _run!.DayPay(person.Id) is { } pay)
            {
                float ratio = size / PersonScale;
                Vector2 hand = view.ShowCompanyPurse(commander.Feet, feet, pay, PayElapsed(pay), ratio);
                RememberPurse(pay, hand, ratio);
            }
        }

        (bool Left, bool Rear) ProjectFacing(int person, int slot, Vector2 heading)
        {
            Vector2 direction = view.FieldDirection(heading.Normalized());
            if (slot == StrandedPick)
                return ProjectedSpriteFacing.Resolve(direction.X, direction.Y, false, false);
            var remembered = _fieldSpriteFacings[slot];
            (bool left, bool rear) = (remembered.Person == person ? remembered.Facing : null) ?? (_faceLeft, false);
            var facing = ProjectedSpriteFacing.Resolve(direction.X, direction.Y, left, rear);
            _fieldSpriteFacings[slot] = (person, facing);
            return facing;
        }
    }

    private Vector2 FieldScreenDirection(Vector2 direction) =>
        SpatialActive ? _spatial!.FieldDirection(direction) : direction;

    private Vector2 FieldPoint(Vector2 world, Vector2 offset) =>
        SpatialActive ? _spatial!.GroundToView(world) : world + offset;

    private float FieldDepth(Vector2 world) =>
        SpatialActive ? _spatial!.GroundToView(world).Y : world.Y;

    private Vector2 FieldWorld(Vector2 screen) =>
        SpatialActive ? _spatial!.FieldPointer(screen) : screen + _camera;
}
