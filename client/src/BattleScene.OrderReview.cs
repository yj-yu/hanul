using System.Globalization;
using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Command;
using Hanul.Sim.Battle;

namespace Hanul.Client;

public partial class BattleScene
{
    private HBoxContainer? _orderReview;
    private Label? _orderReviewCaption;

    private Control BuildOrderReview()
    {
        _orderReview = new HBoxContainer
        {
            Name = "BattleOrderReview",
            Alignment = BoxContainer.AlignmentMode.End,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false,
        };
        _orderReview.AddThemeConstantOverride("separation", 5);
        _orderReviewCaption = Widgets.Text(string.Empty, TextStyle.Overlay, Vector2.Zero, color: UiPalette.Sky);
        _orderReviewCaption.Name = "BattleOrderReviewCaption";
        _orderReviewCaption.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        _orderReview.AddChild(_orderReviewCaption);

        Button cancel = HotkeyButtons.Make(Loc.T("대기 명령 취소"));
        cancel.Name = "CancelBattlePendingOrders";
        cancel.TooltipText = Loc.T("이미 움직이는 부대는 계속 이동합니다. 선택한 부대의 다음 명령을 취소합니다.");
        cancel.Pressed += CancelBattlePendingOrders;
        _orderReview.AddChild(cancel);
        return _orderReview;
    }

    // Siege maneuvers and reinforcement posts have their own orders and may add steps when their conditions change.
    private bool CanReviewOrders(Squad squad) =>
        (!_siegeManeuvers.TryGetValue(squad.Id, out SiegeManeuver order) || order.EnteringGate) && !_siegeReserves.ContainsKey(squad.Id);

    private void UpdateOrderReview()
    {
        if (_orderReview is null)
            return;

        int squadsWithOrders = 0;
        int orders = 0;
        if (_session is { Ready: true, AcceptsInput: true } && !MoveTargeting && !World.IsOver)
        {
            foreach (Squad squad in OwnSelected().Where(CanReviewOrders))
            {
                int waiting = _queue.PendingOrders(squad.Id).Count();
                if (waiting == 0)
                    continue;

                squadsWithOrders++;
                orders += waiting;
            }
        }

        _orderReview.Visible = squadsWithOrders > 0;
        if (_orderReview.Visible)
        {
            _orderReviewCaption!.Text = squadsWithOrders > 1
                ? Loc.F("대기 명령이 있는 부대 {0}개", squadsWithOrders) : Loc.F("대기 중인 명령 {0}건", orders);
        }
    }

    private void CancelBattlePendingOrders()
    {
        if (_session is not { Ready: true, AcceptsInput: true } || MoveTargeting || World.IsOver)
            return;

        bool canceled = false;
        foreach (Squad squad in OwnSelected().Where(CanReviewOrders))
            canceled |= _queue.CancelPendingOrders(squad.Id);

        if (canceled)
        {
            _lastOrder = Loc.T("대기 중인 전투 명령을 취소했습니다.");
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
