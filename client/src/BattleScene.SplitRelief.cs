using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Command;

namespace Hanul.Client;

public partial class BattleScene
{
    private Button _splitReliefButton = null!;
    private Label _splitReliefForecast = null!;
    private SiegeSplitRelief? _splitReliefPlan;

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
    }

    private void UpdateSplitRelief()
    {
        SiegeSector[] needs = Sectors.Where(sector => !_reliefCovered[(int)sector]
            && (_siegePressure[(int)sector].Critical || _reliefOpenings[(int)sector] is { Seconds: <= 12 }))
            .OrderByDescending(sector => _reliefPriority[(int)sector]).ThenBy(sector => sector).Take(2).ToArray();
        _splitReliefPlan = needs.Length == 2 ? SiegeOrders.PlanSplitRelief(World, Need(needs[0]), Need(needs[1]),
            _siegePressure, squad => !HasSiegeAssignment(squad), DepartingSiegeReserves().ToArray()) : null;
        _splitReliefForecast.Visible = needs.Length == 2;
        _splitReliefButton.Visible = _splitReliefPlan.HasValue && _session is { Ready: true, AcceptsInput: true };

        if (_splitReliefPlan is { } plan)
        {
            _splitReliefForecast.Text = DispatchLine(plan.First) + "\n" + DispatchLine(plan.Second);
            _splitReliefButton.TooltipText = Loc.T("대기 중인 두 부대에 각각 배치 명령을 내린다.") + "\n" + _splitReliefForecast.Text;
        }
        else
        {
            _splitReliefForecast.Text = Loc.T("두 구역에 동시에 보낼 예비대가 없다.");
        }

        SiegeReliefNeed Need(SiegeSector sector) => new(sector, _reliefOpenings[(int)sector]);
    }

    private string DispatchLine(SiegeReliefDispatch dispatch) =>
        Loc.F("{0}에 {1}번 부대, 약 {2}초", SiegeSectorName(dispatch.Sector), ReliefSquadNumber(dispatch.Squad.Id), dispatch.Seconds);

    private void IssueSplitRelief()
    {
        if (_session is not { Ready: true, AcceptsInput: true } || LocalSide != 1 || !World.IsSiege || World.IsOver
            || _splitReliefPlan is not { } shown)
            return;

        _siegeObservedTick = _reliefDisplayTick = int.MinValue / 2;
        UpdateSiegePanel();
        if (_splitReliefPlan is not { } plan || !SameAssignments(shown.First, plan.First) || !SameAssignments(shown.Second, plan.Second))
        {
            _lastOrder = Loc.T("예비대 배치 예상이 바뀌었다. 다시 확인하세요.");
            return;
        }

        _swallowLeft = true;
        _moveTargetSquads.Clear();
        DeployRelief(plan.First.Squad, plan.First.Sector, plan.First.Post);
        DeployRelief(plan.Second.Squad, plan.Second.Sector, plan.Second.Post);
        _lastOrder = Loc.F("{0}, {1}에 예비대를 보냈다.", SiegeSectorName(plan.First.Sector), SiegeSectorName(plan.Second.Sector));
        UpdateSiegePanel();

        static bool SameAssignments(SiegeReliefDispatch before, SiegeReliefDispatch after) =>
            before.Squad.Id == after.Squad.Id && before.Sector == after.Sector;
    }
}
