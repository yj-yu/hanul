using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private Panel? _passCard;
    private Label? _passTime;
    private Button? _turnBack;
    private PassCommand? _passSeen;
    private bool _passHidden;
    private ulong _passResultUntil;
    private int _passTimeTick = -1;

    private void PresentPassOrder(CampaignRun run)
    {
        if (!run.HeroMode || _hudView is null || _witnessLetter is { Visible: true }
            || run.World.FieldKitchenFor(run.HeroId) is not null)
        {
            _passCard?.Hide();
            return;
        }
        var latest = run.World.LastPassCommand(run.HeroId);
        if (_passSeen != latest)
        {
            var before = _passSeen;
            _passSeen = latest;
            _passHidden = false;
            _passCard?.QueueFree();
            _passCard = null;
            _passTimeTick = -1;
            if (latest is { } p && (p.Active || before?.Battle == p.Battle))
                BuildPassCard(run, p, before);
        }
        if (_passCard is null || latest is not { } order)
            return;
        _passCard.Visible = !_passHidden && !CampaignOverlayOpen && StopMapVisible && run.AwaitingBattle is null
            && (order.Active || Time.GetTicksMsec() < _passResultUntil);
        if (!_passCard.Visible || _turnBack is null || _passTime is null || _passTimeTick == run.World.Tick)
            return;
        _passTimeTick = run.World.Tick;
        int? lead = run.PassTurnLead(order);
        _turnBack.Visible = lead.HasValue;
        if (lead is int diff)
        {
            int minutes = Math.Abs(diff) * 60 / CampaignWorld.TicksPerHour;
            _passTime.Text = diff == 0 ? Loc.T("거의 동시에 도착")
                : minutes == 0 ? diff > 0 ? Loc.T("간발의 차로 먼저 도착") : Loc.T("한발 늦게 도착")
                : diff > 0 ? Loc.F("지금 돌리면 {0}분 앞섭니다", minutes)
                : Loc.F("지금 돌려도 {0}분 늦습니다", minutes);
            _passTime.Modulate = diff < 0 ? UiPalette.Vermilion : UiPalette.Jade;
        }
        else
        {
            var ours = run.World.ArmyById(order.Loser);
            _passTime.Text = ours is { IsAlive: true } && (ours.Node == order.Region || ours.EdgeTo == order.Region)
                ? Loc.T("성문으로 향한 우리 부대") : Loc.T("적군이 성문으로 향합니다");
        }
    }

    private void BuildPassCard(CampaignRun run, PassCommand p, PassCommand? before)
    {
        if (run.World.CharacterById(p.General) is not { } officer)
            return;
        string place = run.RegionName(p.Target);
        string heading = p.Finish switch
        {
            PassFinish.Secured => Loc.F("{0} 함락", place),
            PassFinish.Recalled => Loc.T("작전 중단"),
            PassFinish.Lost => Loc.T("적장 패퇴"),
            PassFinish.Arrived => Loc.F("{0} 도착", place),
            PassFinish.Clash => p.AtGate ? Loc.T("민병대 출전") : Loc.T("접전"),
            _ when p.Order == PassOrder.Hold => Loc.F("{0} 성문으로", place),
            _ when p.Order == PassOrder.Pursue => Loc.F("{0} 추격", place),
            _ => Loc.T("적장 살피기"),
        };
        string story = p.Finish switch
        {
            PassFinish.Secured => Loc.F("민병이 지키던 {0}의 깃발이 바뀌었습니다.", place),
            PassFinish.Recalled => Loc.T("적장이 처음 내린 명령을 거두었습니다."),
            PassFinish.Arrived => Loc.T("추격대가 퇴각로 끝까지 왔습니다."),
            PassFinish.Lost or PassFinish.Clash when p.AtGate => Loc.F("{0} 주민 {1}명이 성문을 지키러 나섰습니다.", place, p.Opposed),
            PassFinish.Lost or PassFinish.Clash => Loc.F("{0} 길목에서 {1}명과 맞붙었습니다.", place, p.Opposed),
            _ => p.Reason switch
            {
                PassReason.Advantage => Loc.F("“저들은 {0}명뿐이다. 뒤를 쫓아라.”", p.Returning),
                PassReason.Grudge => Loc.T("“이번에야말로 그 빚을 갚겠다.”"),
                PassReason.Grain => Loc.F("“{0}인분을 두고 갔군. 병사들은 보내 주고 성문을 차지하자.”", p.Grain),
                PassReason.Fatigue => Loc.T("“멀리 쫓을 형편이 못 된다. 여기서 버틴다.”"),
                PassReason.Remembered => Loc.T("“지난 추격에서 당한 일을 잊었느냐. 성문으로.”"),
                PassReason.Outnumbered => Loc.T("“저쪽이 더 많다. 성문부터 잡아라.”"),
                PassReason.Caution => Loc.T("“매복이 있을지 모른다. 성문에 남는다.”"),
                _ => Loc.T("적장이 흩어진 대열을 가다듬습니다."),
            },
        };
        if (p.Finish == PassFinish.Secured && !p.AtGate)
            story = Loc.F("{0}의 깃발이 바뀌었습니다.", place);
        const int width = 267;
        var card = Widgets.Panel("panel_title", new Vector2(MapFrame.End.X - width - 4, MapFrame.Position.Y + 4),
            new Vector2(width, 79));
        card.Name = !p.Active ? "PassResult" : p.AtGate ? "PassClash" : "PassOrder";
        _passCard = card;
        _turnBack = null;
        _passTime = null;
        _passResultUntil = Time.GetTicksMsec() + 12000;
        _hudView!.AddChild(card);
        card.MouseFilter = Control.MouseFilterEnum.Stop;
        var face = FaceArt.ForHud(PortraitArt.ForCharacter(run.World, officer, run.HeroId, 32));
        card.AddChild(Widgets.Portrait(face, 32, UiPalette.Vermilion, new Vector2(9, 9), maxHeight: 32));
        string subject = $"{run.PersonName(p.General)}    {heading}";
        var title = Widgets.Text(subject, TextStyle.Heading, new Vector2(46, 6), new Vector2(197, 16), UiPalette.GoldHi);
        title.ClipText = true;
        title.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        title.TooltipText = subject;
        card.AddChild(title);
        var line = Widgets.Text(story, TextStyle.Small, new Vector2(46, 23), new Vector2(213, 29), UiPalette.Cream);
        line.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        line.ClipText = true;
        line.TooltipText = story;
        card.AddChild(line);
        card.AddChild(PanelChrome.CloseButton(width, "", () => { _passHidden = true; card.Hide(); }));
        if (p.Order != PassOrder.Deciding && (before?.Battle != p.Battle || before?.Finish != p.Finish || before?.Order != p.Order))
            run.Note($"{subject}    {story}");
        bool turn = p.Order == PassOrder.Hold && p.Finish == PassFinish.None;
        string detail = p.Remaining >= 0 ? Loc.F("적군 잔존 {0}명", p.Remaining)
            : p.Order == PassOrder.Pursue ? Loc.T("첫 퇴각로를 따라 추격 중") : Loc.T("척후 보고");
        var status = Widgets.Text(turn ? "" : detail, TextStyle.Small, new Vector2(10, 56), new Vector2(162, 15),
            turn ? Colors.White : UiPalette.Jade);
        card.AddChild(status);
        bool waiting = p.Order == PassOrder.Deciding;
        bool loseCare = turn && run.World.KitchenVisitFor(run.HeroId) is not null;
        string action = loseCare ? Loc.T("간병 포기 후 회군") : turn ? Loc.T("성문으로 회군") : waiting ? Loc.T("적장 살피기") : Loc.T("지도에서 보기");
        var button = Widgets.Button(action, new Vector2(174, 53), new Vector2(85, 19), small: true, padding: 1);
        if (turn)
        {
            _turnBack = button;
            _passTime = status;
            button.Name = "DefendPass";
            if (loseCare)
                button.TooltipText = Loc.T("부대를 돌리면 예정된 간병을 받지 못합니다.");
        }
        button.Pressed += () =>
        {
            if (_run != run || CampaignOverlayOpen || run.World.LastPassCommand(run.HeroId) != p)
                return;
            if (turn)
                run.DefendPass(p);
            else if (waiting)
                run.WaitForPassOrder(p);
            else
                LookAtRegion(p.Target);
        };
        card.AddChild(button);
        if (before?.Clash != p.Clash || before?.Finish != p.Finish)
            UiFx.PopIn(card);
    }
}
