using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Command;
using Hanul.Sim.Battle;
using Hanul.Sim.Numerics;

namespace Hanul.Client;

public partial class BattleScene
{
    private readonly SortedSet<int> _interruptedAssaults = new();
    private readonly List<(Squad Squad, SiegeAssaultFallback Route)> _assaultFallback = new();
    private readonly List<FixVec2> _assaultFallbackRoute = new();
    private int _assaultFallbackTick = int.MinValue / 2;
    private int _assaultsWithdrawing;
    private Label _assaultFallbackNotice = null!;
    private Button _assaultFallbackButton = null!;

    private void BuildAssaultFallbackControls(VBoxContainer column)
    {
        _assaultFallbackNotice = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiPalette.GoldHi);
        _assaultFallbackNotice.Name = "InterruptedAssaultForecast";
        _assaultFallbackNotice.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _assaultFallbackNotice.Hide();
        column.AddChild(_assaultFallbackNotice);

        _assaultFallbackButton = Widgets.Button(Loc.T("대체 통로로 재집결"), Vector2.Zero, Vector2.Zero, small: true);
        _assaultFallbackButton.Name = "ResumeInterruptedAssault";
        _assaultFallbackButton.Pressed += IssueAssaultFallback;
        _assaultFallbackButton.Hide();
        column.AddChild(_assaultFallbackButton);
    }

    private void ForgetInterruptedAssault(int squadId)
    {
        if (_interruptedAssaults.Remove(squadId))
            _assaultFallbackTick = int.MinValue / 2;
    }

    private void UpdateAssaultFallback(bool canOrder)
    {
        if (World.Tick - _assaultFallbackTick >= 5)
            PlanAssaultFallback();

        bool visible = _interruptedAssaults.Count > 0;
        if (_assaultFallbackNotice.Visible != visible)
        {
            _assaultFallbackNotice.Visible = visible;
            _siegePanel!.CallDeferred(Control.MethodName.ResetSize);
        }
        _assaultFallbackButton.Visible = canOrder && _assaultFallback.Count > 0;
        if (_interruptedAssaults.Count == 0)
            return;

        string text = Loc.F("우회가 끊긴 부대 {0}개", _interruptedAssaults.Count);
        if (_assaultsWithdrawing > 0)
            text += "\n" + Loc.F("성벽에서 물러나는 중 {0}개", _assaultsWithdrawing);
        if (_assaultFallback.Count > 0)
        {
            string routes = string.Join(", ", _assaultFallback.GroupBy(order => order.Route.Sector)
                .Select(group => Loc.F("{0} {1}개", SiegeSectorName(group.Key), group.Count())));
            text += "\n" + Loc.F("재집결 경로, {0}", routes);
        }

        if (_interruptedAssaults.Count > _assaultFallback.Count + _assaultsWithdrawing)
            text += "\n" + Loc.T("열린 대체 통로를 기다리는 부대가 있다.");

        if (_assaultFallbackNotice.Text != text)
        {
            _assaultFallbackNotice.Text = text;
            _assaultFallbackNotice.TooltipText = text;
            _siegePanel!.CallDeferred(Control.MethodName.ResetSize);
        }
    }

    private void PlanAssaultFallback()
    {
        _assaultFallbackTick = World.Tick;
        _assaultFallback.Clear();
        _assaultsWithdrawing = 0;
        _interruptedAssaults.RemoveWhere(id => !World.Squads[id].IsFighting || World.InsideWalls(World.Squads[id].Anchor));
        foreach (int id in _interruptedAssaults)
        {
            if (_siegeManeuvers.TryGetValue(id, out SiegeManeuver order) && order.Withdrawing)
            {
                _assaultsWithdrawing++;
                continue;
            }

            Squad squad = World.Squads[id];
            if (SiegeOrders.FindAssaultFallback(World, squad, _assaultFallbackRoute) is { } route)
                _assaultFallback.Add((squad, route));
        }
    }

    private void IssueAssaultFallback()
    {
        if (_session is not { Ready: true, AcceptsInput: true } || LocalSide != 0 || !World.IsSiege
            || World.IsOver || _assaultFallback.Count == 0)
            return;

        var shown = _assaultFallback.Select(order => (order.Squad.Id, order.Route.Engine?.Id)).ToArray();
        PlanAssaultFallback();
        if (!shown.SequenceEqual(_assaultFallback.Select(order => (order.Squad.Id, order.Route.Engine?.Id))))
        {
            _lastOrder = Loc.T("대체 통로 상황이 바뀌었다. 다시 확인하세요.");
            UpdateSiegePanel();
            return;
        }

        _swallowLeft = true;
        _moveTargetSquads.Clear();
        Squad[] gate = _assaultFallback.Where(order => order.Route.Engine is null).Select(order => order.Squad).ToArray();
        int issued = gate.Length > 0 ? IssueSiegeAssault(gate, SiegeSector.Gate) : 0;
        foreach (var (squad, route) in _assaultFallback)
        {
            if (route.Engine is not { } engine)
                continue;

            QueueBridgeAssault(squad, engine, route.Sector, followsEngine: false);
            issued++;
        }
        if (issued > 0)
            _lastOrder = Loc.F("{0}개 부대에 대체 통로로 재집결을 명령했다.", issued);
        UpdateSiegePanel();
    }
}
