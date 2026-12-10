using System.Globalization;
using Godot;
using Hanul.Client.KeyMap;
using Hanul.Client.Ui;
using Hanul.Shared.Command;
using Hanul.Sim.Battle;
using Hanul.Sim.Numerics;

namespace Hanul.Client;

public partial class BattleScene
{
    private readonly record struct PendingMove(int Squad, int Index, FixVec2 Destination);
    private readonly record struct PendingOrderRow(int Squad, int Count, QueuedStepKind First, QueuedStepKind? Second,
        QueuedStepKind? Third, PendingMove? NextMove);

    private readonly List<PendingOrderRow> _pendingOrderRows = new();
    private readonly List<PendingOrderRow> _drawnPendingOrderRows = new();
    private PanelContainer? _orderReviewPlate;
    private VBoxContainer? _orderReview;
    private Button? _orderReviewToggle;
    private Button? _orderReviewCancel;
    private Label? _queuedMarchWarning;
    private Button? _routeDetailToggle;
    private Button? _nextWaypointButton;
    private const int CompactRouteLimit = 6;
    private int _selectedRouteCount;
    private bool _showDetailedRoutes;
    private bool CompactBattleRoutes => !_showDetailedRoutes && _selectedRouteCount > CompactRouteLimit;
    private ScrollContainer? _orderReviewDetails;
    private VBoxContainer? _orderReviewRows;
    private bool _orderReviewExpanded;
    private PendingMove? _viewedPendingMove;
    private ulong _viewPendingMoveUntil;

    private Control BuildOrderReview()
    {
        var plate = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        plate.AddThemeStyleboxOverride("panel", UiKit.Box("panel_glass", 3));
        _orderReviewPlate = plate;
        _orderReview = new VBoxContainer
        {
            Name = "BattleOrderReview",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false,
        };
        plate.AddChild(_orderReview);
        _orderReview.AddThemeConstantOverride("separation", 3);
        var toolbar = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End, MouseFilter = Control.MouseFilterEnum.Ignore };
        toolbar.AddThemeConstantOverride("separation", 5);
        _orderReview.AddChild(toolbar);

        _queuedMarchWarning = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiPalette.GoldHi);
        _queuedMarchWarning.Name = "BattleQueuedMarchWarning";
        _queuedMarchWarning.HorizontalAlignment = HorizontalAlignment.Right;
        _queuedMarchWarning.Hide();
        _orderReview.AddChild(_queuedMarchWarning);

        _orderReviewToggle = HotkeyButtons.Make(string.Empty, keyCaption: Hotkeys.Caption("battle.orders"));
        _orderReviewToggle.Name = "BattleOrderReviewCaption";
        _orderReviewToggle.ToggleMode = true;
        _orderReviewToggle.TooltipText = Loc.T("부대별 대기 명령 보기") + $"  [{Hotkeys.Caption("battle.orders")}]";
        _orderReviewToggle.Pressed += ToggleOrderReview;
        toolbar.AddChild(_orderReviewToggle);

        Button cancel = HotkeyButtons.Make(Loc.T("대기 명령 취소"));
        cancel.Name = "CancelBattlePendingOrders";
        cancel.TooltipText = Loc.T("이미 움직이는 부대는 계속 이동합니다. 선택한 부대의 다음 명령을 취소합니다.");
        cancel.Pressed += () => CancelBattlePendingOrders();
        toolbar.AddChild(cancel);
        _orderReviewCancel = cancel;

        _routeDetailToggle = HotkeyButtons.Make(Loc.T("경로 요약"));
        _routeDetailToggle.Name = "BattleRouteDetail";
        _routeDetailToggle.ToggleMode = true;
        _routeDetailToggle.TooltipText = Loc.T("선택한 부대의 전체 경로와 대표 경로를 전환합니다.");
        _routeDetailToggle.Pressed += () =>
        {
            _showDetailedRoutes = !_showDetailedRoutes;
            UpdateOrderBar();
        };
        toolbar.AddChild(_routeDetailToggle);

        _orderReviewDetails = new ScrollContainer
        {
            Name = "BattlePendingOrdersBySquad",
            CustomMinimumSize = new Vector2(316f, 0f),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            Visible = false,
        };
        Widgets.StyleVerticalScroll(_orderReviewDetails);
        _orderReviewRows = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
        _orderReviewRows.AddThemeConstantOverride("separation", 3);
        var scrollContent = new MarginContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore };
        scrollContent.AddThemeConstantOverride("margin_right", 9);
        scrollContent.AddChild(_orderReviewRows);
        _orderReviewDetails.AddChild(scrollContent);
        _orderReview.AddChild(_orderReviewDetails);

        _nextWaypointButton = HotkeyButtons.Make(Loc.T("다음 경유지"), keyCaption: Hotkeys.Caption("battle.next_waypoint"));
        _nextWaypointButton.Name = "BattleNextWaypoint";
        _nextWaypointButton.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
        _nextWaypointButton.TooltipText = Loc.T("선택한 부대의 다음 예약 경유지를 차례로 전장에서 봅니다.");
        _nextWaypointButton.Pressed += CyclePendingMove;
        _orderReview.AddChild(_nextWaypointButton);
        return plate;
    }

    // Siege maneuvers and reinforcement posts have their own orders and may add steps when their conditions change.
    private bool CanReviewOrders(Squad squad) =>
        (!_siegeManeuvers.TryGetValue(squad.Id, out SiegeManeuver order) || order.EnteringGate) && !_siegeReserves.ContainsKey(squad.Id);

    private bool CanReviewSelectedOrders() =>
        _session is { Ready: true, AcceptsInput: true } && !MoveTargeting && !World.IsOver;

    private void UpdateOrderReview(int moving)
    {
        if (_orderReview is null || _orderReviewPlate is null)
            return;

        _pendingOrderRows.Clear();
        int orders = 0;
        if (CanReviewSelectedOrders())
        {
            foreach (Squad squad in OwnSelected().Where(CanReviewOrders))
            {
                if (ReadPendingOrder(squad.Id) is { } row)
                {
                    orders += row.Count;
                    _pendingOrderRows.Add(row);
                }
            }
        }

        if (_viewedPendingMove is { } move && !_pendingOrderRows.Any(row => row.NextMove == move))
        {
            ClearBattleInspection();
        }

        int squadsWithOrders = _pendingOrderRows.Count;
        bool show = _commandMode && CanReviewSelectedOrders() && (moving > 0 || squadsWithOrders > 0);
        _orderReview.Visible = show;
        _orderReviewPlate.Visible = show;
        if (!_orderReview.Visible)
        {
            _orderReviewExpanded = false;
            _orderReviewDetails!.Hide();
            _drawnPendingOrderRows.Clear();
            _queuedMarchForecast = null;
            return;
        }

        if (squadsWithOrders == 0)
            _orderReviewExpanded = false;
        string summary = Loc.F("이동 {0}개, 예약 {1}건 ({2}개 부대)", moving, orders, squadsWithOrders);
        _orderReviewToggle!.Text = summary + (squadsWithOrders == 0 ? string.Empty : _orderReviewExpanded ? " ▴" : " ▾");
        _orderReviewToggle.Disabled = squadsWithOrders == 0;
        _orderReviewToggle.SetPressedNoSignal(_orderReviewExpanded);
        _orderReviewCancel!.Visible = squadsWithOrders > 0;
        _routeDetailToggle!.Visible = _selectedRouteCount > CompactRouteLimit;
        _routeDetailToggle.SetPressedNoSignal(_showDetailedRoutes);
        _routeDetailToggle.Text = _showDetailedRoutes ? Loc.T("전체 경로") : Loc.T("경로 요약");
        _orderReviewDetails!.Visible = _orderReviewExpanded;
        _nextWaypointButton!.Visible = _orderReviewExpanded && _pendingOrderRows.Any(row => row.NextMove.HasValue);
        UpdateQueuedMarchForecast();
        string? warning = _queuedMarchForecast?.Warning;
        _queuedMarchWarning!.Visible = warning is not null;
        _queuedMarchWarning.Text = warning ?? string.Empty;

        if (_orderReviewExpanded && !_pendingOrderRows.SequenceEqual(_drawnPendingOrderRows))
        {
            RebuildPendingOrderRows();
        }
    }

    private void PositionOrderReview()
    {
        if (_orderReviewPlate is not { Visible: true } plate || _orderPlate is null)
        {
            return;
        }

        Vector2 size = plate.GetCombinedMinimumSize();
        if (plate.Size != size)
        {
            plate.Size = size;
        }
        float right = _commandPlate is { Visible: true } command ? command.Position.X - 5f : 637f;
        plate.Position = new Vector2(Mathf.Max(4f, right - size.X), _orderPlate.Position.Y - size.Y - 4f);
    }

    private PendingOrderRow? ReadPendingOrder(int squad)
    {
        int count = 0;
        QueuedStepKind? first = null, second = null, third = null;
        PendingMove? nextMove = null;
        foreach (QueuedStep step in _queue.PendingOrders(squad))
        {
            count++;
            switch (count)
            {
                case 1: first = step.Kind; break;
                case 2: second = step.Kind; break;
                case 3: third = step.Kind; break;
            }
            if (nextMove is null && step.Kind == QueuedStepKind.Move)
            {
                nextMove = new PendingMove(squad, count, step.Target);
            }
        }

        return first is { } kind ? new PendingOrderRow(squad, count, kind, second, third, nextMove) : null;
    }

    private void ToggleOrderReview()
    {
        if (!_commandMode || !CanReviewSelectedOrders())
            return;

        UpdateOrderBar();
        if (_pendingOrderRows.Count == 0)
            return;

        _orderReviewExpanded = !_orderReviewExpanded;
        UpdateOrderBar();
    }

    private void CyclePendingMove()
    {
        if (!_commandMode || !CanReviewSelectedOrders())
            return;

        UpdateOrderBar();
        int count = _pendingOrderRows.Count;
        int current = _viewedPendingMove is { } viewed ? _pendingOrderRows.FindIndex(row => row.NextMove == viewed) : -1;
        for (int step = 1; step <= count; step++)
        {
            if (_pendingOrderRows[(current + step) % count].NextMove is not { } move)
                continue;

            LocatePendingMove(move, _queue);
            if (_orderReviewExpanded && _orderReviewRows!.GetNodeOrNull<Control>($"QueuedSquad{move.Squad}") is { } row)
                _orderReviewDetails!.EnsureControlVisible(row);
            return;
        }
    }

    private bool CloseOrderReview()
    {
        if (!_orderReviewExpanded)
            return false;

        _orderReviewExpanded = false;
        UpdateOrderBar();
        return true;
    }

    private void RebuildPendingOrderRows()
    {
        foreach (Node child in _orderReviewRows!.GetChildren())
        {
            _orderReviewRows.RemoveChild(child);
            child.QueueFree();
        }

        OrderQueue shownQueue = _queue;
        foreach (PendingOrderRow pending in _pendingOrderRows)
        {
            var row = new HBoxContainer { Name = $"QueuedSquad{pending.Squad}", MouseFilter = Control.MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", 7);
            var description = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
            description.AddThemeConstantOverride("separation", 0);
            Squad squad = World.Squads[pending.Squad];
            string name = Loc.F("{0}번 부대 {1}", ReliefSquadNumber(squad.Id), Loc.Of(World.UnitTypeOf(squad).Names));
            Label title = Widgets.Text(name, TextStyle.Small, Vector2.Zero, color: UiPalette.Cream);
            title.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            description.AddChild(title);
            var steps = new List<string> { PendingStepName(pending.First) };
            if (pending.Second is { } second)
                steps.Add(PendingStepName(second));
            if (pending.Third is { } third)
                steps.Add(PendingStepName(third));
            string preview = string.Join(" → ", steps);
            if (pending.Count > steps.Count)
                preview += " " + Loc.F("외 {0}건", pending.Count - steps.Count);
            Label sequence = Widgets.Text(preview, TextStyle.Small, Vector2.Zero, color: UiPalette.Sky);
            sequence.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            description.AddChild(sequence);
            row.AddChild(description);

            if (pending.NextMove is { } move)
            {
                Button locate = HotkeyButtons.Make(Loc.T("다음 이동 위치"), "map");
                locate.Name = $"LocateQueuedSquadMove{squad.Id}";
                locate.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
                locate.TooltipText = Loc.F("{0}번째 예약 명령의 이동 위치를 전장에서 봅니다.", move.Index);
                locate.Pressed += () => LocatePendingMove(move, shownQueue);
                row.AddChild(locate);
            }

            Button cancel = HotkeyButtons.Make(Loc.T("취소"));
            cancel.Name = $"CancelQueuedSquad{squad.Id}";
            cancel.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            cancel.TooltipText = Loc.T("이 부대에 예약된 명령을 취소합니다. 진행 중인 이동은 계속합니다.");
            cancel.Pressed += () => CancelBattlePendingOrders(squad.Id);
            row.AddChild(cancel);
            _orderReviewRows.AddChild(row);
        }

        _orderReviewDetails!.CustomMinimumSize = new Vector2(316, Math.Min(_pendingOrderRows.Count, 3) * 32f);
        _drawnPendingOrderRows.Clear();
        _drawnPendingOrderRows.AddRange(_pendingOrderRows);
    }

    private void LocatePendingMove(PendingMove move, OrderQueue shownQueue)
    {
        if (_queue != shownQueue || !CanReviewSelectedOrders()
            || !OwnSelected().Any(squad => squad.Id == move.Squad && CanReviewOrders(squad))
            || ReadPendingOrder(move.Squad)?.NextMove != move)
        {
            UpdateOrderBar();
            return;
        }

        _swallowLeft = true;
        InspectBattlePoint(ToPixels(move.Destination));
        _viewedPendingMove = move;
        _viewPendingMoveUntil = Time.GetTicksMsec() + 2500;
    }

    private PendingMove? VisiblePendingMove =>
        _viewedPendingMove is { } move && _viewPendingMoveUntil > Time.GetTicksMsec() ? move : null;

    private void DrawLocatedPendingMove(Rect2 view)
    {
        if (_resultShown || VisiblePendingMove is not { } move)
        {
            return;
        }

        Vector2 at = PresentedBattleFoot(ToPixels(move.Destination));
        if (view.HasPoint(at))
        {
            float unit = 1f / _zoom;
            DrawCircle(at, 7f * unit, UiPalette.Ink, filled: false, width: 3f * unit);
            DrawCircle(at, 7f * unit, UiPalette.GoldHi, filled: false, width: 1.2f * unit);
            DrawMarchTag(at, Loc.F("{0}번 부대의 {1}번째 명령", ReliefSquadNumber(move.Squad), move.Index),
                UiPalette.GoldHi, unit, -26f);
        }
    }

    private static string PendingStepName(QueuedStepKind kind) => kind switch
    {
        QueuedStepKind.Attack => Loc.T("공격"),
        QueuedStepKind.Hold => Loc.T("정지"),
        QueuedStepKind.Face => Loc.T("방향 전환"),
        _ => Loc.T("이동"),
    };

    private void CancelBattlePendingOrders(int? singleSquad = null)
    {
        if (!CanReviewSelectedOrders())
            return;

        bool canceled = false;
        foreach (Squad squad in OwnSelected().Where(CanReviewOrders))
        {
            if (singleSquad is null || singleSquad == squad.Id)
            {
                if (_queue.CancelPendingOrders(squad.Id))
                {
                    _fieldScreenPostings.Remove(squad.Id);
                    canceled = true;
                }
            }
        }

        if (canceled)
        {
            _lastOrder = singleSquad is { } id ? Loc.F("{0}번 부대의 대기 명령을 취소했습니다.", ReliefSquadNumber(id))
                : Loc.T("대기 중인 전투 명령을 취소했습니다.");
            UpdateOrderBar();
        }
    }

    private void DrawQueuedAttack(QueuedStep step, Vector2 from, Rect2 view, float px)
    {
        if ((uint)step.TargetSquadId >= (uint)World.Squads.Count)
            return;
        Squad target = World.Squads[step.TargetSquadId];
        if (!target.IsFighting || Unseen(target))
            return;

        Vector2 foe = SquadCentre(target);
        if (!OrderLegInView(from, foe, view))
            return;
        DrawDashedLine(from, foe, RouteOutline, 3.5f * px, 4);
        Color color = EnemyHover;
        DrawDashedLine(from, foe, color, 1.5f * px, 4);
        if (view.HasPoint(foe))
            DrawArrowHead(from, foe, color, px);
    }

    private void DrawOrderSequence(Squad squad, Vector2 origin, Rect2 view, float px, Color routeColor)
    {
        Vector2 current = _queue.Running(squad.Id) is { Kind: QueuedStepKind.Move } running
            ? PresentedBattleFoot(ToPixels(running.Target)) : origin;
        int index = 0;
        int stacked = 0;
        PendingMove? viewed = VisiblePendingMove;
        foreach (QueuedStep step in _queue.PendingOrders(squad.Id))
        {
            Vector2 next = current;
            if (step.Kind == QueuedStepKind.Move)
            {
                next = PresentedBattleFoot(ToPixels(step.Target));
            }
            else if (step.Kind == QueuedStepKind.Attack && (uint)step.TargetSquadId < (uint)World.Squads.Count)
            {
                Squad target = World.Squads[step.TargetSquadId];
                if (target.IsFighting && !Unseen(target))
                    next = SquadCentre(target);
            }

            if (next.DistanceSquaredTo(current) > 16 * px * px)
                stacked = 0;
            current = next;
            index++;
            if (view.HasPoint(next) && (step.Kind != QueuedStepKind.Move
                || viewed != new PendingMove(squad.Id, index, step.Target)))
            {
                Color marker = step.Kind == QueuedStepKind.Attack ? EnemyHover : routeColor;
                string label = index.ToString(CultureInfo.InvariantCulture);
                label = step.Kind switch
                {
                    QueuedStepKind.Attack => label + " " + Loc.T("공격"),
                    QueuedStepKind.Hold => label + " " + Loc.T("정지"),
                    QueuedStepKind.Face => label + " " + Loc.T("방향 전환"),
                    _ => label,
                };
                DrawMarchTag(next, label, marker, px, -16f - stacked * 13f);
            }
            stacked++;
        }
    }
}
