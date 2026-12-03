using Godot;
using Hanul.Client.KeyMap;
using Hanul.Client.Ui;

namespace Hanul.Client;

public partial class BattleScene
{
    private const float ZoomStep = 1.15f;
    private const float LowBattlePitch = 29f;
    private const float TacticalBattlePitch = 55f;
    private bool _panningBattle;
    private bool _orbitingBattle;
    private float _viewPitch = BattleRelief.DefaultPitch;
    private float _viewPitchTarget = BattleRelief.DefaultPitch;
    private float _viewYaw;
    private float _viewYawTarget;
    private float _viewYawRadians;
    private int _shownPitch;
    private Vector2 _freeLook;
    private Vector2? _zoomAnchor;
    private Button? _cameraAngleButton;
    private Label? _cameraZoomLabel;
    private Button? _overviewButton;
    private BattleOverview? _overview;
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
            string keys = Loc.F("{0}/{1} 회전, {2}/{3} 기울기, {4} 초기화",
                Hotkeys.Caption("battle.camera_left"), Hotkeys.Caption("battle.camera_right"),
                Hotkeys.Caption("battle.camera_lower"), Hotkeys.Caption("battle.camera_raise"),
                Hotkeys.Caption("battle.camera_reset"));
            string tip = Loc.T("전술 시점, 낮은 시점, 기본 시점을 전환합니다.") + System.Environment.NewLine + keys
                + System.Environment.NewLine + Loc.T("Alt와 가운데 드래그로 시점을 조절합니다.");
            _cameraAngleButton = CommandButton("battle.camera_angle", tip);
            controls.AddChild(_cameraAngleButton);
            UpdateAngleButton();
        }

        return controls;
    }

    private void UpdateAngleButton()
    {
        int degrees = Mathf.RoundToInt(_viewPitch);
        if (_cameraAngleButton is { } button && _shownPitch != degrees)
        {
            _shownPitch = degrees;
            button.Text = Loc.F("기울기 {0}°", degrees);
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
                    _orbitingBattle = false;
                    _zoomAnchor = null;
                    LookAtGeneral();
                    return true;
                case "battle.camera_near":
                    ZoomBy(ZoomStep);
                    return true;
                case "battle.camera_far":
                    ZoomBy(1f / ZoomStep);
                    return true;
                case "battle.overview" when _commandMode:
                    if (_overview is { } overview)
                    {
                        overview.Visible = !overview.Visible;
                    }
                    return true;
                case "battle.camera_angle" when _groundLayer?.Relief is not null:
                    float pitch = _viewPitchTarget switch
                    {
                        >= 50f => LowBattlePitch,
                        <= LowBattlePitch => _defaultBattlePitch,
                        _ => TacticalBattlePitch,
                    };
                    AdjustView(0f, pitch - _viewPitchTarget);
                    return true;
                case "battle.camera_reset" when _groundLayer?.Relief is not null:
                    ResetBattleView();
                    return true;
            }
        }

        if (_groundLayer?.Relief is not null && input is InputEventKey { Pressed: true } adjustment)
        {
            switch (Hotkeys.Match(adjustment, HotkeyScope.Battle))
            {
                case "battle.camera_left":
                    AdjustView(-6f, 0f);
                    return true;
                case "battle.camera_right":
                    AdjustView(6f, 0f);
                    return true;
                case "battle.camera_lower":
                    AdjustView(0f, -4f);
                    return true;
                case "battle.camera_raise":
                    AdjustView(0f, 4f);
                    return true;
            }
        }

        if (input is InputEventMouseButton { ButtonIndex: MouseButton.Middle } middle)
        {
            _panningBattle = middle.Pressed;
            _orbitingBattle = middle.Pressed && middle.AltPressed && _groundLayer?.Relief is not null;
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
            if (_orbitingBattle)
            {
                AdjustView(motion.Relative.X * 0.28f, motion.Relative.Y * 0.24f);
                return true;
            }

            Vector2 pan = motion.Relative.Rotated(_viewYawRadians) / _zoom;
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

    private void AdjustView(float yaw, float pitch)
    {
        _viewYawTarget = Mathf.Clamp(_viewYawTarget + yaw, -BattleRelief.MaxYaw, BattleRelief.MaxYaw);
        _viewPitchTarget = Mathf.Clamp(_viewPitchTarget + pitch, BattleRelief.MinPitch, BattleRelief.MaxPitch);
        _zoomAnchor = null;
        _leftDragFrom = null;
        _rightDragFrom = null;
    }

    private void AdvanceBattleView(float dt)
    {
        if (_groundLayer?.Relief is not { } relief || (_viewYaw == _viewYawTarget && _viewPitch == _viewPitchTarget))
        {
            return;
        }

        float easing = 1f - Mathf.Exp(-15f * dt);
        _viewYaw = EaseAngle(_viewYaw, _viewYawTarget, easing);
        _viewPitch = EaseAngle(_viewPitch, _viewPitchTarget, easing);
        ApplyBattleView(relief);
    }

    private static float EaseAngle(float current, float target, float weight) =>
        Mathf.Abs(current - target) <= 0.025f ? target : Mathf.Lerp(current, target, weight);

    private Vector2 ToViewAxes(Vector2 point) => point.Rotated(-_viewYawRadians);

    private Vector2 PointerToGround(Vector2 at) => GetCanvasTransform().AffineInverse() * at;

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
            Vector2 shift = anchor.Rotated(_viewYawRadians) * (1f / previous - 1f / _zoom);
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

    private void BuildBattleOverview()
    {
        _overview = new BattleOverview
        {
            FocusRequested = point =>
            {
                _zoomAnchor = null;
                _panningBattle = false;
                _orbitingBattle = false;
                _leftDragFrom = null;
                _rightDragFrom = null;
                _commandCam = ClampToField(point);
            },
        };
        _help!.AddChild(_overview);
    }

    private void UpdateBattleOverview()
    {
        if (_overview is not { Visible: true } overview)
        {
            return;
        }
        if (!_commandMode || World.IsOver)
        {
            overview.Hide();
            return;
        }

        overview.Position = new Vector2(_commandPlate!.Position.X - BattleOverview.Width - 5f, _commandPlate.Position.Y);
        Vector2 halfView = GetViewportRect().Size / (2f * _zoom);
        overview.Present(World, _camera!.Position, halfView, _viewYawRadians, LocalSide, _selectedSquads, Unseen);
    }
}
