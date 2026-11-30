using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const float FieldMinZoom = 0.76f;
    private const float FieldMaxZoom = 1.8f;
    private float _baseCameraYaw = Azimuth;
    private float _baseCameraTilt = Tilt;
    private float _orbitYaw;
    private float _orbitTilt;
    private float _fieldZoom = 1f;
    private bool _orbitDragging;

    internal bool OrbitDragging => _orbitDragging;
    internal float FieldZoom => _fieldZoom;

    private void ApplyCameraOrbit()
    {
        bool mountain = _fieldRelief is { MountainPass: true };
        float yaw = mountain ? Mathf.Clamp(_orbitYaw, -52f, 52f) : _orbitYaw;
        float tilt = Mathf.Clamp(_baseCameraTilt + _orbitTilt, mountain ? 27f : 28f, mountain ? 56f : 68f);
        _camera.RotationDegrees = new Vector3(-tilt, _baseCameraYaw + yaw, 0f);
    }

    private void ChangeCameraOrbit(float yaw, float tilt)
    {
        bool mountain = _fieldRelief is { MountainPass: true };
        _orbitYaw = mountain ? Mathf.Clamp(_orbitYaw + yaw, -52f, 52f) : Mathf.Wrap(_orbitYaw + yaw, -180f, 180f);
        _orbitTilt = Mathf.Clamp(_baseCameraTilt + _orbitTilt + tilt, mountain ? 27f : 28f, mountain ? 56f : 68f)
            - _baseCameraTilt;
    }

    internal void EndCameraDrag() => _orbitDragging = false;

    internal void ResetCamera()
    {
        _orbitDragging = false;
        _orbitYaw = 0f;
        _orbitTilt = 0f;
        _fieldZoom = 1f;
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
