using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Command;
using Hanul.Sim.Battle;
using Hanul.Sim.Numerics;

namespace Hanul.Client;

public partial class BattleScene
{
    private static readonly SiegeBridgeheadDirection[] BridgeheadDirections = Enum.GetValues<SiegeBridgeheadDirection>();
    private VBoxContainer _bridgeheadControls = null!;
    private readonly Button[] _bridgeheadButtons = new Button[BridgeheadDirections.Length];
    private readonly SiegeBridgeheadRoute?[] _bridgeheadPlans = new SiegeBridgeheadRoute[BridgeheadDirections.Length];
    private Label _bridgeheadForecast = null!;
    private Button _wallEntryButton = null!;
    private OptionButton _wallEntryPicker = null!;
    private Label _wallEntryForecast = null!;
    private SiegeWallLanding? _wallEntryLanding;
    private int? _wallEntryRow;
    private bool _wallEntryDocked;
    private readonly List<FixVec2> _bridgeheadRoute = new();
    private readonly List<int> _bridgeheadSelection = new();
    private BattleWorld? _bridgeheadWorld;
    private SiegeSector _bridgeheadSector;
    private SiegeBridgeheadDirection? _bridgeheadPreview;
    private int _bridgeheadTick = int.MinValue / 2;

    private void BuildBridgeheadControls(VBoxContainer panel)
    {
        _bridgeheadControls = new VBoxContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _bridgeheadControls.AddThemeConstantOverride("separation", 2);
        _bridgeheadForecast = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiPalette.CreamLo);
        _bridgeheadForecast.Name = "BridgeheadForecast";
        _bridgeheadForecast.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _bridgeheadControls.AddChild(_bridgeheadForecast);
        foreach (SiegeBridgeheadDirection direction in BridgeheadDirections)
        {
            Button button = Widgets.Button(string.Empty, Vector2.Zero, Vector2.Zero, small: true, padding: 3);
            button.Name = direction == SiegeBridgeheadDirection.Forward ? "AdvanceBridgehead" : $"AdvanceBridgehead{direction}";
            button.Alignment = HorizontalAlignment.Left;
            button.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            button.MouseEntered += () => PreviewBridgehead(direction);
            button.MouseExited += () => { if (_bridgeheadPreview == direction && !button.HasFocus()) PreviewBridgehead(null); };
            button.FocusEntered += () => PreviewBridgehead(direction);
            button.FocusExited += () => { if (_bridgeheadPreview == direction) PreviewBridgehead(null); };
            button.Pressed += () => AdvanceBridgehead(direction);
            _bridgeheadButtons[(int)direction] = button;
            _bridgeheadControls.AddChild(button);
        }
        panel.AddChild(_bridgeheadControls);

        _wallEntryPicker = EnginePicker(Loc.T("진입을 재개할 길을 고릅니다."));
        _wallEntryPicker.Name = "WallEntryCrossing";
        _wallEntryPicker.FitToLongestItem = false;
        _wallEntryPicker.FocusMode = Control.FocusModeEnum.All;
        _wallEntryPicker.Hide();
        _wallEntryPicker.ItemSelected += _ => UpdateSiegePanel();
        panel.AddChild(_wallEntryPicker);
        _wallEntryForecast = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiPalette.CreamLo);
        _wallEntryForecast.Name = "WallEntryForecast";
        _wallEntryForecast.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _wallEntryForecast.Hide();
        panel.AddChild(_wallEntryForecast);
        _wallEntryButton = Widgets.Button(string.Empty, Vector2.Zero, Vector2.Zero, small: true, padding: 3);
        _wallEntryButton.Name = "WallEntryHold";
        _wallEntryButton.Hide();
        _wallEntryButton.Alignment = HorizontalAlignment.Left;
        _wallEntryButton.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _wallEntryButton.Pressed += ToggleWallEntry;
        panel.AddChild(_wallEntryButton);
    }

    private IEnumerable<KeyValuePair<int, SiegeManeuver>> WallEntryFollowers(SiegeSector sector, bool held) =>
        _siegeManeuvers.Where(pair => pair.Value is { Crossing: false, Engine: { } engine } order && order.EntryHeld == held
            && SiegeOrders.SectorOf(World, engine.Dock) == sector && IsActiveAssault(World.Squads[pair.Key], order, sector));

    private IEnumerable<Squad> GateEntryFollowers() => _siegeManeuvers
        .Where(pair => pair.Value.EntryHeld && IsActiveAssault(World.Squads[pair.Key], pair.Value, SiegeSector.Gate))
        .Select(pair => World.Squads[pair.Key]);

    private void UpdateWallEntryControl(bool canOrder)
    {
        bool allowed = canOrder && _siegeSector != SiegeSector.Gate;
        var lanes = allowed ? WallEntryFollowers(_siegeSector, held: true)
            .GroupBy(pair => pair.Value.Engine!.Dock.Y.FloorToInt()).OrderBy(lane => lane.Key).ToArray() : [];
        int queued = allowed && lanes.Length == 0 ? WallEntryFollowers(_siegeSector, held: false).Count() : 0;
        bool multiple = lanes.Length > 1;
        bool hasHeld = lanes.Length > 0;
        int heldAtGate = canOrder && _siegeSector == SiegeSector.Gate ? GateEntryFollowers().Count() : 0;
        bool visible = hasHeld || queued > 0 || heldAtGate > 0;
        if (_wallEntryButton.Visible != visible || _wallEntryPicker.Visible != multiple || _wallEntryForecast.Visible != hasHeld)
            _siegePanel!.CallDeferred(Control.MethodName.ResetSize);

        _wallEntryButton.Visible = visible;
        _wallEntryPicker.Visible = multiple;
        _wallEntryForecast.Visible = hasHeld;
        if (!hasHeld)
        {
            _wallEntryPicker.Clear();
            _wallEntryRow = null;
            _wallEntryLanding = null;
            if (heldAtGate > 0)
            {
                _wallEntryButton.Text = Loc.F("후속대 {0}개 성문 진입 재개", heldAtGate);
                _wallEntryButton.TooltipText = Loc.T("성문 앞에 재집결한 후속대를 안으로 보냅니다.");
            }
            else if (visible)
            {
                _wallEntryButton.Text = Loc.F("후속대 {0}개 진입 보류", queued);
                _wallEntryButton.TooltipText = Loc.T("아직 다리에 오르지 않은 부대가 집결지에서 기다린다.");
            }
            return;
        }

        int previous = _wallEntryPicker.Selected >= 0 ? _wallEntryPicker.GetSelectedId() : -1;
        int selected = 0;
        var landings = new SiegeWallLanding[lanes.Length];
        for (int i = 0; i < lanes.Length; i++)
        {
            int row = lanes[i].Key;
            if (row == previous)
                selected = i;
            landings[i] = SiegeOrders.InspectWallLanding(World, row);
            SiegeEngine engine = lanes[i].MinBy(pair => pair.Value.Engine!.Id).Value.Engine!;
            string label = Loc.F("{0}, 수비대 {1}명", EngineDisplayName(engine), landings[i].VisibleDefenders);
            if (i == _wallEntryPicker.ItemCount)
                _wallEntryPicker.AddItem(label, row);
            else
            {
                _wallEntryPicker.SetItemId(i, row);
                if (_wallEntryPicker.GetItemText(i) != label)
                    _wallEntryPicker.SetItemText(i, label);
            }
        }

        for (int i = _wallEntryPicker.ItemCount - 1; i >= lanes.Length; i--)
            _wallEntryPicker.RemoveItem(i);
        if (_wallEntryPicker.Selected != selected)
            _wallEntryPicker.Select(selected);

        var lane = lanes[selected];
        SiegeWallLanding landing = landings[selected];
        _wallEntryRow = lane.Key;
        _wallEntryLanding = landing;
        _wallEntryDocked = lane.Any(pair => pair.Value.Engine!.State == SiegeEngineState.Docked);
        _wallEntryForecast.Text = Loc.F("진입 지점 주변에 아군 {0}개 부대, 확인된 수비대 {1}명", landing.FriendlySquads, landing.VisibleDefenders);
        if (!_wallEntryDocked)
            _wallEntryForecast.Text += "\n" + Loc.T("장비가 성벽에 닿으면 진입합니다.");
        _wallEntryButton.Text = Loc.F("후속대 {0}개 진입 재개", lane.Count());
        _wallEntryButton.TooltipText = Loc.T("보류한 부대가 기존 순서대로 이 성벽을 건넌다.");
    }

    private void DrawWallEntryPreview()
    {
        if (!_wallEntryForecast.Visible || _wallEntryLanding is not { } landing)
            return;

        Color tint = landing.VisibleDefenders > 0 || landing.FriendlySquads > 0 ? UiPalette.GoldHi : UiPalette.CreamLo;
        if (!_wallEntryDocked)
            tint = UiPalette.CreamLo;
        Vector2 from = ToPixels(landing.InsideEdge);
        Vector2 to = ToPixels(landing.Landing);
        DrawDashedLine(from, to, tint, 1.5f / _zoom, 5f);
        DrawArc(to, 6f / _zoom, 0, Mathf.Tau, 16, tint, 1.5f / _zoom);
    }

    private void ToggleWallEntry()
    {
        if (_session is not { Ready: true, AcceptsInput: true } || LocalSide != 0 || !World.IsSiege || World.IsOver
            || !_wallEntryButton.Visible)
            return;

        if (_siegeSector == SiegeSector.Gate)
        {
            Squad[] staged = GateEntryFollowers().ToArray();
            int issued = staged.Length > 0 ? IssueSiegeAssault(staged, SiegeSector.Gate) : 0;
            if (issued > 0)
            {
                _swallowLeft = true;
                _lastOrder = Loc.F("후속대 {0}개가 진입을 재개한다", issued);
            }
            UpdateSiegePanel();
            return;
        }

        bool resume = _wallEntryRow.HasValue;
        int[] followers = WallEntryFollowers(_siegeSector, held: resume)
            .Where(pair => !resume || pair.Value.Engine!.Dock.Y.FloorToInt() == _wallEntryRow)
            .Select(pair => pair.Key).ToArray();
        if (followers.Length == 0)
        {
            UpdateSiegePanel();
            return;
        }

        foreach (int id in followers)
            _siegeManeuvers[id] = _siegeManeuvers[id] with { EntryHeld = !resume };

        _swallowLeft = true;
        _lastOrder = resume ? Loc.F("후속대 {0}개가 진입을 재개한다", followers.Length)
            : Loc.F("후속대 {0}개가 집결지에서 기다린다", followers.Length);
        UpdateSiegePanel();
    }

    private IEnumerable<Squad> BridgeheadCandidates(IReadOnlyList<Squad> selected) =>
        (selected.Count == 0 ? World.Squads.Where(squad => squad.Order == SquadOrderKind.Hold) : selected)
        .Where(squad => !_queue.Has(squad.Id) && !_siegeManeuvers.ContainsKey(squad.Id));

    private static bool SameBridgeheadPosts(SiegeBridgeheadRoute first, SiegeBridgeheadRoute second)
    {
        if (first.Advances.Count != second.Advances.Count)
            return false;

        for (int i = 0; i < first.Advances.Count; i++)
        {
            SiegeBridgeheadAdvance a = first.Advances[i];
            SiegeBridgeheadAdvance b = second.Advances[i];
            if (a.Squad.Id != b.Squad.Id || a.Destination != b.Destination)
                return false;
        }
        return true;
    }

    private static string BridgeheadRouteName(SiegeBridgeheadDirection direction) => direction switch
    {
        SiegeBridgeheadDirection.North => Loc.T("북쪽 옆길"),
        SiegeBridgeheadDirection.South => Loc.T("남쪽 옆길"),
        _ => Loc.T("정면 진격"),
    };

    private void UpdateBridgehead(bool canOrder, IReadOnlyList<Squad> selected)
    {
        bool refresh = !ReferenceEquals(_bridgeheadWorld, World) || _bridgeheadSector != _siegeSector
            || World.Tick - _bridgeheadTick >= 5 || !_bridgeheadSelection.SequenceEqual(selected.Select(squad => squad.Id));
        if (canOrder && refresh)
        {
            if (_bridgeheadWorld != World || _bridgeheadSector != _siegeSector)
                _bridgeheadPreview = null;
            _bridgeheadWorld = World;
            _bridgeheadTick = World.Tick;
            _bridgeheadSector = _siegeSector;
            _bridgeheadSelection.Clear();
            _bridgeheadSelection.AddRange(selected.Select(squad => squad.Id));
            Squad[] candidates = BridgeheadCandidates(selected).Where(squad => SiegeOrders.AtBridgehead(World, squad, _siegeSector)).ToArray();
            Array.Clear(_bridgeheadPlans);
            if (candidates.Length > 0)
            {
                foreach (SiegeBridgeheadDirection direction in BridgeheadDirections)
                {
                    SiegeBridgeheadRoute plan = SiegeOrders.PlanBridgeheadRoute(World, _siegeSector, candidates, _bridgeheadRoute, direction);
                    if (plan.Advances.Count > 0 && !_bridgeheadPlans.Any(other => other is not null && SameBridgeheadPosts(other, plan)))
                        _bridgeheadPlans[(int)direction] = plan;
                }
            }
        }

        _bridgeheadControls.Visible = canOrder && _bridgeheadPlans.Any(plan => plan is not null);
        if (!_bridgeheadControls.Visible)
            return;

        _bridgeheadForecast.Visible = _siegeSector == SiegeSector.Gate;
        if (_bridgeheadForecast.Visible)
        {
            int followers = _siegeManeuvers.Count(pair => !pair.Value.EntryHeld && IsActiveAssault(World.Squads[pair.Key], pair.Value, _siegeSector));
            _bridgeheadForecast.Text = followers == 0 ? Loc.T("이 길로 들어오는 후속 부대 없음") : Loc.F("후속 부대 {0}개 진입 중", followers);
        }
        int largest = _bridgeheadPlans.Max(plan => plan?.Advances.Count ?? 0);
        foreach (SiegeBridgeheadDirection direction in BridgeheadDirections)
        {
            Button button = _bridgeheadButtons[(int)direction];
            SiegeBridgeheadRoute? plan = _bridgeheadPlans[(int)direction];
            button.Visible = plan is not null;
            if (plan is null)
                continue;

            string name = BridgeheadRouteName(direction);
            if (plan.Advances.Count < largest)
                name = Loc.F("{0} ({1}개 부대)", name, plan.Advances.Count);
            button.Text = Loc.F("{0}, 약 {1}초, 적 {2}명", name, plan.Seconds, plan.VisibleDefenders);
            int ready = plan.Advances.Sum(advance => advance.Squad.Alive);
            button.TooltipText = Loc.F("선봉 {0}명, 진격로에서 보이는 수비대 {1}명", ready, plan.VisibleDefenders)
                + "\n" + Loc.T("성벽을 다 건넌 부대만 전진해 후속대가 들어올 자리를 비운다.");
        }
    }

    private void AdvanceBridgehead(SiegeBridgeheadDirection direction)
    {
        if (_session is not { Ready: true, AcceptsInput: true } || LocalSide != 0 || !World.IsSiege || World.IsOver
            || _bridgeheadPlans[(int)direction] is not { } shown)
            return;

        Squad[] selected = OwnSelected().ToArray();
        if (_selectedSquads.Count != 0 && selected.Length == 0)
            return;

        SiegeBridgeheadRoute current = SiegeOrders.PlanBridgeheadRoute(World, _siegeSector,
            BridgeheadCandidates(selected), _bridgeheadRoute, direction);
        if (!SameBridgeheadPosts(shown, current) || current.VisibleDefenders != shown.VisibleDefenders)
        {
            _bridgeheadTick = int.MinValue / 2;
            UpdateSiegePanel();
            return;
        }

        foreach (SiegeBridgeheadAdvance advance in current.Advances)
            Give(advance.Squad.Id, new[] { QueuedStep.MoveTo(advance.Destination) }, append: false);

        _swallowLeft = true;
        _moveTargetSquads.Clear();
        _bridgeheadTick = int.MinValue / 2;
        _lastOrder = Loc.F("선봉 {0}개 부대가 성 안으로 전진한다", current.Advances.Count);
        UpdateSiegePanel();
    }

    private void PreviewBridgehead(SiegeBridgeheadDirection? direction)
    {
        _bridgeheadPreview = direction;
        QueueRedraw();
    }

    private void DrawBridgeheadPreview()
    {
        if (!_bridgeheadControls.Visible || _bridgeheadPreview is not { } direction
            || _bridgeheadPlans[(int)direction] is not { } plan)
            return;

        Color tint = plan.VisibleDefenders > 0 ? UiPalette.GoldHi : UiPalette.Jade;
        foreach (SiegeBridgeheadAdvance advance in plan.Advances)
        {
            Vector2 from = ToPixels(advance.Squad.Anchor);
            foreach (FixVec2 step in advance.Path)
            {
                Vector2 to = ToPixels(step);
                DrawDashedLine(from, to, tint, 1.5f / _zoom, 5f);
                from = to;
            }
            DrawArc(from, 6f / _zoom, 0, Mathf.Tau, 16, tint, 1.5f / _zoom);
        }
    }
}
