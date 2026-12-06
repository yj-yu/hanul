using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const float FieldMinZoom = 0.76f;
    private const float FieldMaxZoom = 1.8f;
    private const float DefaultCameraFov = 28f;
    private const float ScenicCameraFov = 40f;
    private const float ScenicTilt = 21f;
    private float _viewFov = DefaultCameraFov;
    private const float DefaultShadowDistance = 900f;
    private float _shadowDistance = DefaultShadowDistance;
    private float _cameraHalfSlope = Mathf.Tan(Mathf.DegToRad(DefaultCameraFov * 0.5f));
    private const float DefaultTownYaw = 32f;
    private float _baseCameraYaw = DefaultTownYaw;
    private float _baseCameraTilt = 35f;
    private Vector2 _focusOffset = new(0f, -14f);
    private float _framing = 1f;
    private Vector3 _followFocus;
    private bool _followReady;
    private float _orbitYaw;
    private float _orbitTilt;
    private float _storedOrbitTilt;
    private bool _scenicView;
    private float _fieldZoom = 1f;
    private float _opticalZoom = 1f;
    private bool _orbitDragging;
    private (Vector3 Degrees, Vector3 Radians, Basis Basis)? _appliedCameraOrbit;
    private Vector2 _cameraGroundCentre = Vector2.Inf;
    private float _cameraGroundZoom;
    private float _cameraGroundOpticalZoom;
    private Vector3 _cameraGroundTarget;

    internal bool OrbitDragging => _orbitDragging;
    internal float FieldZoom => _fieldZoom;
    internal Vector2 FieldZoomLimits => new(FieldMinZoom, RoomView ? 1f : FieldMaxZoom);

    internal void SetFieldZoom(float zoom) => _fieldZoom = Mathf.Clamp(zoom, FieldZoomLimits.X, FieldZoomLimits.Y);

    private int _framedTown = -1;

    private void ConfigureTownCamera(TownPlan plan, int tile, Terrain terrain, int region)
    {
        InvalidateCameraGround();
        if (_framedTown != region)
        {
            _framedTown = region;
            ResetCamera();
        }

        float variation = (int)(TownGround.Hash(plan.CenterX, plan.CenterY, (ulong)region) % 13) - 6f;
        (_baseCameraYaw, _baseCameraTilt, _framing) = terrain switch
        {
            Terrain.Forest or Terrain.Jungle => (24f + variation, 29f, 0.94f),
            Terrain.Mountain or Terrain.Hills => (35f + variation, 28f, 1.04f),
            Terrain.Coast or Terrain.River => (26f + variation, 30f, 1.02f),
            _ => (31f + variation, 33f, 0.98f),
        };
        _focusOffset = new Vector2(0f, -14f);
        if (terrain is not (Terrain.Coast or Terrain.River))
        {
            return;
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
            return;
        }
        Vector2 shore = (water / count - square) * tile;
        if (shore.LengthSquared() >= 9f)
        {
            float direction = Mathf.RadToDeg(Mathf.Atan2(shore.X, shore.Y * DepthScale));
            if (HasOpenHarbour(plan))
            {
                _baseCameraYaw = Mathf.Wrap(direction + 126f + variation * 1.4f, -180f, 180f);
                _baseCameraTilt = 29f;
                _focusOffset = shore.Normalized() * 28f;
                _framing = 1.10f;
                return;
            }
            _focusOffset += shore.Normalized() * 17f;
            _baseCameraYaw = Mathf.Abs(Mathf.Wrap(direction - _baseCameraYaw, -180f, 180f)) < 70f
                ? _baseCameraYaw - 15f : _baseCameraYaw + 12f;
        }
    }

    private void ConfigureFieldCamera(Vector2 bearing, Vector2 shore, bool travelWay)
    {
        float heading = Mathf.RadToDeg(Mathf.Atan2(bearing.Y * DepthScale, bearing.X));
        _baseCameraYaw = Azimuth + heading;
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
            _baseCameraYaw = travelWay ? 54f : 32f;
            _baseCameraTilt = travelWay ? 27f : 30f;
            _focusOffset = new Vector2(-11f, -13f);
        }

        if (_fieldRelief?.TravelBank is not null)
        {
            // Give the opposing shore room to appear over the bank while following the road.
            _baseCameraTilt = Mathf.Min(_baseCameraTilt, 25f);
        }
    }

    private Rect2? _visibleGroundBounds;
    private Transform3D? _visibleGroundPose;

    private void SetCameraFov(float degrees)
    {
        _viewFov = _camera.Fov = degrees;
        _cameraHalfSlope = Mathf.Tan(Mathf.DegToRad(degrees * 0.5f));
        InvalidateFacingProjections();
        _visibleGroundBounds = null;
    }

    private bool TrackCamera(Vector2 centre, float zoom, float delta)
    {
        bool lensChanged = false;
        if (_outdoorEnvironment is not null && !RoomView)
        {
            float fov = EaseLens(_viewFov, _scenicView ? ScenicCameraFov : DefaultCameraFov, delta);
            if (fov != _viewFov)
            {
                SetCameraFov(fov);
                lensChanged = true;
            }
        }
        Transform3D cameraTransform = ApplyCameraOrbit(delta);
        Vector3 previousFocus = _followFocus;
        float commandedZoom = zoom * _fieldZoom;
        if (!_followReady || delta <= 0f)
        {
            _opticalZoom = commandedZoom;
        }
        else if (_opticalZoom != commandedZoom)
        {
            _opticalZoom = Mathf.Lerp(_opticalZoom, commandedZoom, 1f - Mathf.Exp(-12f * delta));
        }
        Vector3 target = CameraGroundTarget(centre, zoom);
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
            _followFocus = _followFocus.Lerp(target, 1f - Mathf.Exp(-rate * delta));
        }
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
        if (GameOptions.LowGraphics && !RoomView && !EstateView && PreviewSize == Vector2I.Zero)
        {
            // Give the party and nearby terrain room before the fade. Change the map in steps while zooming.
            const float margin = 144f;
            const float step = 48f;
            cutoff = Mathf.Min(DefaultShadowDistance, Mathf.Ceil((focusDistance + margin) / step) * step);
        }
        if (_shadowDistance == cutoff)
        {
            return;
        }

        _shadowDistance = cutoff;
        _sun.DirectionalShadowMaxDistance = cutoff;
        _sun.DirectionalShadowFadeStart = cutoff == DefaultShadowDistance ? 0.8f : 1f - 96f / cutoff;
    }

    private Vector3 CameraGroundTarget(Vector2 centre, float zoom)
    {
        // The led point and trail clamp only depend on the centre and both zooms while the field is unchanged.
        if (centre == _cameraGroundCentre && zoom == _cameraGroundZoom && _opticalZoom == _cameraGroundOpticalZoom
            && _fieldRelief is not null)
        {
            return _cameraGroundTarget;
        }

        Vector3 target = GroundSpatial(centre + _focusOffset * (zoom / _opticalZoom));
        if (_fieldRelief is { } relief)
        {
            if (relief.MountainPass)
            {
                // A steep drop beside the path must not pull the framing off the party.
                target.Y = Mathf.Max(target.Y, FieldSurfaceLevel(centre) - 30f / _opticalZoom);
            }
            _cameraGroundCentre = centre;
            _cameraGroundZoom = zoom;
            _cameraGroundOpticalZoom = _opticalZoom;
            _cameraGroundTarget = target;
        }

        return target;
    }

    private void InvalidateCameraGround() => _cameraGroundCentre = Vector2.Inf;

    private static float EaseLens(float current, float target, float delta) =>
        delta <= 0f || Mathf.Abs(target - current) < 0.03f
            ? target : Mathf.Lerp(current, target, 1f - Mathf.Exp(-12f * delta));

    private float OrbitBaseTilt => _scenicView ? ScenicTilt : _baseCameraTilt;
    private Vector2 OrbitYawLimits => RoomView ? new(-48f, 35f)
        : _fieldRelief is { MountainPass: true } ? new(-52f, 52f) : new(-180f, 180f);
    private Vector2 OrbitTiltLimits => _fieldRelief is { MountainPass: true } ? new(ScenicTilt, 56f)
        : new(_scenicView ? 16f : 26f, 68f);

    internal (float Yaw, float Tilt, Vector2 YawLimits, Vector2 TiltLimits) CameraAngles
    {
        get
        {
            Vector2 tilt = OrbitTiltLimits;
            return (_orbitYaw, Mathf.Clamp(OrbitBaseTilt + _orbitTilt, tilt.X, tilt.Y), OrbitYawLimits, tilt);
        }
    }

    internal bool CanUseScenicView => !RoomView && _outdoorEnvironment is not null;
    internal bool ScenicViewActive => _scenicView;
    internal void SetCameraYaw(float yaw)
    {
        Vector2 limits = OrbitYawLimits;
        _orbitYaw = Mathf.Clamp(yaw, limits.X, limits.Y);
    }
    internal void SetCameraTilt(float tilt) => ChangeCameraOrbit(0f, tilt - OrbitBaseTilt - _orbitTilt);

    private Transform3D ApplyCameraOrbit(float delta = 0f)
    {
        bool mountain = _fieldRelief is { MountainPass: true };
        float yaw = mountain ? Mathf.Clamp(_orbitYaw, -52f, 52f) : _orbitYaw;
        Vector2 pitch = OrbitTiltLimits;
        float targetTilt = Mathf.Clamp(OrbitBaseTilt + _orbitTilt, pitch.X, pitch.Y);
        float tilt = _scenicView || _viewFov != DefaultCameraFov
            ? EaseLens(-(_appliedCameraOrbit?.Degrees.X ?? -targetTilt), targetTilt, _orbitDragging ? 0f : delta)
            : targetTilt;
        var degrees = new Vector3(-tilt, _baseCameraYaw + yaw, 0f);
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
        Vector2 turn = OrbitYawLimits;
        Vector2 pitch = OrbitTiltLimits;
        _orbitYaw = turn.Y == 180f ? Mathf.Wrap(_orbitYaw + yaw, turn.X, turn.Y)
            : Mathf.Clamp(_orbitYaw + yaw, turn.X, turn.Y);
        float basis = OrbitBaseTilt;
        _orbitTilt = Mathf.Clamp(basis + _orbitTilt + tilt, pitch.X, pitch.Y) - basis;
    }

    internal void EndCameraDrag() => _orbitDragging = false;

    internal void ResetCamera()
    {
        _orbitDragging = false;
        _orbitYaw = 0f;
        _orbitTilt = 0f;
        _storedOrbitTilt = 0f;
        _scenicView = false;
        _fieldZoom = 1f;
        _followReady = false;
        _appliedCameraOrbit = null;
    }

    internal bool HandleCameraPointer(InputEvent input, bool inView, bool fieldZoom)
    {
        if (input is InputEventMouseButton { ButtonIndex: MouseButton.Middle } middle)
        {
            bool wasDragging = _orbitDragging;
            _orbitDragging = middle.Pressed && inView;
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
            ResetCamera();
            return true;
        }
        if (key.Keycode == Key.F7 && CanUseScenicView)
        {
            if (!key.Echo)
            {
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
            ChangeCameraOrbit(key.ShiftPressed ? 0f : 8f * sign, key.ShiftPressed ? 4f * sign : 0f);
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
