using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Command;
using Hanul.Sim.Battle;

namespace Hanul.Client;

public partial class BattleScene
{
    private Button _splitReliefButton = null!;
    private Label _splitReliefForecast = null!;
    private IReadOnlyList<SiegeReliefDispatch> _splitReliefPlan = [];
    private readonly Button[] _singleReliefButtons = new Button[3];
    private readonly SiegeReliefDispatch?[] _singleReliefChoices = new SiegeReliefDispatch?[3];

    private void BuildSplitReliefControls(VBoxContainer panel)
    {
        _splitReliefForecast = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiPalette.CreamLo);
        _splitReliefForecast.Name = "SplitReserveForecast";
        _splitReliefForecast.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _splitReliefForecast.Hide();
        panel.AddChild(_splitReliefForecast);

        _splitReliefButton = Widgets.Button(Loc.T("두 구역에 예비대 투입"), Vector2.Zero, Vector2.Zero, small: true);
        _splitReliefButton.Name = "DispatchSplitReserves";
        _splitReliefButton.Pressed += IssueSplitRelief;
        _splitReliefButton.Hide();
        panel.AddChild(_splitReliefButton);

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
        foreach (Button button in _singleReliefButtons)
            button.Hide();
        _splitReliefForecast.Visible = needs.Length >= 2;
        _splitReliefButton.Hide();
        _splitReliefPlan = [];
        if (needs.Length == 0 || (needs.Length == 1 && needs[0].CommittedSeconds <= 0))
            return;

        bool canOrder = _session is { Ready: true, AcceptsInput: true } && !World.IsOver;
        var leaving = DepartingSiegeReserves().ToArray();
        bool Available(Squad squad) => !HasSiegeAssignment(squad);
        _splitReliefPlan = SiegeOrders.PlanJointRelief(World, needs, _siegePressure, Available, leaving);
        if (_splitReliefPlan.Count >= 2)
        {
            var preview = _splitReliefPlan.Select(DispatchLine).ToList();
            foreach (SiegeReliefNeed need in needs.Where(need => !_splitReliefPlan.Any(order => order.Sector == need.Sector)))
                preview.Add(need.CommittedSeconds > 0 ? UnavailableReliefLine(need)
                    : Loc.F("{0}에 배정된 예비대 없음", SiegeSectorName(need.Sector)));

            _splitReliefForecast.Text = string.Join('\n', preview);
            _splitReliefButton.Text = _splitReliefPlan.Count == 3 ? Loc.T("세 구역에 예비대 투입") : Loc.T("두 구역에 예비대 투입");
            _splitReliefButton.TooltipText = _splitReliefForecast.Text;
            _splitReliefButton.Visible = canOrder;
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
            button.Text = needs.Length == 1 ? Loc.F("{0}에 더 빠른 예비대 투입", SiegeSectorName(sector))
                : Loc.F("{0}만 지원", SiegeSectorName(sector));
            button.TooltipText = need.CommittedSeconds > 0
                ? Loc.T("먼저 닿을 부대를 추가로 보낸다. 이동 중인 부대도 계속 전진한다.")
                : Loc.F("{0} 지원을 우선해 예비대를 보낸다.", SiegeSectorName(sector));
            button.Visible = canOrder;
        }
        if (needs.Length == 1)
        {
            _splitReliefForecast.Visible = _singleReliefChoices[0].HasValue;
            _splitReliefForecast.Text = outlook[0];
            return;
        }

        string availability = _singleReliefChoices.Any(choice => choice.HasValue)
            ? Loc.T("지금은 한 구역만 지원할 수 있다.") : Loc.T("투입 가능한 예비대 없음");
        _splitReliefForecast.Text = availability + "\n" + string.Join('\n', outlook);
    }

    private string DispatchLine(SiegeReliefDispatch dispatch)
    {
        string line = Loc.F("{0}에 {1}번 부대, 약 {2}초", SiegeSectorName(dispatch.Sector), ReliefSquadNumber(dispatch.Squad.Id), dispatch.Seconds);
        if (_reliefNeeds[(int)dispatch.Sector] is not { } need)
            return line;

        if (need.CommittedSeconds > 0)
            line += ", " + Loc.F("기존 지원보다 약 {0}초 빠름", need.CommittedSeconds - dispatch.Seconds);
        string timing = need.Opening is { } opening ? ReliefTimingText(opening.Compare(dispatch.Seconds)) : string.Empty;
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

    private void IssueSplitRelief()
    {
        if (_session is not { Ready: true, AcceptsInput: true } || LocalSide != 1 || !World.IsSiege || World.IsOver
            || _splitReliefPlan.Count < 2)
            return;

        var shown = _splitReliefPlan;
        _siegeObservedTick = _reliefDisplayTick = int.MinValue / 2;
        UpdateSiegePanel();
        var plan = _splitReliefPlan;
        if (shown.Count != plan.Count || !shown.Zip(plan, SameAssignments).All(matches => matches))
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
