using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const float FieldMinZoom = 0.76f;
    private const float FieldMaxZoom = 1.8f;
    private float _baseCameraYaw = 32f;
    private float _baseCameraTilt = 35f;
    private Vector2 _focusOffset = new(0f, -14f);
    private float _framing = 1f;
    private Vector3 _followFocus;
    private bool _followReady;
    private float _orbitYaw;
    private float _orbitTilt;
    private float _fieldZoom = 1f;
    private bool _orbitDragging;

    internal bool OrbitDragging => _orbitDragging;
    internal float FieldZoom => _fieldZoom;

    private void ConfigureFieldCamera(Vector2 bearing, Vector2 shore)
    {
        float heading = Mathf.RadToDeg(Mathf.Atan2(bearing.Y * DepthScale, bearing.X));
        _baseCameraYaw = Azimuth + heading;
        _baseCameraTilt = 39f;
        _focusOffset = Vector2.Zero;
        _framing = 1f;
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
            _baseCameraYaw = Mathf.RadToDeg(Mathf.Atan2(shore.X, shore.Y * DepthScale)) + 24f;
            _baseCameraTilt = 32f;
            _focusOffset = shore.Normalized() * 39f;
            _framing = 1.14f;
        }
        else if (_fieldBiome == Hanul.Sim.Content.Terrain.River)
        {
            _baseCameraTilt = 34f;
        }
    }

    private void TrackCamera(Vector2 centre, float zoom, float delta)
    {
        ApplyCameraOrbit();
        Vector3 target = GroundSpatial(centre + _focusOffset / _fieldZoom);
        Vector3 difference = target - _followFocus;
        if (!_followReady || difference.LengthSquared() > 180f * 180f)
        {
            _followFocus = target;
            _followReady = true;
        }
        else
        {
            // Frame-rate independent damping. Catch up more quickly when moving at travelling speed.
            float rate = 9.5f + Mathf.SmoothStep(24f, 68f, difference.Length()) * 6f;
            _followFocus = _followFocus.Lerp(target, 1f - Mathf.Exp(-rate * delta));
        }
        float halfSlope = Mathf.Tan(Mathf.DegToRad(_camera.Fov * 0.5f));
        float distance = TownView.Height * _framing / (zoom * _fieldZoom * 2f * halfSlope);
        _camera.Position = _followFocus + _camera.Basis.Z * distance;
        FrameAtmosphere(distance, halfSlope);
    }

    private void ApplyCameraOrbit()
    {
        bool mountain = _fieldRelief is { MountainPass: true };
        float yaw = mountain ? Mathf.Clamp(_orbitYaw, -52f, 52f) : _orbitYaw;
        float tilt = Mathf.Clamp(_baseCameraTilt + _orbitTilt, mountain ? 21f : 26f, mountain ? 56f : 68f);
        _camera.RotationDegrees = new Vector3(-tilt, _baseCameraYaw + yaw, 0f);
    }

    private void ChangeCameraOrbit(float yaw, float tilt)
    {
        bool mountain = _fieldRelief is { MountainPass: true };
        _orbitYaw = mountain ? Mathf.Clamp(_orbitYaw + yaw, -52f, 52f) : Mathf.Wrap(_orbitYaw + yaw, -180f, 180f);
        _orbitTilt = Mathf.Clamp(_baseCameraTilt + _orbitTilt + tilt, mountain ? 21f : 26f, mountain ? 56f : 68f)
            - _baseCameraTilt;
    }

    internal void EndCameraDrag() => _orbitDragging = false;

    internal void ResetCamera()
    {
        _orbitDragging = false;
        _orbitYaw = 0f;
        _orbitTilt = 0f;
        _fieldZoom = 1f;
        _followReady = false;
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
        _fieldZoom = Mathf.Clamp(_fieldZoom * (closer ? 1.16f : 1f / 1.16f), FieldMinZoom, FieldMaxZoom);
}
