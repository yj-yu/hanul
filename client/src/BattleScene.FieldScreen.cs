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
    private int _fieldScreenTick = -1;
    private int _fieldScreenTarget = -1;
    private bool _fieldScreenMap;
    private FieldScreenPlan? _fieldScreenPlan;

    private Control BuildFieldScreen()
    {
        _fieldScreen = new VBoxContainer { Name = "FieldScreenWarning", Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _fieldScreenText = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiPalette.GoldHi);
        _fieldScreen.AddChild(_fieldScreenText);

        var actions = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End, MouseFilter = Control.MouseFilterEnum.Ignore };
        _fieldScreenDispatch = HotkeyButtons.Make(string.Empty);
        _fieldScreenDispatch.Name = "DispatchFieldScreen";
        _fieldScreenDispatch.Pressed += DispatchFieldScreen;
        actions.AddChild(_fieldScreenDispatch);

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
                _fieldScreenReturnMap = false;
                _fieldScreenMap = true;
                _swallowLeft = true;
                InspectBattlePoint(ToPixels(live.Approach.Post));
            }
        };
        actions.AddChild(view);
        _fieldScreen.AddChild(actions);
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

        FieldScreenPosting? matching = _fieldScreenPostings.Values.FirstOrDefault(order => !order.Returning
            && order.Plan.Approach.Attacker == plan.Approach.Attacker && order.Plan.Approach.Guarded == id
            && FieldScreenPostsMatch(order.Plan.Approach.Post, plan.Approach.Post));
        bool moving = matching is { } active && _queue.Has(active.Plan.Reserve);
        bool posted = matching is { } ready && World.Squads[ready.Plan.Reserve] is { Order: SquadOrderKind.Hold } reserve
            && FieldScreenPostsMatch(reserve.Anchor, plan.Approach.Post);
        _fieldScreenText.Text = plan.Approach.EnemySeconds <= Fix64.Zero ? Loc.T("기병이 엄호 지점에 닿았다.")
            : Loc.F("기병이 엄호 지점까지 약 {0}초", FieldScreenSeconds(plan.Approach.EnemySeconds));
        if (!moving && !posted && !plan.CanDispatch)
            _fieldScreenText.Text += "  " + Loc.T("제때 도착할 대기 보병이 없다.");
        _fieldScreenDispatch.Visible = plan.CanDispatch && !moving && !posted;
        if (_fieldScreenDispatch.Visible)
            _fieldScreenDispatch.Text = Loc.F("{0}번 예비대 투입 ({1}초)", ReliefSquadNumber(plan.Reserve), FieldScreenSeconds(plan.MarchSeconds));
    }

    private void DispatchFieldScreen()
    {
        if (_fieldScreenPlan is not { CanDispatch: true } shown || !_fieldScreenDispatch.Visible
            || ValidFieldScreenSelection() is not { } target || QuoteFieldScreen(target) is not { CanDispatch: true } live
            || live.Reserve != shown.Reserve || live.Approach.Guarded != shown.Approach.Guarded
            || live.Approach.Attacker != shown.Approach.Attacker || !FieldScreenPostsMatch(live.Approach.Post, shown.Approach.Post))
        {
            _fieldScreenTick = -4;
            RefreshFieldScreen();
            return;
        }

        Squad reserve = World.Squads[live.Reserve];
        var posting = new FieldScreenPosting(live, reserve.Anchor, reserve.Facing);
        TakeOver([live.Reserve]);
        Fix64 facing = (World.Squads[live.Approach.Attacker].Anchor - live.Approach.Post).Angle();
        _queue.Set(live.Reserve, live.Route.Select(QueuedStep.MoveTo)
            .Append(QueuedStep.FaceTo(facing)).Append(QueuedStep.StandFast()));
        _fieldScreenPostings.Add(live.Reserve, posting);
        _fieldScreenPostingId = live.Reserve;
        _fieldScreenTick = -4;
        _lastOrder = Loc.F("{0}번 부대가 {1}번 부대를 엄호한다.", ReliefSquadNumber(live.Reserve), ReliefSquadNumber(live.Approach.Guarded));
        RefreshFieldScreen();
    }

    private static int FieldScreenSeconds(Fix64 seconds) => Fix64.Ceiling(seconds).FloorToInt();

    private static bool FieldScreenPostsMatch(FixVec2 first, FixVec2 second) =>
        FixVec2.DistanceSquared(first, second) <= Fix64.FromInt(4);

    private void DrawFieldScreen(float px)
    {
        DrawFieldScreenReturn(px);
        if (!_fieldScreenMap || _fieldScreen is not { Visible: true } || _fieldScreenPlan is not { } plan)
            return;

        Vector2 post = PresentedBattleFoot(ToPixels(plan.Approach.Post));
        DrawCircle(post, 7f * px, UiPalette.Jade, filled: false, width: 1.5f * px);
        if (!plan.CanDispatch)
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
