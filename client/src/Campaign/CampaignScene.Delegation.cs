using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private DoorCard? _delegationCard;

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
        choices.Add(new DoorChoice(Loc.T("닫기"), null, _delegationCard!.Close));
        return (Loc.T("자동 위임"), Loc.T("맡길 권한을 고르세요. 시간 진행 중에 위임한 일이 처리됩니다."), choices);

        void Add(CampaignDelegation scope, string name, string hint)
        {
            if ((available & scope) == 0)
                return;
            string label = run.Delegates(scope) ? Loc.F("{0} — 위임 중", name) : Loc.F("{0} — 직접 관리", name);
            choices.Add(new DoorChoice(label, null, () => run.SetDelegation(run.Delegation ^ scope), hint, KeepOpen: true));
        }
    }
}
