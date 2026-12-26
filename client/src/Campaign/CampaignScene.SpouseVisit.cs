using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private VisitOffer? _shownWatch;
    private SpouseVisit? _watchTrip;
    private Button? _watchPause;
    private Button? _watchWait;
    private Button? _leaveDesk;
    private Button? _confirmLeave;
    private Label? _watchText;
    private bool _confirmingWatch;

    private static HearthPage? WatchPage(CampaignRun run, HearthJourney h)
    {
        if (run.World.SpouseVisitFor(h.Hero) is not { } v || v.Battle != h.Battle)
            return run.World.VisitOfferFor(h.Hero) is { } o && o.Battle == h.Battle ? HearthPage.WatchOffer : null;
        if (run.AtMissedCrossing(v))
            return HearthPage.WatchAshore;
        if (run.Hero is not { } hero || run.StationaryTownOf(hero) != v.To)
            return v.Broken && v.Stage == VisitStage.Outbound ? HearthPage.WatchReleased : null;
        if (v.Finished && run.World.Tick - v.Tick >= CampaignWorld.TicksPerDay)
            return null;
        return v.Stage switch
        {
            VisitStage.Outbound => HearthPage.WatchOutbound,
            VisitStage.Together => HearthPage.WatchTogether,
            VisitStage.Returning => HearthPage.WatchReturning,
            VisitStage.Stranded => HearthPage.WatchStranded,
            VisitStage.Home => HearthPage.WatchHome,
            _ => HearthPage.WatchMissed,
        };
    }

    private void BuildWatch(CampaignRun run, Action dismiss)
    {
        const int width = 484, height = 152;
        var card = Widgets.Panel("panel_title",
            new Vector2(MapFrame.GetCenter().X - width / 2f, MapFrame.End.Y - height - 4), new Vector2(width, height));
        _hearthCard = card;
        card.Name = _hearthPage.ToString();
        card.MouseFilter = Control.MouseFilterEnum.Stop;
        _hudView!.AddChild(card);
        _watchWait = _watchPause = _leaveDesk = _confirmLeave = null;
        _confirmingWatch = false;
        _watchTrip = null;
        _shownWatch = null;
        var art = new VisitMiniature
        {
            Position = new Vector2(10, 10),
            Scene = _hearthPage switch
            {
                HearthPage.WatchOffer => VisitScene.Bundles,
                HearthPage.WatchTogether => VisitScene.Reunion,
                HearthPage.WatchOutbound or HearthPage.WatchReturning => VisitScene.Ferry,
                _ => VisitScene.Empty,
            }
        };
        card.AddChild(art);
        _watchText = Line(177, 7, 273, 20, UiPalette.GoldHi, true);
        _hearthFigures = Line(177, 29, 298, 55, UiPalette.Cream);
        _hearthFigures.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _hearthStatus = Line(177, 87, 297, 19, UiPalette.Jade);
        card.AddChild(PanelChrome.CloseButton(width, "", dismiss));
        if (_hearthPage == HearthPage.WatchOffer)
        {
            var offer = run.World.VisitOfferFor(run.HeroId)!.Value;
            Choose("WatchCarer", offer.Carer, 10);
            Choose("WatchGuest", offer.Guest, 168);
            Add("WatchTrust", Loc.T("둘에게 맡긴다"), 326, 148, () => Accept(-1))
                .TooltipText = Loc.T("관아에 남는 벗은 이번 휴가를 양보한다. 나는 바로 떠날 수 있다.");
        }
        else if (_hearthPage is HearthPage.WatchHome or HearthPage.WatchMissed or HearthPage.WatchReleased or HearthPage.WatchAshore)
        {
            if (_hearthPage == HearthPage.WatchAshore)
                Street();
            Add("WatchLedger", Loc.T("연대기"), 177, 145, () => { run.Time.Pause(); ToggleChronicle(); });
            Add("WatchClose", Loc.T("닫기"), 328, 146, dismiss);
        }
        else
        {
            _hearthFill = new ColorRect { Position = new Vector2(10, 105), Size = new Vector2(0, 2), Color = UiPalette.GoldHi };
            card.AddChild(_hearthFill);
            if (_hearthPage == HearthPage.WatchTogether)
            {
                Street();
            }
            else
            {
                var caption = Line(10, 114, 156, 23, UiPalette.GoldHi);
                caption.HorizontalAlignment = HorizontalAlignment.Center;
                caption.Text = run.World.SpouseVisitFor(run.HeroId) is { Round: 2 }
                    ? Loc.T("두 번째 배") : Loc.T("첫 번째 배");
            }
            _watchWait = Add("WatchWait", _hearthPage == HearthPage.WatchTogether
                ? Loc.T("배웅까지 기다리기") : Loc.T("계속 기다리기"), 177, 145, () =>
            {
                _confirmingWatch = false;
                run.Time.Resume();
            });
            _watchPause = Add("WatchPause", Loc.T("시간 멈추기"), 177, 145, () => run.Time.Pause());
            if (_hearthPage == HearthPage.WatchOutbound && run.World.SpouseVisitFor(run.HeroId) is { } trip && trip.Cover == run.HeroId)
            {
                _leaveDesk = Add("WatchMarch", Loc.T("부대와 떠나기"), 328, 146, () =>
                {
                    run.Time.Pause();
                    _confirmingWatch = true;
                });
                _confirmLeave = Add("WatchConfirmMarch", Loc.T("당번을 넘기고 출정"), 328, 146, () =>
                {
                    if (_watchTrip is { } v && _confirmingWatch)
                        run.LeaveWatch(v);
                    _confirmingWatch = false;
                });
            }
            else if (_hearthPage == HearthPage.WatchTogether)
                Add("WatchRelations", Loc.T("인물 관계도"), 328, 146, () =>
                {
                    if (_watchTrip is not { } pair || run.World.SpouseVisitFor(run.HeroId) != pair) return;
                    run.Time.Pause();
                    _peoplePanel?.OpenRelations(run, pair.Host);
                });
            else
                Add("WatchFold", Loc.T("접어 두기"), 328, 146, dismiss);
        }
        UiFx.PopIn(card);

        void Street() => Add("WatchStreet", Loc.T("골목에서 만나기"), 10, 156, () =>
        {
            if (_watchTrip is not { } v || run.World.SpouseVisitFor(run.HeroId) != v
                || run.World.HearthFor(run.HeroId) is not { } h || WatchPage(run, h) != _hearthPage)
                return;
            run.Time.Pause();
            EnterHubTown();
        });

        void Choose(string key, int host, int x)
        {
            Add(key, Loc.F("{0} 대신", run.PersonName(host)), x, 152, () => Accept(host))
                .TooltipText = Loc.T("첫 손님이 돌아설 때까지 관아를 지키면 두 번째 집에도 기회가 온다.");
        }

        void Accept(int host)
        {
            if (_shownWatch is { } offer) run.OfferWatch(offer, host);
        }

        Label Line(int x, int y, int span, int high, Color color, bool heading = false)
        {
            var label = Widgets.Text("", heading ? TextStyle.Heading : TextStyle.Small, new Vector2(x, y),
                new Vector2(span, high), color);
            label.ClipText = true;
            card.AddChild(label);
            return label;
        }

        Button Add(string key, string text, int x, int span, Action action)
        {
            var button = Widgets.Button(text, new Vector2(x, 114), new Vector2(span, 26), small: true, padding: 1);
            button.Name = key;
            button.Pressed += () =>
            {
                if (_run == run && card == _hearthCard && card.Visible && button.Visible && !button.Disabled && !CampaignOverlayOpen)
                    action();
            };
            card.AddChild(button);
            return button;
        }
    }

    private void RefreshWatch(CampaignRun run)
    {
        var world = run.World;
        string NameOf(int person) => run.PersonName(person);
        void Text(string heading, string body, string status)
        {
            _watchText!.Text = heading;
            _hearthFigures!.Text = body;
            _hearthStatus!.Text = status;
        }
        if (_hearthPage == HearthPage.WatchOffer)
        {
            if (world.VisitOfferFor(run.HeroId) is not { } o) return;
            _shownWatch = o;
            string first = NameOf(o.Preferred);
            string other = NameOf(o.Preferred == o.Carer ? o.Guest : o.Carer);
            string preferredSpouse = NameOf(o.Preferred == o.Carer ? o.CarerSpouse : o.GuestSpouse);
            Text(Loc.T("두 집의 당번"),
                Loc.F("“{0} 님, {1} 님을 만나고 오세요. 제가 남을게요.”\n첫 배웅까지 내가 관아를 지키면 두 집 모두 만날 수 있다.", first, preferredSpouse),
                Loc.F("{0}의 양보    아침 6시에는 {1} 먼저", other, first));
            return;
        }
        if (world.SpouseVisitFor(run.HeroId) is not { } v) return;
        _watchTrip = v;
        string host = NameOf(v.Host), visitor = NameOf(v.Visitor), friend = NameOf(v.Friend);
        string town = run.RegionName(v.To), home = run.RegionName(v.From);
        if (_hearthPage == HearthPage.WatchAshore)
        {
            Text(Loc.T("배를 못 탄 사람"),
                Loc.F("{0} 돌아왔다. {1} 대신 당번을 서는 바람에 {2} 떠나지 못했다.",
                    PeopleText.Subject(visitor), PeopleText.Subject(friend), PeopleText.Topic(NameOf(v.OtherVisitor))),
                Loc.F("{0} 성문 곁에서 둘을 만날 수 있다.", home));
            return;
        }
        if (_hearthPage == HearthPage.WatchReleased)
        {
            Text(Loc.F("{0} 떠나는 길", PeopleText.Object(town)), Loc.F("{0}에게 당번을 넘겼다. 그 집의 휴가도 함께 미뤄졌다.", friend),
                Loc.F("{0} 방면으로 행군 중", home));
            return;
        }
        if (_watchWait != null)
        {
            _watchWait.Visible = !run.Time.Running;
            _watchPause!.Visible = run.Time.Running;
            _hearthFill!.Size = new Vector2(Mathf.Round(156f * Math.Clamp((world.Tick - v.Tick) / (float)Math.Max(1, v.Due - v.Tick), 0, 1)), 2);
        }
        if (_leaveDesk != null)
        {
            bool canLeave = run.MayLeaveWatch(v);
            _confirmingWatch &= canLeave && !run.Time.Running;
            _leaveDesk.Visible = !_confirmingWatch;
            _leaveDesk.Disabled = !canLeave;
            _confirmLeave!.Visible = _confirmingWatch;
            if (_confirmingWatch)
            {
                Text(Loc.F("{0} 방면으로 출정", home), Loc.F("지금 떠나면 {0}의 집은 휴가를 포기해야 한다. 기다리기를 누르면 남는다.", friend),
                    Loc.T("첫 배웅 전에 떠나면 약속이 깨진다."));
                return;
            }
        }
        int mins = Math.Max(0, (v.Due - world.Tick) * 60 / CampaignWorld.TicksPerHour);
        string span = Loc.F("{0}시간 {1}분", mins / 60, mins % 60);
        string watch = v.Cover == run.HeroId ? Loc.T("내가 당번") : Loc.F("당번 {0}", NameOf(v.Cover));
        switch (v.Stage)
        {
            case VisitStage.Outbound:
                Text(Loc.F("{0}에서 {1}까지", home, town),
                    v.Round == 2 ? Loc.F("이번에는 {0}의 차례다. {1}도 길을 나섰다.", host, visitor)
                        : v.Cover == run.HeroId ? Loc.F("{1} {0}에게 가는 길이다. 배웅할 때까지 관아를 지키자.", host, PeopleText.Topic(visitor))
                        : Loc.F("{0} 대신 {1} 당번을 섰다. {2} 집을 나섰다.", host, PeopleText.Subject(friend), PeopleText.Subject(visitor)),
                    Loc.F("도착까지 {0}    {1}", span, watch));
                break;
            case VisitStage.Together:
                Text(v.Round == 2 ? Loc.T("돌아온 차례") : Loc.T("여덟 시간의 휴가"),
                    Loc.F("{0}    {1}\n성문 곁에서 두 사람에게 말을 걸 수 있다.", host, visitor),
                    Loc.F("배웅까지 {0}    {1}", span, watch));
                break;
            case VisitStage.Returning:
                Text(Loc.F("{0}의 귀갓길", visitor),
                    !v.Met ? Loc.T("사정이 바뀌어 만나지 못하고 돌아선다.")
                        : v.Round == 2 ? Loc.T("두 집 모두 배웅을 마쳤다. 이제 마지막 손님이 돌아갈 차례다.")
                        : v.Cover == run.HeroId ? Loc.F("{0}의 귀가를 기다려 {1}의 집도 길을 나설 수 있다.", visitor, friend)
                        : Loc.F("{0} 관아에 남았다. 이번 휴가에는 한 집만 만났다.", PeopleText.Topic(friend)),
                    Loc.F("{0}까지 {1}", home, span));
                break;
            case VisitStage.Stranded:
                Text(Loc.T("떠나지 못한 손님"), Loc.F("{0} 돌아갈 수 없다. 이곳에 머물며 이레 동안 길을 다시 살핀다.", PeopleText.Subject(visitor)),
                    Loc.F("다시 살피기까지 {0}", span));
                break;
            case VisitStage.Home:
                Text(v.Round == 2 ? Loc.T("두 집에 켜진 등불") : Loc.T("한 집의 배웅"),
                    v.Round == 2 ? Loc.F("먼저 쉬었던 {0} 당번을 이어받았다. {1}의 집도 함께 시간을 보냈다.", PeopleText.Subject(friend), host)
                    : Loc.F("{0} 무사히 돌아갔다. {1}의 집은 이번에 만나지 못했다.", PeopleText.Subject(visitor), friend), home);
                break;
            default:
                Text(Loc.T("엇갈린 걸음"), Loc.T("당번이나 길 사정이 바뀌었다. 이번 방문은 여기서 끝난다."), town);
                break;
        }
    }
}
