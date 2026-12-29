using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const float FieldMinZoom = 0.76f;
    private const float RoomSurveyZoom = .46f;
    private const float FieldMaxZoom = 1.8f;
    private const float DefaultCameraFov = 28f;
    private const float ScenicCameraFov = 40f;
    private const float ScenicTilt = 21f;
    private float _viewFov = DefaultCameraFov;
    private const float DefaultShadowDistance = 900f;
    private float _shadowDistance = DefaultShadowDistance;
    private float _shadowFadeStart = 0.8f;
    private float _cameraHalfSlope = Mathf.Tan(Mathf.DegToRad(DefaultCameraFov * 0.5f));
    private const float DefaultTownYaw = 32f;
    private float _baseCameraYaw = DefaultTownYaw;
    private float _baseCameraTilt = 35f;
    private Vector2 _focusOffset = new(0f, -14f);
    private float _framing = 1f;
    private Vector3 _followFocus;
    private Vector3? _lastWalkTarget;
    private bool _followReady;
    private float _marchYaw;
    private float _marchTilt;
    private float _bankBlend;
    private float _orbitYaw;
    private float _orbitTilt;
    // The command is kept in _orbitYaw/_orbitTilt. The remainder belongs
    // only to the live lens, so repeating a key never loses a turn.
    private Vector2 _orbitRemainder, _orbitVelocity;
    internal static bool SteadyCamera => Ui.UiFx.Still || GameOptions.ReduceCameraMotion;
    private float _storedOrbitTilt;
    private bool _scenicView;
    private float _fieldZoom = 1f;

    private float _opticalZoom = 1f;
    private bool _orbitDragging;
    private (Vector3 Degrees, Vector3 Radians, Basis Basis)? _appliedCameraOrbit;
    private Vector2 _cameraGroundCentre = Vector2.Inf;
    private float _cameraGroundZoom;
    private float _cameraGroundBankBlend;
    private float _cameraGroundOpticalZoom;
    private Vector3 _cameraGroundTarget;

    // Scenery and occlusion follow the live lens. Resident placement and
    // simulation continue to use the town's stable foreground direction.
    internal Vector2 StreetForeground => ReliefForegroundAt(_baseCameraYaw + CameraAngles.Yaw);

    internal bool OrbitDragging => _orbitDragging;
    internal float FieldZoom => _fieldZoom;

    // Keep the resting direction. Never replay a pan or an old screen anchor.
    internal int LocalTurn
    {
        get
        {
            float turn = _orbitYaw;
            if (RoomView) turn += _roomReverse ? 180f : 0f;
            else if (_gateTurn is { } gate) turn += gate.Held ? GateTurnOffset().X : gate.RestYaw;
            return SavedYaw(turn);
        }
    }

    private static int SavedYaw(float turn) => Mathf.Wrap(Mathf.RoundToInt(turn * 10f), -1800, 1800);

    // F5 can land after the crossing but before the first street draw.
    // Match ConfigureTownCamera and ContinueThroughGate without consuming the frame.
    internal static int ArrivalTurn(TownSpatialView? view, GateFrame frame, TownPlan plan, int tile, Terrain terrain, int region)
    {
        if (view?._framedTown != region) view = null;
        if (view is { UntouchedGateLens: false } || frame.Bearing is not { } entry
            || SteadyCamera && !frame.Surveyed)
            return view?.LocalTurn ?? 0;
        var (rest, yaw) = GateYaw(entry.X, TownLens(plan, tile, terrain, region).Yaw, frame.Surveyed);
        return SavedYaw(SteadyCamera ? rest + yaw : rest);
    }

    internal void RestoreLocalTurn(int turn)
    {
        float degrees = turn * .1f;
        if (RoomView)
        {
            _roomReverse = ReverseRoomFrom(degrees);
            _baseCameraYaw = RoomRestYaw;
            if (_roomReverse) degrees = Mathf.Wrap(degrees - 180f, -180f, 180f);
        }
        // A retained quarter turn at the gate must still allow the lens to
        // follow the player back out. A manual orbit would disable that.
        else if (StreetBuilt && turn != 0 && turn % 900 == 0)
        {
            _gateTurn = new GateTurn(Vector2.Zero, 1f, Vector2.Zero, degrees) { Age = 1f };
            return;
        }
        SetCameraYaw(degrees);
    }

    internal Vector2 FieldZoomLimits => RoomView
        ? new(_roomGroundMap == null ? FieldMinZoom : RoomSurveyZoom, 1f)
        : new(FieldMinZoom, FieldMaxZoom);

    internal void SetFieldZoom(float zoom) => _fieldZoom = Mathf.Clamp(zoom, FieldZoomLimits.X, FieldZoomLimits.Y);

    // This is an offset to the usual ground target, below any explicit
    // screen anchor. Returning through a doorway can still pin the feet.
    internal Vector2 StreetLook(GateSurvey street)
    {
        float depth = street.Front.Y - street.GateWard.Position.Y;
        float room = Mathf.SmoothStep(96f, 200f, depth);
        return (Vector2.Up * Mathf.Min(49f, depth * .23f) - _focusOffset) * (room / _fieldZoom);
    }

    private int _framedTown = -1;

    internal void LiftOverEaves(float amount, float delta)
    {
        // Relinquish the automatic lift gradually when the player turns
        // the camera under a roof. A hard reset snaps the pitch by up to 20°.
        if (SteadyCamera || !_followReady) _marchTilt = 0f;
        else
        {
            bool manual = _scenicView || _orbitDragging || _orbitTilt != 0f || _orbitYaw != 0f;
            // A high view carried out of a room may already clear the eaves.
            // Count it towards the same pitch limit as the camera controls.
            float lift = manual ? 0f : 20f * amount;
            if (lift > 0f && _gateTurn.HasValue)
                lift = Mathf.Clamp(OrbitTiltLimits.Y - _baseCameraTilt - GateTurnOffset().Y, 0f, lift);
            _marchTilt = Mathf.MoveToward(_marchTilt, lift, 19f * delta);
        }
    }

    private void ConfigureTownCamera(TownPlan plan, int tile, Terrain terrain, int region)
    {
        InvalidateCameraGround();
        if (_framedTown != region)
        {
            _framedTown = region;
            ResetCamera();
        }

        (_baseCameraYaw, _baseCameraTilt, _framing, _focusOffset) = TownLens(plan, tile, terrain, region);
    }

    // Residents are placed before the first viewport is presented. Use the
    // same shore and harbour bearing, even when coming from another region.
    internal static Vector2 ArrivalForeground(TownPlan plan, int tile, Terrain terrain, int region) =>
        ReliefForegroundAt(TownLens(plan, tile, terrain, region).Yaw);

    private static (float Yaw, float Tilt, float Framing, Vector2 Offset) TownLens(
        TownPlan plan, int tile, Terrain terrain, int region)
    {
        float variation = (int)(TownGround.Hash(plan.CenterX, plan.CenterY, (ulong)region) % 13) - 6f;
        var (yaw, tilt, framing) = terrain switch
        {
            Terrain.Forest or Terrain.Jungle => (24f + variation, 29f, 0.94f),
            Terrain.Mountain or Terrain.Hills => (35f + variation, 28f, 1.04f),
            Terrain.Coast or Terrain.River => (26f + variation, 30f, 1.02f),
            _ => (31f + variation, 33f, 0.98f),
        };
        // Leave a strip of street visible between the near eaves and the next doorway.
        tilt += 5f;
        var offset = new Vector2(0f, -14f);
        if (terrain is not (Terrain.Coast or Terrain.River))
        {
            return (yaw, tilt, framing, offset);
        }

        Vector2 square = new(plan.CenterX + 0.5f, plan.CenterY + 0.5f);
        Vector2 water = Vector2.Zero;
        float count = 0f;
        for (int y = Mathf.Max(0, plan.CenterY - 16); y < Mathf.Min(plan.Height, plan.CenterY + 17); y++)
        {
            for (int x = Mathf.Max(0, plan.CenterX - 16); x < Mathf.Min(plan.Width, plan.CenterX + 17); x++)
            {
                if (plan[x, y] == TownTile.Water)
                {
                    water += new Vector2(x + 0.5f, y + 0.5f);
                    count++;
                }
            }
        }
        if (count <= 0f)
        {
            return (yaw, tilt, framing, offset);
        }
        Vector2 shore = (water / count - square) * tile;
        if (shore.LengthSquared() >= 9f)
        {
            float direction = Mathf.RadToDeg(Mathf.Atan2(shore.X, shore.Y * DepthScale));
            if (HasOpenHarbour(plan))
            {
                yaw = Mathf.Wrap(direction + 126f + variation * 1.4f, -180f, 180f);
                tilt = 34f;
                offset = shore.Normalized() * 28f;
                framing = 1.10f;
                return (yaw, tilt, framing, offset);
            }
            offset += shore.Normalized() * 17f;
            yaw = Mathf.Abs(Mathf.Wrap(direction - yaw, -180f, 180f)) < 70f
                ? yaw - 15f : yaw + 12f;
        }
        return (yaw, tilt, framing, offset);
    }

    private void ConfigureFieldCamera(Vector2 bearing, Vector2 shore, bool travelWay)
    {
        // A held threshold belongs to the previous terrain. A fresh
        // departure, if any, is installed after this field is surveyed.
        if (_gateTurn.HasValue)
        {
            _gateTurn = null;
            EndRoomReturn();
        }
        _marchYaw = _marchTilt = _bankBlend = 0f;
        float heading = Mathf.RadToDeg(Mathf.Atan2(bearing.Y * DepthScale, bearing.X));
        // Keep the gate oblique, but leave the four regional exits in
        // their atlas quadrants before an order picks a particular road.
        _baseCameraYaw = travelWay ? Azimuth + heading : 12f;
        (_baseCameraTilt, _framing) = _fieldBiome switch
        {
            Terrain.Desert => (33f, 1.06f),
            Terrain.Steppe => (35f, 1.04f),
            Terrain.Jungle => (36f, 1.01f),
            Terrain.Mountain => (34f, 1.08f),
            _ => (39f, 1f),
        };
        _focusOffset = Vector2.Zero;
        _followReady = false;
        if (_fieldRelief is { MountainPass: true } relief)
        {
            _baseCameraYaw = relief.ValleySide > 0f ? 23f : 203f;
            _baseCameraTilt = 24f;
            _focusOffset = new Vector2(0f, relief.ValleySide * 58f);
            _framing = 1.31f;
        }
        else if (shore.LengthSquared() > 0.01f)
        {
            // View the coastline from the water with enough room for the shore and its landmarks.
            _baseCameraYaw = Mathf.RadToDeg(Mathf.Atan2(shore.X, shore.Y * DepthScale)) + (travelWay ? 49f : 24f);
            _baseCameraTilt = travelWay ? 28f : 32f;
            _focusOffset = shore.Normalized() * 39f;
            _framing = 1.14f;
        }
        else if (_fieldBiome == Terrain.River)
        {
            _baseCameraYaw = 32f;
            _baseCameraTilt = travelWay ? 27f : 30f;
            _focusOffset = new Vector2(-11f, -13f);
        }

        if (_fieldRelief?.TravelBank is not null)
        {
            // Give the opposing shore room to appear over the bank while following the road.
            _baseCameraTilt = Mathf.Min(_baseCameraTilt, 25f);
        }
    }

    // The same road uses regional coordinates at the gate and a local X axis
    // in the wilderness. At the focus, the projected heading is proportional to
    // (cos(a + yaw), sin(a + yaw) * sin(tilt)), where a includes depth scaling.
    // Rotating both input directions by 180 degrees leaves the correction intact.
    internal void SetMarchLens(Vector2 tangent, Vector2 bearing, float weight, float delta, float turnWeight)
    {
        if (GameOptions.ReduceCameraMotion) turnWeight = 0f;
        float turn = 0f;
        float pitch = 0f;
        _bankBlend = 0f;
        if (!tangent.IsZeroApprox() && !bearing.IsZeroApprox())
        {
            // Undo the apparent shortening of depth at this pitch before
            // solving for yaw. The map direction is already in screen space.
            // Preserve the view across a cliff edge and the far bank of a ford.
            bool cliff = _fieldRelief is { MountainPass: true } || _fieldBiome == Terrain.Coast;
            bool bank = !cliff && (_fieldRelief?.TravelBank != null || _fieldBiome == Terrain.River);
            float blend = cliff ? weight : bank ? Mathf.Lerp(.5f, 1f, weight) : 1f;
            float tilt = cliff ? _baseCameraTilt : Mathf.Lerp(_baseCameraTilt, 41f, blend);
            tangent.Y *= DepthScale;
            bearing.Y /= Mathf.Sin(Mathf.DegToRad(tilt));
            float target = Mathf.RadToDeg(tangent.AngleTo(bearing));
            float difference = Mathf.Wrap(target - _baseCameraYaw, -180f, 180f);
            float limit = cliff ? 8f : bank ? 45f : 58f;
            // A switchback around the far wall may initially face away from
            // the destination. Never orbit behind the wall to force a match.
            float strength = 1f - Mathf.SmoothStep(64f, 102f, Mathf.Abs(difference));
            turn = Mathf.Clamp(difference, -limit, limit) * strength * (cliff ? blend : 1f);
            pitch = (tilt - _baseCameraTilt) * strength;
            if (bank) _bankBlend = blend * strength;
        }

        // Enter a loaded road in its final pose. Only ease a change to the
        // live scene, leaving the player's own orbit and zoom independent.
        float dt = LensDelta(delta);
        _marchYaw = EaseLens(_marchYaw, turn * turnWeight, dt);
        _marchTilt = EaseLens(_marchTilt, pitch * turnWeight, dt);
        _bankBlend *= turnWeight;
    }

    private Rect2? _visibleGroundBounds;
    private Transform3D? _visibleGroundPose;

    private void SetCameraFov(float degrees)
    {
        _viewFov = degrees;
        _cameraHalfSlope = Mathf.Tan(Mathf.DegToRad(degrees * 0.5f));
        // Keep the optical distance to the ground. The extra rows above the
        // HUD use the same rays per pixel as the field about to take over.
        _camera.Fov = _openingFrustum
            ? Mathf.RadToDeg(2f * Mathf.Atan(_cameraHalfSlope * FieldView.OpeningPixels.Y / FieldView.Height))
            : degrees;
        InvalidateFacingProjections();
        _visibleGroundBounds = null;
    }

    // A reused viewport may still hold a half-finished scenic transition.
    // Settle every lens component together before projecting the first frame.
    private float LensDelta(float delta) => _followReady && !SteadyCamera ? delta : 0f;

    private (Vector2 Door, Vector2 Pixel, float Zoom, float Age, bool Gate)? _fromRoom;

    internal bool CrossingThreshold => _fromRoom.HasValue;

    internal void EndRoomReturn() => _fromRoom = null;

    private static Vector2 DoorPixel(Vector2 pixel) => pixel.Clamp(new Vector2(30f, 44f),
        new Vector2(TownView.Width - 30f, TownView.Height - 20f));

    internal void ReturnFromRoom(Vector2 door, Vector2 pixel, float pixelsPerUnit, bool throughGate = false)
    {
        // Frame the door, not the moving hero. The first step away from it
        // must already travel on screen, even while the view is pulling back.
        pixel = throughGate
            ? pixel.Clamp(new Vector2(72f, 48f), new Vector2(TownView.Width - 72f, TownView.Height - 28f))
            : DoorPixel(pixel);
        float zoom = Mathf.Min(2.2f, pixelsPerUnit * _framing);
        _fromRoom = (door, pixel, zoom, 0f, throughGate);
    }

    private bool TrackCamera(Vector2 centre, float zoom, float delta)
    {
        float lensDelta = LensDelta(delta);
        bool lensChanged = false;
        if (_outdoorEnvironment is not null && !RoomView)
        {
            float fov = EaseLens(_viewFov, _scenicView ? ScenicCameraFov : DefaultCameraFov, lensDelta);
            if (fov != _viewFov)
            {
                SetCameraFov(fov);
                lensChanged = true;
            }
        }
        if (_gateTurn is { } turn)
        {
            if (turn.Age >= turn.Duration)
            {
                if (turn.RestYaw == 0f) _gateTurn = null;
            }
            else if (!turn.Held && SteadyCamera)
            {
                // Switching motion back on later must not resume a pan from
                // a gate left behind. Home and manual controls remain live.
                turn.Held = true;
                _gateTurn = turn;
            }
            // Keep the last room bearing through the zoom off the steps.
            // The street can ease back once the walker is clear of the door.
            else if (_followReady && !turn.Held && !turn.Walk.HasValue && _fromRoom is not { Gate: false })
            {
                // Keep the approach in profile while clearing the opening.
                // Still drift to the normal lens if the player stops here.
                float clearance = Mathf.SmoothStep(30f, 61f, centre.DistanceTo(turn.Entry));
                turn.Age += lensDelta * Mathf.Lerp(.19f, 1f, Mathf.Max(clearance, Mathf.SmoothStep(.1f, .5f, turn.Age)));
                _gateTurn = turn;
            }
        }
        Transform3D cameraTransform = ApplyCameraOrbit(lensDelta);
        Vector3 previousFocus = _followFocus;
        float commandedZoom = zoom * _fieldZoom;
        var feet = _anchorFeet;
        var pixel = _anchorPixel;
        float weight = _anchorWeight;
        if (weight == 0f && _gateTurn is { Quiet: { } hold } held)
        {
            (pixel, feet, weight) = hold;
            // In reduced motion, only walking changes the framing. The
            // player's zoom multiplier stays independent of the gate.
            if (held.QuietZoom is float scale) commandedZoom = Mathf.Lerp(zoom, scale, weight) * _fieldZoom;
        }
        if (_fromRoom is { } step)
        {
            if (weight > 0f || SteadyCamera || _orbitDragging || step.Age >= .55f)
                EndRoomReturn();
            else
            {
                feet = step.Door;
                pixel = step.Pixel;
                // A late first draw doesn't consume the pan. Limit only the
                // lens step, so a slow renderer never slows the walker down.
                if (!step.Gate) step.Age += Mathf.Min(lensDelta, .075f);
                weight = 1f - Mathf.SmoothStep(0f, .55f, step.Age);
                commandedZoom = Mathf.Lerp(commandedZoom, step.Zoom, weight);
                if (step.Gate) step.Age += delta;
                _fromRoom = step;
            }
        }
        if (lensDelta <= 0f)
        {
            _opticalZoom = commandedZoom;
        }
        else if (_opticalZoom != commandedZoom)
        {
            _opticalZoom = Mathf.Lerp(_opticalZoom, commandedZoom, 1f - Mathf.Exp(-12f * lensDelta));
        }
        Vector3 target = CameraGroundTarget(centre, zoom);
        if (weight > 0f)
        {
            var basis = cameraTransform.Basis;
            var screen = pixel - new Vector2(TownView.Width, TownView.Height) * .5f;
            var offset = (basis.X * screen.X - basis.Y * screen.Y) * (_framing / _opticalZoom);
            target = target.Lerp(GroundActorSpatial(feet) - offset, weight);
        }
        bool walkingView = weight == 0f && !_orbitDragging && !SteadyCamera;
        Vector3 difference = target - _followFocus;
        if (!_followReady || difference.LengthSquared() > 180f * 180f)
        {
            _followFocus = target;
            _followReady = true;
        }
        else if (difference != Vector3.Zero)
        {
            // Frame-rate independent damping. Catch up more quickly when moving at travelling speed.
            float rate = 9.5f + Mathf.SmoothStep(24f, 68f, difference.Length()) * 6f;
            float elapsedRate = rate * delta;
            float decay = Mathf.Exp(-elapsedRate);
            _followFocus = _followFocus.Lerp(target, 1f - decay);
            // Integrate a moving target over the step. Sampling only its end
            // puts the walker closer to centre on long frames than short ones.
            // Keep explicit framing and abrupt changes on the original curve.
            if (walkingView && _lastWalkTarget is { } last && elapsedRate > .01f
                && last.DistanceSquaredTo(target) <= 24f * 24f)
                _followFocus -= (target - last) * ((1f - decay) / elapsedRate - decay);
        }
        _lastWalkTarget = walkingView ? target : null;
        float distance = TownView.Height * _framing / (_opticalZoom * 2f * _cameraHalfSlope);
        Vector3 position = _followFocus + cameraTransform.Basis.Z * distance;
        if (cameraTransform.Origin != position)
        {
            _camera.Position = position;
        }
        var pose = new Transform3D(cameraTransform.Basis, position);
        bool poseChanged = _visibleGroundPose != pose;
        bool moved = _visibleGroundPose is not { } previous
            || pose.Basis != previous.Basis || pose.Origin.DistanceSquaredTo(previous.Origin) > 0.0004f;
        if (poseChanged)
        {
            _visibleGroundPose = pose;
            _visibleGroundBounds = null;
        }
        if (poseChanged || _followFocus != previousFocus)
        {
            InvalidateFacingProjections();
        }
        FrameAtmosphere(distance, _cameraHalfSlope);
        UpdateCameraShadows(distance);
        return lensChanged || moved;
    }

    private void UpdateCameraShadows(float focusDistance)
    {
        float cutoff = DefaultShadowDistance;
        float fadeSpan = 96f;
        if (GameOptions.LowGraphics && !RoomView && !EstateView && PreviewSize == Vector2I.Zero)
        {
            // Give the party and nearby terrain room before the fade. Change the map in steps while zooming.
            const float margin = 144f;
            const float step = 48f;
            cutoff = Mathf.Min(DefaultShadowDistance, Mathf.Ceil((focusDistance + margin) / step) * step);
        }
        else if (GameOptions.Graphics == GameOptions.GraphicsMode.Balanced && _townGround != null
            && !RoomView && !EstateView && !_openingFrustum && PreviewSize == Vector2I.Zero
            && _visibleGroundPose is { } pose)
        {
            // Keep all shadow receivers, including the canal and the lowest
            // valley outside the gate. The shallowest upper corner reaches
            // y = -32 last. Zoom out to the normal range at the horizon.
            var axis = pose.Basis;
            float slope = _cameraHalfSlope * (Mathf.Abs(axis.Y.Y)
                + Mathf.Abs(axis.X.Y) * RenderSize.X / RenderSize.Y);
            float descent = axis.Z.Y - slope;
            if (descent > .001f)
            {
                // Quantise while zooming. The nearest fade starts beyond the
                // last receiver. Keep the original fade for long vistas.
                float farthest = (pose.Origin.Y + 32f) / descent;
                float end = Mathf.Max(192f, Mathf.Ceil((farthest + 48f) / 96f) * 96f);
                if (end <= 768f)
                {
                    cutoff = end;
                    fadeSpan = 48f;
                }
            }
        }
        float fade = cutoff == DefaultShadowDistance ? 0.8f : 1f - fadeSpan / cutoff;
        if (_shadowDistance == cutoff && _shadowFadeStart == fade)
        {
            return;
        }

        _shadowDistance = cutoff;
        _shadowFadeStart = fade;
        _sun.DirectionalShadowMaxDistance = cutoff;
        _sun.DirectionalShadowFadeStart = fade;
    }

    private Vector3 CameraGroundTarget(Vector2 centre, float zoom)
    {
        // The led point and trail clamp depend on the centre, bank offset and both zooms while the field is unchanged.
        if (centre == _cameraGroundCentre && zoom == _cameraGroundZoom
            && _opticalZoom == _cameraGroundOpticalZoom && _bankBlend == _cameraGroundBankBlend
            && _fieldRelief is not null)
        {
            return _cameraGroundTarget;
        }

        Vector3 target = CameraSurface(centre + _focusOffset * ((1f - _bankBlend) * zoom / _opticalZoom));
        if (_fieldRelief is { } relief)
        {
            if (relief.MountainPass)
            {
                // A steep drop beside the path must not pull the framing off the party.
                target.Y = Mathf.Max(target.Y, FieldSurfaceLevel(centre) - 30f / _opticalZoom);
            }
            _cameraGroundCentre = centre;
            _cameraGroundZoom = zoom;
            _cameraGroundBankBlend = _bankBlend;
            _cameraGroundOpticalZoom = _opticalZoom;
            _cameraGroundTarget = target;
        }

        return target;
    }

    private Vector3 CameraSurface(Vector2 at)
    {
        if (_fieldBridgeSpans.Count == 0) return GroundSpatial(at);

        // River framing looks 13 units upstream, exactly half a bridge wide.
        // A sideways step on the deck can put that sightline over the bed.
        // Carry the deck grade into the shoulders for framing only. Feet,
        // shadows and pointer rays still use the physical edges.
        float level = Mathf.Max(0f, _fieldRelief?.Height(at) ?? 0f);
        foreach (var bridge in _fieldBridgeSpans)
        {
            Rect2 span = bridge.Bounds;
            Vector2 nearest = at.Clamp(span.Position, span.End);
            Vector2 beyond = (at - nearest).Abs();
            if (beyond.X >= bridge.SectionWidth || beyond.Y >= span.Size.Y) continue;

            float deck = bridge.HeightAt(nearest.X);
            float approach = 1f - Mathf.SmoothStep(0f, bridge.SectionWidth, beyond.X);
            float shoulder = 1f - Mathf.SmoothStep(0f, span.Size.Y, beyond.Y);
            level = Mathf.Max(level, deck * approach * shoulder);
        }
        return Spatial(at, level);
    }

    private void InvalidateCameraGround() => _cameraGroundCentre = Vector2.Inf;

    private static float EaseLens(float current, float target, float delta) =>
        delta <= 0f || Mathf.Abs(target - current) < 0.03f
            ? target : Mathf.Lerp(current, target, 1f - Mathf.Exp(-12f * delta));

    private float OrbitBaseTilt => _scenicView ? ScenicTilt : _baseCameraTilt + _marchTilt;
    private Vector2 OrbitYawLimits => RoomView ? RoomTurnLimits
        : _fieldRelief is { MountainPass: true } ? new(-52f, 52f) : new(-180f, 180f);
    private Vector2 OrbitTiltLimits => _fieldRelief is { MountainPass: true } ? new(ScenicTilt, 56f)
        : new(_scenicView ? 16f : 26f, 68f);

    internal (float Yaw, float Tilt, Vector2 YawLimits, Vector2 TiltLimits) CameraAngles
    {
        get
        {
            Vector2 tilt = OrbitTiltLimits;
            Vector2 gate = GateTurnOffset() + _orbitRemainder;
            Vector2 turn = OrbitYawLimits;
            float yaw = _orbitYaw + gate.X;
            if (turn.Y == 180f && Mathf.Abs(yaw) > 180f) yaw = Mathf.Wrap(yaw, -180f, 180f);
            return (Mathf.Clamp(yaw, turn.X, turn.Y),
                Mathf.Clamp(OrbitBaseTilt + _orbitTilt + gate.Y, tilt.X, tilt.Y), turn, tilt);
        }
    }

    internal bool CanUseScenicView => !RoomView && _outdoorEnvironment is not null;
    internal bool ScenicViewActive => _scenicView;
    internal void SetCameraYaw(float yaw)
    {
        TakeOverOrbit();
        Vector2 limits = OrbitYawLimits;
        _orbitYaw = Mathf.Clamp(yaw, limits.X, limits.Y);
    }
    internal void SetCameraTilt(float tilt)
    {
        TakeOverOrbit();
        ChangeCameraOrbit(0f, tilt - OrbitBaseTilt - _orbitTilt);
    }

    private void TakeOverOrbit()
    {
        TakeOverGateTurn();
        _orbitYaw += _orbitRemainder.X;
        _orbitTilt += _orbitRemainder.Y;
        _orbitVelocity = _orbitRemainder = Vector2.Zero;
    }

    private void EaseOrbit(float delta)
    {
        float arc = _orbitRemainder.Length();
        if (delta <= 0f || arc < .02f || _orbitDragging || SteadyCamera)
        {
            _orbitVelocity = _orbitRemainder = Vector2.Zero;
            return;
        }
        // Exact critically damped step, with a lower frequency for a long
        // return to Home. Preserve angular velocity across repeated keys.
        float rate = Mathf.Min(21f, 345f / arc);
        float decay = Mathf.Exp(-rate * delta);
        var change = (_orbitVelocity + rate * _orbitRemainder) * delta;
        _orbitRemainder = (_orbitRemainder + change) * decay;
        _orbitVelocity = (_orbitVelocity - rate * change) * decay;
    }

    private void StepOrbit(float yaw, float tilt)
    {
        TakeOverGateTurn();
        Vector2 previous = new(_orbitYaw, _orbitTilt);
        ChangeCameraOrbit(yaw, tilt);
        if (!_followReady || SteadyCamera || _orbitDragging) return;
        _orbitRemainder.X += Mathf.Wrap(previous.X - _orbitYaw, -180f, 180f);
        _orbitRemainder.Y += previous.Y - _orbitTilt;
    }

    private Transform3D ApplyCameraOrbit(float delta = 0f)
    {
        EaseOrbit(delta);
        bool mountain = _fieldRelief is { MountainPass: true };
        float yaw = _orbitYaw + _orbitRemainder.X;
        if (mountain) yaw = Mathf.Clamp(yaw, -52f, 52f);
        Vector2 pitch = OrbitTiltLimits;
        float targetTilt = Mathf.Clamp(OrbitBaseTilt + _orbitTilt + _orbitRemainder.Y, pitch.X, pitch.Y);
        float tilt = _scenicView || _viewFov != DefaultCameraFov
            ? EaseLens(-(_appliedCameraOrbit?.Degrees.X ?? -targetTilt), targetTilt, _orbitDragging ? 0f : delta)
            : targetTilt;
        Vector2 gate = GateTurnOffset();
        var degrees = new Vector3(-tilt - gate.Y, _baseCameraYaw + _marchYaw + yaw + gate.X, 0f);
        Transform3D transform = _camera.Transform;
        // Compare the live camera as well as the last command. Preview views can position it directly.
        if (_appliedCameraOrbit is not { } applied || applied.Degrees != degrees ||
            applied.Basis != transform.Basis || applied.Radians != _camera.Rotation)
        {
            _camera.RotationDegrees = degrees;
            transform = _camera.Transform;
            _appliedCameraOrbit = (degrees, _camera.Rotation, transform.Basis);
        }
        return transform;
    }

    private void ChangeCameraOrbit(float yaw, float tilt)
    {
        TakeOverGateTurn();
        Vector2 turn = OrbitYawLimits;
        Vector2 pitch = OrbitTiltLimits;
        _orbitYaw = turn.Y == 180f ? Mathf.Wrap(_orbitYaw + yaw, turn.X, turn.Y)
            : Mathf.Clamp(_orbitYaw + yaw, turn.X, turn.Y);
        float basis = OrbitBaseTilt;
        _orbitTilt = Mathf.Clamp(basis + _orbitTilt + tilt, pitch.X, pitch.Y) - basis;
    }

    internal void EndCameraDrag() => _orbitDragging = false;

    internal void ResetCamera(bool fromInput = false)
    {
        bool ease = fromInput && !SteadyCamera && _followReady && !RoomView && !EstateView;
        _orbitRemainder = ease && _appliedCameraOrbit is { } live
            ? new Vector2(Mathf.Wrap(live.Degrees.Y - _baseCameraYaw - _marchYaw, -180f, 180f),
                -live.Degrees.X - _baseCameraTilt - _marchTilt)
            : Vector2.Zero;
        _orbitVelocity = Vector2.Zero;
        _orbitDragging = false;
        _roomEntry = null;
        _gateTurn = null;
        EndRoomReturn();
        _orbitYaw = 0f;
        _orbitTilt = 0f;
        _storedOrbitTilt = 0f;
        _scenicView = false;
        _fieldZoom = 1f;
        if (ease) return;
        _followReady = false;
        _appliedCameraOrbit = null;
    }

    internal bool HandleCameraPointer(InputEvent input, bool inView, bool fieldZoom)
    {
        if (input is InputEventMouseButton { ButtonIndex: MouseButton.Middle } middle)
        {
            bool wasDragging = _orbitDragging;
            _orbitDragging = middle.Pressed && inView;
            if (_orbitDragging) TakeOverOrbit();
            return wasDragging || _orbitDragging;
        }

        if (_orbitDragging && input is InputEventMouseMotion motion)
        {
            if ((motion.ButtonMask & MouseButtonMask.Middle) == 0)
            {
                EndCameraDrag();
                return false;
            }

            ChangeCameraOrbit(-motion.Relative.X * 0.38f, motion.Relative.Y * 0.30f);
            return true;
        }

        if (fieldZoom && inView && input is InputEventMouseButton
            { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel)
        {
            ChangeFieldZoom(wheel.ButtonIndex == MouseButton.WheelUp);
            return true;
        }
        return false;
    }

    internal bool HandleOrbitKey(InputEventKey key)
    {
        if (!key.Pressed || key.CtrlPressed || key.AltPressed || key.MetaPressed)
        {
            return false;
        }

        if (key.Keycode == Key.Home)
        {
            ResetCamera(fromInput: true);
            return true;
        }
        if (key.Keycode == Key.F7 && CanUseScenicView)
        {
            if (!key.Echo)
            {
                TakeOverOrbit();
                if (_scenicView)
                {
                    _orbitTilt = _storedOrbitTilt;
                }
                else
                {
                    _storedOrbitTilt = _orbitTilt;
                    _orbitTilt = 0f;
                }
                _scenicView = !_scenicView;
            }
            return true;
        }

        if (key.PhysicalKeycode is Key.Bracketleft or Key.Bracketright || key.Keycode is Key.Bracketleft or Key.Bracketright)
        {
            bool increase = key.PhysicalKeycode == Key.Bracketright || key.Keycode == Key.Bracketright;
            float sign = increase ? 1f : -1f;
            StepOrbit(key.ShiftPressed ? 0f : 8f * sign, key.ShiftPressed ? 4f * sign : 0f);
            return true;
        }
        return false;
    }

    internal bool HandleFieldZoomKey(InputEventKey key)
    {
        if (!key.Pressed || key.CtrlPressed || key.AltPressed || key.MetaPressed
            || key.Keycode is not (Key.Pageup or Key.Pagedown))
        {
            return false;
        }

        ChangeFieldZoom(key.Keycode == Key.Pageup);
        return true;
    }

    private void ChangeFieldZoom(bool closer) =>
        SetFieldZoom(_fieldZoom * (closer ? 1.16f : 1f / 1.16f));
}
