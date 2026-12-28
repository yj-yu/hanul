using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private Testimony? _heard;
    private Panel? _hearing;
    private Button? _hearingTab, _reliefServe, _reliefFood, _reliefLeave, _reliefTime, _reliefMarch;
    private Button? _reliefStreet, _reliefWitness;
    private Label? _reliefCount, _reliefReport;
    private CampaignRun.Sighting? _band;
    private int _reportTick = -1;
    private bool _foldedHearing, _confirmReliefMarch;

    private bool PresentTestimony(CampaignRun run)
    {
        if (_hudView is null || !run.HeroMode || run.World.TestimonyFor(run.HeroId) is not { } t
            || t.Stage == TestimonyStage.Closed || !run.AtHearing(t))
        {
            _confirmReliefMarch = false;
            _hearing?.Hide();
            _hearingTab?.Hide();
            return false;
        }
        if (_heard != t || _hearing == null)
        {
            _hearing?.QueueFree();
            _heard = t;
            _foldedHearing = _confirmReliefMarch = false;
            BuildTestimony(run, t);
        }
        bool visible = !CampaignOverlayOpen && StopMapVisible && run.AwaitingBattle is null
            && _witnessLetter is not { Visible: true } && _shownVisit is null;
        _hearingTab!.Visible = visible && _foldedHearing;
        _hearing!.Visible = visible && !_foldedHearing;
        if (!_hearing.Visible)
        {
            _confirmReliefMarch = false;
            return true;
        }
        _reliefStreet!.Disabled = !run.CanMeetWitnesses(t);
        if (_reportTick != run.World.Tick)
        {
            _reportTick = run.World.Tick;
            var sighted = run.NearbyOutlaws(t);
            if (_band != sighted) _confirmReliefMarch = false;
            _band = sighted;
        }
        _reliefReport!.Text = _band is { } patrol
            ? Loc.F("{0}에 도적 {1}명    행군 약 {2}시간", run.RegionName(patrol.Region), patrol.Men, patrol.Hours) : "";

        if (_reliefServe is not null)
        {
            _reliefServe.Disabled = !run.MayAnswer(t, TestimonyChoice.Serve);
            _reliefFood!.Disabled = !run.MayAnswer(t, TestimonyChoice.Supply);
            _reliefLeave!.Disabled = !run.MayAnswer(t, TestimonyChoice.Leave);
        }
        if (_reliefTime is not null)
            _reliefTime.Text = _confirmReliefMarch ? Loc.T("취소") : run.Time.Running ? Loc.T("시간 멈추기")
                : t.Stage == TestimonyStage.Serving ? Loc.T("교대까지 기다리기") : Loc.T("점호까지 기다리기");
        if (_reliefMarch is not null)
        {
            _reliefMarch.Visible = _band.HasValue;
            _reliefWitness!.Visible = !_band.HasValue;
            if (_band is { } band)
                _reliefMarch.Text = !_confirmReliefMarch ? Loc.F("{0} 출정", run.RegionName(band.Region))
                    : t.Stage == TestimonyStage.Serving ? Loc.T("간병을 넘기고 출정") : Loc.T("지금 출정 확정");
        }
        int strength = run.Hero is { Army: >= 0 } h ? run.World.ArmyById(h.Army)?.Strength ?? 0 : 0;
        _reliefCount!.Text = t.Stage switch
        {
            TestimonyStage.Mustered => Loc.F("간병으로 빠진 장정 {0}명    현재 내 부대 {1}명", t.Diverted, strength),
            TestimonyStage.Heard => Loc.F("자정까지 일손이 모자라면 장정 {0}명이 하루 동안 보충에서 빠진다.", t.Hands),
            _ when _confirmReliefMarch => Loc.T("다른 부대가 먼저 도착하면 도적을 만나지 못할 수 있다."),
            _ => Loc.F("점호 전    간병에 필요한 장정 {0}명    내 부대 {1}명", t.Hands, strength),
        };
        if (_reliefCount != null && t.Stage == TestimonyStage.Serving)
        {
            int minutes = ((t.Due - run.World.Tick) * 60 + CampaignWorld.TicksPerHour - 1) / CampaignWorld.TicksPerHour;
            _reliefCount.Text = _confirmReliefMarch ? Loc.F("지금 떠나면 장정 {0}명이 간병에 남는다.", t.Hands)
                : Loc.F("교대까지 {0}시간 {1:00}분    자리를 비우면 장정 {2}명이 대신한다.", minutes / 60, minutes % 60, t.Hands);
        }
        return true;
    }

    private void BuildTestimony(CampaignRun run, Testimony t)
    {
        const int width = 486, height = 166;
        var card = Widgets.Panel("panel_title",
            new Vector2(MapFrame.GetCenter().X - width / 2f, MapFrame.End.Y - height - 4), new Vector2(width, height));
        _hearing = card;
        _reportTick = -1;
        _reliefTime = _reliefServe = _reliefFood = _reliefLeave = _reliefMarch = null;
        card.Name = "Testimony" + t.Stage;
        card.MouseFilter = Control.MouseFilterEnum.Stop;
        _hudView!.AddChild(card);
        if (_hearingTab is null)
        {
            _hearingTab = Widgets.Button(Loc.T("다섯 자리"), new Vector2(MapFrame.End.X - 90, MapFrame.End.Y - 28),
                new Vector2(86, 25), small: true);
            _hearingTab.Pressed += () => _foldedHearing = false;
            _hudView.AddChild(_hearingTab);
        }
        card.AddChild(PanelChrome.CloseButton(width, "", () => _foldedHearing = true));
        card.AddChild(new TestimonyMiniature { Position = new Vector2(10, 10), Report = t });

        string witness = run.PersonName(t.Witness), listener = run.PersonName(t.Listener);
        var facts = t.Meal switch
        {
            FieldKitchenChoice.Tend => Loc.F("“약속은 어겼지만 다친 {0}명에게 죽을 쑤셨죠.”", t.Portions),
            FieldKitchenChoice.Share => Loc.F("“약속은 어겼지만 장터에 {0}인분을 나눴죠.”", t.Portions),
            _ => Loc.T("“생환 약속을 어기셨죠. 밥 얘기는 못 하겠어요.”"),
        };
        string heading = t.Stage switch
        {
            TestimonyStage.Heard => Loc.F("{0}의 증언", witness),
            TestimonyStage.Serving => Loc.T("부상병 곁에서"),
            TestimonyStage.Kept => Loc.T("교대를 알리는 종"),
            TestimonyStage.Supplied => Loc.T("군량으로 구한 일손"),
            TestimonyStage.Broken => Loc.T("도중에 비운 자리"),
            TestimonyStage.Local => Loc.F("{0}에게 맡긴 밤", listener),
            _ => Loc.F("{0}의 자정 점호", run.RegionName(t.Town)),
        };
        Line(heading, 177, 7, 276, 23, UiPalette.GoldHi, true);
        Line(t.Stage switch
        {
            TestimonyStage.Heard => facts + "\n" + Loc.F("{0} 사비 {1}냥을 내서 다섯 자리 중 {1}자리를 채웠다.", PeopleText.Subject(listener), t.Silver),
            TestimonyStage.Serving => Loc.F("“제가 등불을 들게요. 세 시간만 같이 있어 주세요.”\n{0} 젖은 수건을 건넨다.", PeopleText.Subject(listener)),
            TestimonyStage.Kept => Loc.T("마지막 환자가 잠들었다. 장정들은 모두 점호에 나간다. 군령장의 깨진 인장은 그대로다."),
            TestimonyStage.Supplied => Loc.F("군량 {0}인분을 장터에 보내 일손을 구했다. 주둔 중인 부대는 자정에 마을 곳간에서 다시 보급받는다.", t.Grain),
            TestimonyStage.Local => Loc.F("{0} 남은 자리를 채운다. 내일 보충병으로 올 장정 중 일부가 하루 동안 간병을 맡는다.", PeopleText.Subject(listener)),
            TestimonyStage.Broken => Loc.T("돌아왔을 때는 이미 다른 사람들이 간병을 맡았다. 오늘은 교대를 되돌릴 수 없다."),
            _ when t.Diverted > 0 => Loc.F("오늘은 장정 {0}명이 병상 곁에 남았다. 내일 자정에 다시 병력을 뽑을 수 있다.", t.Diverted),
            _ when t.Hands > 0 => Loc.T("점호에 나온 장정이 없어 빈자리를 채우지 못했다."),
            _ => Loc.T("다섯 자리가 모두 찼다. 오늘 간병 때문에 점호를 빠진 장정은 없다."),
        }, 177, 32, 298, 52, UiPalette.Cream, wrap: true);

        _reliefReport = Line("", 177, 85, 298, 19, UiPalette.GoldHi);
        _reliefCount = Line("", 11, 107, 464, 19, UiPalette.Jade);
        _reliefStreet = Add("TestimonyStreet", Loc.T("골목에서 만나기"), 10, 116, () =>
        {
            if (!run.CanMeetWitnesses(t)) return;
            run.Time.Pause();
            EnterHubTown();
        });
        if (t.Stage == TestimonyStage.Heard)
        {
            _reliefServe = Add("TestimonyServe", Loc.T("직접 간병   3시간"), 130, 114, () => run.Answer(t, TestimonyChoice.Serve));
            _reliefServe.TooltipText = Loc.T("출정하지 않고 세 시간을 지키면 장정 전원이 점호에 나간다.");
            _reliefFood = Add("TestimonySupply", Loc.T("군량 하루 내기"), 248, 114, () => run.Answer(t, TestimonyChoice.Supply));
            _reliefFood.TooltipText = Loc.T("군량 하루치를 장터에 주고 남은 일손을 모두 구한다.");
            _reliefLeave = Add("TestimonyLeave", Loc.T("마을에 맡기기"), 366, 110, () => run.Answer(t, TestimonyChoice.Leave));
            _reliefLeave.TooltipText = Loc.T("아무 조치 없이 자정을 넘겨도 마을에서 장정을 부른다.");
        }
        else
        {
            if (t.Stage == TestimonyStage.Mustered)
                Add("TestimonyLedger", Loc.T("연대기"), 130, 167, () => { run.Time.Pause(); ToggleChronicle(); });
            else
                _reliefTime = Add("TestimonyTime", "", 130, 167, () =>
                {
                    if (_confirmReliefMarch) _confirmReliefMarch = false;
                    else if (run.Time.Running) run.Time.Pause();
                    else run.Time.Resume();
                });
            _reliefMarch = Add("TestimonyMarch", "", 301, 175, () =>
            {
                run.Time.Pause();
                if (_band is not { } target) return;
                if (_confirmReliefMarch) run.RideFromWard(t, target);
                _confirmReliefMarch = !_confirmReliefMarch;
            });
            _reliefMarch.TooltipText = Loc.T("다른 부대가 먼저 도착하면 도적을 만나지 못할 수 있다.");
            _reliefWitness = Add("TestimonyWitness", Loc.T("인물 관계도"), 301, 175, () =>
            {
                run.Time.Pause();
                _peoplePanel?.OpenRelations(run, t.Witness);
            });
        }
        UiFx.PopIn(card);

        Label Line(string words, int x, int y, int w, int h, Color colour, bool title = false, bool wrap = false)
        {
            var label = Widgets.Text("", title ? TextStyle.Heading : TextStyle.Small, new Vector2(x, y),
                new Vector2(w, h), colour);
            // Size the wrapped label before the first line can set a larger minimum.
            label.ClipText = true;
            if (wrap) label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            label.Text = words;
            card.AddChild(label);
            return label;
        }
        Button Add(string name, string words, int x, int w, Action act)
        {
            var b = Widgets.Button(words, new Vector2(x, 130), new Vector2(w, 26), small: true, padding: 1);
            b.Name = name;
            b.Pressed += () =>
            {
                if (_run == run && card == _hearing && card.Visible && !b.Disabled && !CampaignOverlayOpen
                    && run.World.TestimonyFor(run.HeroId) == t && run.AtHearing(t)) act();
            };
            card.AddChild(b);
            return b;
        }
    }
}
