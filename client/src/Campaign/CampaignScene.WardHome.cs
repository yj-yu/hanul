using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private CampaignRun.WardCamp? _lastCamp;
    private Panel? _campReport;
    private Button? _campTime;

    private bool PresentWardHome(CampaignRun run)
    {
        if (_hudView is null || run.WardStop is not { } stop)
        {
            _campReport?.Hide();
            return false;
        }
        if (_lastCamp != stop || _campReport is null)
        {
            _lastCamp = stop;
            _campReport?.QueueFree();
            const int width = 450, height = 156;
            var origin = new Vector2(MapFrame.GetCenter().X - width / 2f, MapFrame.End.Y - height - 4);
            var card = Widgets.Panel("panel_title", origin, new Vector2(width, height));
            _campReport = card;
            card.MouseFilter = Control.MouseFilterEnum.Stop;
            _hudView.AddChild(card);
            card.Name = stop.After is null ? "WardHome" : "WardMuster";
            card.AddChild(new RoadsideMiniature { Position = new Vector2(11, 13), Stage = stop.After.HasValue ? 3 : 2 });
            var name = run.RegionName(stop.Town);
            var first = stop.Before;
            card.AddChild(Widgets.Text(Loc.F("{0}의 귀환 장부", name), TextStyle.Heading, new Vector2(179, 6),
                new Vector2(240, 19), UiPalette.GoldHi));
            card.AddChild(PanelChrome.CloseButton(width, "", run.DismissWardStop));
            Row(Loc.T("성문 도착"), first, 30, UiPalette.Cream);
            if (stop.After is { } last)
                Row(Loc.T("자정 점호"), last, 70, UiPalette.Jade);
            else
            {
                var words = Loc.T("이곳에서 밤을 보내면 보충병과 군량을 얼마나 받을 수 있을까?");
                var question = Widgets.Text(words, TextStyle.Small, new Vector2(179, 73), new Vector2(256, 36), UiPalette.Jade);
                question.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                card.AddChild(question);
            }
            var town = Widgets.Button(Loc.T("마을로 들어가기"), new Vector2(10, 114), new Vector2(211, 32), small: true);
            card.AddChild(town);
            town.Pressed += () =>
            {
                if (!Active()) return;
                run.Time.Pause();
                EnterHubTown();
            };
            _campTime = Widgets.Button("", new Vector2(229, 114), new Vector2(211, 32), small: true);
            _campTime.Name = "WardWait";
            card.AddChild(_campTime);
            _campTime.Pressed += () =>
            {
                if (!Active()) return;
                if (stop.After.HasValue) run.DismissWardStop();
                else run.Time.Toggle();
            };
            UiFx.PopIn(card);

            bool Active() => _run == run && _campReport == card && card.Visible && !CampaignOverlayOpen && run.WardStop == stop;
            void Row(string label, CampaignRun.CampState state, int y, Color colour)
            {
                string line = Loc.F("{0}    병력 {1}명    피로 {2}", label, state.Men, state.Fatigue)
                    + "\n" + Loc.F("군량 {0:0.00}일    곳간 {1}일", state.Food, state.Stores);
                card.AddChild(Widgets.Text(line, TextStyle.Small, new Vector2(179, y), new Vector2(260, 37), colour));
            }
        }
        _campReport.Visible = !CampaignOverlayOpen && StopMapVisible && run.AwaitingBattle is null;
        _campTime!.Text = stop.After.HasValue ? Loc.T("장부 덮기") :
            run.Time.Running ? Loc.T("시간 멈추기") : Loc.T("점호까지 기다리기");
        return true;
    }
}
