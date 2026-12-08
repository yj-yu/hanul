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
        SiegeSector[] needs = Sectors.Where(sector => !_reliefCovered[(int)sector]
            && (_siegePressure[(int)sector].Critical || _reliefOpenings[(int)sector] is { Seconds: <= 12 }))
            .OrderByDescending(sector => _reliefPriority[(int)sector]).ThenBy(sector => sector).ToArray();
        Array.Clear(_singleReliefChoices);
        foreach (Button button in _singleReliefButtons)
            button.Hide();
        _splitReliefForecast.Visible = needs.Length >= 2;
        _splitReliefButton.Hide();
        _splitReliefPlan = [];
        if (needs.Length < 2)
            return;

        bool canOrder = _session is { Ready: true, AcceptsInput: true } && !World.IsOver;
        var leaving = DepartingSiegeReserves().ToArray();
        bool Available(Squad squad) => !HasSiegeAssignment(squad);
        SiegeReliefNeed[] requested = needs.Select(sector => new SiegeReliefNeed(sector, _reliefOpenings[(int)sector])).ToArray();
        _splitReliefPlan = SiegeOrders.PlanJointRelief(World, requested, _siegePressure, Available, leaving);
        if (_splitReliefPlan.Count >= 2)
        {
            var preview = _splitReliefPlan.Select(DispatchLine).ToList();
            foreach (SiegeSector sector in needs.Where(sector => !_splitReliefPlan.Any(order => order.Sector == sector)))
                preview.Add(Loc.F("{0}에 배정된 예비대 없음", SiegeSectorName(sector)));

            _splitReliefForecast.Text = string.Join('\n', preview);
            _splitReliefButton.Text = _splitReliefPlan.Count == 3 ? Loc.T("세 구역에 예비대 투입") : Loc.T("두 구역에 예비대 투입");
            _splitReliefButton.TooltipText = _splitReliefForecast.Text;
            _splitReliefButton.Visible = canOrder;
            return;
        }

        var outlook = new List<string>(needs.Length);
        for (int i = 0; i < needs.Length; i++)
        {
            SiegeSector sector = needs[i];
            if (SiegeOrders.PlanWallRelief(World, sector, _siegePressure, Available, leaving) is not { } option)
            {
                outlook.Add(Loc.F("{0}에 보낼 예비대 없음", SiegeSectorName(sector)));
                continue;
            }

            _singleReliefChoices[i] = option;
            string timing = _reliefOpenings[(int)sector] is { } opening ? ReliefTimingText(opening.Compare(option.Seconds)) : string.Empty;
            string line = DispatchLine(option);
            outlook.Add(timing.Length > 0 ? line + ", " + timing : line);

            Button button = _singleReliefButtons[i];
            button.Text = Loc.F("{0}만 지원", SiegeSectorName(sector));
            button.TooltipText = Loc.F("{0} 지원을 우선해 예비대를 보낸다.", SiegeSectorName(sector));
            button.Visible = canOrder;
        }
        string availability = _singleReliefChoices.Any(choice => choice.HasValue)
            ? Loc.T("지금은 한 구역만 지원할 수 있다.") : Loc.T("투입 가능한 예비대 없음");
        _splitReliefForecast.Text = availability + "\n" + string.Join('\n', outlook);
    }

    private string DispatchLine(SiegeReliefDispatch dispatch) =>
        Loc.F("{0}에 {1}번 부대, 약 {2}초", SiegeSectorName(dispatch.Sector), ReliefSquadNumber(dispatch.Squad.Id), dispatch.Seconds);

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
