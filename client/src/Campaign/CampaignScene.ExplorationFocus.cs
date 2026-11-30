using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private static readonly Vector2 ExplorationPosition = new(7f, 31f);
    private const float ExplorationWidth = ViewWidth - 14f;
    private const float SmallClockScale = 0.66f;
    private bool _wantsExplorationFocus;
    private bool _explorationFocused;
    private Button? _explorationFocusButton;

    private bool CanFocusExploration => _run is { AwaitingBattle: null }
        && (_townView is { Active: true } || _fieldView is { Active: true, Visible: true });

    private void BuildExplorationFocus()
    {
        _explorationFocusButton = Widgets.Button(string.Empty, new Vector2(550f, 339f), new Vector2(84f, 17f), small: true);
        _explorationFocusButton.Visible = false;
        _explorationFocusButton.Pressed += ToggleExplorationFocus;
        _hudView!.AddChild(_explorationFocusButton);
        UpdateExplorationFocusLabel();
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

        bool focused = available && _wantsExplorationFocus;
        if (_explorationFocused == focused)
        {
            return;
        }
        _explorationFocused = focused;
        if (_townView is { } town)
        {
            town.Scale = Vector2.One * (focused ? ExplorationWidth / TownView.Width : 1f);
            town.Position = focused ? ExplorationPosition : MapFrame.Position;
        }
        if (_fieldView is { } field)
        {
            field.Scale = Vector2.One * (focused ? ExplorationWidth / FieldView.Width : 1f);
            field.Position = focused ? ExplorationPosition : MapFrame.Position;
        }
        if (_timeBar is { } clock)
        {
            clock.Scale = Vector2.One * (focused ? SmallClockScale : 1f);
            clock.Position = focused ? new Vector2(522f, 38f) : new Vector2(ViewWidth - TimeBar.BarWidth - 4, 47);
        }
        _hudView?.SetExplorationFocus(focused);
        UpdateExplorationFocusLabel();
    }

    private void UpdateExplorationFocusLabel()
    {
        if (_explorationFocusButton is { } button)
        {
            string label = Loc.T(_explorationFocused ? "기본 화면" : "넓게 보기");
            button.Text = $"{label}  F8";
            button.TooltipText = Loc.T("여행 화면을 넓게 보거나 기본 배치로 돌아간다");
        }
    }
}
