using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public sealed partial class TimeBar
{
    private Button? _stopToggle;
    private PanelContainer? _stopCard;
    private Label? _stopBody;
    private Button? _stopAction;
    private Action? _followStop;
    private bool _stopCollapsed;
    private WorldClockStop? _shownStop;

    private readonly record struct WorldClockStop(CampaignRun Run, int Number, string Reason);

    private void BuildStopCard()
    {
        _stopToggle = Widgets.Button(string.Empty, new Vector2(Edge, 44), new Vector2(BarWidth - 2 * Edge, 11), small: true);
        _stopToggle.ClipText = true;
        _stopToggle.AddThemeStyleboxOverride("normal", UiTheme.Flat(UiTheme.AccentSoft, Colors.Transparent,
            UiTheme.RadiusSmall, borderWidth: 0));
        _stopToggle.Pressed += () =>
        {
            _stopCollapsed = !_stopCollapsed;
            PaintStopCard();
        };
        _stopToggle.Hide();
        AddChild(_stopToggle);

        const int width = 168;
        _stopCard = new PanelContainer
        {
            Name = "AutomaticPause",
            Position = new Vector2(-width - 5, 0),
            CustomMinimumSize = new Vector2(width, 0),
            MouseFilter = MouseFilterEnum.Stop,
            Visible = false,
        };
        _stopCard.AddThemeStyleboxOverride("panel", UiTheme.Flat(UiTheme.SurfaceRaised, UiTheme.HairlineStrong,
            UiTheme.RadiusCard, shadow: 4, content: new[] { 7, 6, 7, 6 }));
        var body = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        body.AddThemeConstantOverride("separation", 4);
        _stopCard.AddChild(body);
        _stopBody = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiPalette.Cream);
        _stopBody.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        body.AddChild(_stopBody);
        _stopAction = Widgets.Button(string.Empty, Vector2.Zero, new Vector2(0, 16), small: true);
        _stopAction.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        _stopAction.Pressed += () => _followStop?.Invoke();
        body.AddChild(_stopAction);
        AddChild(_stopCard);
    }

    internal void ShowAutomaticStop(CampaignRun run, string reason, bool available, string actionLabel, Action? follow)
    {
        var stop = new WorldClockStop(run, run.Time.Stops, reason);
        if (_shownStop != stop)
        {
            _shownStop = stop;
            _stopCollapsed = false;
        }
        _followStop = follow;
        _stopToggle!.Visible = available && reason.Length > 0;
        _status!.Visible = !_stopToggle.Visible;
        Set(_stopBody, reason);
        _stopAction!.Visible = follow is not null;
        _stopAction.Text = actionLabel;
        PaintStopCard();
    }

    private void PaintStopCard()
    {
        _stopCard!.Visible = _stopToggle!.Visible && !_stopCollapsed;
        string status = _status!.Text;
        _stopToggle.Text = status + (_stopCollapsed ? "  ▾" : "  ▴");
        _stopToggle.TooltipText = _stopCollapsed ? Loc.T("멈춘 이유 펼치기") : Loc.T("멈춘 이유 접기");
        if (_stopCard.Visible)
        {
            _stopCard.ResetSize();
        }
    }
}
