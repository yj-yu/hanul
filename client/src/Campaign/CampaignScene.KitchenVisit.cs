using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private Panel? _visitCard;
    private Button? _visitReminder;
    private Label? _visitProgress;
    private ColorRect? _visitFill;
    private KitchenVisit? _shownVisit;
    private bool _visitDismissed;
    private ulong _visitReceiptUntil;

    private void PresentKitchenVisit(CampaignRun run, IReadOnlyList<CampaignEvent> fresh)
    {
        if (!run.HeroMode || _hudView is null)
            return;
        KitchenVisit? visit = run.World.KitchenVisitFor(run.HeroId);
        // Pausing on the road or loading a save must not lose a still-valid invitation.
        if (visit is { Stage: KitchenVisitStage.Word } word && (run.Time.Running
            || _witnessLetter is { Visible: true } || run.PendingArmyManeuver(word.Army) is not null
            || !run.World.OffersKitchenShelter(word)))
            visit = null;
        CampaignEvent? receipt = fresh.LastOrDefault(e => e.CharacterA == run.HeroId &&
            e.Kind is CampaignEventKind.KitchenWatchFinished or CampaignEventKind.KitchenVisitMissed);
        if (visit != _shownVisit || receipt is not null)
        {
            _visitCard?.QueueFree();
            _visitCard = null;
            _visitProgress = null;
            _visitReminder = null;
            _visitFill = null;
            _shownVisit = visit;
            _visitDismissed = false;
            int id = visit is { Stage: KitchenVisitStage.Word } hall ? hall.Witness : visit?.Visitor ?? receipt?.CharacterB ?? -1;
            if (run.World.CharacterById(id) is { } helper)
                BuildVisitCard(run, helper, visit, receipt);
        }
        if (_visitCard is null)
            return;
        if (visit is null && Time.GetTicksMsec() > _visitReceiptUntil)
        {
            _visitCard.QueueFree();
            _visitCard = null;
            return;
        }
        _visitCard.Visible = !_visitDismissed && !CampaignOverlayOpen && StopMapVisible && run.AwaitingBattle is null
            && _witnessLetter is not { Visible: true };
        if (!_visitCard.Visible || visit is not { } current || _visitReminder is null)
            return;
        string action = run.WatchingVisit(current) ? Loc.T("알림 취소") : current.Stage switch
        {
            KitchenVisitStage.Riding => Loc.T("도착하면 멈춤"),
            KitchenVisitStage.Waiting => Loc.T("만나면 멈춤"),
            _ => Loc.T("간병 후 멈춤"),
        };
        if (_visitReminder.Text != action)
            _visitReminder.Text = action;
        if (_visitFill is null || _visitProgress is null)
            return;
        bool riding = current.Stage == KitchenVisitStage.Riding;
        int end = riding ? run.World.CharacterById(current.Visitor)!.ArriveTick : current.Until;
        int duration = riding ? Math.Max(1, end - current.Started) : CampaignWorld.TicksPerHour;
        int left = Math.Clamp(end - run.World.Tick + 1, 0, duration);
        int minutes = (left * 60 + CampaignWorld.TicksPerHour - 1) / CampaignWorld.TicksPerHour;
        _visitFill.Size = new Vector2(Mathf.Round(157f * (duration - left) / duration), 3);
        string remaining = minutes > 60 ? Loc.F("{0}시간 {1}분 남음", minutes / 60, minutes % 60)
            : Loc.F("{0}분 남음", minutes);
        if (_visitProgress.Text != remaining)
            _visitProgress.Text = remaining;
    }

    private void BuildVisitCard(CampaignRun run, Character helper, KitchenVisit? visit, CampaignEvent? receipt)
    {
        bool finished = receipt?.Kind == CampaignEventKind.KitchenWatchFinished;
        int from = visit?.From ?? receipt!.Value;
        int to = visit?.Stage == KitchenVisitStage.Word ? from : visit?.To ?? receipt!.Region;
        int count = visit?.Wounded ?? receipt!.People;
        string origin = run.RegionName(from), destination = run.RegionName(to);
        bool family = run.World.SoulOf(helper.Id)?.Memories.Any(m => m.Kind == MemoryKind.KitchenRecipient
            && m.Other == run.HeroId && m.Region == from) == true;
        string heading = visit?.Stage switch
        {
            KitchenVisitStage.Word => Loc.T("관아의 초대"),
            KitchenVisitStage.Riding => Loc.T("한 그릇의 답례"),
            KitchenVisitStage.Waiting => Loc.T("성문 앞 마중"),
            KitchenVisitStage.Nursing => Loc.T("한 시간의 간병"),
            _ => finished ? Loc.T("간병을 마치며") : Loc.T("엇갈린 발걸음"),
        };
        string story = visit?.Stage switch
        {
            KitchenVisitStage.Word => Loc.F("“{0} 관아를 열어 두겠습니다. 회군하시면 한 시간 곁을 지키지요.”", origin),
            KitchenVisitStage.Riding => Loc.F("“{0}에서 제 몫까지 챙겨 주셨죠. {1}에서 기다릴게요.”", origin, destination),
            KitchenVisitStage.Waiting when from == to => Loc.F("“{0} 관아에 자리를 폈어요. 다친 분들과 함께 오세요.”", origin),
            KitchenVisitStage.Waiting when family => Loc.F("“먼저 {0}에 닿았어요. 다친 분들은 제가 돌볼게요.”", destination),
            KitchenVisitStage.Waiting => Loc.F("“{0}에서 밥을 나누셨다지요? {1} 성문에서 기다릴게요.”", origin, destination),
            KitchenVisitStage.Nursing => Loc.F("“중상병 {0}명은 제가 돌볼게요. 지금 출발하면 간병을 마칠 수 없어요.”", count),
            _ when finished && from == to => Loc.T("“이제 다들 잠들었어요. 마루에 자리가 남으니 장수님도 좀 쉬세요.”"),
            _ when finished => Loc.F("“{0}에서 나눠 주신 밥 한 끼가 여기까지 왔네요. 이제 조금 쉬세요.”", origin),
            _ => Loc.F("{0}에서 부상병 곁을 지키지 못했습니다. 간병으로 줄어든 피로는 없습니다.", destination),
        };
        const int width = 352;
        const int height = 91;
        var card = Widgets.Panel("panel_title", new Vector2(MapFrame.GetCenter().X - width / 2f, MapFrame.End.Y - height - 4),
            new Vector2(width, height));
        card.Name = visit?.Stage switch
        {
            KitchenVisitStage.Word => "HallInvitation",
            KitchenVisitStage.Riding => "KitchenRider",
            KitchenVisitStage.Waiting => "KitchenGate",
            KitchenVisitStage.Nursing => "KitchenWatch",
            _ => "KitchenReport",
        };
        _visitCard = card;
        _hudView!.AddChild(card);
        card.MouseFilter = Control.MouseFilterEnum.Stop;
        var face = FaceArt.ForHud(PortraitArt.ForCharacter(run.World, helper, run.HeroId, 48));
        card.AddChild(Widgets.Portrait(face, 48, UiPalette.Jade, new Vector2(9, 9), maxHeight: 48));
        var title = Widgets.Text($"{heading}    {run.PersonName(helper.Id)}", TextStyle.Heading,
            new Vector2(67, 7), new Vector2(252, 16), UiPalette.GoldHi);
        title.ClipText = true;
        title.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        card.AddChild(title);
        var line = Widgets.Text(story, TextStyle.Small, new Vector2(67, 25), new Vector2(274, 28), UiPalette.Cream);
        line.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        line.ClipText = true;
        line.MouseFilter = Control.MouseFilterEnum.Pass;
        line.TooltipText = story;
        card.AddChild(line);
        card.AddChild(PanelChrome.CloseButton(width, "", () =>
        {
            if (visit is { } live && run.WatchingVisit(live))
                run.ToggleVisitReminder(live);
            _visitDismissed = true;
            card.Hide();
        }));
        Button person = Widgets.Button(Loc.T("인물 관계"), new Vector2(8, 62), new Vector2(55, 19), small: true, padding: 1);
        person.Pressed += () =>
        {
            if (_run == run && !CampaignOverlayOpen)
                _peoplePanel?.OpenRelations(run, helper.Id);
        };
        card.AddChild(person);

        if (visit is { } current)
        {
            Button map = Widgets.Button(destination, new Vector2(72, 62), new Vector2(86, 19), small: true, padding: 1);
            map.Pressed += () => LookAtRegion(to);
            card.AddChild(map);
            if (current.Stage == KitchenVisitStage.Word)
            {
                Button back = Widgets.Button(Loc.F("회군  {0}", origin), new Vector2(199, 62), new Vector2(144, 19), small: true, padding: 1);
                back.Name = "RecallToHall";
                back.TooltipText = Loc.F("회군하면 {0} 방면의 행군을 멈춥니다.", run.RegionName(current.To));
                back.Pressed += () =>
                {
                    if (_run == run && !CampaignOverlayOpen)
                        run.ReturnToHall(current);
                };
                card.AddChild(back);
                UiFx.PopIn(card);
                return;
            }
            _visitReminder = Widgets.Button("", new Vector2(249, 62), new Vector2(94, 19), small: true, padding: 1);
            _visitReminder.Name = "VisitReminder";
            _visitReminder.Pressed += () =>
            {
                if (_run == run && !CampaignOverlayOpen)
                    run.ToggleVisitReminder(current);
            };
            card.AddChild(_visitReminder);
            if (current.Stage != KitchenVisitStage.Waiting)
            {
                card.AddChild(new ColorRect { Position = new Vector2(73, 57), Size = new Vector2(157, 3), Color = UiPalette.Line });
                _visitFill = new ColorRect { Position = new Vector2(73, 57), Color = UiPalette.Jade };
                card.AddChild(_visitFill);
                _visitProgress = Widgets.Text("", TextStyle.Small, new Vector2(166, 65), new Vector2(79, 14), UiPalette.Jade);
                card.AddChild(_visitProgress);
            }
        }
        else
        {
            _visitReceiptUntil = Time.GetTicksMsec() + 12000;
            string effect = !finished ? Loc.T("Z 연대기") : receipt!.Amount == 0
                ? Loc.F("중상병 {0}명    간병 완료", count)
                : Loc.F("중상병 {0}명    간병으로 피로 −{1}", count, receipt.Amount);
            card.AddChild(Widgets.Text($"{destination}    {effect}", TextStyle.Small,
                new Vector2(72, 65), new Vector2(269, 14), UiPalette.Jade));
        }
        UiFx.PopIn(card);
    }
}
