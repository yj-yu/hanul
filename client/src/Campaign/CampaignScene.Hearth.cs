using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private Panel? _hearthCard;
    private HearthJourney? _hearthView;
    private Label? _hearthStatus;
    private ColorRect? _hearthFill;
    private readonly Dictionary<HearthChoice, Button> _hearthActions = new();
    private int _hearthTick = -1;
    private bool _hearthHidden;
    private Button? _hearthTab;
    private enum HearthPage { Journey, Tonight, Waiting, Ledger, Opening, Watching, Working,
        Short, Earning, Earned, PayWait, Paid, Decision, Freight, FruitRoad, FruitDone, FruitLost, NewsWait, News, LetterOffer, LetterRoad, LetterAnswer, LetterDecision, LetterOath,
        WatchOffer, WatchOutbound, WatchTogether, WatchReturning, WatchHome, WatchStranded, WatchMissed, WatchReleased, WatchAshore }
    private HearthPage _hearthPage;
    private Label? _hearthFigures;

    private void PresentHearth(CampaignRun run)
    {
        if (PresentDispatch(run) || PresentWardHome(run) || PresentTestimony(run))
        {
            _hearthCard?.Hide();
            _hearthTab?.Hide();
            return;
        }
        var world = run.World;
        var extra = run.HeroMode && !run.Autoplay && world.HearthFor(run.HeroId) is { Stage: HearthStage.Lit } lit
            ? WatchPage(run, lit) ?? PayPage(run, lit) : null;
        if (!run.HeroMode || run.Autoplay || _hudView is null || world.HearthFor(run.HeroId) is not { } h
            || world.ArmyById(h.Army) is not { } army || (extra is null && h.Ended && world.Tick - h.Changed > CampaignWorld.TicksPerDay
                && (!world.AwaitingHearthPay(h) || !run.ReadingAtHome(h)) && (h.Returned == 0 || world.Day - h.Changed / CampaignWorld.TicksPerDay > 7 || !run.ReadingAtHome(h))))
        {
            _hearthCard?.Hide();
            _hearthTab?.Hide();
            return;
        }
        _exileCard?.Hide();
        var page = extra ?? (!run.ReadingAtHome(h) ? HearthPage.Journey
            : run.HearthWorkSite.HasValue ? HearthPage.Watching
            : run.HearthLedgerDue.HasValue ? HearthPage.Waiting
            : world.Day == h.Changed / CampaignWorld.TicksPerDay ? HearthPage.Tonight
            : world.HearthResident(h) is { Job: CommonerJob.Worker } ? HearthPage.Working
            : world.HearthOpening(h) is not null ? HearthPage.Opening : HearthPage.Ledger);
        if (_hearthView != h || page != _hearthPage)
        {
            if (page >= HearthPage.Short || _hearthPage == HearthPage.Watching || _hearthView?.Battle != h.Battle || _hearthView?.Stage != h.Stage)
                _hearthHidden = false;
            _hearthView = h;
            _hearthPage = page;
            _hearthFigures = null;
            _hearthTick = -1;
            _hearthCard?.QueueFree();
            _hearthActions.Clear();
            _hearthFill = null;
            BuildHearth(run, h);
        }
        var card = _hearthCard!;
        bool visible = !CampaignOverlayOpen && StopMapVisible && run.AwaitingBattle is null
            && _witnessLetter is not { Visible: true } && _shownVisit is null;
        if (_hearthTab != null)
            _hearthTab.Visible = visible && _hearthHidden;
        card.Visible = visible && !_hearthHidden;
        if (page >= HearthPage.WatchOffer)
        {
            if (card.Visible)
                RefreshWatch(run);
            return;
        }
        if (page >= HearthPage.LetterOffer)
        {
            if (card.Visible)
                RefreshLetter(run);
            return;
        }
        if (!card.Visible || _hearthTick == world.Tick)
            return;

        _hearthTick = world.Tick;
        if (page >= HearthPage.Short)
        {
            RefreshPay(run, h);
            return;
        }
        foreach (var (choice, button) in _hearthActions)
            button.Disabled = !run.CanChooseHearth(h, choice);
        int food = army.Food.FloorToInt();
        if (page == HearthPage.Working && world.HearthResident(h) is { } worker
            && world.ManorAt(h.Home) is { } manor && manor.BuildingById(worker.Work) is { } job)
        {
            var def = world.EstateList[job.Estate];
            _hearthFigures!.Text = Loc.F("{0}에서 일하는 중    손재주 {1}    숙련 {2}", def.Names.Local(), worker.Craft, worker.Practice)
                + "\n" + Loc.F("장원 식량 {0}    하루에 {1} 필요", world.FoodStoredOf(manor), world.FoodNeedOf(manor));
            _hearthStatus!.Text = def.Recipe is { } recipe
                ? Loc.F("생산 진척 {0}%    일손 {1}명", job.Progress / recipe.Days, world.WorkersAt(manor, job.Id))
                : Loc.F("남은 집 {0}가구    장터 식량 {1}%", manor.People.Count - world.SoldiersOf(manor), world.MarketFoodAt(h.Home).Coverage);
            return;
        }
        if (page is HearthPage.Ledger or HearthPage.Opening && world.ManorAt(h.Home) is { } estate && run.Hero is { } hero)
        {
            var wages = world.CompanyWageBudgetOf(hero);
            _hearthFigures!.Text = Loc.F("남은 집 {0}가구    장터 식량 {1}%", estate.People.Count - world.SoldiersOf(estate),
                world.MarketFoodAt(h.Home).Coverage) + "\n" + Loc.F("장원 식량 {0}    하루에 {1} 필요", world.FoodStoredOf(estate), world.FoodNeedOf(estate));
            _hearthStatus!.Text = Loc.F("국고 {0}냥    내 돈 {1}냥    길벗 하루 품삯 {2}냥",
                world.Factions[hero.Faction].Silver, wages.Purse, wages.Due);
            _hearthStatus.AddThemeColorOverride("font_color", wages.Due > wages.Purse ? UiPalette.Vermilion : UiPalette.Jade);
            return;
        }
        if (_hearthFill is null)
        {
            _hearthStatus!.Text = h.Stage switch
            {
                HearthStage.Offered => Loc.F("남은 집 {0}가구    군량 {1}일분", h.Before, food),
                HearthStage.Gate => Loc.F("징발 시 약 {0}가구 피란    군량 {1}일분", world.HearthAtRisk(h.Home), food),
                HearthStage.Home when h.Protected => Loc.F("{0}가구를 지킴    국고 수입 {1}냥 포기", h.After, h.Levy),
                HearthStage.Home when h.Lost > 0 => Loc.F("{0}가구 중 {1}가구 피란    국고 +{2}냥", h.Before, h.Lost, h.Levy),
                HearthStage.Home => Loc.F("남은 집 {0}가구    군량 {1}일분", h.After, food),
                HearthStage.Lit => Loc.F("귀환 {0}가구    곳간에 떡 +{1}    군량 {2}일분 사용", h.Returned, h.Stored, h.Food),
                _ => "",
            };
            return;
        }

        int required = world.CaptureTicksRequired(h.Home);
        int remaining = Math.Max(0, required - world.Regions[h.Home].CaptureTicks);
        if (h.Stage is HearthStage.Supper or HearthStage.Road || page is HearthPage.Waiting or HearthPage.Watching)
        {
            int due = run.HearthLedgerDue ?? (h.Stage == HearthStage.Supper ? h.Until
                : world.ForecastMarch(army, [])?.ArrivalTick ?? world.Tick);
            required = Math.Max(1, due - (run.HearthLedgerDue.HasValue ? run.HearthWaitStarted : h.Changed));
            remaining = Math.Max(0, due - world.Tick);
        }
        int minutes = (remaining * 60 + CampaignWorld.TicksPerHour - 1) / CampaignWorld.TicksPerHour;
        _hearthStatus!.Text = Loc.F("약 {0}시간 {1}분    군량 {2}일분", minutes / 60, minutes % 60, food);
        _hearthFill.Size = new Vector2(Mathf.Round(320 * Math.Clamp(1f - remaining / (float)required, 0, 1)), 3);
    }

    private void BuildHearth(CampaignRun run, HearthJourney h)
    {
        if (_hearthPage >= HearthPage.WatchOffer)
        {
            BuildWatch(run, Dismiss);
            return;
        }
        if (_hearthPage >= HearthPage.LetterOffer)
        {
            BuildLetter(run, Dismiss);
            return;
        }
        if (_hearthPage >= HearthPage.Short)
        {
            BuildPay(run, h, Dismiss);
            return;
        }
        bool moving = _hearthPage is HearthPage.Waiting or HearthPage.Watching || h.Stage is HearthStage.Road or HearthStage.Guarding or HearthStage.Levy or HearthStage.Supper;
        int w = moving ? 342 : 446, height = moving ? 40 : 114;
        var card = Widgets.Panel("panel_title", new Vector2(MapFrame.GetCenter().X - w / 2f, MapFrame.End.Y - height - 4),
            new Vector2(w, height));
        _hearthCard = card;
        card.MouseFilter = Control.MouseFilterEnum.Stop;
        _hudView!.AddChild(card);
        string home = run.RegionName(h.Home);
        string who = run.PersonName(h.Guest);
        string neighbour = run.HearthFamily(h);
        (string name, string title) = h.Stage switch
        {
            HearthStage.Offered => ("HearthOffer", Loc.F("{0}의 부탁", who)),
            HearthStage.Road => ("HearthRoad", Loc.F("{0}로 향하는 길", home)),
            HearthStage.Gate => ("HearthGate", Loc.F("{0} 성문 앞", home)),
            HearthStage.Guarding => ("HearthGuard", Loc.F("{0} 민가를 지키는 중", home)),
            HearthStage.Levy => ("HearthGuard", Loc.F("{0} 징발 준비", home)),
            HearthStage.Home => ("HearthHome", Loc.F("{0}에 돌아온 {1}", home, who)),
            HearthStage.Supper => ("HearthSupper", Loc.F("{0}에서 떡을 찌는 중", home)),
            HearthStage.Lit when _hearthPage == HearthPage.Waiting => ("HearthWait", Loc.T("이튿날을 기다리는 중")),
            HearthStage.Lit when _hearthPage == HearthPage.Watching => ("HearthWorkWait", Loc.F("{0}의 구직", neighbour)),
            HearthStage.Lit when _hearthPage == HearthPage.Working => ("HearthWork", Loc.F("{0}의 일터", neighbour)),
            HearthStage.Lit when _hearthPage is HearthPage.Ledger or HearthPage.Opening => ("HearthLedger",
                run.World.Day == h.Changed / CampaignWorld.TicksPerDay + 1 ? Loc.F("{0}의 이튿날 장부", home) : Loc.F("{0}의 장부", home)),
            HearthStage.Lit => ("HearthLit", Loc.F("{0}에 다시 켜진 등불", home)),
            _ => ("HearthBroken", Loc.T("끊어진 귀향길")),
        };
        card.Name = name;
        if (moving)
        {
            Line(title, 11, 6, 158, 17, UiPalette.GoldHi, true);
            _hearthStatus = Line("", 171, 8, 165, 15, UiPalette.Cream);
            card.AddChild(new ColorRect { Position = new Vector2(11, 26), Size = new Vector2(320, 3), Color = UiPalette.Line });
            _hearthFill = new ColorRect { Position = new Vector2(11, 26), Color = UiPalette.Jade };
            card.AddChild(_hearthFill);
            return;
        }
        card.AddChild(new HearthMiniature { Position = new Vector2(10, 10), Light = h.Stage switch
        {
            HearthStage.Lit => HearthLight.Lit,
            HearthStage.Home => HearthLight.Free,
            HearthStage.Gate => HearthLight.Occupied,
            _ => HearthLight.Lost,
        } });
        string text = h.Stage switch
        {
            HearthStage.Offered => Loc.F("“{0}에 두고 온 이웃들이 있어요. 저랑 같이 집에 가 주실래요?”", home),
            HearthStage.Gate => Loc.F("“우리 군사들이 곳간을 엽니다. {0}의 집들을 지키려면 우리 군량을 풀어야 해요.”", home),
            HearthStage.Home when h.Invited >= 0 => Loc.F("“{0}네도 떠났어요. 빈집과 먹을 게 있으면 데려올 수 있어요.”", neighbour),
            HearthStage.Home when h.Protected => Loc.T("“문을 두드리니 다들 집에 있었어요. 우리 같이 떡을 쪄 먹어요.”"),
            HearthStage.Home => Loc.T("“마을로 가는 길이 열렸어요. 남아 있는 사람들과 같이 먹을까요?”"),
            HearthStage.Lit when h.Returned > 0 => Loc.F("“{0}네가 돌아왔어요. 저기 불 켜진 창이 보여요?”", neighbour),
            HearthStage.Lit when h.Lost > 0 => Loc.F("“{0}네가 지낼 방과 끼니를 다 마련해 주진 못했어요.”", neighbour),
            HearthStage.Lit => Loc.T("“밥 짓는 연기가 나네요. 길을 잃어도 이 냄새를 따라오면 되겠어요.”"),
            _ => Loc.T("함께 돌아갈 수 없게 되었다. 이미 내어 준 군량은 돌려받지 못한다."),
        };
        Line(title, 177, 7, 243, 17, UiPalette.GoldHi, true);
        _hearthFigures = Line(text, 177, 27, 259, 34, UiPalette.Cream);
        _hearthStatus = Line("", 177, 62, 261, 16, UiPalette.Jade);
        card.AddChild(PanelChrome.CloseButton(w, "", Dismiss));
        switch (h.Stage)
        {
            case HearthStage.Offered:
                Action(HearthChoice.Depart, "VisitHearth", Loc.F("{0}까지 함께 진군", home), 177, 259);
                break;
            case HearthStage.Gate:
                Action(HearthChoice.Guard, "GuardHearth", Loc.T("민가 보호   군량 1일분"), 177, 149);
                Action(HearthChoice.Levy, "LevyHearth", Loc.T("징발 허용"), 330, 106);
                break;
            case HearthStage.Home:
                Action(HearthChoice.Cook, "CookHearth", Loc.T("떡 나누기   2시간   군량 1일분"), 177, 259);
                break;
            default:
                if (_hearthPage == HearthPage.Tonight)
                {
                    var wait = Widgets.Button(Loc.T("이튿날 장부 보기"), new Vector2(177, 82), new Vector2(149, 21), small: true, padding: 1);
                    wait.Name = "WaitHearthLedger";
                    wait.Pressed += () =>
                    {
                        if (_run == run && !CampaignOverlayOpen && card.Visible)
                            run.WaitForHearthLedger(h);
                    };
                    card.AddChild(wait);
                }
                if (_hearthPage == HearthPage.Opening && run.World.HearthOpening(h) is { } opening)
                {
                    string building = run.World.EstateList[opening.Estate].Names.Local();
                    var work = Widgets.Button(Loc.F("{0} 구직 지켜보기", building),
                        new Vector2(177, 82), new Vector2(149, 21), small: true, padding: 1);
                    work.Name = "WaitHearthWork";
                    work.TooltipText = Loc.F("{0}의 지원을 지켜봅니다. 준공 전에 형편이 나아지면 마음이 바뀔 수 있습니다.", neighbour);
                    work.Pressed += () =>
                    {
                        if (_run == run && !CampaignOverlayOpen && card.Visible)
                            run.WatchHearthWork(h, opening.Id);
                    };
                    card.AddChild(work);
                }
                if (_hearthPage is HearthPage.Tonight or HearthPage.Ledger or HearthPage.Opening or HearthPage.Working)
                {
                    var street = Widgets.Button(Loc.T("골목 둘러보기"), new Vector2(330, 82), new Vector2(106, 21), small: true, padding: 1);
                    street.Name = "EnterHearthStreet";
                    street.Pressed += () =>
                    {
                        if (_run == run && !CampaignOverlayOpen && card.Visible && run.ReadingAtHome(h))
                            EnterHubTown();
                    };
                    card.AddChild(street);
                    if (_hearthPage is HearthPage.Tonight or HearthPage.Opening)
                        break;
                }
                if (_hearthPage is HearthPage.Working or HearthPage.Ledger && run.World.AwaitingHearthPay(h))
                {
                    var payday = Widgets.Button(Loc.T("다음 품삯 살피기"), new Vector2(177, 82), new Vector2(149, 21), small: true, padding: 1);
                    payday.Name = "WaitHearthWage";
                    payday.TooltipText = Loc.T("길벗의 품삯이 모자라기 직전에 멈춥니다. 귀환 뒤 일주일까지만 살핍니다.");
                    payday.Pressed += () =>
                    {
                        if (_run == run && !CampaignOverlayOpen && card.Visible)
                            run.WatchPay(h, CampaignRun.PayWatch.Trouble);
                    };
                    card.AddChild(payday);
                    break;
                }
                var done = Widgets.Button(Loc.T("닫기"), new Vector2(177, 82), new Vector2(149, 21), small: true, padding: 1);
                done.Pressed += Dismiss;
                card.AddChild(done);
                break;
        }
        UiFx.PopIn(card);

        void Dismiss()
        {
            if (_hearthTab is null)
            {
                _hearthTab = Widgets.Button(Loc.T("귀향길"), new Vector2(MapFrame.End.X - 79, MapFrame.End.Y - 25),
                    new Vector2(74, 21), small: true, padding: 1);
                _hearthTab.Pressed += () => _hearthHidden = false;
                _hudView!.AddChild(_hearthTab);
            }
            _hearthHidden = true;
            _hearthCard?.Hide();
        }

        void Action(HearthChoice choice, string key, string caption, int x, int width)
        {
            var button = Widgets.Button(caption, new Vector2(x, 82), new Vector2(width, 21), small: true, padding: 1);
            button.Name = key;
            button.Pressed += () =>
            {
                if (_run == run && !CampaignOverlayOpen && card.Visible)
                    run.ChooseHearth(h, choice);
            };
            _hearthActions.Add(choice, button);
            card.AddChild(button);
        }

        Label Line(string value, int x, int y, int width, int size, Color color, bool large = false)
        {
            var label = Widgets.Text("", large ? TextStyle.Heading : TextStyle.Small,
                new Vector2(x, y), new Vector2(width, size), color);
            label.ClipText = true;
            if (size > 20)
                label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            label.Text = value;
            label.Size = new Vector2(width, size);
            card.AddChild(label);
            return label;
        }
    }
}
