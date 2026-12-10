using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Command;
using Hanul.Sim.Battle;
using Hanul.Sim.Numerics;

namespace Hanul.Client;

public partial class BattleScene
{
    private sealed record FieldScreenPosting(FieldScreenPlan Plan, FixVec2 Home, Fix64 HomeFacing, bool Returning = false);

    private readonly SortedDictionary<int, FieldScreenPosting> _fieldScreenPostings = new();
    private readonly List<int> _finishedFieldScreens = new();
    private VBoxContainer? _fieldScreenPostingPanel;
    private Label _fieldScreenPostingText = null!;
    private OptionButton _fieldScreenPostingPicker = null!;
    private Button _fieldScreenRecall = null!;
    private int[] _fieldScreenPostingChoices = [];
    private int _fieldScreenPostingId = -1;
    private int _fieldScreenReturnTick = -4;
    private FieldScreenPosting? _fieldScreenReturnFor;
    private FieldScreenReturn? _fieldScreenReturnQuote;
    private bool _fieldScreenReturnMap;

    private Control BuildFieldScreenPostings()
    {
        _fieldScreenPostingPanel = new VBoxContainer { Name = "FieldScreenPostings", Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _fieldScreenPostingText = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiPalette.CreamLo);
        _fieldScreenPostingText.Name = "FieldScreenPostingStatus";
        _fieldScreenPostingPanel.AddChild(_fieldScreenPostingText);
        var actions = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End, MouseFilter = Control.MouseFilterEnum.Ignore };
        _fieldScreenPostingPanel.AddChild(actions);

        _fieldScreenPostingPicker = EnginePicker(Loc.T("투입한 예비대를 고른다"));
        _fieldScreenPostingPicker.Name = "FieldScreenPostingPicker";
        _fieldScreenPostingPicker.ItemSelected += _ =>
        {
            _fieldScreenPostingId = _fieldScreenPostingPicker.GetSelectedId();
            _fieldScreenReturnMap = false;
            RefreshFieldScreenPostings();
        };
        actions.AddChild(_fieldScreenPostingPicker);

        var view = HotkeyButtons.Make(Loc.T("대기 지점 보기"), "map");
        view.Name = "ViewFieldScreenHome";
        view.Pressed += () =>
        {
            if (!CanManageFieldScreenPostings() || !_fieldScreenPostings.TryGetValue(_fieldScreenPostingId, out var posting))
                return;

            _fieldScreenMap = false;
            _fieldScreenReturnMap = true;
            _swallowLeft = true;
            InspectBattlePoint(ToPixels(posting.Home));
        };
        actions.AddChild(view);

        _fieldScreenRecall = HotkeyButtons.Make(string.Empty);
        _fieldScreenRecall.Name = "RecallFieldScreenReserve";
        _fieldScreenRecall.Pressed += RecallFieldScreenPosting;
        actions.AddChild(_fieldScreenRecall);
        return _fieldScreenPostingPanel;
    }

    private bool CanManageFieldScreenPostings() => _commandMode && !MoveTargeting
        && _session is { Ready: true, AcceptsInput: true } && !World.IsSiege && !World.IsOver;

    private bool FieldScreenMoving(Squad reserve) => _queue.Has(reserve.Id) || reserve.Order == SquadOrderKind.MoveTo;

    private void RefreshFieldScreenPostings()
    {
        if (_fieldScreenPostingPanel is null)
            return;

        _finishedFieldScreens.Clear();
        foreach (var (id, posting) in _fieldScreenPostings)
        {
            Squad reserve = World.Squads[id];
            if (!reserve.IsFighting || _aide?.Leads(id) == true
                || (posting.Returning && !FieldScreenMoving(reserve) && FieldScreenPostsMatch(reserve.Anchor, posting.Home)))
            {
                _finishedFieldScreens.Add(id);
            }
        }
        foreach (int id in _finishedFieldScreens)
            _fieldScreenPostings.Remove(id);

        _fieldScreenPostingPanel.Visible = CanManageFieldScreenPostings() && _fieldScreenPostings.Count > 0;
        if (!_fieldScreenPostingPanel.Visible)
        {
            _fieldScreenReturnMap = false;
            return;
        }

        if (!_fieldScreenPostings.ContainsKey(_fieldScreenPostingId))
        {
            _fieldScreenPostingId = _fieldScreenPostings.Keys.First();
            _fieldScreenReturnMap = false;
        }
        SyncFieldScreenPostingPicker();

        FieldScreenPosting selected = _fieldScreenPostings[_fieldScreenPostingId];
        Squad unit = World.Squads[_fieldScreenPostingId];
        bool moving = FieldScreenMoving(unit);
        bool returning = selected.Returning && moving;
        if (_fieldScreenReturnFor != selected || World.Tick - _fieldScreenReturnTick >= 4)
        {
            _fieldScreenReturnFor = selected;
            _fieldScreenReturnTick = World.Tick;
            _fieldScreenReturnQuote = returning ? null : BattlePlanner.PlanFieldScreenReturn(World, unit, selected.Home);
        }

        string status = returning ? Loc.T("대기 지점으로 복귀 중")
            : selected.Returning ? Loc.T("복귀 중에 멈춤")
            : moving ? Loc.T("엄호 지점으로 이동 중")
            : FieldScreenPostsMatch(unit.Anchor, selected.Plan.Approach.Post) ? Loc.T("엄호 지점에 배치됨") : Loc.T("엄호 지점 앞에서 멈춤");
        _fieldScreenPostingText.Text = Loc.F("{0}번 예비대, {1}", ReliefSquadNumber(unit.Id), status);
        _fieldScreenRecall.Visible = !returning && _fieldScreenReturnQuote is not null;
        if (_fieldScreenReturnQuote is { } route && !returning)
            _fieldScreenRecall.Text = Loc.F("대기 지점 복귀 (약 {0}초)", FieldScreenSeconds(route.Seconds));
        else if (!returning)
            _fieldScreenPostingText.Text += "  " + Loc.T("복귀 경로 확보 대기");
    }

    private void SyncFieldScreenPostingPicker()
    {
        if (!_fieldScreenPostings.Keys.SequenceEqual(_fieldScreenPostingChoices))
        {
            _fieldScreenPostingChoices = _fieldScreenPostings.Keys.ToArray();
            _fieldScreenPostingPicker.Clear();
            foreach (int id in _fieldScreenPostingChoices)
                _fieldScreenPostingPicker.AddItem(Loc.F("{0}번 예비대", ReliefSquadNumber(id)), id);
        }

        _fieldScreenPostingPicker.Visible = _fieldScreenPostingChoices.Length > 1;
        _fieldScreenPostingPicker.Select(Array.IndexOf(_fieldScreenPostingChoices, _fieldScreenPostingId));
    }

    private void RecallFieldScreenPosting()
    {
        if (!CanManageFieldScreenPostings() || !_fieldScreenPostings.TryGetValue(_fieldScreenPostingId, out var posting))
            return;

        int id = posting.Plan.Reserve;
        Squad reserve = World.Squads[id];
        if ((posting.Returning && FieldScreenMoving(reserve)) || _aide?.Leads(id) == true
            || BattlePlanner.PlanFieldScreenReturn(World, reserve, posting.Home) is not { } home)
        {
            _fieldScreenReturnTick = -4;
            RefreshFieldScreenPostings();
            return;
        }

        TakeOver([id]);
        _queue.Set(id, home.Route.Select(QueuedStep.MoveTo).Append(QueuedStep.FaceTo(posting.HomeFacing)).Append(QueuedStep.StandFast()));
        _fieldScreenPostings.Add(id, posting with { Returning = true });
        _lastOrder = Loc.F("{0}번 예비대에 복귀를 지시했다.", ReliefSquadNumber(id));
        RefreshFieldScreenPostings();
    }

    private void DrawFieldScreenReturn(float px)
    {
        if (!_fieldScreenReturnMap || _fieldScreenPostingPanel is not { Visible: true }
            || !_fieldScreenPostings.TryGetValue(_fieldScreenPostingId, out var posting))
        {
            return;
        }

        Vector2 home = PresentedBattleFoot(ToPixels(posting.Home));
        DrawCircle(home, 7f * px, UiPalette.Sky, filled: false, width: 1.5f * px);
        if (_fieldScreenReturnQuote is not { } path)
            return;

        Vector2 from = PresentedBattleFoot(ToPixels(World.Squads[posting.Plan.Reserve].Anchor));
        foreach (FixVec2 waypoint in path.Route)
        {
            Vector2 to = PresentedBattleFoot(ToPixels(waypoint));
            DrawDashedLine(from, to, UiPalette.Sky, 1.4f * px, 4);
            from = to;
        }
    }
}
