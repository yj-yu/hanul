using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Command;
using Hanul.Sim.Battle;
using Hanul.Sim.Numerics;

namespace Hanul.Client;

public partial class BattleScene
{
    private VBoxContainer? _fieldScreen;
    private Label _fieldScreenText = null!;
    private Button _fieldScreenDispatch = null!;
    private Button _fieldScreenTransfer = null!;
    private Label _fieldScreenTransferWarning = null!;
    private Label _fieldScreenArrivalText = null!;
    private FieldScreenTransfer? _fieldScreenTransferQuote;
    private int _fieldScreenTransferTick = -4;
    private FieldScreenApproach _fieldScreenTransferApproach;
    private FieldScreenPosting? _fieldScreenTransferSource;
    private int _fieldScreenTick = -1;
    private int _fieldScreenTarget = -1;
    private bool _fieldScreenMap;
    private FieldScreenPlan? _fieldScreenPlan;

    private Control BuildFieldScreen()
    {
        _fieldScreen = new VBoxContainer { Name = "FieldScreenWarning", Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _fieldScreenText = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiPalette.GoldHi);
        _fieldScreen.AddChild(_fieldScreenText);
        _fieldScreenArrivalText = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiPalette.CreamLo);
        _fieldScreenArrivalText.Name = "FieldScreenCoverageTiming";
        _fieldScreen.AddChild(_fieldScreenArrivalText);

        var actions = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End, MouseFilter = Control.MouseFilterEnum.Ignore };
        _fieldScreenDispatch = HotkeyButtons.Make(string.Empty);
        _fieldScreenDispatch.Name = "DispatchFieldScreen";
        _fieldScreenDispatch.Pressed += DispatchFieldScreen;
        actions.AddChild(_fieldScreenDispatch);
        _fieldScreenTransfer = HotkeyButtons.Make(string.Empty);
        _fieldScreenTransfer.Name = "TransferFieldScreenReserve";
        _fieldScreenTransfer.Pressed += TransferFieldScreen;
        actions.AddChild(_fieldScreenTransfer);

        Button square = HotkeyButtons.Make(Loc.T("방진으로 전환"));
        square.Name = "SquareAgainstFieldCharge";
        square.Pressed += () =>
        {
            if (ValidFieldScreenSelection() is { } target && QuoteFieldScreen(target) is not null)
                FormationSelected(FormationKind.Square);
            RefreshFieldScreen();
        };
        actions.AddChild(square);

        Button view = HotkeyButtons.Make(Loc.T("엄호 지점 보기"), "map");
        view.Name = "ViewFieldScreenPost";
        view.Pressed += () =>
        {
            RefreshFieldScreen();
            if (_fieldScreenPlan is { } live)
            {
                _fieldScreenPostingMap = false;
                _fieldScreenReturnMap = false;
                _fieldScreenMap = true;
                _swallowLeft = true;
                InspectBattlePoint(ToPixels(live.Approach.Post));
            }
        };
        actions.AddChild(view);
        _fieldScreen.AddChild(actions);
        _fieldScreenTransferWarning = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiPalette.Vermilion);
        _fieldScreenTransferWarning.Name = "FieldScreenTransferWarning";
        _fieldScreen.AddChild(_fieldScreenTransferWarning);
        return _fieldScreen;
    }

    private Squad? ValidFieldScreenSelection()
    {
        if (!_commandMode || _session is not { Ready: true, AcceptsInput: true } || World.IsSiege || World.IsOver
            || MoveTargeting || _selectedSquads.Count != 1)
        {
            return null;
        }

        int id = _selectedSquads.First();
        return World.Squads[id] is { IsFighting: true } squad && squad.Side == LocalSide ? squad : null;
    }

    private FieldScreenPlan? QuoteFieldScreen(Squad target) => BattlePlanner.PlanFieldScreen(World, target,
        id => !_fieldScreenPostings.ContainsKey(id) && !_queue.Has(id)
            && !_queue.IsWithdrawalGuard(id) && _aide?.Leads(id) != true);

    private void RefreshFieldScreen()
    {
        if (_fieldScreen is null)
            return;

        Squad? target = ValidFieldScreenSelection();
        int id = target?.Id ?? -1;
        if (_fieldScreenTarget != id)
            _fieldScreenMap = false;
        if (id != _fieldScreenTarget || World.Tick != _fieldScreenTick && World.Tick - _fieldScreenTick >= 4)
        {
            _fieldScreenPlan = target is null ? null : QuoteFieldScreen(target);
            _fieldScreenTarget = id;
            _fieldScreenTick = World.Tick;
        }

        RefreshFieldScreenPostings();
        _fieldScreen.Visible = target is not null && _fieldScreenPlan is not null;
        if (!_fieldScreen.Visible || _fieldScreenPlan is not { } plan)
            return;

        var arrival = FieldScreenArrival(plan.Approach);
        bool covered = arrival is { Seconds: { } seconds } && seconds <= Fix64.Max(Fix64.Zero, plan.Approach.EnemySeconds);
        UpdateFieldScreenArrival(plan.Approach, arrival, covered);
        _fieldScreenText.Text = plan.Approach.EnemySeconds <= Fix64.Zero ? Loc.T("기병이 엄호 지점에 닿았다.")
            : Loc.F("기병이 엄호 지점까지 약 {0}초", FieldScreenSeconds(plan.Approach.EnemySeconds));
        UpdateFieldScreenTransfer(plan.Approach, covered);
        if (!covered && !plan.CanDispatch && !_fieldScreenTransfer.Visible)
            _fieldScreenText.Text += "  " + Loc.T("제때 도착할 대기 보병이 없다.");
        _fieldScreenDispatch.Visible = plan.CanDispatch && !covered;
        if (_fieldScreenDispatch.Visible)
        {
            int reserve = ReliefSquadNumber(plan.Reserve);
            int eta = FieldScreenSeconds(plan.MarchSeconds);
            _fieldScreenDispatch.Text = arrival.HasValue
                ? Loc.F("{0}번 예비대 추가 투입 ({1}초)", reserve, eta)
                : Loc.F("{0}번 예비대 투입 ({1}초)", reserve, eta);
        }
    }

    private (int Reserve, Fix64? Seconds)? FieldScreenArrival(FieldScreenApproach approach)
    {
        (int Reserve, Fix64? Seconds)? best = null;
        foreach (var (id, order) in _fieldScreenPostings)
        {
            Squad reserve = World.Squads[id];
            if (order.Returning || order.Plan.Approach.Guarded != approach.Guarded || !reserve.IsFighting
                || !FieldScreenPostsMatch(order.Plan.Approach.Post, approach.Post))
                continue;

            Fix64? seconds = AtFieldScreenPost(reserve, approach.Post) ? Fix64.Zero
                : BattlePlanner.ForecastFieldScreenMarch(World, _queue, reserve, order.Plan.Approach.Post)?.Seconds;
            if (best is null || (seconds ?? Fix64.MaxValue) < (best.Value.Seconds ?? Fix64.MaxValue))
                best = (id, seconds);
        }
        return best;
    }

    private bool AtFieldScreenPost(Squad reserve, FixVec2 post) => reserve.State == SquadState.Steady
        && reserve.Order == SquadOrderKind.Hold && !_queue.Has(reserve.Id) && !World.Fires.IsBurning(post)
        && FieldScreenPostsMatch(reserve.Anchor, post);

    private bool FieldScreenCovered(FieldScreenApproach approach) => FieldScreenArrival(approach) is { Seconds: { } seconds }
        && seconds <= Fix64.Max(Fix64.Zero, approach.EnemySeconds);

    private void UpdateFieldScreenArrival(FieldScreenApproach approach, (int Reserve, Fix64? Seconds)? arrival, bool covered)
    {
        _fieldScreenArrivalText.Visible = arrival.HasValue;
        if (arrival is not { } screen)
            return;

        int number = ReliefSquadNumber(screen.Reserve);
        _fieldScreenArrivalText.AddThemeColorOverride("font_color", covered ? UiPalette.Jade : UiPalette.GoldHi);
        if (screen.Seconds is not { } seconds)
        {
            _fieldScreenArrivalText.Text = Loc.F("{0}번 예비대의 도착 시각을 알 수 없다.", number);
            return;
        }

        int arrivalSeconds = FieldScreenSeconds(seconds);
        int delay = arrivalSeconds - FieldScreenSeconds(Fix64.Max(Fix64.Zero, approach.EnemySeconds));
        if (covered)
        {
            _fieldScreenArrivalText.Text = seconds == Fix64.Zero
                ? Loc.F("{0}번 예비대가 엄호 지점에 있다.", number)
                : Loc.F("{0}번 예비대가 약 {1}초 뒤 도착한다.", number, arrivalSeconds);
        }
        else
        {
            _fieldScreenArrivalText.Text = delay > 0
                ? Loc.F("{0}번 예비대가 기병보다 약 {1}초 늦는다.", number, delay)
                : Loc.F("{0}번 예비대보다 기병이 조금 앞선다.", number);
        }
    }

    private void DispatchFieldScreen()
    {
        if (_fieldScreenPlan is not { CanDispatch: true } shown || !_fieldScreenDispatch.Visible
            || ValidFieldScreenSelection() is not { } target || QuoteFieldScreen(target) is not { CanDispatch: true } live
            || FieldScreenCovered(live.Approach) || live.Reserve != shown.Reserve || live.Approach.Guarded != shown.Approach.Guarded
            || live.Approach.Attacker != shown.Approach.Attacker || !FieldScreenPostsMatch(live.Approach.Post, shown.Approach.Post))
        {
            _fieldScreenTick = -4;
            RefreshFieldScreen();
            return;
        }

        Squad reserve = World.Squads[live.Reserve];
        var posting = new FieldScreenPosting(live, reserve.Anchor, reserve.Facing);
        IssueFieldScreen(posting);
    }

    private void UpdateFieldScreenTransfer(FieldScreenApproach approach, bool covered)
    {
        _fieldScreenPostings.TryGetValue(_fieldScreenPostingId, out var posting);
        if (posting != _fieldScreenTransferSource || _fieldScreenTransferApproach.Guarded != approach.Guarded
            || _fieldScreenTransferApproach.Attacker != approach.Attacker || World.Tick - _fieldScreenTransferTick >= 4)
        {
            _fieldScreenTransferTick = World.Tick;
            _fieldScreenTransferSource = posting;
            _fieldScreenTransferApproach = approach;
            _fieldScreenTransferQuote = QuoteFieldScreenTransfer(posting, approach);
        }

        _fieldScreenTransfer.Visible = !covered && _fieldScreenTransferQuote is not null;
        _fieldScreenTransferWarning.Visible = _fieldScreenTransfer.Visible && _fieldScreenTransferQuote!.LeavesThreatenedSquad;
        if (_fieldScreenTransfer.Visible && _fieldScreenTransferQuote is { } transfer)
        {
            _fieldScreenTransfer.Text = Loc.F("{0}번 예비대 전환 (약 {1}초)", ReliefSquadNumber(transfer.Plan.Reserve),
                FieldScreenSeconds(transfer.Plan.MarchSeconds));
            if (_fieldScreenTransferWarning.Visible && posting is not null)
                _fieldScreenTransferWarning.Text = Loc.F("{0}번 부대에도 기병이 접근 중이다.", ReliefSquadNumber(posting.Plan.Approach.Guarded));
        }
    }

    private FieldScreenTransfer? QuoteFieldScreenTransfer(FieldScreenPosting? posting, FieldScreenApproach approach)
    {
        if (posting is not { Returning: false } || _aide?.Leads(posting.Plan.Reserve) == true)
            return null;

        return BattlePlanner.PlanFieldScreenTransfer(World, World.Squads[posting.Plan.Reserve], approach,
            World.Squads[posting.Plan.Approach.Guarded]);
    }

    private void TransferFieldScreen()
    {
        if (!_fieldScreenTransfer.IsVisibleInTree() || _fieldScreenTransferQuote is not { } shown
            || !_fieldScreenPostings.TryGetValue(_fieldScreenPostingId, out var posting)
            || posting != _fieldScreenTransferSource || ValidFieldScreenSelection() is not { } target
            || QuoteFieldScreen(target) is not { } threat || FieldScreenCovered(threat.Approach)
            || QuoteFieldScreenTransfer(posting, threat.Approach) is not { } live
            || live.Plan.Approach.Attacker != shown.Plan.Approach.Attacker || live.Plan.Approach.Guarded != shown.Plan.Approach.Guarded
            || live.LeavesThreatenedSquad != shown.LeavesThreatenedSquad
            || !FieldScreenPostsMatch(live.Plan.Approach.Post, shown.Plan.Approach.Post))
        {
            _fieldScreenTransferTick = _fieldScreenTick = -4;
            RefreshFieldScreen();
            return;
        }

        IssueFieldScreen(posting with { Plan = live.Plan });
    }

    private void IssueFieldScreen(FieldScreenPosting posting)
    {
        FieldScreenPlan plan = posting.Plan;
        TakeOver([plan.Reserve]);
        Fix64 facing = (World.Squads[plan.Approach.Attacker].Anchor - plan.Approach.Post).Angle();
        _queue.Set(plan.Reserve, plan.Route.Select(QueuedStep.MoveTo)
            .Append(QueuedStep.FaceTo(facing)).Append(QueuedStep.StandFast()));
        _fieldScreenPostings.Add(plan.Reserve, posting);
        _fieldScreenPostingMap = _fieldScreenReturnMap = false;
        _fieldScreenPostingId = plan.Reserve;
        _fieldScreenTransferTick = _fieldScreenTick = -4;
        _lastOrder = Loc.F("{0}번 부대가 {1}번 부대를 엄호한다.", ReliefSquadNumber(plan.Reserve), ReliefSquadNumber(plan.Approach.Guarded));
        RefreshFieldScreen();
    }

    private static int FieldScreenSeconds(Fix64 seconds) => Fix64.Ceiling(seconds).FloorToInt();

    private static bool FieldScreenPostsMatch(FixVec2 first, FixVec2 second) =>
        FixVec2.DistanceSquared(first, second) <= Fix64.FromInt(4);

    private void DrawFieldScreen(float px)
    {
        DrawFieldScreenPostingRoute(px);
        if (!_fieldScreenMap || _fieldScreen is not { Visible: true } || _fieldScreenPlan is not { } plan)
            return;

        Vector2 post = PresentedBattleFoot(ToPixels(plan.Approach.Post));
        DrawCircle(post, 7f * px, UiPalette.Jade, filled: false, width: 1.5f * px);
        if (_fieldScreenTransfer.IsVisibleInTree() && _fieldScreenTransferQuote is { } transfer)
            plan = transfer.Plan;
        else if (!_fieldScreenDispatch.IsVisibleInTree())
            return;

        Vector2 from = PresentedBattleFoot(ToPixels(World.Squads[plan.Reserve].Anchor));
        foreach (FixVec2 leg in plan.Route)
        {
            Vector2 to = PresentedBattleFoot(ToPixels(leg));
            DrawDashedLine(from, to, UiPalette.Jade, 1.4f * px, 4);
            from = to;
        }
    }
}
