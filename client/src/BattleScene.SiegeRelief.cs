using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Command;
using Hanul.Sim.Battle;
using Hanul.Sim.Numerics;

namespace Hanul.Client;

public partial class BattleScene
{
    private readonly record struct ReliefOrder(FixVec2 Home, Fix64 HomeFacing, SiegeSector Sector, FixVec2 Post, bool Returning);
    private readonly SortedDictionary<int, ReliefOrder> _siegeReserves = new();
    private readonly Label[] _reliefNotes = new Label[3];
    private VBoxContainer _reliefControls = null!;
    private OptionButton _reliefPicker = null!;
    private Button _reliefRedirect = null!;
    private Button _reliefRecall = null!;
    private int _reliefDisplayTick = int.MinValue / 2;

    private void BuildReliefControls(VBoxContainer panel)
    {
        _reliefControls = new VBoxContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _reliefControls.AddThemeConstantOverride("separation", 2);
        _reliefPicker = EnginePicker(Loc.T("투입한 예비대를 고른다"));
        _reliefPicker.Name = "DeployedReserves";
        _reliefPicker.FitToLongestItem = false;
        _reliefPicker.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _reliefPicker.ItemSelected += _ => UpdateReliefButtons();
        _reliefControls.AddChild(_reliefPicker);

        var actions = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _reliefRedirect = Widgets.Button(Loc.T("배치 전환"), Vector2.Zero, Vector2.Zero, small: true, padding: 3);
        _reliefRedirect.Name = "RedirectReserve";
        _reliefRedirect.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _reliefRedirect.Pressed += () => ChangeReliefOrder(recall: false);
        actions.AddChild(_reliefRedirect);
        _reliefRecall = Widgets.Button(Loc.T("복귀"), Vector2.Zero, Vector2.Zero, small: true, padding: 3);
        _reliefRecall.Name = "RecallReserve";
        _reliefRecall.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _reliefRecall.TooltipText = Loc.T("지금 고른 부대를 처음 출발한 자리로 돌려보낸다");
        _reliefRecall.Pressed += () => ChangeReliefOrder(recall: true);
        actions.AddChild(_reliefRecall);
        _reliefControls.AddChild(actions);
        panel.AddChild(_reliefControls);
    }

    private static int ReliefEta(BattleWorld world, Squad squad, FixVec2 post, bool followCurrentPath)
    {
        Fix64 time = world.SiegeReinforcementTravelSeconds(squad, post, followCurrentPath);
        return time == Fix64.MaxValue ? -1 : Math.Max(1, Fix64.Ceiling(time).FloorToInt());
    }

    private void UpdateReliefOverview(bool newBattle)
    {
        if (!newBattle && World.Tick - _reliefDisplayTick < 5)
        {
            return;
        }

        _reliefDisplayTick = World.Tick;
        int mostUrgent = _siegePressure.Max(pressure => pressure.Urgency);
        foreach (SiegeSector sector in Sectors)
        {
            int index = (int)sector;
            SiegePressure pressure = _siegePressure[index];
            int arriving = int.MaxValue;
            int posted = 0;
            foreach ((int id, ReliefOrder order) in _siegeReserves)
            {
                if (order.Returning || order.Sector != sector || !World.Squads[id].IsFighting)
                {
                    continue;
                }

                if (!_queue.Has(id))
                {
                    posted++;
                }
                else if (ReliefEta(World, World.Squads[id], order.Post, followCurrentPath: true) is >= 0 and var eta)
                {
                    arriving = Math.Min(arriving, eta);
                }
            }

            bool priority = mostUrgent > 0 && pressure.Urgency == mostUrgent;
            string status = string.Empty;
            if (arriving != int.MaxValue)
            {
                status = posted > 0 ? Loc.F("{0}개 배치, 도착 약 {1}초", posted, arriving) : Loc.F("도착 약 {0}초", arriving);
            }
            else if (posted > 0)
            {
                status = Loc.F("예비대 {0}개 배치", posted);
            }
            else if (pressure.Urgency > 0 || pressure.Critical)
            {
                FixVec2 post = SiegeOrders.ReinforcementPost(World, sector, 5);
                Squad? reserve = AvailableSiegeReserves(post, counter: false).FirstOrDefault();
                status = reserve is null ? Loc.T("대기 예비대 없음")
                    : Loc.F("투입 시 약 {0}초", ReliefEta(World, reserve, post, followCurrentPath: false));
            }

            Label note = _reliefNotes[index];
            note.Text = priority ? Loc.F("우선 방어, {0}", status) : status;
            note.Visible = status.Length > 0;
            note.AddThemeColorOverride("font_color", priority ? UiPalette.GoldHi : UiPalette.CreamLo);
        }

        UpdateReliefPicker();
        _siegePanel!.CallDeferred(Control.MethodName.ResetSize);
    }

    private int ReliefSquadNumber(int id) => World.Squads.Count(squad => squad.Side == LocalSide && squad.Id <= id);

    private void UpdateReliefPicker()
    {
        int selected = _reliefPicker.GetSelectedId();
        int[] ids = _siegeReserves.Keys.Where(id => World.Squads[id].IsFighting).ToArray();
        _reliefControls.Visible = ids.Length > 0;
        if (ids.Length == 0)
        {
            _reliefPicker.Clear();
            return;
        }

        if (!ids.SequenceEqual(Enumerable.Range(0, _reliefPicker.ItemCount).Select(_reliefPicker.GetItemId)))
        {
            _reliefPicker.Clear();
            foreach (int id in ids)
            {
                _reliefPicker.AddItem(string.Empty, id);
            }
            _reliefPicker.Select(Math.Max(0, Array.IndexOf(ids, selected)));
        }
        for (int i = 0; i < ids.Length; i++)
        {
            int id = ids[i];
            ReliefOrder order = _siegeReserves[id];
            string status = order.Returning ? Loc.T("복귀 중") : SiegeSectorName(order.Sector);
            string text = Loc.F("{0}번 부대, {1}", ReliefSquadNumber(id), status);
            if (_reliefPicker.GetItemText(i) != text)
            {
                _reliefPicker.SetItemText(i, text);
            }
        }
        UpdateReliefButtons();
    }

    private void UpdateReliefButtons()
    {
        int id = _reliefPicker.GetSelectedId();
        if (!_siegeReserves.TryGetValue(id, out ReliefOrder order))
        {
            _reliefRedirect.Disabled = _reliefRecall.Disabled = true;
            return;
        }

        Squad squad = World.Squads[id];
        bool ready = _session is { Ready: true, AcceptsInput: true } && !World.IsOver && SiegeOrders.InGarrison(World, squad);
        _reliefRedirect.Disabled = !ready || (!order.Returning && order.Sector == _siegeSector);
        _reliefRecall.Disabled = !ready || order.Returning;
        FixVec2 station = SiegeOrders.ReinforcementPost(World, _siegeSector, 5);
        int eta = ReliefEta(World, squad, station, followCurrentPath: false);
        _reliefRedirect.TooltipText = Loc.F("{0}으로 이동, 약 {1}초", SiegeSectorName(_siegeSector), eta);
        bool moving = _queue.Has(id);
        int remaining = moving ? ReliefEta(World, squad, order.Post, followCurrentPath: true) : -1;
        string detail = remaining < 0 ? Loc.T("배치 완료")
            : order.Returning ? Loc.F("복귀까지 약 {0}초", remaining) : Loc.F("도착 약 {0}초", remaining);
        _reliefPicker.TooltipText = Loc.Of(World.UnitTypeOf(squad).Names) + "\n" + detail;
    }

    private bool HasSiegeAssignment(Squad squad) => _queue.Has(squad.Id)
        || _siegeManeuvers.ContainsKey(squad.Id) || _siegeReserves.ContainsKey(squad.Id);

    private bool CanDeployRelief(Squad squad, SiegeSector sector) => SiegeOrders.InGarrison(World, squad)
        && (!_siegeReserves.TryGetValue(squad.Id, out ReliefOrder order) || order.Returning || order.Sector != sector);

    private void DeployRelief(Squad squad, SiegeSector sector, FixVec2 post)
    {
        ReliefOrder order = _siegeReserves.GetValueOrDefault(squad.Id,
            new ReliefOrder(squad.Anchor, squad.Facing, sector, post, Returning: false));
        Give(squad.Id, new[] { QueuedStep.MoveTo(post), QueuedStep.FaceTo(Fix64.Pi) }, append: false);
        _siegeReserves[squad.Id] = order with { Sector = sector, Post = post, Returning = false };
        _reliefDisplayTick = int.MinValue / 2;
    }

    private void ChangeReliefOrder(bool recall)
    {
        if (_session is not { Ready: true, AcceptsInput: true } || LocalSide != 1 || World.IsOver)
        {
            return;
        }

        int id = _reliefPicker.GetSelectedId();
        if (!_siegeReserves.TryGetValue(id, out ReliefOrder order) || !SiegeOrders.InGarrison(World, World.Squads[id])
            || (recall ? order.Returning : !order.Returning && order.Sector == _siegeSector))
        {
            return;
        }

        _swallowLeft = true;
        _moveTargetSquads.Clear();
        Squad squad = World.Squads[id];
        if (recall)
        {
            Give(id, new[] { QueuedStep.MoveTo(order.Home), QueuedStep.FaceTo(order.HomeFacing) }, append: false);
            _siegeReserves[id] = order with { Post = order.Home, Returning = true };
            _lastOrder = Loc.F("{0}번 부대를 원래 자리로 돌려보낸다", ReliefSquadNumber(id));
        }
        else
        {
            DeployRelief(squad, _siegeSector, SiegeOrders.ReinforcementPost(World, _siegeSector, 5));
            _lastOrder = Loc.F("{0}번 부대를 {1}으로 보낸다", ReliefSquadNumber(id), SiegeSectorName(_siegeSector));
        }
        _reliefDisplayTick = int.MinValue / 2;
        UpdateSiegePanel();
    }

    private void AdvanceReliefOrders()
    {
        foreach ((int id, ReliefOrder order) in _siegeReserves.ToArray())
        {
            Squad squad = World.Squads[id];
            if (!squad.IsFighting || (!_queue.Has(id)
                && (order.Returning || FixVec2.DistanceSquared(squad.Anchor, order.Post) > Fix64.One)))
            {
                ForgetReliefOrder(id);
            }
        }
    }

    private void ForgetReliefOrder(int squadId)
    {
        if (_siegeReserves.Remove(squadId))
        {
            _reliefDisplayTick = int.MinValue / 2;
        }
    }
}
