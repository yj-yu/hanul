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
    private bool _wallEntryResumeShown;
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

        _wallEntryButton = Widgets.Button(string.Empty, Vector2.Zero, Vector2.Zero, small: true, padding: 3);
        _wallEntryButton.Name = "WallEntryHold";
        _wallEntryButton.Hide();
        _wallEntryButton.Alignment = HorizontalAlignment.Left;
        _wallEntryButton.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _wallEntryButton.Pressed += ToggleWallEntry;
        panel.AddChild(_wallEntryButton);
    }

    private IEnumerable<int> WallEntryFollowers(SiegeSector sector, bool held) =>
        _siegeManeuvers.Where(pair => pair.Value is { Crossing: false } order && order.EntryHeld == held
            && IsActiveAssault(World.Squads[pair.Key], order, sector))
        .Select(pair => pair.Key);

    private void UpdateWallEntryControl(bool canOrder)
    {
        int held = 0, queued = 0;
        if (canOrder && _siegeSector != SiegeSector.Gate)
        {
            held = WallEntryFollowers(_siegeSector, held: true).Count();
            if (held == 0)
                queued = WallEntryFollowers(_siegeSector, held: false).Count();
        }

        bool visible = held + queued > 0;
        if (_wallEntryButton.Visible != visible)
        {
            _wallEntryButton.Visible = visible;
            _siegePanel!.CallDeferred(Control.MethodName.ResetSize);
        }
        if (!visible)
            return;

        _wallEntryResumeShown = held > 0;
        _wallEntryButton.Text = held > 0 ? Loc.F("후속대 {0}개 진입 재개", held) : Loc.F("후속대 {0}개 진입 보류", queued);
        _wallEntryButton.TooltipText = held > 0
            ? Loc.T("보류한 부대가 기존 순서대로 이 성벽을 건넌다.")
            : Loc.T("아직 다리에 오르지 않은 부대가 집결지에서 기다린다.");
    }

    private void ToggleWallEntry()
    {
        if (_session is not { Ready: true, AcceptsInput: true } || LocalSide != 0 || !World.IsSiege || World.IsOver
            || _siegeSector == SiegeSector.Gate || !_wallEntryButton.Visible)
            return;

        bool resume = _wallEntryResumeShown;
        int[] followers = WallEntryFollowers(_siegeSector, held: resume).ToArray();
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
            int followers = _siegeManeuvers.Count(pair => IsActiveAssault(World.Squads[pair.Key], pair.Value, _siegeSector));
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
