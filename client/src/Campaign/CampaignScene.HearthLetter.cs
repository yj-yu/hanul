using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private LetterMiniature? _letterPicture;
    private Label? _letterName;
    private Button? _letterPause;
    private Button? _letterResume;
    private Button? _letterShare;
    private Button? _letterMarch;
    private Button? _letterVisit;
    private LetterOffer? _letterOffer;
    private LetterMeal? _letterMeal;
    private HearthLetter? _letterShown;

    private static HearthPage? LetterPage(CampaignRun run, HearthJourney h)
    {
        var world = run.World;
        if (world.LetterFor(h.Hero) is not { } l || h.Battle != l.Battle)
            return world.LetterOfferFor(h.Hero).HasValue ? HearthPage.LetterOffer : null;
        if (l.InTransit || run.MarchingToKitchen(l))
            return HearthPage.LetterRoad;
        if (run.LetterOathHere(l))
            return HearthPage.LetterOath;
        if (!l.AwaitingSeal && world.Tick - l.Tick >= 2 * CampaignWorld.TicksPerDay)
            return null;
        return l.Stage is LetterStage.Returned or LetterStage.Served or LetterStage.Expired
            ? HearthPage.LetterDecision : HearthPage.LetterAnswer;
    }

    private void BuildLetter(CampaignRun run, Action dismiss)
    {
        const int width = 478, height = 146;
        var card = Widgets.Panel("panel_title",
            new Vector2(MapFrame.GetCenter().X - width / 2f, MapFrame.End.Y - height - 4), new Vector2(width, height));
        _hearthCard = card;
        _letterShown = null;
        _letterMeal = null;
        _letterOffer = null;
        _letterPause = _letterResume = _letterShare = _letterMarch = _letterVisit = null;
        card.Name = _hearthPage.ToString();
        card.MouseFilter = Control.MouseFilterEnum.Stop;
        _hudView!.AddChild(card);
        _letterPicture = new LetterMiniature { Position = new Vector2(10, 10) };
        card.AddChild(_letterPicture);
        _letterName = Line(10, 112, 156, 20, UiPalette.GoldHi);
        _letterName.HorizontalAlignment = HorizontalAlignment.Center;
        _payHeading = Line(177, 8, 269, 20, UiPalette.GoldHi, true);
        _hearthFigures = Line(177, 31, 290, 53, UiPalette.Cream);
        _hearthFigures.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _hearthStatus = Line(177, 86, 290, 18, UiPalette.Jade);
        card.AddChild(PanelChrome.CloseButton(width, "", dismiss));
        if (_hearthPage == HearthPage.LetterOffer)
        {
            Add("SealPrivate", Loc.T("사적인 안부"), 177, 142, () => Send(LetterKind.Private))
                .TooltipText = Loc.T("옛 길벗에게만 보낸다. 사비를 나눌지, 거절할지는 본인이 정한다.");
            Add("SealPetition", Loc.T("공동 청원"), 324, 144, () => Send(LetterKind.Petition))
                .TooltipText = Loc.T("조정에 구휼을 청한다. 허가가 오면 부대를 데려가 군량 하루치를 보탤 수 있다.");
        }
        else if (_hearthPage == HearthPage.LetterRoad)
        {
            card.AddChild(new ColorRect { Position = new Vector2(177, 75), Size = new Vector2(290, 3), Color = UiPalette.Line });
            _hearthFill = new ColorRect { Position = new Vector2(177, 75), Size = new Vector2(0, 3), Color = UiPalette.Jade };
            card.AddChild(_hearthFill);
            _letterPause = Add("PauseLetter", Loc.T("시간 멈추기"), 177, 142, () => run.Time.Pause());
            _letterResume = Add("ContinueLetter", Loc.T("계속 기다리기"), 177, 142, () => run.Time.Resume());
            Add("FoldLetter", Loc.T("접어 두기"), 324, 144, dismiss);
        }
        else if (run.World.LetterFor(run.HeroId) is { AwaitingSeal: true })
        {
            _letterMarch = Add("MarchLetter", Loc.T("부대와 가기"), 177, 142, () =>
            {
                if (_letterShown is { } note)
                    run.MarchToKitchen(note);
            });
            _letterShare = Add("AcceptLetterGrant", Loc.T("밥상 차리기"), 177, 142, () =>
            {
                if (_letterShown is { } note && _letterMeal.HasValue)
                    run.SealLetter(note, _letterMeal);
            });
            Add("ReturnLetterGrant", Loc.T("허가장 반납"), 324, 144, () =>
            {
                if (_letterShown is { } note)
                    run.SealLetter(note, null);
            }).TooltipText = Loc.T("군량과 국고를 그대로 둔다. 같은 부탁은 다시 올리지 않는다.");
        }
        else
        {
            _letterVisit = Add("LetterStreet", Loc.T("골목 둘러보기"), 177, 142, () =>
            {
                if (run.Hero is { } hero && _letterShown is { } l && run.StationaryTownOf(hero) == l.From)
                    EnterHubTown();
            });
            if (_hearthPage == HearthPage.LetterOath)
                Add("SeeSwornKin", Loc.T("인물 관계도"), 324, 144, () =>
                {
                    run.Time.Pause();
                    if (_letterShown is { } l)
                        _peoplePanel?.OpenRelations(run, l.Carer);
                });
            else
                Add("ReadLetterHistory", Loc.T("연대기"), 324, 144, () => { run.Time.Pause(); ToggleChronicle(); });
        }
        UiFx.PopIn(card);

        void Send(LetterKind kind)
        {
            if (_letterOffer is { } quote)
                run.PostLetter(quote, kind);
        }

        Label Line(int x, int y, int span, int high, Color color, bool heading = false)
        {
            var label = Widgets.Text("", heading ? TextStyle.Heading : TextStyle.Small,
                new Vector2(x, y), new Vector2(span, high), color);
            label.ClipText = true;
            card.AddChild(label);
            return label;
        }

        Button Add(string key, string text, int x, int span, Action action)
        {
            var button = Widgets.Button(text, new Vector2(x, 111), new Vector2(span, 23), small: true, padding: 1);
            button.Name = key;
            button.Pressed += () =>
            {
                if (_run == run && _hearthCard == card && card.Visible && !CampaignOverlayOpen && !button.Disabled)
                    action();
            };
            card.AddChild(button);
            return button;
        }
    }

    private void RefreshLetter(CampaignRun run)
    {
        var world = run.World;
        if (_letterPause != null)
        {
            _letterPause.Visible = run.Time.Running;
            _letterResume!.Visible = !run.Time.Running;
        }
        if (_hearthTick == world.Tick)
            return;
        _hearthTick = world.Tick;
        if (_hearthPage == HearthPage.LetterOffer && world.LetterOfferFor(run.HeroId) is { } offer)
        {
            _letterOffer = offer;
            Set(LetterScene.Message, run.PersonName(offer.Carer), Loc.T("나루를 건넌 안부"),
                Loc.F("“그날 밤 다친 병사들 곁을 지킨 저를 잊지 않았더군요. {0} 님께 제 안부만 전할까요, 마을 밥상도 청할까요?”", run.PersonName(offer.Guest)),
                offer.From == offer.To
                    ? Loc.F("{0}의 두 이웃    {1} 소속", run.RegionName(offer.From), run.FactionName(offer.Faction))
                    : Loc.F("{0}에서 {1}까지    {2} 소속", run.RegionName(offer.From), run.RegionName(offer.To), run.FactionName(offer.Faction)));
            return;
        }
        if (world.LetterFor(run.HeroId) is not { } l)
            return;
        _letterShown = l;
        string name = run.PersonName(l.Guest), host = run.PersonName(l.Carer);
        string town = run.RegionName(l.From), state = run.FactionName(l.Faction);
        if (_letterVisit != null)
            _letterVisit.Disabled = run.Hero is not { } actor || run.StationaryTownOf(actor) != l.From;

        if (_hearthPage == HearthPage.LetterRoad)
        {
            if (l.InTransit)
            {
                bool official = l.Kind == LetterKind.Petition;
                string leg = l.Collecting ? Loc.F("{0}에게 편지를 청하는 길", host)
                    : l.Stage == LetterStage.Returning ? Loc.T("봉한 답장이 오는 길")
                    : l.Stage == LetterStage.Court ? Loc.T("수도로 향하는 청원")
                    : official ? Loc.T("연명을 부탁하는 길") : Loc.T("안부가 가는 길");
                string address = l.Collecting ? town : l.Stage == LetterStage.Court ? run.RegionName(l.Court)
                    : l.Stage == LetterStage.Returning ? town : run.RegionName(l.To);
                string route = l.Node == l.Next ? Loc.F("{0} 골목에서 기다리는 중", address)
                    : Loc.F("{0}  ›  {1}", run.RegionName(l.Node), run.RegionName(l.Next));
                int minutes = (int)(((long)l.Due - world.Tick) * 60 / CampaignWorld.TicksPerHour);
                Set(l.Stage == LetterStage.Court ? LetterScene.Court : LetterScene.Road, address, leg, route,
                    Loc.F("다음 전갈까지 약 {0}시간 {1}분", minutes / 60, minutes % 60));
                _hearthFill!.Size = new Vector2(290f * (world.Tick - l.Tick) / Math.Max(1, l.Due - l.Tick), 3);
            }
            else
            {
                Set(LetterScene.Road, town, Loc.T("밥상을 차리러 가는 길"),
                    Loc.F("{0} 님이 관아에서 부대를 기다린다.", host), Remaining(l));
                _hearthFill!.Size = new Vector2(290f * (world.Tick - l.Tick) /
                    (CampaignWorld.LetterSealDays * CampaignWorld.TicksPerDay), 3);
            }
            return;
        }
        if (_hearthPage == HearthPage.LetterOath)
        {
            Set(LetterScene.Oath, town, Loc.T("술잔 두 개, 한집안"),
                Loc.F("“{0} 님과 의형제를 맺었어요. 서로의 집에 빈자리가 생기면 먼저 찾아가자고요.”", name),
                Loc.F("{0}    맹세의 벗    {1}", host, name));
            return;
        }
        if (l.AwaitingSeal)
        {
            bool march = run.CanMarchToKitchen(l);
            _letterMeal = world.LetterMealFor(l.Hero);
            _letterShare!.Visible = !march;
            _letterShare.Disabled = !_letterMeal.HasValue;
            _letterMarch!.Visible = march;
            string terms = _letterMeal is { } meal
                ? Loc.F("“우리가 은 {0}냥으로 일손을 댈 테니, 그대는 군량 하루치로 {1}명의 밥을 지어 주시오.”", meal.Silver, meal.Portions)
                : march ? Loc.F("“{0}에 군량 하루치를 가져오면 조정도 밥 짓는 품삯을 대겠소.”", town)
                : Loc.F("{0}에 군량 하루치가 있는 부대가 필요하다. 조정의 돈과 장터의 사정도 살피자.", town);
            Set(LetterScene.Court, state, Loc.T("함께 차릴 밥상"), terms, Remaining(l));
            return;
        }

        switch (l.Stage)
        {
            case LetterStage.Served:
                Set(LetterScene.Visit, host, Loc.F("{0}에 열린 밥상", town),
                    Loc.F("“{0} 님이 올린 청원 덕에 다시 솥을 걸었어요. 오늘은 이 골목 식구들도 같이 먹어요.”", name),
                    Loc.F("군량 {0}인분    {1}에서 은 {2}냥", l.Portions, state, l.Amount));
                break;
            case LetterStage.Returned:
                Set(LetterScene.Court, state, Loc.T("도장을 찍지 않았다"),
                    Loc.F("허가장을 돌려보냈다. {0}의 솥은 비어 있고 군량은 부대에 남았다.", town), Loc.T("군량과 국고 그대로"));
                break;
            case LetterStage.Expired:
                Set(LetterScene.Court, state, Loc.T("효력을 잃은 허가장"),
                    Loc.T("사흘을 넘기거나 당사자의 형편이 바뀌면 조정의 약속은 끝난다."), Loc.T("군량과 국고 그대로"));
                break;
            case LetterStage.Lost:
                Set(LetterScene.Road, town, Loc.T("답장을 받지 못했다"),
                    Loc.T("길이 막혔거나 받을 사람이 자리를 비웠다. 편지에 무슨 말이 적혔는지는 알 수 없다."), Loc.T("전갈이 끊겼다"));
                break;
            default:
                if (l.Reply == LetterReply.Help)
                    Set(LetterScene.Reply, name, Loc.T("봉투 속의 품삯"),
                        Loc.T("“나도 한때 품삯을 기다리던 사람이에요. 그날 밤 한잠도 못 주무셨을 텐데, 이번엔 제 몫으로 쉬세요.”"),
                        Loc.F("{0} 님이 사비로 보낸 은 {1}냥", name, l.Amount));
                else if (l.Reply == LetterReply.Denied)
                    Set(LetterScene.Court, state, Loc.T("조정의 답장"),
                        Loc.F("{0} 님이 올린 청원이 문턱을 넘지 못했다.", name), Loc.T("청원 기각"));
                else
                    Set(LetterScene.Reply, name, Loc.T("옛 길벗의 거절"),
                        Loc.T("“한때 같은 길을 걸었어도 지금 제겐 따로 지킬 자리가 있습니다. 이번엔 부탁을 받지 못하겠습니다.”"), state);
                break;
        }

        string Remaining(HearthLetter note)
        {
            int ticks = CampaignWorld.LetterSealDays * CampaignWorld.TicksPerDay - (world.Tick - note.Tick);
            return Loc.F("허가 기한    {0}시간 남음", (ticks + CampaignWorld.TicksPerHour - 1) / CampaignWorld.TicksPerHour);
        }
        void Set(LetterScene scene, string caption, string title, string story, string status)
        {
            _letterPicture!.Scene = scene;
            _letterName!.Text = caption;
            _payHeading!.Text = title;
            _hearthFigures!.Text = story;
            _hearthStatus!.Text = status;
        }
    }
}
