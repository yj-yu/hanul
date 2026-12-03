using Godot;
using Hanul.Client.KeyMap;
using Hanul.Client.Ui;

namespace Hanul.Client;

public partial class BattleScene
{
    private const float ZoomStep = 1.15f;
    private bool _panningBattle;
    private bool _angleChangePending;
    private Vector2 _freeLook;
    private Vector2? _zoomAnchor;
    private Button? _cameraAngleButton;
    private Label? _cameraZoomLabel;
    private int _shownZoom;

    private Control BuildBattleCameraControls()
    {
        var controls = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        controls.AddThemeConstantOverride("separation", 2);
        var zoom = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        zoom.AddThemeConstantOverride("separation", 2);
        controls.AddChild(zoom);

        Button zoomOut = HotkeyButtons.Make("-");
        zoomOut.TooltipText = $"{Loc.T("축소")}  [-]";
        zoomOut.Pressed += () => ZoomBy(1f / ZoomStep);
        zoom.AddChild(zoomOut);

        _cameraZoomLabel = Widgets.Text(string.Empty, TextStyle.Overlay, Vector2.Zero, align: HorizontalAlignment.Center);
        _cameraZoomLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _cameraZoomLabel.VerticalAlignment = VerticalAlignment.Center;
        zoom.AddChild(_cameraZoomLabel);

        Button zoomIn = HotkeyButtons.Make("+");
        zoomIn.TooltipText = $"{Loc.T("확대")}  [+]";
        zoomIn.Pressed += () => ZoomBy(ZoomStep);
        zoom.AddChild(zoomIn);

        controls.AddChild(CommandButton("battle.camera", Loc.T("카메라를 장수에게 되돌린다")));
        if (_groundLayer?.Relief is not null)
        {
            _cameraAngleButton = CommandButton("battle.camera_angle", Loc.T("비스듬한 시점과 위에서 보는 시점을 전환한다"));
            controls.AddChild(_cameraAngleButton);
            UpdateAngleButton();
        }

        return controls;
    }

    private void UpdateAngleButton()
    {
        if (_cameraAngleButton is { } button && _groundLayer?.Relief is { } relief)
        {
            button.Text = Loc.T(relief.HighAngle ? "높은 시점" : "비스듬한 시점");
        }
    }

    private bool HandleBattleCamera(InputEvent input)
    {
        if (input is InputEventKey { Pressed: true, Echo: false } key)
        {
            switch (Hotkeys.Match(key, HotkeyScope.Battle))
            {
                case "battle.camera":
                    _panningBattle = false;
                    _zoomAnchor = null;
                    LookAtGeneral();
                    return true;
                case "battle.camera_near":
                    ZoomBy(ZoomStep);
                    return true;
                case "battle.camera_far":
                    ZoomBy(1f / ZoomStep);
                    return true;
                case "battle.camera_angle" when _groundLayer?.Relief is not null:
                    _angleChangePending = !_angleChangePending;
                    return true;
            }
        }

        if (input is InputEventMouseButton { ButtonIndex: MouseButton.Middle } middle)
        {
            _panningBattle = middle.Pressed;
            if (middle.Pressed)
            {
                _freeLook = _camPos;
                _zoomAnchor = null;
                _leftDragFrom = null;
                _rightDragFrom = null;
            }
            return true;
        }

        if (input is InputEventMouseMotion motion && _panningBattle)
        {
            Vector2 pan = motion.Relative / _zoom;
            if (_commandMode)
            {
                _commandCam = ClampToField(_commandCam - pan);
            }
            else
            {
                _freeLook = ClampToField(_freeLook - pan);
            }
            return true;
        }

        if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel)
        {
            float step = wheel.ButtonIndex == MouseButton.WheelUp ? ZoomStep : 1f / ZoomStep;
            ZoomBy(step, _commandMode && !_panningBattle ? wheel.Position - GetViewportRect().GetCenter() : null);
            return true;
        }

        return false;
    }

    private void ZoomBy(float step, Vector2? anchor = null)
    {
        _zoomAnchor = anchor;
        _zoomTarget = Mathf.Clamp(_zoomTarget * step, MinZoom, MaxZoom);
    }

    private void AdvanceBattleZoom(float dt)
    {
        float previous = _zoom;
        _zoom = Mathf.Lerp(_zoom, _zoomTarget, 1f - Mathf.Exp(-12f * dt));
        if (Mathf.Abs(_zoom - _zoomTarget) < 0.002f)
        {
            _zoom = _zoomTarget;
        }
        if (_zoom != previous && _zoomAnchor is { } anchor)
        {
            // Apply the same correction to the eased camera and the pan target so the cursor keeps its ground point.
            Vector2 shift = anchor * (1f / previous - 1f / _zoom);
            _commandCam = ClampToField(_commandCam + shift);
            _camPos = ClampToField(_camPos + shift);
        }
        if (_zoom == _zoomTarget)
        {
            _zoomAnchor = null;
        }

        _camera!.Zoom = Vector2.One * _zoom;
        int percent = Mathf.RoundToInt(_zoom * 100f);
        if (_cameraZoomLabel is { } label && _shownZoom != percent)
        {
            _shownZoom = percent;
            label.Text = $"{percent}%";
        }
    }

    private Vector2 GeneralViewPoint(float alpha) => LocalGeneralId >= 0
        ? _fx.GeneralAt(LocalGeneralId, alpha)
        : Vector2.One * (World.FieldSize * PixelsPerTile * 0.5f);
}
