using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private PanelContainer? _explorationCameraPanel;
    private TownSpatialView? _cameraPanelView;
    private (HSlider Slider, Label Caption, Label Value) _explorationYaw;
    private (HSlider Slider, Label Caption, Label Value) _explorationPitch;
    private (HSlider Slider, Label Caption, Label Value) _explorationZoom;
    private Label? _cameraPanelTitle;
    private Button? _cameraPanelClose;
    private Button? _cameraPanelReset;
    private Button? _scenicCameraButton;
    private (float Yaw, float Tilt, Vector2 YawLimits, Vector2 TiltLimits, float Zoom, Vector2 ZoomLimits, bool Scenic)? _cameraPanelStamp;
    private string? _cameraPanelLanguage;

    private TownSpatialView? AdjustableExplorationCamera => _townView?.AdjustableCamera ?? _fieldView?.AdjustableCamera;

    // Sample the road the atlas actually drew. Work before screen rounding
    // so one notch of zoom cannot turn a distant road into a staircase.
    private Vector2 AtlasRoadBearing(int from, int to, float progress)
    {
        if ((uint)from >= (uint)_regionPixels.Length || (uint)to >= (uint)_regionPixels.Length
            || !MapKnowsRegion(from) || !MapKnowsRegion(to)) return default;
        float along = Mathf.Clamp(progress, .23f, .77f);
        return MapTravelPoint(from, to, along + .23f) - MapTravelPoint(from, to, along - .23f);
    }

    private void BuildExplorationCameraPanel()
    {
        _fieldView!.AtlasRoadBearing = AtlasRoadBearing;
        var panel = new PanelContainer
        {
            Name = "ExplorationCameraPanel",
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Stop,
            CustomMinimumSize = new Vector2(214f, 0f),
        };
        panel.AddThemeStyleboxOverride("panel", UiKit.Box("panel_glass", UiTheme.Space4));
        var rows = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        rows.AddThemeConstantOverride("separation", UiTheme.Space2);
        panel.AddChild(rows);

        var header = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _cameraPanelTitle = Widgets.Text(string.Empty, TextStyle.Heading, Vector2.Zero, color: UiPalette.GoldHi);
        _cameraPanelTitle.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _cameraPanelTitle.VerticalAlignment = VerticalAlignment.Center;
        header.AddChild(_cameraPanelTitle);
        _cameraPanelClose = CameraPanelButton("×");
        _cameraPanelClose.CustomMinimumSize = new Vector2(22f, 20f);
        _cameraPanelClose.Pressed += () => CloseExplorationCameraPanel();
        header.AddChild(_cameraPanelClose);
        rows.AddChild(header);
        rows.AddChild(new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore });

        _explorationYaw = AddCameraRow(rows, 1f, value => _cameraPanelView?.SetCameraYaw(value));
        _explorationPitch = AddCameraRow(rows, 1f, value => _cameraPanelView?.SetCameraTilt(value));
        _explorationZoom = AddCameraRow(rows, 0.01f, SetExplorationCameraZoom);
        var footer = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        footer.AddThemeConstantOverride("separation", UiTheme.Space2);
        _scenicCameraButton = CameraPanelButton(string.Empty);
        _scenicCameraButton.ToggleMode = true;
        _scenicCameraButton.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _scenicCameraButton.Pressed += () => _cameraPanelView?.HandleOrbitKey(new InputEventKey
            { Keycode = Key.F7, Pressed = true });
        footer.AddChild(_scenicCameraButton);

        _cameraPanelReset = CameraPanelButton(string.Empty);
        _cameraPanelReset.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _cameraPanelReset.Pressed += ResetExplorationCamera;
        footer.AddChild(_cameraPanelReset);
        rows.AddChild(footer);

        _explorationCameraPanel = panel;
        _hudView!.AddChild(panel);
        panel.MinimumSizeChanged += PlaceExplorationCameraPanel;
    }

    private static (HSlider, Label, Label) AddCameraRow(VBoxContainer rows, float step, Action<float> change)
    {
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", UiTheme.Space3);
        var caption = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiPalette.Cream);
        caption.CustomMinimumSize = new Vector2(44f, 0f);
        caption.VerticalAlignment = VerticalAlignment.Center;
        row.AddChild(caption);

        var slider = new HSlider
        {
            Step = step,
            Scrollable = false,
            FocusMode = Control.FocusModeEnum.All,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(80f, 17f),
        };
        slider.AddThemeStyleboxOverride("slider", UiTheme.Flat(UiTheme.Sunk, UiTheme.Hairline, UiTheme.RadiusSmall,
            content: [0, 3, 0, 3]));
        slider.AddThemeStyleboxOverride("grabber_area", UiTheme.Flat(UiTheme.AccentSoft, Colors.Transparent, UiTheme.RadiusSmall,
            borderWidth: 0));
        slider.AddThemeStyleboxOverride("grabber_area_highlight", UiTheme.Flat(UiTheme.Accent, Colors.Transparent, UiTheme.RadiusSmall,
            borderWidth: 0));
        slider.ValueChanged += value => change((float)value);
        row.AddChild(slider);

        var value = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiTheme.JourneySecondary, align: HorizontalAlignment.Right);
        value.CustomMinimumSize = new Vector2(36f, 0f);
        value.VerticalAlignment = VerticalAlignment.Center;
        row.AddChild(value);
        rows.AddChild(row);
        return (slider, caption, value);
    }

    private static Button CameraPanelButton(string label)
    {
        Button button = Widgets.Button(label, Vector2.Zero, new Vector2(0f, 21f), small: true);
        EnableCameraControlFocus(button);
        return button;
    }

    private static void EnableCameraControlFocus(Button button)
    {
        button.FocusMode = Control.FocusModeEnum.All;
        button.AddThemeStyleboxOverride("focus", UiTheme.Flat(Colors.Transparent, UiPalette.GoldHi, UiTheme.RadiusSmall));
    }

    private void ToggleExplorationCameraPanel()
    {
        if (CloseExplorationCameraPanel() || AdjustableExplorationCamera is not { } view
            || _explorationCameraPanel is not { } panel)
        {
            return;
        }

        _cameraPanelView = view;
        panel.Show();
        _explorationCameraButton?.SetPressedNoSignal(true);
        UpdateExplorationCameraPanel(view);
        _explorationYaw.Slider.GrabFocus();
    }

    private bool CloseExplorationCameraPanel()
    {
        if (_explorationCameraPanel is not { Visible: true } panel)
        {
            return false;
        }

        Control? focus = GetViewport().GuiGetFocusOwner();
        bool ownedFocus = focus is not null && panel.IsAncestorOf(focus);
        panel.Hide();
        _cameraPanelView = null;
        _cameraPanelStamp = null;
        _explorationCameraButton?.SetPressedNoSignal(false);
        if (ownedFocus && _explorationCameraButton is { Visible: true, Disabled: false } launcher)
        {
            launcher.GrabFocus();
        }
        return true;
    }

    private CampaignMovementInput.Tap _moveTap;

    public override void _Input(InputEvent @event)
    {
        _moveTap.Observe(@event);
        // A focused control can consume ui_cancel before _UnhandledInput.
        // Close only the frontmost dock, never the walk or a modal behind it.
        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape }
            && _explorationCameraPanel is not { Visible: true } && !CampaignOverlayOpen
            && _hudView?.CloseMenu() == true)
        {
            GetViewport().SetInputAsHandled();
            return;
        }
        if (_explorationCameraPanel is not { Visible: true } panel
            || GetViewport().GuiGetFocusOwner() is not { } focus
            || !panel.IsAncestorOf(focus)
            || @event is not InputEventKey { Pressed: true, Echo: false } key
            || key.CtrlPressed || key.AltPressed || key.MetaPressed)
        {
            return;
        }

        if (key.Keycode == Key.Home)
        {
            ResetExplorationCamera();
            GetViewport().SetInputAsHandled();
        }
        else if (key.Keycode == Key.Escape)
        {
            CloseExplorationCameraPanel();
            GetViewport().SetInputAsHandled();
        }
    }

    private void PlaceExplorationCameraPanel()
    {
        if (_explorationCameraPanel is not { Visible: true } panel)
        {
            return;
        }

        Vector2 size = panel.GetCombinedMinimumSize();
        panel.Size = size;
        panel.Position = new Vector2(ExplorationDockRight - size.X, ExplorationDockTop - size.Y - UiTheme.Space2);
    }

    private void SetExplorationCameraZoom(float zoom)
    {
        if (_cameraPanelView is not { } view)
        {
            return;
        }

        if (_townView?.AdjustableCamera == view && !view.RoomView)
        {
            _townView.ZoomTo(zoom);
        }
        else
        {
            view.SetFieldZoom(zoom);
        }
    }

    private void UpdateExplorationCameraPanel(TownSpatialView? view)
    {
        if (_explorationCameraPanel is not { Visible: true })
        {
            return;
        }
        if (view is null || !ReferenceEquals(_cameraPanelView, view))
        {
            CloseExplorationCameraPanel();
            return;
        }

        if (_cameraPanelLanguage != Loc.Language)
        {
            _cameraPanelLanguage = Loc.Language;
            _cameraPanelTitle!.Text = Loc.T("카메라");
            _cameraPanelClose!.AccessibilityName = _cameraPanelClose.TooltipText = Loc.T("닫기") + "  [Esc]";
            _cameraPanelReset!.Text = Loc.T("시점 초기화");
            _cameraPanelReset.TooltipText = _cameraPanelReset.Text + "  [Home]";
            _scenicCameraButton!.Text = Loc.T("풍경 시점");
            _scenicCameraButton.TooltipText = _scenicCameraButton.Text + "  [F7]";
            DescribeControl(_explorationYaw, Loc.T("회전"), "[ ]");
            DescribeControl(_explorationPitch, Loc.T("기울기"), "Shift + [ ]");
            DescribeControl(_explorationZoom, Loc.T("카메라 배율"), "PgUp / PgDn");
            _cameraPanelStamp = null;
        }

        var (yaw, tilt, yawLimits, tiltLimits) = view.CameraAngles;
        bool street = _townView?.AdjustableCamera == view && !view.RoomView;
        float zoom = street ? _townView!.CameraZoom : view.FieldZoom;
        Vector2 zoomLimits = street ? TownView.CameraZoomLimits : view.FieldZoomLimits;
        var stamp = (yaw, tilt, yawLimits, tiltLimits, zoom, zoomLimits, view.ScenicViewActive);
        if (_cameraPanelStamp == stamp)
        {
            return;
        }

        bool layout = _cameraPanelStamp is null;
        _cameraPanelStamp = stamp;
        PutValue(_explorationYaw, yaw, yawLimits, $"{Mathf.RoundToInt(yaw)}°");
        PutValue(_explorationPitch, tilt, tiltLimits, $"{Mathf.RoundToInt(tilt)}°");
        PutValue(_explorationZoom, zoom, zoomLimits, $"{Mathf.RoundToInt(zoom * 100f)}%");
        _scenicCameraButton!.Visible = view.CanUseScenicView;
        _scenicCameraButton.SetPressedNoSignal(view.ScenicViewActive);
        if (layout)
        {
            PlaceExplorationCameraPanel();
        }
    }

    private static void DescribeControl((HSlider Slider, Label Caption, Label Value) row, string label, string keys)
    {
        row.Caption.Text = label;
        row.Slider.AccessibilityName = label;
        row.Slider.TooltipText = $"{label}  [{keys}]";
    }

    private static void PutValue((HSlider Slider, Label Caption, Label Value) row, float value, Vector2 limits, string text)
    {
        if (row.Slider.MinValue != limits.X || row.Slider.MaxValue != limits.Y)
        {
            row.Slider.SetBlockSignals(true);
            row.Slider.MinValue = limits.X;
            row.Slider.MaxValue = limits.Y;
            row.Slider.SetBlockSignals(false);
        }
        row.Slider.SetValueNoSignal(value);
        row.Value.Text = text;
    }
}
