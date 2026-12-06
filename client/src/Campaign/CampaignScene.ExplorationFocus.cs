using Godot;
using Hanul.Client.Story;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private const string KeyboardCameraHint = "회전 [ ], 기울기 Shift+[ ], 풍경 시점 F7";
    private const string MouseCameraHint = "휠 드래그, 휠 확대, Home 초기화";
    private static readonly Vector2 ExplorationPosition = new(7f, 31f);
    private const float ExplorationWidth = ViewWidth - 14f;
    private static readonly Vector2 FocusedClockPosition = new(
        CampaignHud.PortraitLeft - UiTheme.Space2 - TimeBar.BarWidth, ExplorationPosition.Y + 1f);
    private const float ExplorationDockRight = 634f;
    private const float ExplorationDockTop = 338f;
    private const int ExplorationDockHeight = 18;
    private const float FocusControlWidth = 82f;
    private const float CameraControlWidth = 56f;
    private const float HelpControlWidth = 43f;
    private bool _wantsExplorationFocus = true;
    private bool _explorationFocused;
    private Button? _explorationFocusButton;
    private Button? _explorationCameraButton;
    private Button? _guideButton;
    private Button? _explorationControlsButton;
    private Panel? _explorationControlsDock;
    private ColorRect? _explorationBackdrop;
    private FirstSteps? _heroGuide;
    private FirstSteps? _realmGuide;
    private bool _focusGuideOpen;

    private bool CanFocusExploration => _run is { AwaitingBattle: null }
        && (_townView is { Active: true } || _fieldView is { Active: true, Visible: true });

    private void BuildExplorationBackdrop()
    {
        Rect2 bounds = MapFrame.Grow(4);
        _explorationBackdrop = new ColorRect
        {
            Position = bounds.Position,
            Size = bounds.Size,
            Color = Backdrop,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false,
        };
        AddChild(_explorationBackdrop);
    }

    private void BuildExplorationFocus()
    {
        _explorationControlsDock = Widgets.Panel("map_card", new Vector2(0f, ExplorationDockTop), Vector2.Zero);
        _explorationControlsDock.Visible = false;
        _hudView!.AddChild(_explorationControlsDock);
        _explorationFocusButton = ExplorationDockButton(FocusControlWidth, emphasized: true);
        _explorationFocusButton.Visible = false;
        _explorationFocusButton.Pressed += ToggleExplorationFocus;
        _explorationCameraButton = ExplorationDockButton(CameraControlWidth);
        _explorationCameraButton.Text = Loc.T("카메라");
        _explorationCameraButton.ToggleMode = true;
        EnableCameraControlFocus(_explorationCameraButton);
        _explorationCameraButton.Visible = false;
        _explorationCameraButton.TooltipText = $"{Loc.T(KeyboardCameraHint)}\n{Loc.T(MouseCameraHint)}";
        _explorationCameraButton.Pressed += ToggleExplorationCameraPanel;
        BuildExplorationCameraPanel();
        _explorationControlsButton = ExplorationDockButton(HelpControlWidth);
        _explorationControlsButton.Text = Loc.T("조작");
        _explorationControlsButton.Visible = false;
        _explorationControlsButton.TooltipText = Loc.T("조작 안내 열기 (F1)");
        _explorationControlsButton.Pressed += ToggleExplorationControls;
        _hudView.ExplorationCameraRequested += ToggleExplorationCameraPanel;
        _guideButton = Widgets.Button(string.Empty, new Vector2(370f, 339f), new Vector2(69f, 17f), small: true);
        _guideButton.Visible = false;
        _guideButton.Pressed += ToggleFocusGuide;
        _hudView.AddChild(_guideButton);
        UpdateExplorationFocusLabel();
    }

    private Button ExplorationDockButton(float width, bool emphasized = false)
    {
        var button = Widgets.Button(string.Empty, Vector2.Zero, new Vector2(width, ExplorationDockHeight - 2), small: true, padding: 2);
        button.ClipText = true;
        button.TextureFilter = TextureFilterEnum.Linear;
        StyleBoxFlat fill = UiTheme.Flat(emphasized ? UiTheme.SurfaceRaised : Colors.Transparent, Colors.Transparent,
            UiTheme.RadiusSmall, borderWidth: 0);
        button.AddThemeStyleboxOverride("normal", fill);
        button.AddThemeColorOverride("font_color", emphasized ? UiPalette.GoldHi : UiPalette.Cream);
        _explorationControlsDock!.AddChild(button);
        return button;
    }

    private void UpdateExplorationDock(bool available, bool overlayOpen)
    {
        if (_explorationControlsDock is not { } dock)
        {
            return;
        }

        Button focusButton = _explorationFocusButton!;
        Button cameraButton = _explorationCameraButton!;
        Button helpButton = _explorationControlsButton!;
        bool helpOpen = _hudView is { HelpOpen: true };
        bool controls = available && (!overlayOpen || helpOpen);
        bool camera = controls && (helpOpen ? cameraButton.Visible
            : AdjustableExplorationCamera is not null);
        UpdateExplorationCameraPanel(camera && !overlayOpen ? AdjustableExplorationCamera : null);
        focusButton.Disabled = overlayOpen;
        cameraButton.Disabled = overlayOpen;
        if (focusButton.Visible == controls && cameraButton.Visible == camera && helpButton.Visible == controls)
        {
            return;
        }

        float x = 2f;
        Place(helpButton, controls, HelpControlWidth);
        Place(cameraButton, camera, CameraControlWidth);
        Place(focusButton, controls, FocusControlWidth);
        float width = x + 1f;
        dock.Position = new Vector2(ExplorationDockRight - width, ExplorationDockTop);
        dock.Size = new Vector2(width, ExplorationDockHeight);
        dock.Visible = controls;

        void Place(Button button, bool visible, float width)
        {
            button.Visible = visible;
            if (visible)
            {
                button.Position = new Vector2(x, 1f);
                x += width + 1f;
            }
        }
    }

    private void ToggleExplorationControls()
    {
        _hudView?.ToggleExplorationHelp(_townView is { Active: true }, _fieldView is { Active: true, OnWay: true },
            AdjustableExplorationCamera,
            _fieldView is { CanSellAtGate: true }, _fieldView is { CanSearchField: true },
            _fieldView?.FieldGuidePrice);
    }

    private void ToggleExplorationFocus()
    {
        if (CanFocusExploration && !CampaignOverlayOpen)
        {
            _wantsExplorationFocus = !_wantsExplorationFocus;
            UpdateExplorationFocus();
        }
    }

    private void UpdateExplorationFocus()
    {
        bool available = CanFocusExploration;
        bool overlayOpen = CampaignOverlayOpen;
        UpdateExplorationDock(available, overlayOpen);
        bool focused = available && _wantsExplorationFocus;
        _hudView?.SetExplorationFocus(focused, available);
        _loreToast?.Dock(focused ? new Rect2(ExplorationPosition.X, 17, 230, 14) :
            available ? CampaignHud.TravelNoticeDock : LoreToast.MapDock);
        if (!focused)
        {
            _focusGuideOpen = false;
        }
        UpdateFocusGuide(focused, overlayOpen);
        if (_explorationFocused == focused)
        {
            return;
        }
        _explorationFocused = focused;
        _explorationBackdrop!.Visible = focused;
        Vector2 viewPosition = focused ? ExplorationPosition : MapFrame.Position;
        if (_townView is { } town)
        {
            float scale = focused ? ExplorationWidth / TownView.Width : 1f;
            town.Scale = Vector2.One * scale;
            town.Position = viewPosition;
            town.PlaceHeader(HeaderRight(TownView.Width, scale));
        }
        if (_fieldView is { } field)
        {
            float scale = focused ? ExplorationWidth / FieldView.Width : 1f;
            field.Scale = Vector2.One * scale;
            field.Position = viewPosition;
            field.PlaceHeader(HeaderRight(FieldView.Width, scale));
        }
        if (_timeBar is { } clock)
        {
            clock.Position = focused ? FocusedClockPosition : new Vector2(ViewWidth - TimeBar.BarWidth - 4, 47);
        }
        UpdateExplorationFocusLabel();

        float HeaderRight(int width, float scale) => focused && _timeBar is not null
            ? (FocusedClockPosition.X - ExplorationPosition.X - 7f) / scale : width - 1f;
    }

    private void ToggleFocusGuide()
    {
        if (_explorationFocused)
        {
            _focusGuideOpen = !_focusGuideOpen;
            UpdateFocusGuide(focused: true, CampaignOverlayOpen);
        }
    }

    private void UpdateFocusGuide(bool focused, bool overlayOpen)
    {
        if (_realmGuide is { } realmGuide && GodotObject.IsInstanceValid(realmGuide) && !realmGuide.Complete)
        {
            realmGuide.Visible = !overlayOpen && _run?.AwaitingBattle is null;
        }

        if (_guideButton is not { } button)
        {
            return;
        }
        if (_heroGuide is not { } guide || !GodotObject.IsInstanceValid(guide) || guide.Complete)
        {
            button.Visible = false;
            return;
        }

        bool interactionOpen = overlayOpen || _run?.AwaitingBattle is not null
            || _townView is { Active: true, InnOpen: true }
            || _fieldView is { Active: true, InteractionOpen: true };
        button.Visible = focused && !interactionOpen;
        if (focused && button.Text != guide.CurrentStep)
        {
            button.Text = guide.CurrentStep;
        }
        if (focused && button.TooltipText != guide.CurrentInstruction)
        {
            button.TooltipText = guide.CurrentInstruction;
        }
        guide.Visible = !interactionOpen && (!focused || _focusGuideOpen);
    }

    private void ResetExplorationCamera()
    {
        if (_townView is { CanAdjustCamera: true } town)
        {
            town.ResetViewCamera();
        }
        else if (_fieldView is { CanAdjustCamera: true } field)
        {
            field.ResetViewCamera();
        }
    }

    private void UpdateExplorationFocusLabel()
    {
        if (_explorationFocusButton is { } button)
        {
            string label = Loc.T(_explorationFocused ? "기본 화면" : "넓게 보기");
            button.Text = label;
            button.TooltipText = Loc.T("여행 화면을 넓게 보거나 기본 배치로 돌아간다") + "  [F8]";
        }
    }
}
