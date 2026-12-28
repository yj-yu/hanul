using Godot;
using Hanul.Client.KeyMap;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

internal readonly record struct CampaignPledgeBrief(
    string WitnessName, string Appeal, PledgeOffer Homecoming, PledgeOffer? Victory, BattlePledge Selected, bool RepeatHomecoming);

public sealed partial class CampaignHud
{
    private CampaignPledgeBrief? _shownPledge;
    private Button? _promptPledge;
    internal event Action<BattlePledge>? PledgeChosen;

    private static string PledgeName(BattlePledge choice) => choice switch
    {
        BattlePledge.Homecoming => Loc.T("생환"),
        BattlePledge.Victory => Loc.T("승전"),
        _ => Loc.T("없음"),
    };

    private void PresentPledge(CampaignPledgeBrief pledge, int width, int height, bool withTechniques)
    {
        _promptPledge!.Position = new Vector2(withTechniques ? width / 2f + 2 : 12, height - 58);
        _promptPledge.Size = new Vector2(withTechniques ? width / 2f - 14 : width - 24, 20);
        _promptPledge.Text = Loc.F("군령장  {0}", PledgeName(pledge.Selected)) + "  " + Hotkeys.Caption("call.pledge");
        _promptPledge.TooltipText = Loc.T("병사들에게 할 약속을 고릅니다. 출전 전까지 바꿀 수 있습니다.");
    }

    internal void OpenPledge()
    {
        if (DeploymentOpen || _promptPledge?.IsVisibleInTree() != true || _shownPledge is not { } pledge)
            return;

        bool witnessed = !string.IsNullOrWhiteSpace(pledge.WitnessName);
        string witness = witnessed ? Loc.F("증인  {0}", pledge.WitnessName) : Loc.T("증인 없음");
        string title = Loc.F("군령장   현재 군령 {0}", PledgeName(pledge.Selected));
        string body = string.Join('\n', witness, pledge.Appeal, Loc.T("마지막 군령의 결과는 60일간 다음 전투의 신뢰에 영향을 줍니다."),
            Loc.T("↑↓ 고르기, Enter/숫자 하기, Esc 닫기"));
        PledgeOffer home = pledge.Homecoming;
        PledgeOffer win = pledge.Victory ?? default;
        DoorChoice[] choices =
        {
            new(Loc.T("군령 없이 출전한다"), null, () => PledgeChosen?.Invoke(BattlePledge.None),
                string.Join('\n', Loc.T("군령으로 얻는 기세도, 전투 뒤에 질 책임도 없습니다."),
                    Loc.F("생환을 약속하려면 직속 병사 {0}명 중 {1}명 이상을 살려야 합니다.", home.Deployed, home.Required),
                    Loc.T("승전을 약속하면 승패에 따라 위신이나 명성이 달라집니다."))),
            new(Loc.F("병사들을 살려 데려오겠다    기세 {0:+0;-0;0}", home.Spirit), null,
                () => PledgeChosen?.Invoke(BattlePledge.Homecoming),
                Details(home, Loc.F("직속 병사 {0}명 중 {1}명 이상 생환하면 패전해도 약속을 지킵니다.", home.Deployed, home.Required),
                    (pledge.RepeatHomecoming ? Loc.T("7일 안에 다시 지키면 신뢰만 회복합니다. 어기면 지역 은혜 -6")
                        : Loc.T("지키면 지역 은혜 +4, 어기면 지역 은혜 -6"))
                        + (witnessed ? "\n" + Loc.T("약속을 지키면 증인이 이 고을의 다음 야전에 약도를 전할 수 있습니다.") : ""), pledge.RepeatHomecoming)),
            new(pledge.Victory.HasValue ? Loc.F("반드시 승리하겠다    기세 {0:+0;-0;0}", win.Spirit) : Loc.T("승전 군령    증인이 거부했습니다"),
                pledge.Victory.HasValue ? null : Loc.T("생환 약속을 지켜 신뢰를 되찾거나, 지난 군령으로부터 60일이 지나야 합니다."),
                () => PledgeChosen?.Invoke(BattlePledge.Victory),
                Details(win, Loc.T("승리하면 가문 위신 +3, 승리하지 못하면 가문 위신 -5와 명성 -4"),
                    Loc.T("가문 없는 장수는 승리하면 명성 +3, 그 외에는 명성 -5"))),
        };
        int selected = pledge.Selected switch { BattlePledge.Homecoming => 1, BattlePledge.Victory => 2, _ => 0 };
        ShowDeployment(() => (title, body, choices), selected);

        string Details(PledgeOffer offer, string terms, string stakes, bool repeat = false)
        {
            if (repeat)
                return string.Join('\n', terms, stakes, Loc.T("이행해도 추가 은혜나 호감 상승, 스트레스 감소는 없습니다."))
                    + (witnessed ? "\n" + Loc.T("어기면 증인의 호감 -8") : "");
            string detail = string.Join('\n', terms, stakes,
                Loc.F("이번 기세에 신뢰 {0:+0;-0;0} 반영    약속을 지키면 장수의 스트레스 -2", offer.Trust));
            if (witnessed)
                detail += "\n" + Loc.F("{0}의 호감은 약속을 지키면 +4, 어기면 -8", pledge.WitnessName);
            return detail;
        }
    }
}
