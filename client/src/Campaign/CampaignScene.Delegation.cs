using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private DoorCard? _delegationCard;
    private int _stewardPage;
    private Character[] _stewardCandidates = [];

    private void OpenDelegation()
    {
        if (_run is not { AwaitingBattle: null, AutoResolvingBattle: null } run || _hudLayer is null
            || run.AvailableDelegation == CampaignDelegation.None)
            return;

        if (_delegationCard is null)
        {
            _delegationCard = new DoorCard
            {
                Name = "Delegation",
                Position = new Vector2((ViewWidth - 320f) / 2, 50),
                SelectedHintHeight = 30f,
                ZIndex = 9,
            };
            _hudLayer.AddChild(_delegationCard);
        }

        _explorePanel?.DismissArrival();
        _delegationCard.Open(DelegationChoices);
    }

    private (string, string, IReadOnlyList<DoorChoice>) DelegationChoices()
    {
        CampaignRun run = _run!;
        CampaignDelegation available = run.AvailableDelegation;
        var choices = new List<DoorChoice>(DoorCard.MaxChoices);
        Add(CampaignDelegation.Armies, Loc.T("군 운영"), Loc.T("진군, 주둔, 함대, 용병을 맡긴다. 군에 직접 명령하면 군 운영 위임을 해제한다."));
        Add(CampaignDelegation.Realm, Loc.T("내정"), Loc.T("고을 경제와 도로, 신앙과 문화를 맡긴다."));
        Add(CampaignDelegation.Court, Loc.T("인사와 영지"), Loc.T("임명, 영지 배분, 등용과 가문 관리를 맡긴다."));
        Add(CampaignDelegation.Diplomacy, Loc.T("외교와 책략"), Loc.T("선물, 협정, 전쟁과 책략을 맡긴다."));
        Add(CampaignDelegation.Battles, Loc.T("전투 자동 해결"), Loc.T("내가 관여한 전투도 세계 지도에서 자동으로 끝낸다."));
        Add(CampaignDelegation.Routine, Loc.T("월간 일과"), Loc.T("고을에서 수련, 생업과 교류 일과를 짠다. 직접 일과를 정하면 회수한다."));

        bool all = available != CampaignDelegation.None && run.Delegates(available);
        if (available != CampaignDelegation.None)
        {
            choices.Add(new DoorChoice(all ? Loc.T("모든 권한 회수") : Loc.T("가능한 권한 모두 위임"), null,
                () => run.SetDelegation(all ? CampaignDelegation.None : available), KeepOpen: true));
        }
        if ((available & CampaignDelegation.Realm) != 0)
        {
            choices.Add(new DoorChoice(Loc.T("내정 담당자와 보고"), null, () =>
            {
                _stewardPage = 0;
                _stewardCandidates = run.StewardCandidates().ToArray();
                _delegationCard!.Open(StewardChoices);
            }));
        }
        else
        {
            choices.Add(new DoorChoice(Loc.T("닫기"), null, _delegationCard!.Close));
        }
        return (Loc.T("자동 위임"), Loc.T("맡길 권한을 고르세요. 시간 진행 중에 위임한 일이 처리됩니다."), choices);

        void Add(CampaignDelegation scope, string name, string hint)
        {
            if ((available & scope) == 0)
                return;
            string label = run.Delegates(scope) ? Loc.F("{0} — 위임 중", name) : Loc.F("{0} — 직접 관리", name);
            choices.Add(new DoorChoice(label, null, () => run.SetDelegation(run.Delegation ^ scope), hint, KeepOpen: true));
        }
    }

    private (string, string, IReadOnlyList<DoorChoice>) StewardChoices()
    {
        CampaignRun run = _run!;
        DoorCard card = _delegationCard!;
        const int pageSize = 5;
        int lastPage = Math.Max(0, (_stewardCandidates.Length - 1) / pageSize);
        _stewardPage = Math.Min(_stewardPage, lastPage);
        var choices = new List<DoorChoice>(DoorCard.MaxChoices);
        foreach (Character person in _stewardCandidates.Skip(_stewardPage * pageSize).Take(pageSize))
        {
            AdvisorProfile policy = AdvisorProfile.From(person, Ability.Governance);
            string name = run.PersonName(person.Id);
            string label = Loc.F("{0}  정무 {1} / 충성 {2}", name, policy.Skill, policy.Loyalty);
            if (run.StewardId == person.Id)
                label = "● " + label;
            string hint = Loc.F("{0}, {1}. 감세 기준 민심 {2}.",
                PeopleText.Trait(person.TraitA), PeopleText.Trait(person.TraitB), policy.LowTaxOrder);
            string? blocked = run.CanAppointSteward(person.Id) ? null : Loc.T("현재 내정을 맡길 수 없다.");
            choices.Add(new DoorChoice(label, blocked, () => run.AppointSteward(person.Id), hint, KeepOpen: true));
        }

        if (lastPage > 0)
        {
            choices.Add(new DoorChoice(Loc.F("다른 내정 후보 ({0}/{1})", _stewardPage + 1, lastPage + 1), null,
                () => _stewardPage = (_stewardPage + 1) % (lastPage + 1), KeepOpen: true));
        }
        choices.Add(new DoorChoice(Loc.T("조정의 기본 판단에 맡기기"), null, () => run.AppointSteward(-1), KeepOpen: true));
        choices.Add(new DoorChoice(Loc.T("돌아가기"), null, () => card.Open(DelegationChoices)));

        string body = run.Steward is { } steward
            ? Loc.F("내정 담당 {0}", run.PersonName(steward.Id))
            : run.StewardId >= 0 ? Loc.T("임명한 담당자가 일을 할 수 없어 내정 위임을 멈췄다.")
            : Loc.T("인물을 고르면 내정을 맡긴다.");
        if (run.LatestStewardReport is { } report && report.Person == run.StewardId)
            body += "\n" + StewardReportText(run, report.Advice);
        return (Loc.T("내정 담당자와 보고"), body, choices);
    }

    private static string StewardReportText(CampaignRun run, StewardAdvice advice) => advice.Kind switch
    {
        StewardAdviceKind.Tax when advice.Tax == TaxLevel.Low =>
            Loc.F("민심 {0}이 기준 {1}보다 낮아 감세했다.", advice.Amount, advice.Threshold),
        StewardAdviceKind.Tax when advice.Tax == TaxLevel.High =>
            Loc.F("민심 {0}이 감세선 {1} 이상이라 국고를 위해 증세했다.", advice.Amount, advice.Threshold),
        StewardAdviceKind.Tax => Loc.F("민심 {0}과 국고 수지를 보고 보통 세율을 택했다.", advice.Amount),
        StewardAdviceKind.Relief => Loc.F("{0}의 민심이 {1}까지 떨어져 우선 구호했다.", run.RegionName(advice.Region), advice.Amount),
        StewardAdviceKind.Work => Loc.F("은 {0}을 비축할 수 있어 {1}의 공사를 지시했다.", advice.Threshold, run.RegionName(advice.Region)),
        _ => string.Empty,
    };
}
