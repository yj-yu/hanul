using System.Globalization;
using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Command;
using Hanul.Sim.Battle;

namespace Hanul.Client;

public partial class BattleScene
{
    private readonly record struct PendingOrderRow(int Squad, int Count, QueuedStepKind First, QueuedStepKind? Second, QueuedStepKind? Third);

    private readonly List<PendingOrderRow> _pendingOrderRows = new();
    private readonly List<PendingOrderRow> _drawnPendingOrderRows = new();
    private VBoxContainer? _orderReview;
    private Button? _orderReviewToggle;
    private ScrollContainer? _orderReviewDetails;
    private VBoxContainer? _orderReviewRows;
    private bool _orderReviewExpanded;

    private Control BuildOrderReview()
    {
        _orderReview = new VBoxContainer
        {
            Name = "BattleOrderReview",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false,
        };
        _orderReview.AddThemeConstantOverride("separation", 3);
        var toolbar = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End, MouseFilter = Control.MouseFilterEnum.Ignore };
        toolbar.AddThemeConstantOverride("separation", 5);
        _orderReview.AddChild(toolbar);

        _orderReviewToggle = HotkeyButtons.Make(string.Empty);
        _orderReviewToggle.Name = "BattleOrderReviewCaption";
        _orderReviewToggle.ToggleMode = true;
        _orderReviewToggle.TooltipText = Loc.T("부대별 대기 명령 보기");
        _orderReviewToggle.Pressed += () =>
        {
            _orderReviewExpanded = !_orderReviewExpanded;
            UpdateOrderBar();
        };
        toolbar.AddChild(_orderReviewToggle);

        Button cancel = HotkeyButtons.Make(Loc.T("대기 명령 취소"));
        cancel.Name = "CancelBattlePendingOrders";
        cancel.TooltipText = Loc.T("이미 움직이는 부대는 계속 이동합니다. 선택한 부대의 다음 명령을 취소합니다.");
        cancel.Pressed += () => CancelBattlePendingOrders();
        toolbar.AddChild(cancel);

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
        _orderReviewDetails.AddChild(_orderReviewRows);
        _orderReview.AddChild(_orderReviewDetails);
        return _orderReview;
    }

    // Siege maneuvers and reinforcement posts have their own orders and may add steps when their conditions change.
    private bool CanReviewOrders(Squad squad) =>
        (!_siegeManeuvers.TryGetValue(squad.Id, out SiegeManeuver order) || order.EnteringGate) && !_siegeReserves.ContainsKey(squad.Id);

    private bool CanReviewSelectedOrders() =>
        _session is { Ready: true, AcceptsInput: true } && !MoveTargeting && !World.IsOver;

    private void UpdateOrderReview()
    {
        if (_orderReview is null)
            return;

        _pendingOrderRows.Clear();
        int orders = 0;
        if (CanReviewSelectedOrders())
        {
            foreach (Squad squad in OwnSelected().Where(CanReviewOrders))
            {
                using IEnumerator<QueuedStep> waiting = _queue.PendingOrders(squad.Id).GetEnumerator();
                if (!waiting.MoveNext())
                    continue;

                QueuedStepKind first = waiting.Current.Kind;
                QueuedStepKind? second = null;
                QueuedStepKind? third = null;
                int count = 1;
                while (waiting.MoveNext())
                {
                    count++;
                    if (count == 2)
                        second = waiting.Current.Kind;
                    else if (count == 3)
                        third = waiting.Current.Kind;
                }

                orders += count;
                _pendingOrderRows.Add(new PendingOrderRow(squad.Id, count, first, second, third));
            }
        }

        int squadsWithOrders = _pendingOrderRows.Count;
        _orderReview.Visible = squadsWithOrders > 0;
        if (!_orderReview.Visible)
        {
            _orderReviewExpanded = false;
            _orderReviewDetails!.Hide();
            _drawnPendingOrderRows.Clear();
            return;
        }

        string summary = squadsWithOrders > 1
            ? Loc.F("대기 명령이 있는 부대 {0}개", squadsWithOrders) : Loc.F("대기 중인 명령 {0}건", orders);
        _orderReviewToggle!.Text = summary + (_orderReviewExpanded ? " ▴" : " ▾");
        _orderReviewToggle.SetPressedNoSignal(_orderReviewExpanded);
        _orderReviewDetails!.Visible = _orderReviewExpanded;
        if (_orderReviewExpanded && !_pendingOrderRows.SequenceEqual(_drawnPendingOrderRows))
        {
            RebuildPendingOrderRows();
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

        foreach (PendingOrderRow pending in _pendingOrderRows)
        {
            var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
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
                canceled |= _queue.CancelPendingOrders(squad.Id);
            }
        }

        if (canceled)
        {
            _lastOrder = singleSquad is { } id ? Loc.F("{0}번 부대의 대기 명령을 취소했습니다.", ReliefSquadNumber(id))
                : Loc.T("대기 중인 전투 명령을 취소했습니다.");
            UpdateOrderBar();
        }
    }

    private void DrawQueuedAttack(QueuedStep step, Vector2 from, Rect2 view, float px, bool selected)
    {
        if ((uint)step.TargetSquadId >= (uint)World.Squads.Count)
            return;
        Squad target = World.Squads[step.TargetSquadId];
        if (!target.IsFighting || Unseen(target))
            return;

        Vector2 foe = SquadCentre(target);
        if (selected)
            DrawDashedLine(from, foe, RouteOutline, 3.5f * px, 4);
        Color color = new(EnemyHover, selected ? 1f : 0.7f);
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
            if (view.HasPoint(next))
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
