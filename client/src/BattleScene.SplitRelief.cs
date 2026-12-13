using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Command;
using Hanul.Sim.Battle;

namespace Hanul.Client;

public partial class BattleScene
{
    private readonly Button[] _splitReliefButtons = new Button[3];
    private Label _splitReliefForecast = null!;
    private IReadOnlyList<SiegeReliefDispatch[]> _splitReliefPlans = [];
    private readonly Button[] _singleReliefButtons = new Button[3];
    private readonly SiegeReliefDispatch?[] _singleReliefChoices = new SiegeReliefDispatch?[3];

    private void BuildSplitReliefControls(VBoxContainer panel)
    {
        _splitReliefForecast = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiPalette.CreamLo);
        _splitReliefForecast.Name = "SplitReserveForecast";
        _splitReliefForecast.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _splitReliefForecast.Hide();
        panel.AddChild(_splitReliefForecast);

        for (int index = 0; index < _splitReliefButtons.Length; index++)
        {
            int choice = index;
            Button button = Widgets.Button(string.Empty, Vector2.Zero, Vector2.Zero, small: true);
            button.Name = choice == 0 ? "DispatchSplitReserves" : $"DispatchSplitReserves{choice}";
            button.Pressed += () => IssueSplitRelief(choice);
            button.Hide();
            panel.AddChild(button);
            _splitReliefButtons[index] = button;
        }

        for (int index = 0; index < _singleReliefButtons.Length; index++)
        {
            int choice = index;
            Button button = Widgets.Button(string.Empty, Vector2.Zero, Vector2.Zero, small: true);
            button.Name = $"DispatchOneReserve{index}";
            button.Pressed += () => IssueOneRelief(choice);
            button.Hide();
            panel.AddChild(button);
            _singleReliefButtons[index] = button;
        }
    }

    private void UpdateSplitRelief()
    {
        SiegeReliefNeed[] needs = _reliefNeeds.OfType<SiegeReliefNeed>()
            .OrderByDescending(need => _reliefPriority[(int)need.Sector]).ThenBy(need => need.Sector).ToArray();
        Array.Clear(_singleReliefChoices);
        _splitReliefForecast.Visible = needs.Length >= 2;
        _splitReliefPlans = [];
        if (needs.Length == 0 || (needs.Length == 1 && needs[0].CommittedSeconds <= 0
            && (_reliefCoverage[(int)needs[0].Sector].Incoming == 0 || needs[0].Sector == _siegeSector)))
        {
            foreach (Button button in _splitReliefButtons)
                button.Hide();
            foreach (Button button in _singleReliefButtons)
                button.Hide();
            return;
        }

        bool canOrder = _session is { Ready: true, AcceptsInput: true } && !World.IsOver;
        var leaving = DepartingSiegeReserves().ToArray();
        bool Available(Squad squad) => squad.State == SquadState.Steady && !HasSiegeAssignment(squad);
        _splitReliefPlans = SiegeOrders.JointReliefOptions(World, needs, _siegePressure, Available, leaving);
        for (int i = 0; i < _splitReliefButtons.Length; i++)
            _splitReliefButtons[i].Visible = canOrder && i < _splitReliefPlans.Count;
        if (_splitReliefPlans.Count > 0)
        {
            foreach (Button button in _singleReliefButtons)
                button.Hide();
            for (int i = 0; i < _splitReliefPlans.Count; i++)
            {
                SiegeReliefDispatch[] plan = _splitReliefPlans[i];
                Button button = _splitReliefButtons[i];
                ReliefDeployment[] deployments = plan.Select(dispatch => new ReliefDeployment(dispatch.Squad, dispatch.Post, dispatch.Seconds)).ToArray();
                var preview = plan.Select(dispatch => DispatchLine(dispatch, deployments)).ToList();
                foreach (SiegeReliefNeed need in needs.Where(need => !plan.Any(order => order.Sector == need.Sector)))
                {
                    string sector = SiegeSectorName(need.Sector);
                    preview.Add(need.CommittedSeconds > 0 ? Loc.F("{0} 기존 지원 약 {1}초", sector, need.CommittedSeconds)
                        : Loc.F("{0}에 배정된 예비대 없음", sector));
                }

                button.TooltipText = string.Join('\n', preview);
                button.Text = plan.Length == 3 ? Loc.T("세 구역에 예비대 투입")
                    : needs.Length == 2 ? Loc.T("두 구역에 예비대 투입")
                    : Loc.F("{0} {1}초 / {2} {3}초 지원", SiegeSectorName(plan[0].Sector), plan[0].Seconds,
                        SiegeSectorName(plan[1].Sector), plan[1].Seconds);
            }

            _splitReliefForecast.Text = _splitReliefButtons[0].TooltipText;
            return;
        }

        var outlook = new List<string>(needs.Length);
        for (int i = 0; i < needs.Length; i++)
        {
            SiegeReliefNeed need = needs[i];
            SiegeSector sector = need.Sector;
            if (SiegeOrders.PlanWallRelief(World, need, _siegePressure, Available, leaving) is not { } option)
            {
                outlook.Add(UnavailableReliefLine(need));
                continue;
            }

            _singleReliefChoices[i] = option;
            outlook.Add(DispatchLine(option));

            Button button = _singleReliefButtons[i];
            button.Text = needs.Length != 1 ? Loc.F("{0}만 지원", SiegeSectorName(sector))
                : need.CommittedSeconds > 0 ? Loc.F("{0}에 더 빠른 예비대 투입", SiegeSectorName(sector))
                : Loc.F("{0}에 예비대 추가 투입", SiegeSectorName(sector));
            button.TooltipText = need.CommittedSeconds > 0
                ? Loc.T("먼저 닿을 부대를 추가로 보낸다. 이동 중인 부대도 계속 전진한다.")
                : Loc.F("{0} 지원을 우선해 예비대를 보낸다.", SiegeSectorName(sector));
        }
        for (int i = 0; i < _singleReliefButtons.Length; i++)
            _singleReliefButtons[i].Visible = canOrder && _singleReliefChoices[i].HasValue;
        if (needs.Length == 1)
        {
            _splitReliefForecast.Visible = _singleReliefChoices[0].HasValue;
            _splitReliefForecast.Text = outlook[0];
            return;
        }

        string availability = _singleReliefChoices.Any(choice => choice.HasValue)
            ? Loc.T("대기 중인 예비대로는 한 구역만 지원할 수 있다.") : Loc.T("투입 가능한 예비대 없음");
        _splitReliefForecast.Text = availability + "\n" + string.Join('\n', outlook);
    }

    private string DispatchLine(SiegeReliefDispatch dispatch, IReadOnlyList<ReliefDeployment>? deployments = null)
    {
        string line = Loc.F("{0}에 {1}번 부대, 약 {2}초", SiegeSectorName(dispatch.Sector), ReliefSquadNumber(dispatch.Squad.Id), dispatch.Seconds);
        if (_reliefNeeds[(int)dispatch.Sector] is not { } need)
            return line;

        SiegeReliefCoverage coverage = CoverageWithNewOrders(dispatch.Sector,
            deployments ?? [new ReliefDeployment(dispatch.Squad, dispatch.Post, dispatch.Seconds)]);
        if (coverage.OpeningShortfall is > 0 and var shortfall)
            line += ", " + Loc.F("통로가 열릴 때 {0}명 부족", shortfall);
        if (coverage.RemainingShortfall > 0)
            return line + ", " + Loc.F("도착해도 {0}명 부족", coverage.RemainingShortfall);
        int gained = need.CommittedSeconds - coverage.CoveredSeconds;
        if (need.CommittedSeconds > 0 && gained > 0)
            line += ", " + Loc.F("필요 병력 약 {0}초 일찍 확보", gained);
        string timing = ReliefTimingText(need.Opening, coverage.CoveredSeconds);
        return timing.Length > 0 ? line + ", " + timing : line;
    }

    private string UnavailableReliefLine(SiegeReliefNeed need) => need.CommittedSeconds > 0
        ? Loc.F("{0}에 먼저 닿을 예비대 없음", SiegeSectorName(need.Sector))
        : Loc.F("{0}에 보낼 예비대 없음", SiegeSectorName(need.Sector));

    private void IssueOneRelief(int index)
    {
        if (_session is not { Ready: true, AcceptsInput: true } || LocalSide != 1 || !World.IsSiege || World.IsOver
            || _singleReliefChoices[index] is not { } shown)
            return;

        _siegeObservedTick = _reliefDisplayTick = int.MinValue / 2;
        UpdateSiegePanel();
        SiegeReliefDispatch? updated = _singleReliefChoices.FirstOrDefault(option =>
            option is { } current && current.Squad.Id == shown.Squad.Id && current.Sector == shown.Sector);
        if (updated is not { } plan)
        {
            _lastOrder = Loc.T("예비대 배치 예상이 바뀌었다. 다시 확인하세요.");
            return;
        }

        _swallowLeft = true;
        _moveTargetSquads.Clear();
        DeployRelief(plan.Squad, plan.Sector, plan.Post);
        _lastOrder = Loc.F("{0}번 부대를 {1}으로 보낸다", ReliefSquadNumber(plan.Squad.Id), SiegeSectorName(plan.Sector));
        SelectSiegeSector(plan.Sector);
    }

    private void IssueSplitRelief(int index)
    {
        if (_session is not { Ready: true, AcceptsInput: true } || LocalSide != 1 || !World.IsSiege || World.IsOver
            || (uint)index >= (uint)_splitReliefPlans.Count)
            return;

        SiegeReliefDispatch[] shown = _splitReliefPlans[index];
        _siegeObservedTick = _reliefDisplayTick = int.MinValue / 2;
        UpdateSiegePanel();
        SiegeReliefDispatch[]? plan = _splitReliefPlans.FirstOrDefault(current => current.Length == shown.Length
            && shown.All(before => current.Any(after => SameAssignments(before, after))));
        if (plan is null)
        {
            _lastOrder = Loc.T("예비대 배치 예상이 바뀌었다. 다시 확인하세요.");
            return;
        }

        _swallowLeft = true;
        _moveTargetSquads.Clear();
        foreach (SiegeReliefDispatch order in plan)
            DeployRelief(order.Squad, order.Sector, order.Post);
        _lastOrder = Loc.F("{0}에 예비대를 보냈다.", string.Join(", ", plan.Select(order => SiegeSectorName(order.Sector))));
        UpdateSiegePanel();

        static bool SameAssignments(SiegeReliefDispatch before, SiegeReliefDispatch after) =>
            before.Squad.Id == after.Squad.Id && before.Sector == after.Sector && before.Post == after.Post;
    }
}
