using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Command;
using Hanul.Sim.Battle;
using Hanul.Sim.Numerics;

namespace Hanul.Client;

public partial class BattleScene
{
    private VBoxContainer _bridgeheadControls = null!;
    private Button _bridgeheadAdvance = null!;
    private Label _bridgeheadForecast = null!;
    private readonly List<FixVec2> _bridgeheadRoute = new();
    private readonly List<int> _bridgeheadSelection = new();
    private List<SiegeBridgeheadAdvance> _bridgeheadPlans = new();
    private BattleWorld? _bridgeheadWorld;
    private SiegeSector _bridgeheadSector;
    private int _bridgeheadTick = int.MinValue / 2;

    private void BuildBridgeheadControls(VBoxContainer panel)
    {
        _bridgeheadControls = new VBoxContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _bridgeheadControls.AddThemeConstantOverride("separation", 2);
        _bridgeheadForecast = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiPalette.CreamLo);
        _bridgeheadForecast.Name = "BridgeheadForecast";
        _bridgeheadForecast.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _bridgeheadControls.AddChild(_bridgeheadForecast);
        _bridgeheadAdvance = Widgets.Button(Loc.T("교두보에서 전진"), Vector2.Zero, Vector2.Zero, small: true, padding: 3);
        _bridgeheadAdvance.Name = "AdvanceBridgehead";
        _bridgeheadAdvance.Pressed += AdvanceBridgehead;
        _bridgeheadControls.AddChild(_bridgeheadAdvance);
        panel.AddChild(_bridgeheadControls);
    }

    private IEnumerable<Squad> BridgeheadCandidates(IReadOnlyList<Squad> selected) =>
        (selected.Count == 0 ? World.Squads.Where(squad => squad.Order == SquadOrderKind.Hold) : selected)
        .Where(squad => !_queue.Has(squad.Id) && !_siegeManeuvers.ContainsKey(squad.Id));

    private void UpdateBridgehead(bool canOrder, IReadOnlyList<Squad> selected)
    {
        bool refresh = !ReferenceEquals(_bridgeheadWorld, World) || _bridgeheadSector != _siegeSector
            || World.Tick - _bridgeheadTick >= 5 || !_bridgeheadSelection.SequenceEqual(selected.Select(squad => squad.Id));
        if (canOrder && refresh)
        {
            _bridgeheadWorld = World;
            _bridgeheadTick = World.Tick;
            _bridgeheadSector = _siegeSector;
            _bridgeheadSelection.Clear();
            _bridgeheadSelection.AddRange(selected.Select(squad => squad.Id));
            _bridgeheadPlans = SiegeOrders.PlanBridgeheadAdvance(World, _siegeSector, BridgeheadCandidates(selected), _bridgeheadRoute);
        }

        _bridgeheadControls.Visible = canOrder && _bridgeheadPlans.Count > 0;
        if (!_bridgeheadControls.Visible)
            return;

        int ready = _bridgeheadPlans.Sum(plan => plan.Squad.Alive);
        int visible = World.Squads.Where(enemy => enemy.Side == 1 && enemy.IsFighting && !enemy.Hidden
            && World.InsideWalls(enemy.Anchor) && _bridgeheadPlans.Any(plan =>
                FixVec2.DistanceSquared(plan.Destination, enemy.Anchor) <= Fix64.FromInt(13 * 13))).Sum(enemy => enemy.Alive);
        int followers = _siegeManeuvers.Count(pair => IsActiveAssault(World.Squads[pair.Key], pair.Value, _siegeSector));
        int seconds = Math.Max(1, Fix64.Ceiling(_bridgeheadPlans.Max(plan => plan.Seconds)).FloorToInt());
        _bridgeheadForecast.Text = Loc.F("선봉 {0}명, 앞에 보이는 적 {1}명", ready, visible) + "\n"
            + (followers == 0 ? Loc.T("이 길로 들어오는 후속 부대 없음") : Loc.F("후속 부대 {0}개 진입 중", followers));
        _bridgeheadAdvance.Text = Loc.F("교두보에서 전진 (약 {0}초)", seconds);
        _bridgeheadAdvance.TooltipText = Loc.T("성벽을 다 건넌 부대를 안쪽으로 보내 후속 부대가 들어올 자리를 비운다.");
    }

    private void AdvanceBridgehead()
    {
        if (_session is not { Ready: true, AcceptsInput: true } || LocalSide != 0 || !World.IsSiege || World.IsOver)
            return;

        Squad[] selected = OwnSelected().ToArray();
        if (_selectedSquads.Count != 0 && selected.Length == 0)
            return;

        List<SiegeBridgeheadAdvance> plans = SiegeOrders.PlanBridgeheadAdvance(World, _siegeSector,
            BridgeheadCandidates(selected), _bridgeheadRoute);
        if (plans.Count == 0)
            return;

        foreach (SiegeBridgeheadAdvance plan in plans)
            Give(plan.Squad.Id, new[] { QueuedStep.MoveTo(plan.Destination) }, append: false);

        _swallowLeft = true;
        _moveTargetSquads.Clear();
        _bridgeheadTick = int.MinValue / 2;
        _lastOrder = Loc.F("선봉 {0}개 부대가 성 안으로 전진한다", plans.Count);
        UpdateSiegePanel();
    }
}
