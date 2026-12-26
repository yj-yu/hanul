using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private Panel? _roadNews;
    private CampaignRun.WardDispatch? _roadSeen;

    private bool PresentDispatch(CampaignRun run)
    {
        if (_hudView is null || run.Dispatch is not { } news || news.Tick != run.World.Tick
            || run.World.CharacterById(news.Victor) is not { } commander)
        {
            _roadNews?.Hide();
            return false;
        }
        if (_roadSeen != news || _roadNews is null)
        {
            _roadNews?.QueueFree();
            _roadSeen = news;
            const int width = 416, height = 121;
            var card = Widgets.Panel("panel_title", new Vector2(MapFrame.GetCenter().X - width / 2f,
                MapFrame.End.Y - height - 4), new Vector2(width, height));
            _roadNews = card;
            card.Name = "WardDispatch";
            card.MouseFilter = Control.MouseFilterEnum.Stop;
            _hudView.AddChild(card);
            var face = FaceArt.ForHud(PortraitArt.ForCharacter(run.World, commander, run.HeroId, 48));
            card.AddChild(Widgets.Portrait(face, 48, UiPalette.GoldHi, new Vector2(10, 11), maxHeight: 48));
            string name = run.PersonName(news.Victor), ahead = run.RegionName(news.Ahead), home = run.RegionName(news.Home);
            card.AddChild(Widgets.Text(Loc.F("{0}에서 온 급보", ahead), TextStyle.Heading,
                new Vector2(68, 7), new Vector2(337, 18), UiPalette.GoldHi));
            var message = Loc.F("{0} 도적을 몰아내고 은 {1}냥을 받았다. 우리 {2}명은 아직 고갯길에 있다.",
                PeopleText.Subject(name), news.Prize, news.Men);
            var body = Widgets.Text("", TextStyle.Small,
                new Vector2(68, 28), new Vector2(336, 33), UiPalette.Cream);
            body.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            body.ClipText = true;
            body.Text = message;
            card.AddChild(body);
            var back = run.BackToWard(news);
            string estimate = back is { } trip
                ? Loc.F("지금 돌아서면 약 {0}시간 뒤 {1} 도착    도착 시 피로 {2}",
                    (trip.ArrivalTick - news.Tick + CampaignWorld.TicksPerHour - 1) / CampaignWorld.TicksPerHour,
                    home, trip.ArrivalFatigue.FloorToInt())
                : Loc.T("지금은 귀환로를 잡을 수 없다.");
            card.AddChild(Widgets.Text(estimate, TextStyle.Small, new Vector2(10, 63), new Vector2(396, 18), UiPalette.Jade));
            Add("WardOnward", Loc.F("{0}까지 계속", ahead), 10, false);
            Add("WardReturn", Loc.F("{0}로 회군", home), 210, true).Disabled = back is null;
            UiFx.PopIn(card);

            Button Add(string id, string label, int x, bool turn)
            {
                var button = Widgets.Button(label, new Vector2(x, 85), new Vector2(196, 26), small: true);
                button.Name = id;
                button.Pressed += () =>
                {
                    if (_run == run && _roadNews == card && card.Visible && !button.Disabled && !CampaignOverlayOpen)
                        run.AnswerDispatch(news, turn);
                };
                card.AddChild(button);
                return button;
            }
        }
        _roadNews.Visible = !CampaignOverlayOpen && StopMapVisible && run.AwaitingBattle is null;
        return true;
    }
}
