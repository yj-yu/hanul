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
    private readonly Dictionary<int, int> _reliefEtas = new();
    private readonly List<FixVec2> _reliefRoute = new();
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
        _reliefPicker.ItemSelected += _ => SelectReliefSquad(_reliefPicker.GetSelectedId());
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

    private int ReliefEta(Squad squad, FixVec2 post, bool followCurrentPath)
    {
        if (FixVec2.DistanceSquared(squad.Anchor, post) <= Fix64.FromFraction(1, 16))
            return 1;

        World.PreviewMarchRoute(squad, post, _reliefRoute);
        if (_reliefRoute.Count == 0 || _reliefRoute[^1] != post)
            return -1;

        Fix64 time = World.SiegeReinforcementTravelSeconds(squad, post, followCurrentPath, _reliefRoute);
        return time == Fix64.MaxValue ? -1 : Math.Max(1, Fix64.Ceiling(time).FloorToInt());
    }

    private void UpdateReliefOverview(bool newBattle)
    {
        if (!newBattle && World.Tick - _reliefDisplayTick < 5)
        {
            return;
        }

        _reliefDisplayTick = World.Tick;
        _reliefEtas.Clear();
        int mostUrgent = _siegePressure.Max(pressure => pressure.Urgency);
        foreach (SiegeSector sector in Sectors)
        {
            int index = (int)sector;
            SiegePressure pressure = _siegePressure[index];
            int arriving = int.MaxValue, homebound = int.MaxValue;
            int posted = 0, returning = 0, blocked = 0;
            foreach ((int id, ReliefOrder order) in _siegeReserves)
            {
                if (order.Sector != sector || !World.Squads[id].IsFighting)
                {
                    continue;
                }

                bool moving = _queue.Has(id);
                int eta = moving ? ReliefEta(World.Squads[id], order.Post, followCurrentPath: true) : -1;
                _reliefEtas[id] = eta;
                if (moving && eta < 0)
                    blocked++;
                else if (order.Returning)
                {
                    returning++;
                    if (eta > 0)
                        homebound = Math.Min(homebound, eta);
                }
                else if (!moving)
                {
                    posted++;
                }
                else
                {
                    arriving = Math.Min(arriving, eta);
                }
            }

            bool priority = mostUrgent > 0 && pressure.Urgency == mostUrgent;
            var statuses = new List<string>(3);
            if (arriving != int.MaxValue)
            {
                statuses.Add(posted > 0 ? Loc.F("{0}개 배치, 도착 약 {1}초", posted, arriving) : Loc.F("도착 약 {0}초", arriving));
            }
            else if (posted > 0)
            {
                statuses.Add(Loc.F("예비대 {0}개 배치", posted));
            }
            if (returning > 0)
                statuses.Add(homebound == int.MaxValue ? Loc.F("{0}개 부대 복귀 중", returning)
                    : returning == 1 ? Loc.F("복귀까지 약 {0}초", homebound)
                    : Loc.F("{0}개 복귀 중, 첫 복귀 약 {1}초", returning, homebound));
            if (blocked > 0)
                statuses.Add(Loc.F("{0}개 부대 경로 없음", blocked));

            Button progress = _assaultProgressButtons[index];
            Label note = _reliefNotes[index];
            progress.Visible = statuses.Count > 0;
            if (progress.Visible)
            {
                string summary = string.Join(", ", statuses);
                progress.Text = priority ? Loc.F("우선 방어, {0}", summary) : summary;
                progress.TooltipText = summary + "\n" + Loc.T("이 구역의 예비대를 선택합니다. 배치 전환은 현재 고른 구역으로 보냅니다.");
                note.Hide();
                continue;
            }

            string status = string.Empty;
            if (pressure.Urgency > 0 || pressure.Critical)
            {
                FixVec2 post = SiegeOrders.ReinforcementPost(World, sector, 5);
                Squad? reserve = AvailableSiegeReserves(post, counter: false).FirstOrDefault();
                int eta = reserve is null ? -1 : ReliefEta(reserve, post, followCurrentPath: false);
                status = eta < 0 ? Loc.T("대기 예비대 없음") : Loc.F("투입 시 약 {0}초", eta);
            }

            note.Text = priority ? Loc.F("우선 방어, {0}", status) : status;
            note.Visible = status.Length > 0;
            note.AddThemeColorOverride("font_color", priority ? UiPalette.GoldHi : UiPalette.CreamLo);
        }

        UpdateReliefPicker();
        _siegePanel!.CallDeferred(Control.MethodName.ResetSize);
    }

    private void SelectSectorReserve(SiegeSector sector)
    {
        if (_session is not { Ready: true, AcceptsInput: true } || World.IsOver)
            return;

        int selectedId = _reliefPicker.GetSelectedId();
        int id = _siegeReserves.Where(pair => pair.Value.Sector == sector && World.Squads[pair.Key].IsFighting)
            .OrderBy(pair => pair.Key == selectedId ? 0 : pair.Value.Returning ? 4
                : _reliefEtas.GetValueOrDefault(pair.Key, -1) >= 0 ? 1 : _queue.Has(pair.Key) ? 3 : 2)
            .ThenBy(pair => _reliefEtas.GetValueOrDefault(pair.Key, -1))
            .Select(pair => pair.Key).FirstOrDefault(-1);
        SelectReliefSquad(id);
    }

    private void SelectReliefSquad(int id)
    {
        if (_session is not { Ready: true, AcceptsInput: true } || World.IsOver
            || !_siegeReserves.ContainsKey(id) || !World.Squads[id].IsFighting)
            return;

        _selectedSquads.Clear();
        _selectedSquads.Add(id);
        _swallowLeft = true;
        for (int i = 0; i < _reliefPicker.ItemCount; i++)
        {
            if (_reliefPicker.GetItemId(i) != id)
                continue;

            _reliefPicker.Select(i);
            break;
        }
        FocusOffscreenSiegeSquad(World.Squads[id]);
        _lastOrder = Loc.F("예비대 {0}번 선택", ReliefSquadNumber(id));
        UpdateReliefButtons();
        UpdateOrderBar();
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
            string text = Loc.F("{0}번 부대, {1}", ReliefSquadNumber(id), SiegeSectorName(order.Sector))
                + ", " + ReliefStatus(id, order);
            if (_reliefPicker.GetItemText(i) != text)
            {
                _reliefPicker.SetItemText(i, text);
            }
        }
        UpdateReliefButtons();
    }

    private string ReliefStatus(int id, ReliefOrder order)
    {
        if (!_queue.Has(id))
            return order.Returning ? Loc.T("복귀 중") : Loc.T("배치 완료");

        int eta = _reliefEtas.GetValueOrDefault(id, -1);
        if (eta < 0)
            return Loc.T("이동 경로 없음");
        if (order.Returning)
            return Loc.F("복귀까지 약 {0}초", eta);

        return Loc.F("도착 약 {0}초", eta);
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
        bool samePost = !order.Returning && order.Sector == _siegeSector;
        int eta = ready && !samePost
            ? ReliefEta(squad, SiegeOrders.ReinforcementPost(World, _siegeSector, 5), followCurrentPath: false) : -1;
        int homeEta = ready && !order.Returning ? ReliefEta(squad, order.Home, followCurrentPath: false) : -1;
        _reliefRedirect.Disabled = eta < 0;
        _reliefRecall.Disabled = homeEta < 0;
        string redirect = _siegeSector switch
        {
            SiegeSector.North => Loc.T("북쪽 배치"),
            SiegeSector.South => Loc.T("남쪽 배치"),
            _ => Loc.T("성문 배치"),
        };
        _reliefRedirect.Text = eta > 0 ? Loc.F("{0} ({1}초)", redirect, eta) : redirect;
        _reliefRecall.Text = homeEta > 0 ? Loc.F("{0} ({1}초)", Loc.T("복귀"), homeEta) : Loc.T("복귀");
        _reliefRedirect.TooltipText = !ready ? Loc.T("지휘할 수 있는 부대가 없습니다.")
            : samePost ? Loc.T("이미 이 구역에 배치 명령을 내렸다.")
            : eta < 0 ? Loc.T("이동 경로 없음")
            : Loc.F("{0}으로 이동, 약 {1}초", SiegeSectorName(_siegeSector), eta);
        _reliefRecall.TooltipText = !ready ? Loc.T("지휘할 수 있는 부대가 없습니다.")
            : order.Returning ? ReliefStatus(id, order)
            : homeEta < 0 ? Loc.T("이동 경로 없음")
            : Loc.T("지금 고른 부대를 처음 출발한 자리로 돌려보낸다");
        _reliefPicker.TooltipText = Loc.Of(World.UnitTypeOf(squad).Names) + "\n" + ReliefStatus(id, order);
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

        Squad squad = World.Squads[id];
        FixVec2 destination = recall ? order.Home : SiegeOrders.ReinforcementPost(World, _siegeSector, 5);
        if (ReliefEta(squad, destination, followCurrentPath: false) < 0)
        {
            _lastOrder = Loc.T("이동 경로 없음");
            UpdateReliefButtons();
            return;
        }

        _swallowLeft = true;
        _moveTargetSquads.Clear();
        if (recall)
        {
            Give(id, new[] { QueuedStep.MoveTo(order.Home), QueuedStep.FaceTo(order.HomeFacing) }, append: false);
            _siegeReserves[id] = order with { Post = order.Home, Returning = true };
            _lastOrder = Loc.F("{0}번 부대를 원래 자리로 돌려보낸다", ReliefSquadNumber(id));
        }
        else
        {
            DeployRelief(squad, _siegeSector, destination);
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
