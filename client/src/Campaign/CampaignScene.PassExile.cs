using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private Panel? _exileCard;
    private Label? _exileEta;
    private Button? _exileWait;
    private int _exileUpdated = -1;
    private bool _exileHidden;
    private readonly record struct ExileView(int Person, bool Riding, bool Joined, string? Block,
        int Fee, int Chance, int Wage, int Refused, int Feeling, bool Busy,
        InteractionDef? Chat, InteractionDef? Drink, LifeNote? LastTalk);
    private ExileView? _exileView;

    private void PresentPassExile(CampaignRun run)
    {
        if (!run.HeroMode || _hudView is null || run.Hero is not { } hero
            || run.World.LastPassCommand(run.HeroId) is not { Exile: >= 0 } p
            || run.World.CharacterById(p.Exile) is not { IsAlive: true } person)
        {
            _exileCard?.Hide();
            return;
        }
        var world = run.World;
        bool riding = person.TravelTo == p.Shelter && person.Region == p.Region;
        bool joined = person.Post == CharacterPost.Companion && person.Follows == hero.Id;
        bool here = person.Region == p.Shelter && person.TravelTo < 0;
        if ((!here && !riding && !joined) || world.Tick - p.Started > 2 * CampaignWorld.TicksPerDay)
        {
            _exileCard?.Hide();
            return;
        }
        if (_exileUpdated != world.Tick)
        {
            _exileUpdated = world.Tick;
            string? block = riding || joined ? null : world.CompanionObstacle(hero, person);
            bool quote = !riding && !joined;
            bool social = quote && block is null or "silver" or "full" or "wait";
            InteractionDef? Available(string id)
            {
                if (!social)
                    return null;
                var key = ContentId.Parse(id);
                var action = world.InteractionList.FirstOrDefault(d => d.Id == key);
                return action is not null && world.InteractionObstacle(hero, person, action) is null ? action : null;
            }
            var last = social ? world.LifeNotes.LastOrDefault(n => n.Kind == LifeNoteKind.Interaction
                && n.Person == hero.Id && n.Other == person.Id && n.Tick >= p.Started
                && (uint)n.Def < world.InteractionList.Count && world.InteractionList[n.Def].Id.Name is "chat" or "share_drink") : null;
            var view = new ExileView(person.Id, riding, joined, block,
                quote ? world.HireFee(hero, person) : 0, quote ? world.CompanionChance(hero, person) : 0,
                quote ? world.WageOf(hero, person) : 0,
                block == "wait" ? CampaignWorld.RefusalDays - (world.Day - person.LastApproach) : 0,
                person.RelationWith(hero.Id), social && world.IsBusy(hero),
                Available("core:interaction/chat"), Available("core:interaction/share_drink"), last);
            if (_exileView != view)
            {
                if (_exileView?.Person != view.Person || _exileView?.Riding != view.Riding)
                    _exileHidden = false;
                _exileView = view;
                _exileCard?.QueueFree();
                BuildExileCard(run, p, person, view);
            }
        }
        if (_exileCard is null)
            return;
        if (_shownVisit is null && _visitCard is not null)
            _visitCard.Hide();
        _exileCard.Visible = !_exileHidden && !CampaignOverlayOpen && StopMapVisible && run.AwaitingBattle is null
            && _witnessLetter is not { Visible: true } && _shownVisit is null;
        if (!riding || _exileWait is null || _exileEta is null || !_exileCard.Visible)
            return;
        _exileWait.Text = run.WaitingForPassExile == person.Id ? Loc.T("알림 취소") : Loc.T("도착하면 멈춤");
        int left = Math.Max(0, person.ArriveTick - world.Tick + 1);
        _exileEta.Text = Loc.F("{0}분 남음", (left * 60 + CampaignWorld.TicksPerHour - 1) / CampaignWorld.TicksPerHour);
    }

    private void BuildExileCard(CampaignRun run, PassCommand p, Character person, ExileView view)
    {
        const int width = 359;
        bool social = view.Chat is not null || view.Drink is not null || view.LastTalk is not null;
        int height = social ? 120 : 97;
        var card = Widgets.Panel("panel_title", new Vector2(MapFrame.GetCenter().X - width / 2f, MapFrame.End.Y - height - 4),
            new Vector2(width, height));
        _exileCard = card;
        _exileEta = null;
        _exileWait = null;
        card.Name = view.Riding ? "PassExile" : "MeetPassExile";
        card.MouseFilter = Control.MouseFilterEnum.Stop;
        _hudView!.AddChild(card);
        string from = run.RegionName(p.Region), to = run.RegionName(p.Shelter);
        var face = FaceArt.ForHud(FaceArt.Of(run.World, person));
        card.AddChild(Widgets.Portrait(face, 48, UiPalette.Jade, new Vector2(9, 9), maxHeight: 48));
        string heading = view.Riding ? Loc.F("{0} 장원에서 떠난 사람", from)
            : view.Joined ? Loc.T("함께 걷는 길") : Loc.F("{0}에 닿은 피난민", to);
        string story = view.Riding ? Loc.F("“장원은 잃었지만 그날 곡식을 남긴 군대를 기억합니다. 저도 {0}로 가겠습니다.”", to)
            : view.Joined ? Loc.T("“제 집은 사라졌지만 제가 배운 것은 남았어요. 함께 가겠습니다.”")
            : view.Refused > 0 ? Loc.T("“밥 한 끼는 고맙습니다. 하지만 누구와 길을 갈지는 제가 고릅니다.”")
            : view.Block == "post" ? Loc.T("이미 다른 길을 택했습니다.")
            : Loc.F("“{0} 장원에서 일했습니다. 이제 어디에 살지 제 손으로 정하고 싶어요.”", from);
        if (view.Refused == 0 && view.LastTalk is { } last)
        {
            var def = run.World.InteractionList[last.Def];
            string reply = LifeText.Reply(run, def, last);
            if (!string.IsNullOrEmpty(reply))
                story = $"“{reply}”";
            else
                story = last.Success ? Loc.T("서로 이야기가 통했습니다.") : Loc.T("대화가 자꾸 겉돕니다.");
        }
        void Line(string text, int x, int y, int w, int h, Color color, bool heading = false)
        {
            var line = Widgets.Text(text, heading ? TextStyle.Heading : TextStyle.Small,
                new Vector2(x, y), new Vector2(w, h), color);
            line.ClipText = true;
            if (h > 20)
                line.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            line.TooltipText = text;
            card.AddChild(line);
        }
        Line($"{run.PersonName(person.Id)}    {heading}", 67, 6, 265, 16, UiPalette.GoldHi, true);
        Line(story, 67, 23, 284, 29, UiPalette.Cream);
        Line(Loc.F("{0}세   {1}    무력 {2}    정무 {3}", run.World.AgeOf(person), PeopleText.Traits(person),
            person.Get(Ability.Valour), person.Get(Ability.Governance)), 67, 52, 283, 14, UiPalette.CreamLo);
        card.AddChild(PanelChrome.CloseButton(width, "", () =>
        {
            if (run.WaitingForPassExile == person.Id)
                run.TogglePassArrival(person.Id);
            _exileHidden = true;
            card.Hide();
        }));
        var profile = Widgets.Button(Loc.T("인물 관계"), new Vector2(8, 69), new Vector2(57, 19), small: true, padding: 1);
        profile.Pressed += () =>
        {
            if (_run == run && !CampaignOverlayOpen)
                _peoplePanel?.OpenRelations(run, person.Id);
        };
        card.AddChild(profile);
        if (view.Riding)
        {
            _exileEta = Widgets.Text("", TextStyle.Small, new Vector2(73, 72), new Vector2(160, 14), UiPalette.Jade);
            card.AddChild(_exileEta);
            _exileWait = Widgets.Button("", new Vector2(253, 69), new Vector2(97, 19), small: true, padding: 1);
            _exileWait.Name = "WaitPassExile";
            _exileWait.Pressed += () =>
            {
                if (_run == run && !CampaignOverlayOpen)
                    run.TogglePassArrival(person.Id);
            };
            card.AddChild(_exileWait);
        }
        else if (view.Joined || view.Block is not null || view.Busy)
        {
            string why = view.Busy ? Loc.T("이야기를 마칠 때까지 기다립니다.") : view.Joined ? Loc.T("길벗으로 합류했습니다.") : view.Block switch
            {
                "wait" => Loc.F("거절했습니다. {0}일 뒤 다시 청할 수 있습니다.", view.Refused),
                "silver" => Loc.F("길벗으로 맞을 은이 모자란다 (필요 {0})", view.Fee),
                "full" => Loc.T("길벗 자리가 다 찼습니다."),
                "place" => Loc.T("같은 땅에 서 있어야 길벗으로 삼을 수 있다"),
                _ => Loc.T("지금은 길벗으로 삼을 수 없다"),
            };
            Line(why, 73, 72, 278, 14, UiPalette.Jade);
        }
        else
        {
            Line(Loc.F("은 {0}   하루 {1}   수락 {2}%", view.Fee, view.Wage, view.Chance), 73, 72, 177, 14, UiPalette.Jade);
            var invite = Widgets.Button(Loc.T("길벗으로 청하기"), new Vector2(253, 69), new Vector2(97, 19), small: true, padding: 1);
            invite.Name = "InvitePassExile";
            invite.Pressed += () =>
            {
                if (_run == run && !CampaignOverlayOpen)
                    run.InvitePassExile(person.Id, view.Fee, view.Chance, view.Wage);
            };
            card.AddChild(invite);
        }
        if (social)
        {
            Line(Loc.F("친밀 {0}", view.Feeling), 11, 96, 74, 14, UiPalette.GoldHi);
            if (view.Chat is { } chat)
                Conversation(chat, "ChatPassExile", Loc.F("담소 {0}시간", CampaignWorld.InteractionHours), 88, 109);
            if (view.Drink is { } drink)
                Conversation(drink, "DrinkPassExile", Loc.F("술 한잔 {0}시간   은 {1}", CampaignWorld.InteractionHours, drink.Cost), 202, 148);
            if (view.LastTalk is { } lastTalk && view.Chat is null && view.Drink is null)
            {
                string note = lastTalk.Success ? Loc.T("서로 이야기가 통했습니다.") : Loc.T("대화가 자꾸 겉돕니다.");
                Line(note, 88, 96, 260, 14, UiPalette.CreamLo);
            }
        }
        if (view.Riding || view.Joined || view.LastTalk is null)
            UiFx.PopIn(card);

        void Conversation(InteractionDef activity, string name, string text, int x, int w)
        {
            var button = Widgets.Button(text, new Vector2(x, 93), new Vector2(w, 19), small: true, padding: 1);
            button.Name = name;
            button.Pressed += () =>
            {
                if (_run == run && !CampaignOverlayOpen)
                    run.TalkToPassExile(person.Id, activity);
            };
            card.AddChild(button);
        }
    }
}
