using Godot;
using Hanul.Client.Story;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private const string KeyboardCameraHint = "회전 [ ], 기울기 Shift+[ ]";
    private const string MouseCameraHint = "휠 드래그, 휠 확대, Home 초기화";
    private static readonly Vector2 ExplorationPosition = new(7f, 31f);
    private const float ExplorationWidth = ViewWidth - 14f;
    private const float SmallClockScale = 0.66f;
    private static readonly Vector2 FocusedClockPosition = new(522f, 38f);
    private bool _wantsExplorationFocus = true;
    private bool _explorationFocused;
    private Button? _explorationFocusButton;
    private Button? _cameraResetButton;
    private Button? _guideButton;
    private Button? _explorationControlsButton;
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
        _explorationFocusButton = Widgets.Button(string.Empty, new Vector2(550f, 339f), new Vector2(84f, 17f), small: true);
        _explorationFocusButton.Visible = false;
        _explorationFocusButton.Pressed += ToggleExplorationFocus;
        _hudView!.AddChild(_explorationFocusButton);
        _cameraResetButton = Widgets.Button(string.Empty, new Vector2(491f, 339f), new Vector2(56f, 17f), small: true);
        _cameraResetButton.Text = Loc.T("시점 초기화");
        _cameraResetButton.Visible = false;
        _cameraResetButton.TooltipText = $"{Loc.T(KeyboardCameraHint)}\n{Loc.T(MouseCameraHint)}";
        _cameraResetButton.Pressed += ResetExplorationCamera;
        _hudView.AddChild(_cameraResetButton);
        _explorationControlsButton = Widgets.Button(string.Empty, new Vector2(444f, 339f), new Vector2(43f, 17f), small: true);
        _explorationControlsButton.Text = Loc.T("조작");
        _explorationControlsButton.Visible = false;
        _explorationControlsButton.TooltipText = Loc.T("조작 안내 열기 (F1)");
        _explorationControlsButton.Pressed += ToggleExplorationControls;
        _hudView.AddChild(_explorationControlsButton);
        _guideButton = Widgets.Button(string.Empty, new Vector2(370f, 339f), new Vector2(69f, 17f), small: true);
        _guideButton.Visible = false;
        _guideButton.Pressed += ToggleFocusGuide;
        _hudView.AddChild(_guideButton);
        UpdateExplorationFocusLabel();
    }

    private void ToggleExplorationControls()
    {
        _hudView?.ToggleExplorationHelp(_townView is { Active: true }, _fieldView is { Active: true, OnWay: true },
            _townView is { CanAdjustCamera: true } || _fieldView is { CanAdjustCamera: true });
    }

    private void ToggleExplorationFocus()
    {
        if (CanFocusExploration)
        {
            _wantsExplorationFocus = !_wantsExplorationFocus;
            UpdateExplorationFocus();
        }
    }

    private void UpdateExplorationFocus()
    {
        bool available = CanFocusExploration;
        if (_explorationFocusButton is not null)
        {
            _explorationFocusButton.Visible = available;
        }

        if (_cameraResetButton is not null)
        {
            _cameraResetButton.Visible = available &&
                (_townView is { CanAdjustCamera: true } || _fieldView is { CanAdjustCamera: true });
        }

        bool focused = available && _wantsExplorationFocus;
        if (_explorationControlsButton is { } controls)
        {
            controls.Visible = available;
        }
        _hudView?.SetExplorationFocus(focused, available);
        _loreToast?.Dock(focused ? new Rect2(ExplorationPosition.X, 17, 230, 14) :
            available ? CampaignHud.TravelNoticeDock : LoreToast.MapDock);
        if (!focused)
        {
            _focusGuideOpen = false;
        }
        UpdateFocusGuide(focused);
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
            town.PlaceViewModeButton(ModeButtonRight(TownView.Width, scale));
        }
        if (_fieldView is { } field)
        {
            float scale = focused ? ExplorationWidth / FieldView.Width : 1f;
            field.Scale = Vector2.One * scale;
            field.Position = viewPosition;
            field.PlaceViewModeButton(ModeButtonRight(FieldView.Width, scale));
        }
        if (_timeBar is { } clock)
        {
            clock.Scale = Vector2.One * (focused ? SmallClockScale : 1f);
            clock.Position = focused ? FocusedClockPosition : new Vector2(ViewWidth - TimeBar.BarWidth - 4, 47);
        }
        UpdateExplorationFocusLabel();

        float ModeButtonRight(int width, float scale) => focused && _timeBar is not null
            ? (FocusedClockPosition.X - ExplorationPosition.X - 7f) / scale : width - 1f;
    }

    private void ToggleFocusGuide()
    {
        if (_explorationFocused)
        {
            _focusGuideOpen = !_focusGuideOpen;
            UpdateFocusGuide(focused: true);
        }
    }

    private void UpdateFocusGuide(bool focused)
    {
        bool menuOpen = _actionMenu is { IsOpen: true } || _commandBar is { IsOpen: true }
            || _peoplePanel is { BookOpen: true } || _books is { Visible: true } || StoryShowing();
        if (_realmGuide is { } realmGuide && GodotObject.IsInstanceValid(realmGuide) && !realmGuide.Complete)
        {
            realmGuide.Visible = !menuOpen;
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

        bool interactionOpen = menuOpen || _run?.AwaitingBattle is not null || _campProvisionCard is { IsOpen: true }
            || _reliefWagonCard is { IsOpen: true }
            || _town is { Visible: true }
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
