using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private PanelContainer? _roadWakePanel;
    private Label? _roadWakeReadout;
    private Button? _roadWakeStart;
    private Button? _roadWakeToggle;
    private Button? _roadWakeCancel;
    private Button? _roadWakeContinue;

    private void UpdateRoadWakePanel(Character hero, int? wake)
    {
        CampaignRun run = _run!;
        bool woke = run.ReadyAfterRoadWake;
        if (!CanUseRoadControls || wake is null && !woke)
        {
            _roadWakePanel?.Hide();
            return;
        }

        if (_roadWakePanel is null)
        {
            BuildRoadWakePanel();
        }

        bool waiting = wake is not null && run.WaitingForRoadWake;
        _roadWakeStart!.Visible = wake is not null && !waiting;
        _roadWakeToggle!.Visible = waiting;
        _roadWakeCancel!.Visible = waiting;
        _roadWakeContinue!.Visible = woke && run.CanContinueAfterRoadWake;
        if (waiting)
        {
            string action = run.Time.PlayerPaused ? Loc.T("기상 대기 재개") : Loc.T("대기 잠시 멈추기");
            if (_roadWakeToggle.Text != action)
            {
                _roadWakeToggle.Text = action;
            }
        }
        if (_roadWakeContinue.Visible)
        {
            _roadWakeContinue.Text = run.World.IsHalted(hero) ? Loc.T("길로 돌아가기") : Loc.T("여정 계속하기");
            _roadWakeContinue.TooltipText = _roadWakeContinue.Text + "  [R]";
        }

        string status;
        if (wake is int tick)
        {
            string left = TimeText.Duration(Math.Max(0, tick - run.World.Tick));
            status = run.Time.PlayerPaused && waiting
                ? Loc.F("대기 일시정지, 기상까지 {0}", left)
                : Loc.F("{0} 기상 예정, {1} 남음", run.Clock(tick), left);
        }
        else
        {
            status = _roadWakeContinue.Visible
                ? Loc.F("야영을 마쳤다. {0} 방면으로 이어 간다.", run.RegionName(hero.TravelTo))
                : Loc.T("야영을 마쳤다. 상황을 살핀 뒤 길을 떠난다.");
        }

        Label readout = _roadWakeReadout!;
        if (readout.Text != status)
        {
            readout.Text = status;
        }

        PanelContainer panel = _roadWakePanel!;
        panel.Size = panel.GetCombinedMinimumSize();
        panel.Scale = Vector2.One / Scale;
        panel.Position = new Vector2(Width, Height) - (panel.Size + new Vector2(7, 7)) / Scale;
        panel.Show();
    }

    private bool CanUseRoadControls => !_postcardFrame && Active && Visible && _way >= 0 && AcceptsWorldInput && !InteractionOpen
        && _run is { AwaitingBattle: null };

    private void BuildRoadWakePanel()
    {
        var panel = new PanelContainer
        {
            Name = "RoadWakePanel",
            CustomMinimumSize = new Vector2(180, 0),
            ZIndex = 4,
        };
        panel.AddThemeStyleboxOverride("panel", UiTheme.Flat(UiTheme.SurfaceRaised, UiTheme.HairlineStrong,
            UiTheme.RadiusCard, content: new[] { 6, 5, 6, 5 }));
        var body = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        body.AddThemeConstantOverride("separation", 3);
        _roadWakeReadout = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiPalette.Cream);
        _roadWakeReadout.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        body.AddChild(_roadWakeReadout);
        var actions = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        actions.AddThemeConstantOverride("separation", 4);
        body.AddChild(actions);
        _roadWakeStart = WakeButton(Loc.T("기상까지 대기"), run => run.WaitForRoadWake());
        _roadWakeToggle = WakeButton(string.Empty, run => run.ToggleRoadWakePause());
        _roadWakeCancel = WakeButton(Loc.T("대기 취소"), run => run.StopRoadWakeWait());
        _roadWakeContinue = WakeButton(Loc.T("여정 계속하기"), ContinueWakeJourney, primary: true);
        panel.AddChild(body);
        _roadWakePanel = panel;
        AddChild(panel);

        Button WakeButton(string text, Action<CampaignRun> action, bool primary = false)
        {
            Button button = Widgets.Button(text, Vector2.Zero, new Vector2(0, 16), small: true, primary: primary);
            button.Pressed += () =>
            {
                if (button.Visible && CanUseRoadControls && _run is { } run)
                {
                    action(run);
                }
            };
            actions.AddChild(button);
            return button;
        }
    }

    private void ContinueWakeJourney(CampaignRun run)
    {
        if (run.CanContinueAfterRoadWake && run.Hero is { } hero
            && (!run.World.IsHalted(hero) || ReturnToWay()))
        {
            run.ContinueAfterRoadWake();
        }
    }

    private void HideRoadWake()
    {
        _roadWakePanel?.Hide();
        _run?.StopRoadWakeWait();
    }
}
