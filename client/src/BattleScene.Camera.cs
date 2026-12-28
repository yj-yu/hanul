using Godot;
using Hanul.Client.Campaign;
using Hanul.Client.KeyMap;
using Hanul.Client.Ui;
using Hanul.Sim.Battle;
using Hanul.Sim.Core;

namespace Hanul.Client;

public partial class BattleScene
{
    private const float ZoomStep = 1.15f;
    private const float LowBattlePitch = 9f;
    private const float TacticalBattlePitch = 67f;
    private bool _panningBattle;
    private bool _orbitingBattle;
    private bool _capturedOrbit;
    private BattleHorizon? _battleHorizon;
    private float _viewPitch = BattleRelief.DefaultPitch;
    private float _viewPitchTarget = BattleRelief.DefaultPitch;
    private float _viewYaw;
    private float _viewYawTarget;
    private float _viewYawRadians;
    private int _shownPitch;
    private int _shownYaw = int.MinValue;
    private Vector2 _freeLook;
    private Vector2? _zoomAnchor;
    private (Vector2 Centre, Vector2 Leader, float Zoom)? _roadOpening;
    private Button? _cameraAngleButton;
    private Button? _commanderCameraButton;
    private Button? _selectedSquadCameraButton;
    private Vector2 _inspectionLookAt;
    private double _inspectionLookLeft;
    private PanelContainer? _cameraAngles;
    private HSlider? _pitchSlider;
    private HSlider? _yawSlider;
    private Label? _pitchValue;
    private Label? _yawValue;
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

        _commanderCameraButton = CommandButton("battle.camera", Loc.T("카메라를 장수에게 되돌린다"));
        _commanderCameraButton.Name = "CommanderCamera";
        controls.AddChild(_commanderCameraButton);
        _vanguardButton = CommandButton("battle.vanguard", Loc.F("장수를 직접 이끕니다. {0}으로 가까운 근접 부대를 부르거나 그 자리를 지키게 합니다.", Hotkeys.Caption("battle.guard")));
        _help!.AddChild(_vanguardButton);
        _vanguardButton.Size = _vanguardButton.GetCombinedMinimumSize();
        _vanguardButton.Position = new Vector2(_battleControlsToggle!.GetRect().End.X + 4f, 356f - _vanguardButton.Size.Y);
        _selectedSquadCameraButton = HotkeyButtons.Make(Loc.T("선택 부대 보기"), "map");
        _selectedSquadCameraButton.Name = "SelectedSquadCamera";
        _selectedSquadCameraButton.TooltipText = Loc.T("여러 부대를 골랐다면 누를 때마다 다음 부대를 봅니다.");
        _selectedSquadCameraButton.Pressed += FocusSelectedColumn;
        _selectedSquadCameraButton.Hide();
        controls.AddChild(_selectedSquadCameraButton);
        if (_groundLayer?.Relief is not null)
        {
            string keys = Loc.F("{0}/{1} 회전, {2}/{3} 기울기, {4} 초기화",
                Hotkeys.Caption("battle.camera_left"), Hotkeys.Caption("battle.camera_right"),
                Hotkeys.Caption("battle.camera_lower"), Hotkeys.Caption("battle.camera_raise"),
                Hotkeys.Caption("battle.camera_reset"));
            string tip = Loc.F("{0} 전술, 지면, 기본 시점 전환", Hotkeys.Caption("battle.camera_angle")) + System.Environment.NewLine + keys
                + System.Environment.NewLine + Loc.T("휠 버튼을 누르고 드래그하면 시점이 돌아갑니다. Shift를 함께 누르면 카메라가 이동합니다.");
            _cameraAngleButton = HotkeyButtons.Make(string.Empty);
            _cameraAngleButton.Name = "BattleCameraAnglesToggle";
            _cameraAngleButton.Alignment = HorizontalAlignment.Left;
            _cameraAngleButton.TooltipText = Loc.T("카메라 시점") + System.Environment.NewLine + tip;
            _cameraAngleButton.Pressed += () => SetCameraAnglesOpen(_cameraAngles is { Visible: false });
            controls.AddChild(_cameraAngleButton);
            BuildCameraAngles();
            UpdateAngleButton();
        }

        return controls;
    }

    private void BuildCameraAngles()
    {
        var panel = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        panel.AddThemeConstantOverride("separation", 3);
        (_yawSlider, _yawValue) = Row(-BattleRelief.MaxYaw, BattleRelief.MaxYaw,
            value => AdjustView(WrapBattleYaw((float)value - _viewYawTarget), 0f));
        (_pitchSlider, _pitchValue) = Row(BattleRelief.MinPitch, BattleRelief.MaxPitch,
            value => AdjustView(0f, (float)value - _viewPitchTarget));

        var presets = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        presets.AddThemeConstantOverride("separation", 3);
        AddPreset(Loc.T("지면 시점"), LowBattlePitch);
        AddPreset(Loc.T("전술 시점"), TacticalBattlePitch);
        panel.AddChild(presets);
        panel.AddChild(CommandButton("battle.camera_reset", Loc.T("전장의 기본 회전과 기울기로 돌아갑니다.")));
        panel.AddChild(Widgets.Text(Loc.T("휠 드래그로 시점 조절"), TextStyle.Small, Vector2.Zero, color: UiPalette.Muted));
        _cameraAngles = BuildCommandFlyout("BattleCameraAngles", panel);

        void AddPreset(string caption, float pitch)
        {
            Button preset = HotkeyButtons.Make(caption);
            preset.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            preset.Pressed += () => AdjustView(0f, pitch - _viewPitchTarget);
            presets.AddChild(preset);
        }

        (HSlider Slider, Label Value) Row(float minimum, float maximum, Godot.Range.ValueChangedEventHandler change)
        {
            var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", 4);
            Label value = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiPalette.Cream);
            value.CustomMinimumSize = new Vector2(44f, 0f);
            row.AddChild(value);
            var slider = new HSlider
            {
                MinValue = minimum,
                MaxValue = maximum,
                Step = 1.0,
                CustomMinimumSize = new Vector2(44f, 11f),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                FocusMode = Control.FocusModeEnum.None,
                Scrollable = false,
            };
            slider.ValueChanged += change;
            row.AddChild(slider);
            panel.AddChild(row);
            return (slider, value);
        }
    }

    private void SetCameraAnglesOpen(bool open)
    {
        if (_cameraAngles is { } panel)
        {
            if (open)
                SetPlansOpen(false, playSound: false);
            panel.Visible = open;
            if (_cameraAngleButton is { } button)
            {
                button.Text = Loc.F("카메라 {0}°", _shownPitch) + (open ? "  ▾" : "  ▸");
                if (open)
                    PositionCommandFlyout(panel, button);
            }
        }
    }

    private void UpdateAngleButton()
    {
        int degrees = Mathf.RoundToInt(_viewPitch);
        if (_cameraAngleButton is { } button && _shownPitch != degrees)
        {
            _shownPitch = degrees;
            button.Text = Loc.F("카메라 {0}°", degrees) + (_cameraAngles is { Visible: true } ? "  ▾" : "  ▸");
            _pitchValue!.Text = Loc.F("기울기 {0}°", degrees);
            _pitchSlider!.TooltipText = _pitchValue.Text;
        }
        int yaw = Mathf.RoundToInt(WrapBattleYaw(_viewYaw));
        if (_yawValue is { } yawValue && _shownYaw != yaw)
        {
            _shownYaw = yaw;
            yawValue.Text = Loc.F("회전 {0}°", yaw);
            _yawSlider!.TooltipText = yawValue.Text;
        }
        _pitchSlider?.SetValueNoSignal(_viewPitchTarget);
        _yawSlider?.SetValueNoSignal(WrapBattleYaw(_viewYawTarget));
    }

    private bool HandleBattleCamera(InputEvent input)
    {
        if (input is InputEventKey { Pressed: true, Echo: false } key)
        {
            switch (Hotkeys.Match(key, HotkeyScope.Battle))
            {
                case "battle.camera":
                    if (LivingPlayerCommander() is not null)
                    {
                        EndBattleCameraDrag();
                        _zoomAnchor = null;
                        _lookAt = null;
                        ClearBattleInspection();
                        LookAtGeneral();
                    }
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
                    LeaveVanguard();
                    float pitch = _viewPitchTarget switch
                    {
                        >= 50f => LowBattlePitch,
                        <= LowBattlePitch => _defaultBattlePitch,
                        _ => TacticalBattlePitch,
                    };
                    AdjustView(0f, pitch - _viewPitchTarget);
                    return true;
                case "battle.camera_reset" when _groundLayer?.Relief is not null:
                    LeaveVanguard();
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
            if (!middle.Pressed)
            {
                EndBattleCameraDrag();
                return true;
            }

            _panningBattle = true;
            _orbitingBattle = !middle.ShiftPressed && _groundLayer?.Relief is not null;
            if (_orbitingBattle && GetWindow().HasFocus() && Input.MouseMode == Input.MouseModeEnum.Visible)
            {
                Input.MouseMode = Input.MouseModeEnum.Captured;
                _capturedOrbit = true;
            }
            _freeLook = _camPos;
            ClearBattleInspection();
            _zoomAnchor = null;
            _leftDragFrom = null;
            _rightDragFrom = null;
            return true;
        }

        if (input is InputEventMouseMotion motion && _panningBattle)
        {
            if (_orbitingBattle)
            {
                Vector2 drag = motion.ScreenRelative.IsZeroApprox() ? motion.Relative : motion.ScreenRelative;
                AdjustView(drag.X * 0.28f, drag.Y * 0.24f);
                return true;
            }

            Vector2 pan = motion.Relative.Rotated(_viewYawRadians) / _zoom;
            pan = _groundLayer?.Relief?.ExpandBattleDepth(pan) ?? pan;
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
        _roadOpening = null;
        _viewYawTarget += yaw;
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
        if (_viewYaw < -180f || _viewYaw >= 180f)
        {
            float wrapped = WrapBattleYaw(_viewYaw);
            _viewYawTarget += wrapped - _viewYaw;
            _viewYaw = wrapped;
        }
        _viewPitch = EaseAngle(_viewPitch, _viewPitchTarget, easing);
        ApplyBattleView(relief);
    }

    private void EndBattleCameraDrag()
    {
        _panningBattle = false;
        _orbitingBattle = false;
        if (_capturedOrbit)
        {
            if (Input.MouseMode == Input.MouseModeEnum.Captured)
            {
                Input.MouseMode = Input.MouseModeEnum.Visible;
            }
            _capturedOrbit = false;
        }
    }

    private void InspectBattlePoint(Vector2 point)
    {
        point = ClampToField(point);
        EndBattleCameraDrag();
        _zoomAnchor = null;
        _leftDragFrom = null;
        _rightDragFrom = null;
        ClearBattleInspection();
        if (_commandMode)
        {
            _commandCam = point;
        }
        else
        {
            _inspectionLookAt = point;
            _inspectionLookLeft = 2.5;
        }
    }

    private void ClearBattleInspection()
    {
        _roadOpening = null;
        _followingExtraction = false;
        _inspectionLookLeft = 0;
        _locatedSquadUntil = 0;
        _viewedPendingMove = null;
        _viewPendingMoveUntil = 0;
    }

    private static float WrapBattleYaw(float yaw) => Mathf.PosMod(yaw + 180f, 360f) - 180f;

    private static float EaseAngle(float current, float target, float weight) =>
        Mathf.Abs(current - target) <= 0.025f ? target : Mathf.Lerp(current, target, weight);

    private Vector2 ToViewAxes(Vector2 point) => point.Rotated(-_viewYawRadians);

    private Vector2 PointerToCanvas(Vector2 at) => GetCanvasTransform().AffineInverse() * at;

    private Vector2 GroundUnder(Vector2 canvasPoint) => _groundLayer?.Relief?.PickGround(canvasPoint) ?? canvasPoint;

    private Vector2 PointerToGround(Vector2 at) => GroundUnder(PointerToCanvas(at));

    private bool PointerIsSky(Vector2 at) =>
        _groundLayer?.Relief?.CanPointAtGround(PointerToCanvas(at)) == false;

    private void ZoomBy(float step, Vector2? anchor = null)
    {
        _roadOpening = null;
        _manualCartZoom = true;
        _zoomAnchor = anchor;
        _zoomTarget = Mathf.Clamp(_zoomTarget * step, MinZoom, MaxZoom);
    }

    // A meeting on a road starts with the two standards a full deployment
    // apart. Use only visible companies, before the first zoom is applied.
    private void FrameRoadEncounter(float alpha)
    {
        if (_groundLayer?.Relief is not { } relief || _zoomGiven || _manualCartZoom || _lookAt != null
            || InVanguard || _panningBattle || World.GuardCart || World.IsSiege || World.Soldiers.Length > 1500
            || World.FieldSize >= BattleSetup.GrandFieldSize || LivingPlayerCommander() == null
            || CampaignHandoff.ArmyOnSide(LocalSide) is not { Node: < 0, AtSea: false }) return;

        AssignMarchStandards();
        if (_marchStandards.Count != 2) return;
        Vector2 leader = GeneralViewPoint(alpha);
        var bounds = new Rect2(leader, Vector2.Zero);
        foreach (int id in _marchStandards.Keys)
        {
            Squad squad = World.Squads[id];
            if (!squad.IsFighting || Unseen(squad)) return;
            bounds = bounds.Expand(ToPixels(squad.Anchor));
        }

        // Fit the poles between the squad cards and the order column.
        // Bias the ground centre to leave the lower left cards clear.
        float zoom = Mathf.Clamp(342f / Mathf.Max(1f, bounds.Size.Length()), MinZoom, .54f);
        Vector2 shift = relief.ExpandBattleDepth(new Vector2(12f, 25f).Rotated(_viewYawRadians) / zoom);
        Vector2 centre = bounds.GetCenter() + shift;
        _zoom = _zoomTarget = zoom;
        if (_commandMode) _commandCam = centre;
        else _roadOpening = (centre, leader, zoom);
    }

    private Vector2 FollowRoadEncounter(Vector2 target, float alpha)
    {
        var opening = _roadOpening!.Value;
        if (World.IsOver || LivingPlayerCommander() == null || InVanguard || _commandMode || _inspectionLookLeft > 0)
        {
            _roadOpening = null;
            return target;
        }
        // Follow a rider leaving the frame even in a still capture. The
        // automatic change of view stops while the battle is paused.
        float travel = opening.Leader.DistanceTo(GeneralViewPoint(alpha)) * opening.Zoom;
        float follow = Mathf.SmoothStep(12f, 88f, travel);
        float time = (World.Tick + alpha) / SimClock.BattleTicksPerSecond;
        // Let both lines reach the crossing before the normal close view
        // takes over. Switching early loses the enemy until first contact.
        if (!UiFx.Still) follow = Mathf.Max(follow, Mathf.SmoothStep(12f, 22f, time));
        // Interpolate in screen space so the zoom cannot outrun the rider.
        float lineZoom = _zoomTarget;
        _zoomTarget = Mathf.Lerp(opening.Zoom, lineZoom, follow);
        if (follow >= 1f) _roadOpening = null;
        return opening.Centre.Lerp(target, follow * lineZoom / _zoomTarget);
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
            shift = _groundLayer?.Relief?.ExpandBattleDepth(shift) ?? shift;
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

    private General? PlayerCommander() => LocalGeneralId >= 0 && LocalGeneralId < World.Generals.Count
        ? World.Generals[LocalGeneralId] : null;

    private General? LivingPlayerCommander() => PlayerCommander() is { IsAlive: true } general ? general : null;

    private void UpdateCommanderCamera(float alpha)
    {
        if (_commanderCameraButton is not { } button)
            return;

        General? commander = LivingPlayerCommander();
        button.Visible = commander is not null;
        if (commander is null)
            return;

        Vector2 world = PresentedBattleFoot(_fx.GeneralAt(commander.Id, alpha));
        Vector2 screen = GetGlobalTransformWithCanvas() * world;
        Rect2 viewport = GetViewportRect().Grow(-8f);
        string direction = viewport.HasPoint(screen) ? string.Empty : CommanderDirection(screen - viewport.GetCenter());
        string label = Loc.T("장수 보기");
        string text = direction.Length == 0 ? label : $"{direction} {label}";
        if (button.Text != text)
            button.Text = text;
        button.Modulate = direction.Length == 0 ? Colors.White : UiPalette.GoldHi;
    }

    private static string CommanderDirection(Vector2 direction)
    {
        float x = Mathf.Abs(direction.X);
        float y = Mathf.Abs(direction.Y);
        if (x >= y * 2f)
            return direction.X < 0 ? "←" : "→";
        if (y >= x * 2f)
            return direction.Y < 0 ? "↑" : "↓";
        if (direction.Y < 0)
            return direction.X < 0 ? "↖" : "↗";
        return direction.X < 0 ? "↙" : "↘";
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
                ClearBattleInspection();
                _zoomAnchor = null;
                EndBattleCameraDrag();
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
