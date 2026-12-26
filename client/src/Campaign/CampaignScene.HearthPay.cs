using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private Button? _carryFruit;
    private Button? _earnPay;
    private Button? _earnTavern;
    private FruitOffer? _shownFruit;
    private Label? _payHeading;

    private static HearthPage? PayPage(CampaignRun run, HearthJourney h)
    {
        var world = run.World;
        if (run.PayWait == CampaignRun.PayWatch.News)
            return HearthPage.NewsWait;
        if (run.NewsTick == world.Tick)
            return HearthPage.News;
        if (LetterPage(run, h) is { } letter)
            return letter;
        if (world.FruitFor(h.Hero) is { } fruit && fruit.Battle == h.Battle)
        {
            if (fruit.Stage == FruitStage.Road)
                return HearthPage.FruitRoad;
            if (world.Tick - fruit.Tick < CampaignWorld.TicksPerDay)
                return fruit.Stage == FruitStage.Delivered ? HearthPage.FruitDone : HearthPage.FruitLost;
            return null;
        }
        if (run.PayWait != CampaignRun.PayWatch.None)
            return run.PayWait switch
            {
                CampaignRun.PayWatch.Fruit => HearthPage.FruitRoad,
                CampaignRun.PayWatch.Work => HearthPage.Earning,
                _ => HearthPage.PayWait,
            };
        if (world.WageFor(h.Hero) is { } wage)
        {
            if (world.Tick - wage.Tick >= CampaignWorld.TicksPerDay)
                return null;
            return world.FruitOfferFor(h.Hero) is not null ? HearthPage.Freight : HearthPage.Decision;
        }
        if (run.ReadingAtHome(h) && !run.HearthLedgerDue.HasValue)
        {
            if (run.PaidTick == world.Tick)
                return HearthPage.Paid;
            if (run.PayWorkTick == world.Tick)
                return HearthPage.Earned;
            if (world.AwaitingHearthPay(h) && run.ShortAtMidnight(h))
                return HearthPage.Short;
        }
        return null;
    }

    private static string ReasonForPay(HearthReason reason) => reason switch
    {
        HearthReason.Guarded => Loc.T("“우리 집들을 지키느라 군량까지 내셨잖아요. 하루쯤은 제 돈으로 버틸 수 있어요.”"),
        HearthReason.Neighbours => Loc.T("“징발 때 떠난 이웃이 일터를 잡았어요. 저도 이곳에 남아 제 일을 찾을래요.”"),
        HearthReason.Family => Loc.T("“고향에 제 식구가 있어요. 오늘부터는 그 곁에서 살고 싶어요.”"),
        HearthReason.Livelihood => Loc.T("“언제 받을지 모를 품삯을 기다리느니 제 밥벌이를 찾겠어요.”"),
        HearthReason.Trust => Loc.T("“빈 주머니를 봤어요. 오늘은 제 몫을 기다릴 테니 함께 가요.”"),
        HearthReason.Road => Loc.T("“지금은 고향에 짐을 풀 형편이 못 돼요. 함께 가겠습니다.”"),
        _ => Loc.T("“이제 더는 기다릴 수 없어요. 여기서 헤어져요.”"),
    };

    private void BuildPay(CampaignRun run, HearthJourney h, Action dismiss)
    {
        var page = _hearthPage;
        bool wait = page is HearthPage.PayWait or HearthPage.Earning or HearthPage.FruitRoad;
        int width = wait ? 358 : 478, height = wait ? 42 : 142;
        var card = Widgets.Panel("panel_title", new Vector2(MapFrame.GetCenter().X - width / 2f, MapFrame.End.Y - height - 4),
            new Vector2(width, height));
        _hearthCard = card;
        card.MouseFilter = Control.MouseFilterEnum.Stop;
        _hudView!.AddChild(card);
        _carryFruit = _earnTavern = _earnPay = null;
        _shownFruit = null;
        card.Name = page switch
        {
            HearthPage.PayWait => "HearthPayWait",
            HearthPage.NewsWait => "HearthNewsWait",
            HearthPage.News => "HearthNews",
            HearthPage.Short => "HearthShort",
            HearthPage.Earning => "HearthEarning",
            HearthPage.Earned => "HearthEarned",
            HearthPage.Paid => "HearthPaid",
            HearthPage.FruitRoad => "HearthFruitRoad",
            HearthPage.FruitDone => "HearthFruitDone",
            HearthPage.FruitLost => "HearthFruitLost",
            _ => "HearthWage",
        };
        if (wait)
        {
            _payHeading = LabelAt(11, 6, 221, 18, UiPalette.GoldHi, true);
            _hearthStatus = LabelAt(234, 8, 116, 16, UiPalette.Cream);
            card.AddChild(new ColorRect { Position = new Vector2(11, 28), Size = new Vector2(336, 3), Color = UiPalette.Line });
            _hearthFill = new ColorRect { Position = new Vector2(11, 28), Color = UiPalette.Jade };
            card.AddChild(_hearthFill);
            return;
        }

        var scene = page switch
        {
            HearthPage.Earned => run.TookTavernShift ? WageScene.Purse : WageScene.Boats,
            HearthPage.News or HearthPage.NewsWait => WageScene.Ferry,
            HearthPage.Freight or HearthPage.FruitLost => WageScene.Orchard,
            HearthPage.FruitDone => WageScene.Ferry,
            HearthPage.Paid => WageScene.Stand,
            HearthPage.Decision when run.World.WageFor(h.Hero) is { Left: false } => WageScene.Stand,
            _ => WageScene.Purse,
        };
        card.AddChild(new WageMiniature { Position = new Vector2(10, 10), Scene = scene });
        var caption = LabelAt(10, 112, 156, 20, UiPalette.GoldHi);
        caption.HorizontalAlignment = HorizontalAlignment.Center;
        caption.Text = page switch
        {
            HearthPage.FruitDone => run.RegionName(h.From),
            HearthPage.Earned => run.TookTavernShift ? Loc.T("주막 허드렛일") : Loc.T("어선 고치기"),
            _ => run.PersonName(h.Guest),
        };
        _payHeading = LabelAt(177, 8, 271, 19, UiPalette.GoldHi, true);
        _hearthFigures = LabelAt(177, 31, 290, 49, UiPalette.Cream);
        _hearthFigures.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _hearthStatus = LabelAt(177, 83, 291, 17,
            page is HearthPage.Short or HearthPage.FruitLost ? UiPalette.Vermilion.Lightened(0.4f) : UiPalette.Jade);
        card.AddChild(PanelChrome.CloseButton(width, "", dismiss));
        if (page == HearthPage.Short)
        {
            _earnPay = Add("EarnHearthWage", Loc.T("어선 고치기 4시간"), 177, 109, () => run.WatchPay(h, CampaignRun.PayWatch.Work));
            _earnTavern = Add("TavernHearthWage", Loc.T("주막 일 6시간"), 289, 94, () => run.WatchPay(h, CampaignRun.PayWatch.Work, true));
            Add("WaitHearthWage", Loc.T("자정까지"), 386, 82, () => run.WatchPay(h, CampaignRun.PayWatch.Payday));
        }
        else if (page == HearthPage.Earned)
        {
            Add("WaitHearthWage", Loc.T("품삯 주는 날까지"), 177, 161, () => run.WatchPay(h, CampaignRun.PayWatch.Payday));
            Street(342, 126);
        }
        else if (page == HearthPage.Freight)
        {
            _carryFruit = Add("CarryHearthFruit", Loc.T("직접 배달"), 177, 91, () =>
            {
                if (_shownFruit is { } offer)
                    run.TakeFruit(offer);
            });
            _carryFruit.TooltipText = Loc.T("부대를 이끌고 출발합니다. 무사히 전해야 운임을 받습니다.");
            Add("WatchHearthFruit", Loc.T("지켜보기"), 271, 90, () => run.WatchPay(h, CampaignRun.PayWatch.Fruit))
                .TooltipText = Loc.T("새벽까지 기다립니다. 옛 길벗이 스스로 길을 떠날지 지켜봅니다.");
            Street(364, 104);
        }
        else if (page is HearthPage.News or HearthPage.NewsWait)
        {
            Add("SeeHearthRelations", Loc.T("인물 관계도"), 177, 143, () =>
            {
                run.Time.Pause();
                _peoplePanel?.OpenRelations(run, h.Guest);
            });
            if (page == HearthPage.NewsWait)
                Add("StopHearthNews", Loc.T("관찰 멈추기"), 324, 144, run.StopFollowingNews);
            else if (run.World.LetterOfferFor(h.Hero).HasValue)
                Add("WriteLetter", Loc.T("안부를 묻는다"), 324, 144, run.OpenLetterAfterNews);
            else
                Add("CloseHearthPay", Loc.T("닫기"), 324, 144, dismiss);
        }
        else if (page == HearthPage.FruitDone && run.World.CharacterById(h.Guest) is { IsAlive: true, Post: CharacterPost.Drifter })
        {
            var waitNews = Add("WaitHearthNews", Loc.T("옛 길벗의 소식"), 177, 147, () => run.WaitForNews(h));
            waitNews.TooltipText = Loc.T("길벗이 새 신분을 얻기까지 최대 14일을 보냅니다. 전쟁과 살림도 계속됩니다.");
            Street(328, 140);
        }
        else
        {
            Add("CloseHearthPay", Loc.T("닫기"), 177, 135, dismiss);
            if (run.Hero is { } lead && run.StationaryTownOf(lead) >= 0)
                Street(316, 152);
        }
        UiFx.PopIn(card);

        void Street(int x, int span) =>
            Add("EnterHearthStreet", Loc.T("골목 둘러보기"), x, span, () =>
            {
                if (run.Hero is { } hero && run.StationaryTownOf(hero) >= 0)
                    EnterHubTown();
            });

        Button Add(string key, string text, int x, int span, Action action)
        {
            var button = Widgets.Button(text, new Vector2(x, 108), new Vector2(span, 23), small: true, padding: 1);
            button.Name = key;
            button.Pressed += () =>
            {
                if (_run == run && _hearthCard == card && card.Visible && !CampaignOverlayOpen)
                    action();
            };
            card.AddChild(button);
            return button;
        }

        Label LabelAt(int x, int y, int span, int high, Color color, bool heading = false)
        {
            var label = Widgets.Text("", heading ? TextStyle.Heading : TextStyle.Small,
                new Vector2(x, y), new Vector2(span, high), color);
            label.ClipText = true;
            card.AddChild(label);
            return label;
        }
    }

    private void RefreshPay(CampaignRun run, HearthJourney h)
    {
        var world = run.World;
        var hero = run.Hero!;
        string who = run.PersonName(h.Guest);
        var fruit = world.FruitFor(h.Hero);
        if (_hearthFill is not null)
        {
            int start = run.PayStart, end = run.PayEnd;
            string action = _hearthPage switch
            {
                HearthPage.FruitRoad => Loc.F("{0}의 새벽길", who),
                HearthPage.Earning => Loc.T("어부들과 배를 고치는 중"),
                _ => Loc.F("{0}의 품삯을 살피는 중", who),
            };
            if (fruit is { Stage: FruitStage.Road } road)
            {
                start = road.Departed;
                end = road.Alone ? world.CharacterById(road.Guest)!.ArriveTick
                    : world.ArmyById(road.Army) is { } army ? world.ForecastMarch(army, [])?.ArrivalTick ?? world.Tick : world.Tick;
                action = road.Alone ? Loc.F("{0} 홀로 과일을 싣고 가는 길", who) : Loc.F("{0}까지 과일 배달", run.RegionName(road.To));
            }
            if (run.PayWait == CampaignRun.PayWatch.Trouble)
                end = Math.Min(end, (world.Day + 1) * CampaignWorld.TicksPerDay);
            int mins = (Math.Max(0, end - world.Tick) * 60 + CampaignWorld.TicksPerHour - 1) / CampaignWorld.TicksPerHour;
            _payHeading!.Text = action;
            _hearthStatus!.Text = Loc.F("약 {0}시간 {1}분", mins / 60, mins % 60);
            _hearthFill.Size = new Vector2(Mathf.Round(336 * Math.Clamp((float)(world.Tick - start) / Math.Max(1, end - start), 0, 1)), 3);
            return;
        }
        var wage = world.WageFor(h.Hero);
        var guest = world.CharacterById(h.Guest)!;
        string title, story, figures;
        switch (_hearthPage)
        {
            case HearthPage.NewsWait:
            case HearthPage.News:
                int days = (world.Tick - run.PayStart) / CampaignWorld.TicksPerDay;
                string where = run.RegionName(guest.Region);
                bool following = _hearthPage == HearthPage.NewsWait;
                string aim = world.SoulOf(guest.Id) is { Aim: >= 0 } purpose ? run.AimName(purpose.Aim) : PeopleText.Post(guest.Post);
                title = following ? Loc.F("{0}의 소식    {1}일째", who, days + 1)
                    : guest.IsAlive ? Loc.F("{0}의 새 소식", who) : Loc.F("{0}의 부고", who);
                string road = string.Join("  ›  ", run.NewsStops.TakeLast(4).Select(run.RegionName));
                string now = !guest.IsAlive ? Loc.F("{0}에서 생을 마쳤다.", where)
                    : guest.Faction >= 0 ? Loc.F("현재 {0}    {1} 소속 {2}", where, run.FactionName(guest.Faction), PeopleText.Post(guest.Post))
                    : guest.TravelTo >= 0 ? Loc.F("{0}로 가는 중    {1}", run.RegionName(guest.TravelTo), aim)
                    : Loc.F("{0}에 머무는 중    {1}", where, aim);
                story = now + "\n" + road;
                figures = fruit is { } journey
                    ? Loc.F("나와의 관계 {0}    간병인과의 관계 {1}", guest.RelationWith(hero.Id), guest.RelationWith(journey.Carer))
                    : "";
                break;
            case HearthPage.Short:
                title = Loc.T("다음 품삯이 모자란다");
                story = Loc.F("“{0}에서 내일도 함께 떠날 수 있을까요?”\n길벗의 품삯은 장수의 사비에서 나간다.", run.RegionName(h.Home));
                figures = Loc.F("국고 {0}냥    내 돈 {1}냥    길벗 하루 품삯 {2}냥", world.Factions[hero.Faction].Silver,
                    hero.Silver, world.CompanyWageBudgetOf(hero).Due);
                _earnPay!.Disabled = !run.CanWorkForPay(h);
                _earnTavern!.Disabled = !run.CanWorkForPay(h, true);
                break;
            case HearthPage.Earned:
                title = run.TookTavernShift ? Loc.F("주막 일로 {0}냥을 벌었다", run.PayEarned)
                    : Loc.F("어선 수리로 {0}냥을 벌었다", run.PayEarned);
                story = run.TookTavernShift ? Loc.T("장작을 패고 국을 젓고 나니 여섯 시간이 지났다. 주모가 내민 품삯을 세어 본다.")
                    : Loc.T("갈라진 뱃전에 새 널을 댔다. 어부들이 건넨 품삯을 챙겨 길벗에게 돌아간다.");
                figures = Loc.F("내 돈 {0}냥    다음 품삯 {1}냥", hero.Silver, world.CompanyWageBudgetOf(hero).Due);
                break;
            case HearthPage.Paid:
                title = Loc.F("{0}에게 품삯을 줬다", who);
                story = !run.PayFromWork ? Loc.T("“제 몫을 챙겨 주셨군요. 오늘도 함께 가요.”")
                    : run.TookTavernShift ? Loc.T("“국솥 앞에서 제 품삯을 버셨다면서요. 다음엔 제가 장작을 팰게요.”")
                    : Loc.T("“장수님 손에 나무 가시가 박혔어요. 어선 고치러 가셨다면서요. 다음에는 저도 불러요.”");
                figures = Loc.F("지급 {0}냥    내 돈 {1}냥    길벗의 돈 {2}냥", run.PaidAmount, hero.Silver, guest.Silver);
                break;
            case HearthPage.Freight:
                _shownFruit = world.FruitOfferFor(hero.Id);
                if (_shownFruit is not { } offer)
                    return;
                title = Loc.F("{0}, 길벗을 그만두다", who);
                story = Loc.F("“품삯은 됐어요. 징발 뒤 돌아온 {0}네 과일을 살게요. {1}에서 병사들을 돌본 {2} 님께 전해 주세요. 새벽엔 제가 갈게요.”",
                    run.HearthFamily(h), run.RegionName(offer.To), run.PersonName(offer.Carer));
                figures = Loc.F("과일 {0}개    과일값 {1}냥    내가 받을 운임 {2}냥", offer.Amount, offer.Price, offer.Fee);
                _carryFruit!.Disabled = run.PendingArmyManeuver(offer.Army) is not null;
                break;
            case HearthPage.FruitDone:
            case HearthPage.FruitLost:
                var f = fruit!.Value;
                title = f.Stage == FruitStage.Lost ? Loc.T("전하지 못한 과일") : Loc.F("{0}에게 닿은 과일", run.PersonName(f.Carer));
                story = f.Stage == FruitStage.Lost && f.Alone ? Loc.T("옛 길벗이 길에서 과일을 잃었다.")
                    : f.Stage == FruitStage.Lost ? Loc.T("길이 끊겼다. 과일은 상했고, 맡아 둔 운임은 의뢰인에게 돌려주었다.")
                    : f.Alone ? Loc.F("{0} 님이 혼자 길을 건너 간병인에게 과일을 건넸다. 옛 길벗은 새벽에 떠나겠다던 약속을 지켰다.", who)
                    : Loc.F("내게 품삯을 받던 {0} 님이 이번에는 내게 운임을 줬다. 골목에서 그날의 간병인을 만나 보자.", who);
                figures = Loc.F("과일 {0}개    운임 {1}냥    내 돈 {2}냥", f.Amount, f.Stage == FruitStage.Delivered ? f.Fee : 0, hero.Silver);
                break;
            default:
                var debt = wage!.Value;
                title = debt.Left ? Loc.F("{0}, 제 길을 가다", who) : Loc.F("{0}, 곁에 남다", who);
                story = ReasonForPay(debt.Reason);
                figures = Loc.F("밀린 품삯 {0}냥    당시 내 돈 {1}냥    길벗의 돈 {2}냥", debt.Due, debt.Purse, debt.Savings);
                break;
        }
        _payHeading!.Text = title;
        _hearthFigures!.Text = story;
        _hearthStatus!.Text = figures;
    }
}
