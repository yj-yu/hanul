using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private PanelContainer? _explorationCameraPanel;
    private TownSpatialView? _cameraPanelView;
    private (HSlider Slider, Label Value) _explorationYaw;
    private (HSlider Slider, Label Value) _explorationPitch;
    private Button? _scenicCameraButton;
    private (float Yaw, float Tilt, Vector2 YawLimits, Vector2 TiltLimits, bool Scenic, string Language)? _cameraPanelStamp;

    private TownSpatialView? AdjustableExplorationCamera => _townView?.AdjustableCamera ?? _fieldView?.AdjustableCamera;

    private void BuildExplorationCameraPanel()
    {
        var panel = new PanelContainer
        {
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Stop,
            CustomMinimumSize = new Vector2(147f, 0f),
        };
        panel.AddThemeStyleboxOverride("panel", UiKit.Box("panel_glass", 5));
        var rows = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        rows.AddThemeConstantOverride("separation", 3);
        panel.AddChild(rows);
        _explorationYaw = AddAngleRow(value => _cameraPanelView?.SetCameraYaw((float)value));
        _explorationPitch = AddAngleRow(value => _cameraPanelView?.SetCameraTilt((float)value));
        _scenicCameraButton = Widgets.Button(Loc.T("풍경 시점"), Vector2.Zero, new Vector2(0f, 15f), small: true);
        _scenicCameraButton.ToggleMode = true;
        _scenicCameraButton.Pressed += () => _cameraPanelView?.HandleOrbitKey(new InputEventKey
            { Keycode = Key.F7, Pressed = true });
        rows.AddChild(_scenicCameraButton);
        Button reset = Widgets.Button(Loc.T("시점 초기화"), Vector2.Zero, new Vector2(0f, 15f), small: true);
        reset.Pressed += ResetExplorationCamera;
        rows.AddChild(reset);
        _explorationCameraPanel = panel;
        _hudView!.AddChild(panel);

        (HSlider, Label) AddAngleRow(Godot.Range.ValueChangedEventHandler onChange)
        {
            var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", 5);
            Label label = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiPalette.Cream);
            label.CustomMinimumSize = new Vector2(52f, 0f);
            label.VerticalAlignment = VerticalAlignment.Center;
            row.AddChild(label);
            var slider = new HSlider
            {
                Step = 1,
                Scrollable = false,
                FocusMode = Control.FocusModeEnum.None,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(72f, 12f),
            };
            slider.ValueChanged += onChange;
            row.AddChild(slider);
            rows.AddChild(row);
            return (slider, label);
        }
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
        UpdateExplorationCameraPanel(view);
    }

    private bool CloseExplorationCameraPanel()
    {
        if (_explorationCameraPanel is not { Visible: true } panel)
        {
            return false;
        }
        panel.Hide();
        _cameraPanelView = null;
        _cameraPanelStamp = null;
        return true;
    }

    private void UpdateExplorationCameraPanel(TownSpatialView? view)
    {
        if (_explorationCameraPanel is not { Visible: true } panel)
        {
            return;
        }
        if (view is null || !ReferenceEquals(_cameraPanelView, view))
        {
            CloseExplorationCameraPanel();
            return;
        }

        var (yaw, tilt, yawLimits, tiltLimits) = view.CameraAngles;
        var stamp = (yaw, tilt, yawLimits, tiltLimits, view.ScenicViewActive, Loc.Language);
        if (_cameraPanelStamp == stamp)
        {
            return;
        }
        _cameraPanelStamp = stamp;
        PutAngle(_explorationYaw, yaw, yawLimits, Loc.F("회전 {0}°", Mathf.RoundToInt(yaw)));
        PutAngle(_explorationPitch, tilt, tiltLimits, Loc.F("기울기 {0}°", Mathf.RoundToInt(tilt)));
        _scenicCameraButton!.Visible = view.CanUseScenicView;
        _scenicCameraButton.SetPressedNoSignal(view.ScenicViewActive);
        Vector2 size = panel.GetCombinedMinimumSize();
        panel.Size = size;
        panel.Position = new Vector2(ExplorationDockRight - size.X, ExplorationDockTop - size.Y - 3f);

        static void PutAngle((HSlider Slider, Label Value) row, float angle, Vector2 limits, string text)
        {
            row.Slider.SetBlockSignals(true);
            row.Slider.MinValue = limits.X;
            row.Slider.MaxValue = limits.Y;
            row.Slider.SetValueNoSignal(angle);
            row.Slider.SetBlockSignals(false);
            row.Value.Text = text;
        }
    }
}
