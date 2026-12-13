using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Command;
using Hanul.Sim.Battle;
using Hanul.Sim.Numerics;

namespace Hanul.Client;

public partial class BattleScene
{
    private readonly record struct ReliefHandoff(int Replacement, SiegeSector? Destination);
    private readonly record struct ReliefHandoffQuote(int Guard, SiegeSector? Destination, ReliefReplacement Replacement);
    private enum ReliefHandoffState
    {
        Marching, Ready, ReadyWithOtherDefenders, ReplacementLost, ReplacementShaken, ReplacementBlocked, Shortfall, DestinationBlocked
    }
    private readonly record struct ReliefHandoffForecast(ReliefHandoffState State, SiegeReliefRisk? Gap = null, int Wait = -1, int March = -1);
    private readonly record struct ReliefReplacement(int Id, int Eta, SiegeReliefDispatch? NewOrder = null);
    private readonly record struct ReliefOrder(FixVec2 Home, Fix64 HomeFacing, SiegeSector Sector, FixVec2 Post, bool Returning,
        ReliefHandoff? Handoff = null, SiegeInteriorThreat? InteriorTarget = null, bool Fallback = false)
    {
        public bool Interior => InteriorTarget.HasValue || Fallback;
    }
    private readonly record struct ReliefDeployment(Squad Squad, FixVec2 Post, int Eta);
    private readonly List<ReliefDeployment> _reliefDeployments = new();
    private readonly List<int> _reliefDeploymentBlocked = new();
    private readonly List<int> _reliefDeploymentSelection = new();
    private BattleWorld? _reliefDeploymentWorld;
    private int _reliefDeploymentTick = int.MinValue / 2;
    private SiegeSector _reliefDeploymentSector;
    private SiegeInteriorBlock? _interiorRelief;
    private SiegeReliefDispatch? _fallbackRelief;
    private Fix64? _fallbackEnemyArrival;
    private bool _interiorOrderWeakensWall;
    private readonly SortedDictionary<int, ReliefOrder> _siegeReserves = new();
    private readonly Dictionary<int, int> _reliefEtas = new();
    private readonly Dictionary<int, int> _reliefHandoffEtas = new();
    private readonly List<FixVec2> _reliefRoute = new();
    private readonly Label[] _reliefNotes = new Label[3];
    private readonly int[] _reliefPriority = new int[3];
    private readonly SiegeOpening?[] _reliefOpenings = new SiegeOpening?[3];
    private readonly SiegeReliefNeed?[] _reliefNeeds = new SiegeReliefNeed?[3];
    private readonly int[] _reliefWallArrival = new int[3];
    private readonly SiegeReliefCoverage[] _reliefCoverage = new SiegeReliefCoverage[3];
    private readonly Dictionary<int, SiegeReliefCommitment> _reliefCommitments = new();
    private VBoxContainer _reliefControls = null!;
    private OptionButton _reliefPicker = null!;
    private Button _reliefRedirect = null!;
    private Button _reliefRecall = null!;
    private VBoxContainer _reliefExchangeControls = null!;
    private Button _reliefExchange = null!;
    private Label _reliefExchangeForecast = null!;
    private SiegeReliefExchange? _reliefExchangeQuote;
    private HBoxContainer _reliefHandoffActions = null!;
    private Button _reliefHandoff = null!;
    private Button _reliefRecallHandoff = null!;
    private Button _reliefHandoffRetry = null!;
    private ReliefHandoffQuote? _reliefHandoffQuote;
    private ReliefHandoffQuote? _reliefRecallHandoffQuote;
    private (int Guard, ReliefHandoff Previous, ReliefReplacement Replacement)? _reliefHandoffRetryQuote;
    private Button _interiorReliefButton = null!;
    private Button _interiorRedirect = null!;
    private Label _reliefChangeForecast = null!;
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
        _interiorRedirect = Widgets.Button(string.Empty, Vector2.Zero, Vector2.Zero, small: true, padding: 3);
        _interiorRedirect.Name = "RedirectInteriorReserve";
        _interiorRedirect.Pressed += RedirectInteriorReserve;
        _interiorRedirect.Hide();
        _reliefControls.AddChild(_interiorRedirect);
        _reliefHandoffActions = new HBoxContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _reliefControls.AddChild(_reliefHandoffActions);
        _reliefHandoff = Widgets.Button(Loc.T("교대 후 전환"), Vector2.Zero, Vector2.Zero, small: true, padding: 3);
        _reliefHandoff.Name = "ReserveHandoff";
        _reliefHandoff.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _reliefHandoff.Pressed += () => ChangeReliefHandoff(recall: false);
        _reliefHandoff.Hide();
        _reliefHandoffActions.AddChild(_reliefHandoff);
        _reliefRecallHandoff = Widgets.Button(Loc.T("교대 후 복귀"), Vector2.Zero, Vector2.Zero, small: true, padding: 3);
        _reliefRecallHandoff.Name = "RecallReserveAfterHandoff";
        _reliefRecallHandoff.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _reliefRecallHandoff.Pressed += () => ChangeReliefHandoff(recall: true);
        _reliefRecallHandoff.Hide();
        _reliefHandoffActions.AddChild(_reliefRecallHandoff);
        _reliefHandoffRetry = Widgets.Button(string.Empty, Vector2.Zero, Vector2.Zero, small: true, padding: 3);
        _reliefHandoffRetry.Name = "ReplaceStalledSiegeRelief";
        _reliefHandoffRetry.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _reliefHandoffRetry.Pressed += ReplaceStalledRelief;
        _reliefHandoffRetry.Hide();
        _reliefHandoffActions.AddChild(_reliefHandoffRetry);
        _reliefChangeForecast = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiPalette.CreamLo);
        _reliefChangeForecast.Name = "ReserveTransferForecast";
        _reliefChangeForecast.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _reliefChangeForecast.Hide();
        _reliefControls.AddChild(_reliefChangeForecast);
        panel.AddChild(_reliefControls);
    }

    private void BuildReliefExchangeControls(VBoxContainer panel)
    {
        _reliefExchangeControls = new VBoxContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _reliefExchangeControls.AddThemeConstantOverride("separation", 2);
        _reliefExchange = Widgets.Button(Loc.T("두 예비대의 목적지 맞바꾸기"), Vector2.Zero, Vector2.Zero, small: true, padding: 3);
        _reliefExchange.Name = "ExchangeMarchingReserves";
        _reliefExchange.Pressed += ExchangeMarchingRelief;
        _reliefExchangeControls.AddChild(_reliefExchange);
        _reliefExchangeForecast = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiPalette.CreamLo);
        _reliefExchangeForecast.Name = "ReserveExchangeForecast";
        _reliefExchangeForecast.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _reliefExchangeControls.AddChild(_reliefExchangeForecast);
        panel.AddChild(_reliefExchangeControls);
    }

    private int ReliefEta(Squad squad, FixVec2 post, bool followCurrentPath)
    {
        if (World.GroundAt(post) == Ground.Cliff)
            return -1;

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
        _reliefHandoffEtas.Clear();
        _reliefCommitments.Clear();
        foreach ((int id, ReliefOrder order) in _siegeReserves)
        {
            Squad squad = World.Squads[id];
            if (squad.IsFighting && _queue.Has(id) && !AtReliefPost(squad, order))
            {
                int eta = ReliefEta(squad, order.Post, followCurrentPath: true);
                _reliefEtas[id] = eta;
                _reliefCommitments[id] = new(squad, order.Post, eta, Marching: true,
                    ReinforcesWall: !order.Returning && !order.Interior);
            }
        }

        Span<int> handoffArrivals = stackalloc int[3] { int.MaxValue, int.MaxValue, int.MaxValue };
        foreach ((int id, ReliefOrder order) in _siegeReserves)
        {
            if (order.Handoff is not { } handoff)
                continue;

            Squad guard = World.Squads[id];
            ReliefHandoffForecast forecast = ForecastHandoff(guard, order, handoff, _siegePressure);
            int eta = SiegeOrders.ReliefHandoffArrival(forecast.Wait, forecast.March);
            if (eta <= 0)
                continue;

            _reliefHandoffEtas[id] = eta;
            FixVec2 post = order.Home;
            if (handoff.Destination is { } wall)
            {
                int sector = (int)wall;
                handoffArrivals[sector] = Math.Min(handoffArrivals[sector], eta);
                post = SiegeOrders.ReinforcementPost(World, wall, 5);
            }
            _reliefCommitments[id] = new(guard, post, eta, Marching: false, ReinforcesWall: handoff.Destination.HasValue)
            {
                LeavesWallAt = forecast.Wait,
            };
        }
        foreach (SiegeSector sector in Sectors)
        {
            int index = (int)sector;
            SiegePressure pressure = _siegePressure[index];
            int arriving = int.MaxValue, homebound = int.MaxValue, redirecting = int.MaxValue, interiorEta = int.MaxValue;
            int posted = 0, returning = 0, blocked = 0, movingIn = 0, displaced = 0, handoffs = 0, interior = 0;
            int shiftedInterior = 0, lostInterior = 0, fallback = 0, fallbackEta = int.MaxValue, wavering = 0;
            FixVec2 currentPost = SiegeOrders.ReinforcementPost(World, sector, 5);
            var assigned = new List<int>();
            foreach ((int id, ReliefOrder order) in _siegeReserves)
            {
                if (order.Sector != sector || !World.Squads[id].IsFighting)
                {
                    continue;
                }

                assigned.Add(id);
                if (order.Handoff.HasValue)
                    handoffs++;
                Squad squad = World.Squads[id];
                if (!order.Returning && !order.Interior && squad.State == SquadState.Wavering)
                    wavering++;
                bool moving = _queue.Has(id) && !AtReliefPost(squad, order);
                int eta = _reliefEtas.GetValueOrDefault(id, -1);
                bool oldPost = !order.Returning && !order.Interior && SiegeOrders.CanShiftReliefPost(World, sector, order.Post, currentPost);
                if (oldPost)
                {
                    displaced++;
                    if (SiegeOrders.InGarrison(World, squad) && ReliefEta(squad, currentPost, followCurrentPath: false) is > 0 and var shift)
                        redirecting = Math.Min(redirecting, shift);
                }
                SiegeInteriorThreat? tracked = !order.Returning && order.Interior ? TrackedInteriorThreat(order) : null;
                if (!order.Returning && order.InteriorTarget.HasValue && !tracked.HasValue)
                    lostInterior++;
                else if (tracked is { } threat && InteriorTargetMoved(order, threat))
                    shiftedInterior++;
                else if (moving && eta < 0)
                    blocked++;
                else if (order.Returning)
                {
                    returning++;
                    if (eta > 0)
                        homebound = Math.Min(homebound, eta);
                }
                else if (order.Fallback)
                {
                    fallback++;
                    if (moving)
                        fallbackEta = Math.Min(fallbackEta, eta);
                }
                else if (order.Interior)
                {
                    interior++;
                    if (moving)
                        interiorEta = Math.Min(interiorEta, eta);
                }
                else if (!moving && !oldPost)
                {
                    posted++;
                }
                else if (moving && !oldPost)
                {
                    movingIn++;
                    arriving = Math.Min(arriving, eta);
                }
            }

            var statuses = new List<string>(4);
            int sorties = 0, fighting = 0;
            foreach (var (_, order) in ActiveSiegeCounterattacks(sector))
            {
                sorties++;
                if (order.Counterattack is { InContact: true })
                    fighting++;
            }
            if (fighting > 0)
                statuses.Add(Loc.F("역습대 {0}개 교전 중", fighting));
            if (sorties > fighting)
                statuses.Add(Loc.F("역습대 {0}개 접근 중", sorties - fighting));
            if (wavering > 0)
                statuses.Add(Loc.F("사기 저하 {0}개 부대", wavering));
            if (movingIn > 0)
            {
                statuses.Add(movingIn == 1 ? Loc.F("도착 약 {0}초", arriving)
                    : Loc.F("첫 도착 약 {0}초 ({1}개 부대)", arriving, movingIn));
            }
            if (handoffs > 0)
                statuses.Add(Loc.F("{0}개 부대 교대 대기", handoffs));
            if (interior > 0)
                statuses.Add(interiorEta < int.MaxValue ? Loc.F("성 안쪽 도착 약 {0}초", interiorEta) : Loc.T("성 안쪽 차단 중"));
            if (fallback > 0)
                statuses.Add(fallbackEta < int.MaxValue ? Loc.F("안쪽 방어선 도착 약 {0}초", fallbackEta) : Loc.T("안쪽 방어선 배치"));
            if (shiftedInterior > 0)
                statuses.Add(Loc.T("침입 병력 이동"));
            if (lostInterior > 0)
                statuses.Add(Loc.T("차단할 적이 보이지 않음"));
            if (posted > 0)
            {
                statuses.Add(Loc.F("예비대 {0}개 배치", posted));
            }
            if (returning > 0)
                statuses.Add(homebound == int.MaxValue ? Loc.F("{0}개 부대 복귀 중", returning)
                    : returning == 1 ? Loc.F("복귀까지 약 {0}초", homebound)
                    : Loc.F("{0}개 복귀 중, 첫 복귀 약 {1}초", returning, homebound));
            if (blocked > 0)
                statuses.Add(Loc.F("{0}개 부대 경로 없음", blocked));
            if (displaced > 0)
                statuses.Add(Loc.F("{0}개 부대 위치 조정 필요", displaced));

            Button progress = _assaultProgressButtons[index];
            Label note = _reliefNotes[index];
            SiegeOpening? opening = SiegeOrders.EstimateOpening(World, pressure, _reliefRoute);
            _reliefOpenings[index] = opening;
            SiegeReliefCoverage coverage = SiegeOrders.ForecastReliefCoverage(World, sector, pressure, _reliefCommitments, opening: opening);
            SiegePressure effectivePressure = pressure with { Defenders = coverage.Holding };
            bool covered = coverage.CoveredSeconds == 0;
            _reliefCoverage[index] = coverage;
            _reliefWallArrival[index] = coverage.CoveredSeconds;
            SiegeReliefNeed? need = SiegeOrders.UrgentReliefNeed(sector, effectivePressure, opening, coverage.CoveredSeconds, covered,
                coverage.OpeningShortfall);
            _reliefNeeds[index] = need is { } urgent ? urgent with { RequireAdditionalDefenders = true } : null;
            _reliefPriority[index] = SiegeOrders.DefencePriority(effectivePressure, opening, coverage.CoveredSeconds, covered);
            progress.Visible = statuses.Count > 0;
            if (progress.Visible)
            {
                progress.Text = string.Join(", ", statuses);
                var details = new List<string> { progress.Text };
                foreach (int id in assigned.OrderBy(ReserveArrivalSort).ThenBy(id => id).Take(5))
                {
                    details.Add(Loc.F("{0}번 부대, {1}", ReliefSquadNumber(id), ReliefStatus(id, _siegeReserves[id])));
                }
                if (assigned.Count > 5)
                    details.Add(Loc.F("그 외 {0}개 부대", assigned.Count - 5));
                if (assigned.Count > 0)
                    details.Add(Loc.T("이 구역의 예비대를 선택합니다. 배치 전환은 현재 고른 구역으로 보냅니다."));
                else if (sorties > 0)
                    details.Add(Loc.T("이 구역의 역습대를 선택합니다."));
                progress.TooltipText = string.Join('\n', details);
            }

            var outlook = new List<string>(3);
            if (opening is { } forecast)
            {
                outlook.Add(forecast.Kind == SiegeOpeningKind.GateBreach
                    ? Loc.F("성문 돌파 약 {0}초", forecast.Seconds)
                    : Loc.F("공성탑 연결 약 {0}초", forecast.Seconds));
            }

            int coverageEta = coverage.CoveredSeconds;
            int comparisonEta = coverageEta;
            string strength = string.Empty;
            if (!covered && (opening.HasValue || effectivePressure.Urgency > 0 || effectivePressure.Critical))
            {
                strength = Loc.F("수비 {0}명 / 필요 {1}명", coverage.Holding, coverage.Needed);
                if (coverageEta > 0)
                    strength += ", " + Loc.F("필요 병력 약 {0}초 뒤 도착", coverageEta);
                else if (coverage.Incoming > 0)
                    strength += ", " + Loc.F("도착해도 {0}명 부족", coverage.RemainingShortfall);
                else if (coverage.Outgoing > 0)
                    strength += ", " + Loc.F("교대 후 {0}명 부족", coverage.RemainingShortfall);
                else if (redirecting < int.MaxValue)
                    outlook.Add(Loc.F("재배치 시 약 {0}초", redirecting));
                else if (PlanAutomaticRelief(sector) is { } plan)
                {
                    outlook.Add(Loc.F("단독 투입 약 {0}초", plan.Eta));
                    comparisonEta = CoverageWithNewOrders(sector, [plan]).CoveredSeconds;
                }
                else
                    outlook.Add(Loc.T("대기 예비대 없음"));
            }

            if (coverage.OpeningShortfall is > 0 and var shortage && (coverage.Incoming > 0 || coverage.Outgoing > 0))
                strength += "\n" + Loc.F("통로가 열릴 때 {0}명 부족", shortage);
            if (coverage.LosesCoverageAt is int departure)
                strength = string.Join('\n', new[] { strength, HandoffCoverageLossText(departure) }.Where(line => line.Length > 0));

            SiegeReliefTiming timing = covered ? SiegeReliefTiming.Unknown
                : opening?.Compare(comparisonEta) ?? SiegeReliefTiming.Unknown;
            string comparison = comparisonEta > 0 ? ReliefTimingText(opening, comparisonEta) : string.Empty;
            note.Text = string.Join('\n', new[] { string.Join(" / ", outlook), strength, comparison }.Where(line => line.Length > 0));
            if (handoffArrivals[index] < int.MaxValue)
            {
                string handoffLine = Loc.F("교대 경유 약 {0}초", handoffArrivals[index]);
                note.Text = note.Text.Length > 0 ? $"{note.Text}\n{handoffLine}" : handoffLine;
            }
            note.Visible = note.Text.Length > 0;
            note.TooltipText = strength.Length > 0
                ? Loc.T("전열을 지킬 수 있는 병력과 보이는 적을 비교한다. 사기와 이동 경로가 그대로일 때의 예상이다.")
                : opening.HasValue ? Loc.T("공성 장비가 방해받지 않을 때의 예상이다. 예비대 도착은 이동 경로를 기준으로 한다.") : note.Text;
            note.AddThemeColorOverride("font_color", timing switch
            {
                SiegeReliefTiming.BeforeOpening => UiPalette.Jade,
                SiegeReliefTiming.AfterOpening => UiPalette.Vermilion,
                _ => !covered && strength.Length > 0 ? UiPalette.GoldHi : UiPalette.CreamLo,
            });
        }

        UpdateSplitRelief();
        UpdateReliefPicker();
        _siegePanel!.CallDeferred(Control.MethodName.ResetSize);
    }

    private static string ReliefTimingText(SiegeOpening? opening, int arrival)
    {
        if (opening is not { } forecast)
            return string.Empty;

        return forecast.Compare(arrival) switch
        {
            SiegeReliefTiming.BeforeOpening => Loc.F("예비대가 약 {0}초 먼저 도착", forecast.MarginSeconds(arrival)),
            SiegeReliefTiming.NearOpening => Loc.T("도착 시점이 비슷함"),
            SiegeReliefTiming.AfterOpening => Loc.F("예비대가 약 {0}초 늦게 도착", -forecast.MarginSeconds(arrival)),
            _ => string.Empty,
        };
    }

    private void SelectSectorReserve(SiegeSector sector)
    {
        if (_session is not { Ready: true, AcceptsInput: true } || World.IsOver)
            return;

        int selectedId = _reliefPicker.GetSelectedId();
        if (_selectedSquads.Count != 1 || !_selectedSquads.Contains(selectedId))
            selectedId = -1;

        int id = _siegeReserves.Where(pair => pair.Value.Sector == sector && World.Squads[pair.Key].IsFighting)
            .OrderBy(pair => pair.Key == selectedId ? 0 : pair.Value.Returning ? 4
                : _reliefEtas.GetValueOrDefault(pair.Key, -1) >= 0 ? 1 : _queue.Has(pair.Key) ? 3 : 2)
            .ThenBy(pair => _reliefEtas.GetValueOrDefault(pair.Key, -1))
            .Select(pair => pair.Key).FirstOrDefault(-1);
        if (id >= 0)
        {
            SelectReliefSquad(id);
            return;
        }

        var sorties = ActiveSiegeCounterattacks(sector).OrderBy(pair => pair.Key).ToArray();
        if (sorties.Length == 0)
            return;

        SelectSiegeSector(sector);
        _selectedSquads.Clear();
        foreach (var sortie in sorties)
            _selectedSquads.Add(sortie.Key);
        FocusOffscreenSiegeSquad(World.Squads[sorties[0].Key]);
        UpdateSiegePanel();
        UpdateOrderBar();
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
            _reliefExchangeControls.Hide();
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
            int index = Array.IndexOf(ids, selected);
            if (index < 0)
            {
                int fastest = ids.MinBy(ReserveArrivalSort);
                index = Array.IndexOf(ids, fastest);
            }
            _reliefPicker.Select(index);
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

    private int ReserveArrivalSort(int id)
    {
        int eta = _reliefEtas.GetValueOrDefault(id, -1);
        return eta >= 0 && !_siegeReserves[id].Returning ? eta : int.MaxValue;
    }

    private static bool AtReliefPost(Squad squad, ReliefOrder order) => !order.Returning
        && FixVec2.DistanceSquared(squad.Anchor, order.Post) <= Fix64.FromFraction(1, 16);

    private SiegeInteriorThreat? TrackedInteriorThreat(ReliefOrder order) =>
        order.InteriorTarget is { } target ? SiegeOrders.InteriorThreat(World, target.SquadId) : null;

    private static bool InteriorTargetMoved(ReliefOrder order, SiegeInteriorThreat threat) =>
        order.InteriorTarget is { } target && threat.HasMoved(target.Sector, target.Post);

    private string ReliefStatus(int id, ReliefOrder order)
    {
        if (order.Handoff is { } handoff)
            return handoff.Destination is { } wall ? Loc.F("{0} 교대 대기", SiegeSectorName(wall)) : Loc.T("복귀 전 교대 대기");

        if (order.InteriorTarget.HasValue && !order.Returning)
        {
            if (TrackedInteriorThreat(order) is not { } threat)
                return Loc.T("차단할 적이 보이지 않음");
            if (InteriorTargetMoved(order, threat))
                return Loc.T("침입 병력 이동");
        }

        if (!_queue.Has(id) || AtReliefPost(World.Squads[id], order))
            return order.Returning ? Loc.T("복귀 중") : order.Fallback ? Loc.T("안쪽 방어선 배치")
                : order.Interior ? Loc.T("성 안쪽 차단 중") : Loc.T("배치 완료");

        int eta = _reliefEtas.GetValueOrDefault(id, -1);
        if (eta < 0)
            return Loc.T("이동 경로 없음");
        if (order.Returning)
            return Loc.F("복귀까지 약 {0}초", eta);

        return order.Fallback ? Loc.F("안쪽 방어선 도착 약 {0}초", eta)
            : order.Interior ? Loc.F("성 안쪽 도착 약 {0}초", eta) : Loc.F("도착 약 {0}초", eta);
    }

    private void UpdateReliefButtons()
    {
        _reliefExchangeQuote = null;
        _reliefExchangeControls.Hide();
        _reliefHandoffQuote = null;
        _reliefRecallHandoffQuote = null;
        _reliefHandoffRetryQuote = null;
        _reliefRecallHandoff.Hide();
        _reliefHandoffRetry.Hide();
        _reliefHandoffActions.Hide();
        int id = _reliefPicker.GetSelectedId();
        if (!_siegeReserves.TryGetValue(id, out ReliefOrder order))
        {
            _reliefRedirect.Disabled = _reliefRecall.Disabled = true;
            _interiorRedirect.Hide();
            _reliefHandoff.Hide();
            _reliefChangeForecast.Hide();
            return;
        }

        Squad squad = World.Squads[id];
        bool ready = _session is { Ready: true, AcceptsInput: true } && !World.IsOver && SiegeOrders.InGarrison(World, squad);
        var interiorChange = ready ? PlanInteriorRedirect(squad, order, _siegePressure) : null;
        _interiorRedirect.Visible = interiorChange.HasValue;
        if (interiorChange is { } nextPost)
        {
            _interiorRedirect.Text = Loc.F("길목 변경 (약 {0}초)", nextPost.Dispatch.Seconds);
            _interiorRedirect.TooltipText = Loc.F("같은 예비대를 {0}의 새 차단 위치로 보낸다.", SiegeSectorName(nextPost.Dispatch.Sector))
                + "\n" + InteriorBlockTimingText(nextPost);
            (string coverage, bool weakens) = InteriorReassignmentText(nextPost.Dispatch);
            if (coverage.Length > 0)
                _interiorRedirect.TooltipText += "\n" + coverage;
            if (weakens)
                _interiorRedirect.Text = Loc.F("{0} / 성벽 방어 약화", _interiorRedirect.Text);
        }
        FixVec2 post = SiegeOrders.ReinforcementPost(World, _siegeSector, 5);
        bool sameSector = !order.Returning && order.Sector == _siegeSector;
        bool samePost = sameSector && !order.Interior && !SiegeOrders.CanShiftReliefPost(World, _siegeSector, order.Post, post);
        int eta = ready && !samePost
            ? ReliefEta(squad, post, followCurrentPath: false) : -1;
        int homeEta = ready && !order.Returning ? ReliefEta(squad, order.Home, followCurrentPath: false) : -1;
        _reliefRedirect.Disabled = eta < 0;
        _reliefRecall.Disabled = homeEta < 0;
        string redirect = _siegeSector switch
        {
            SiegeSector.North => Loc.T("북쪽 배치"),
            SiegeSector.South => Loc.T("남쪽 배치"),
            _ => Loc.T("성문 배치"),
        };
        if (sameSector && !samePost)
            redirect = Loc.T("새 방어 위치로");
        _reliefRedirect.Text = eta > 0 ? Loc.F("{0} ({1}초)", redirect, eta) : redirect;
        _reliefRecall.Text = homeEta > 0 ? Loc.F("{0} ({1}초)", Loc.T("복귀"), homeEta) : Loc.T("복귀");
        _reliefRedirect.TooltipText = !ready ? Loc.T("지휘할 수 있는 부대가 없습니다.")
            : samePost ? Loc.T("이미 이 구역에 배치 명령을 내렸다.")
            : eta < 0 ? Loc.T("이동 경로 없음")
            : Loc.F("{0}으로 이동, 약 {1}초", SiegeSectorName(_siegeSector), eta);
        string timing = string.Empty;
        _reliefRecall.TooltipText = !ready ? Loc.T("지휘할 수 있는 부대가 없습니다.")
            : order.Returning ? ReliefStatus(id, order)
            : homeEta < 0 ? Loc.T("이동 경로 없음")
            : Loc.T("지금 고른 부대를 처음 출발한 자리로 돌려보낸다");
        SiegeReliefRisk? redirectRisk = eta > 0 ? ReliefDepartureRisk(squad, post, _siegePressure) : null;
        SiegeReliefRisk? recallRisk = homeEta > 0 ? ReliefDepartureRisk(squad, order.Home, _siegePressure) : null;
        var (redirectCoverage, redirectWeakens) = eta >= 0
            ? ReliefReassignmentText(new(squad, post, eta, Marching: true, ReinforcesWall: true)) : (string.Empty, false);
        var (recallCoverage, recallWeakens) = homeEta >= 0
            ? ReliefReassignmentText(new(squad, order.Home, homeEta, Marching: true, ReinforcesWall: false)) : (string.Empty, false);
        if (redirectCoverage.Length > 0)
        {
            _reliefRedirect.TooltipText += "\n" + redirectCoverage;
            timing = Loc.F("배치를 바꾸면 {0}", redirectCoverage);
        }
        if (recallCoverage.Length > 0)
            _reliefRecall.TooltipText += "\n" + recallCoverage;
        if (redirectRisk is { } exposed)
            _reliefRedirect.TooltipText += "\n" + ReliefDepartureText(exposed);
        if (recallRisk is { } abandoned)
            _reliefRecall.TooltipText += "\n" + ReliefDepartureText(abandoned);
        ReliefReplacement? incoming = ready && !order.Handoff.HasValue && (redirectRisk ?? recallRisk) is { } risk
            ? FindReliefReplacement(squad, order, risk, _siegePressure) : null;
        _reliefHandoff.Visible = order.Handoff.HasValue || incoming.HasValue && redirectRisk.HasValue;
        _reliefRecallHandoff.Visible = incoming.HasValue && recallRisk.HasValue;
        _reliefHandoffActions.Visible = _reliefHandoff.Visible || _reliefRecallHandoff.Visible;
        _reliefHandoff.Disabled = _reliefRecallHandoff.Disabled = !ready;
        if (order.Handoff is { } handoff)
        {
            ReliefHandoffForecast forecast = ForecastHandoff(squad, order, handoff, _siegePressure);
            _reliefHandoff.Text = Loc.T("교대 명령 취소");
            _reliefHandoff.TooltipText = Loc.T("교대 대기를 취소하고 지금 위치를 지킨다.");
            string pending = (handoff.Destination is { } wall
                ? Loc.F("{0} 전환 대기", SiegeSectorName(wall)) : Loc.T("복귀 전 교대 대기"))
                + "\n" + PendingHandoffStatus(handoff, forecast);
            timing = timing.Length > 0 ? timing + "\n" + pending : pending;
            if (_reliefHandoffEtas.TryGetValue(id, out int arrival))
                timing += "\n" + HandoffArrivalText(arrival, handoff.Destination);
            if (ready && StalledHandoff(forecast.State) && forecast.Gap is { } gap
                && FindReliefReplacement(squad, order, gap, _siegePressure, replace: handoff.Replacement) is { } replacement)
            {
                _reliefHandoffRetryQuote = (id, handoff, replacement);
                _reliefHandoffRetry.Text = Loc.F("{0}번 교대 투입 ({1}초)", ReliefSquadNumber(replacement.Id), replacement.Eta);
                _reliefHandoffRetry.TooltipText = Loc.F("지금 위치를 지키면서 {0}번 부대가 들어오기를 기다린다.", ReliefSquadNumber(replacement.Id));
                _reliefHandoffRetry.Show();
                int afterRelief = SiegeOrders.ReliefHandoffArrival(replacement.Eta, forecast.March);
                if (afterRelief > 0)
                    timing += "\n" + HandoffArrivalText(afterRelief, handoff.Destination, alternate: ReliefSquadNumber(replacement.Id));
            }
        }
        else if (incoming is { } next)
        {
            string wait = next.NewOrder is { } dispatch
                ? Loc.F("{0}에 {1}번 교대대 파견, 약 {2}초", SiegeSectorName(dispatch.Sector), ReliefSquadNumber(next.Id), next.Eta)
                : Loc.F("{0}번 교대대 도착까지 약 {1}초", ReliefSquadNumber(next.Id), next.Eta);
            if (_reliefHandoff.Visible)
            {
                _reliefHandoffQuote = new(id, _siegeSector, next);
                _reliefHandoff.Text = next.NewOrder.HasValue ? Loc.T("교대대를 보내고 전환") : Loc.T("교대 후 전환");
                string forecast = HandoffArrivalText(SiegeOrders.ReliefHandoffArrival(next.Eta, eta), _siegeSector);
                string orderTiming = next.NewOrder.HasValue ? wait
                    : Loc.F("{0}번 부대 도착 후 전환, 약 {1}초 뒤 출발", ReliefSquadNumber(next.Id), next.Eta);
                _reliefHandoff.TooltipText = orderTiming + "\n" + forecast;
                timing = string.Join('\n', new[] { timing, wait, forecast }.Where(line => line.Length > 0));
            }
            if (_reliefRecallHandoff.Visible)
            {
                _reliefRecallHandoffQuote = new(id, null, next);
                _reliefRecallHandoff.Text = next.NewOrder.HasValue ? Loc.T("교대대를 보내고 복귀") : Loc.T("교대 후 복귀");
                string forecast = HandoffArrivalText(SiegeOrders.ReliefHandoffArrival(next.Eta, homeEta), null);
                _reliefRecallHandoff.TooltipText = wait + "\n" + forecast;
                timing = string.Join('\n', new[] { timing, _reliefHandoff.Visible ? string.Empty : wait, forecast }
                    .Where(line => line.Length > 0));
            }
        }

        if (ready && !sameSector && PlanMarchingReliefExchange(id, _siegePressure, _reliefOpenings) is { } exchange)
        {
            _reliefExchangeQuote = exchange;
            _reliefExchangeControls.Show();
            _reliefExchangeForecast.Text = ExchangeCoverageLine(exchange.ToSelectedWall.Sector, exchange.SelectedCoverage)
                + "\n" + ExchangeCoverageLine(exchange.ToOriginalWall.Sector, exchange.OriginalCoverage);
            _reliefExchange.TooltipText = _reliefExchangeForecast.Text
                + "\n" + ReliefExchangeEta(exchange.ToSelectedWall, exchange.SelectedWallBefore)
                + "\n" + ReliefExchangeEta(exchange.ToOriginalWall, exchange.OriginalWallBefore);
        }

        if (recallCoverage.Length > 0)
            timing = string.Join('\n', new[] { timing, Loc.F("복귀시키면 {0}", recallCoverage) }.Where(line => line.Length > 0));
        UpdateReliefChangeForecast(timing, redirectRisk, recallRisk, redirectWeakens || recallWeakens);
        _reliefPicker.TooltipText = Loc.Of(World.UnitTypeOf(squad).Names) + "\n" + ReliefStatus(id, order);
    }

    private (string Text, bool Weakens) ReliefReassignmentText(SiegeReliefCommitment order, bool showHolding = false)
    {
        var changes = new List<string>(2);
        SiegeReliefCommitment? dependentOrder = null;
        foreach ((int guardId, ReliefOrder guard) in _siegeReserves)
        {
            if (guard.Handoff?.Replacement != order.Squad.Id
                || !_reliefCommitments.TryGetValue(guardId, out SiegeReliefCommitment pending)
                || pending.LeavesWallAt is not int wait || wait <= 0)
                continue;

            if (order.ReinforcesWall && SiegeOrders.CanHoldReliefPost(World, guard.Sector, order.Post))
            {
                int arrival = SiegeOrders.ReliefHandoffArrival(order.Seconds, pending.Seconds - wait);
                dependentOrder = pending with { LeavesWallAt = order.Seconds, Seconds = arrival };
            }
            else
            {
                dependentOrder = new(pending.Squad, pending.Squad.Anchor, 0, Marching: false, ReinforcesWall: false);
                changes.Add(Loc.F("{0}번 부대가 교대를 기다리며 지금 위치를 지킨다.", ReliefSquadNumber(guardId)));
            }
            break;
        }

        bool weakens = false;
        for (int i = 0; i < _siegePressure.Length; i++)
        {
            SiegePressure pressure = _siegePressure[i];
            if (pressure.Attackers == 0 && pressure.ThreateningEngine is null)
                continue;

            SiegeSector sector = (SiegeSector)i;
            SiegeReliefCoverage before = _reliefCoverage[i];
            SiegeReliefCoverage after = SiegeOrders.ForecastReliefCoverage(World, sector, pressure, _reliefCommitments, order,
                dependentOrder, _reliefOpenings[i]);
            if (showHolding && after.Holding != before.Holding)
                changes.Add(Loc.F("{0} 수비 병력 {1}명 → {2}명", SiegeSectorName(sector), before.Holding, after.Holding));
            weakens |= after.OpeningShortfall > before.OpeningShortfall || after.RemainingShortfall > before.RemainingShortfall
                || before.CoveredSeconds >= 0 && after.CoveredSeconds > before.CoveredSeconds;
            if (after.LosesCoverageAt is int loss && (before.LosesCoverageAt is null || loss < before.LosesCoverageAt))
            {
                weakens = true;
                changes.Add(Loc.F("{0}, {1}", SiegeSectorName(sector), HandoffCoverageLossText(loss)));
            }
            if (OpeningCoverageChange(sector, before, after) is { } openingChange)
                changes.Add(openingChange);
            if (before.RemainingShortfall != after.RemainingShortfall)
            {
                changes.Add(Loc.F("{0} 병력 부족 {1}명 → {2}명", SiegeSectorName(sector),
                    before.RemainingShortfall, after.RemainingShortfall));
                if (after.RemainingShortfall > 0)
                    continue;
            }
            if (after.CoveredSeconds > 0 && before.CoveredSeconds != after.CoveredSeconds)
            {
                string line = Loc.F("{0} 병력 확보까지 약 {1}초", SiegeSectorName(sector), after.CoveredSeconds);
                string timing = ReliefTimingText(_reliefOpenings[i], after.CoveredSeconds);
                changes.Add(timing.Length > 0 ? line + ", " + timing : line);
            }
        }
        return (string.Join('\n', changes), weakens);
    }

    private (string Text, bool Weakens) InteriorReassignmentText(SiegeReliefDispatch order) =>
        ReliefReassignmentText(new(order.Squad, order.Post, order.Seconds, Marching: true, ReinforcesWall: false), showHolding: true);

    private static string HandoffCoverageLossText(int seconds) =>
        Loc.F("약 {0}초 뒤 교대가 끝나면 수비 병력이 모자란다.", seconds);

    private SiegeReliefExchange? PlanMarchingReliefExchange(int id, IReadOnlyList<SiegePressure> pressure,
        IReadOnlyList<SiegeOpening?> openings)
    {
        if (MarchingRelief(id) is not { } selected || selected.Sector == _siegeSector)
            return null;

        IEnumerable<SiegeReliefDispatch> others = _siegeReserves.Where(pair => pair.Value.Sector == _siegeSector)
            .Select(pair => MarchingRelief(pair.Key)).OfType<SiegeReliefDispatch>();
        return SiegeOrders.PlanReliefExchange(World, selected, _siegeSector, others, pressure, openings,
            DepartingSiegeReserves().ToArray(), _reliefCommitments);
    }

    private SiegeReliefDispatch? MarchingRelief(int id)
    {
        if (!_siegeReserves.TryGetValue(id, out ReliefOrder order) || order.Returning || order.Interior
            || order.Handoff.HasValue || !_queue.Has(id)
            || _siegeReserves.Values.Any(reserve => reserve.Handoff?.Replacement == id))
            return null;

        Squad squad = World.Squads[id];
        if (AtReliefPost(squad, order) || !SiegeOrders.InGarrison(World, squad))
            return null;

        int eta = ReliefEta(squad, order.Post, followCurrentPath: true);
        return eta > 0 ? new SiegeReliefDispatch(squad, order.Sector, order.Post, eta) : null;
    }

    private string ExchangeCoverageLine(SiegeSector sector, SiegeReliefCoverageChange change) =>
        OpeningCoverageChange(sector, change.Before, change.After) ?? ExchangeArrivalLine(sector, change);

    private string? OpeningCoverageChange(SiegeSector sector, SiegeReliefCoverage before, SiegeReliefCoverage after) =>
        before.OpeningShortfall is { } oldGap && after.OpeningShortfall is { } newGap && oldGap != newGap
            ? Loc.F("{0} 개방 시 부족 병력 {1}명 → {2}명", SiegeSectorName(sector), oldGap, newGap)
            : null;

    private string ExchangeArrivalLine(SiegeSector sector, SiegeReliefCoverageChange change)
    {
        string wall = SiegeSectorName(sector);
        int before = change.Before.CoveredSeconds;
        int after = change.After.CoveredSeconds;
        if (after == 0)
            return Loc.F("{0} 방어 병력 확보", wall);
        if (after < 0)
            return change.Before.RemainingShortfall != change.After.RemainingShortfall
                ? Loc.F("{0} 병력 부족 {1}명 → {2}명", wall, change.Before.RemainingShortfall, change.After.RemainingShortfall)
                : Loc.F("{0} 병력 {1}명 부족", wall, change.After.RemainingShortfall);

        string line = before >= 0 && before != after
            ? Loc.F("{0} 병력 확보 {1}초 → {2}초", wall, before, after)
            : Loc.F("{0} 병력 확보까지 약 {1}초", wall, after);
        string timing = ReliefTimingText(_reliefOpenings[(int)sector], after);
        return timing.Length > 0 ? line + ", " + timing : line;
    }

    private string ReliefExchangeEta(SiegeReliefDispatch dispatch, int before)
    {
        return Loc.F("{0}, {1}번 부대 (약 {2}초 → {3}초)", SiegeSectorName(dispatch.Sector),
            ReliefSquadNumber(dispatch.Squad.Id), before, dispatch.Seconds);
    }

    private void ExchangeMarchingRelief()
    {
        if (_session is not { Ready: true, AcceptsInput: true } || LocalSide != 1 || World.IsOver
            || _reliefExchangeQuote is not { } shown || shown.ToSelectedWall.Sector != _siegeSector
            || shown.ToSelectedWall.Squad.Id != _reliefPicker.GetSelectedId())
            return;

        _siegeObservedTick = _reliefDisplayTick = int.MinValue / 2;
        UpdateSiegePanel();
        if (_reliefExchangeQuote is not { } plan
            || plan.ToSelectedWall.Squad.Id != shown.ToSelectedWall.Squad.Id
            || plan.ToOriginalWall.Squad.Id != shown.ToOriginalWall.Squad.Id
            || plan.ToOriginalWall.Post != shown.ToOriginalWall.Post || plan.ToSelectedWall.Post != shown.ToSelectedWall.Post)
        {
            _lastOrder = Loc.T("예비대 배치 예상이 바뀌었다. 다시 확인하세요.");
            return;
        }

        _swallowLeft = true;
        _moveTargetSquads.Clear();
        DeployRelief(plan.ToSelectedWall.Squad, plan.ToSelectedWall.Sector, plan.ToSelectedWall.Post);
        DeployRelief(plan.ToOriginalWall.Squad, plan.ToOriginalWall.Sector, plan.ToOriginalWall.Post);
        _lastOrder = Loc.F("{0}번과 {1}번 예비대의 목적지를 바꿨다.",
            ReliefSquadNumber(plan.ToSelectedWall.Squad.Id), ReliefSquadNumber(plan.ToOriginalWall.Squad.Id));
        UpdateSiegePanel();
    }

    private string HandoffArrivalText(int arrival, SiegeSector? destination, int alternate = 0)
    {
        if (destination is not { } wall)
            return alternate > 0
                ? Loc.F("{0}번으로 교대하면 약 {1}초 뒤 원래 자리에 복귀", alternate, arrival)
                : Loc.F("교대가 순조로우면 약 {0}초 뒤 원래 자리에 복귀", arrival);

        string time = alternate > 0
            ? Loc.F("{0}번으로 교대하면 기존 수비대는 약 {1}초 뒤 목적지 도착", alternate, arrival)
            : Loc.F("교대가 순조로우면 약 {0}초 뒤 도착", arrival);
        if (_reliefOpenings[(int)wall] is not { } forecast)
            return time;
        string timing = forecast.Compare(arrival) switch
        {
            SiegeReliefTiming.BeforeOpening => Loc.F("개방 약 {0}초 전", forecast.MarginSeconds(arrival)),
            SiegeReliefTiming.NearOpening => Loc.T("통로가 열릴 무렵"),
            SiegeReliefTiming.AfterOpening => Loc.F("개방 약 {0}초 뒤", -forecast.MarginSeconds(arrival)),
            _ => string.Empty,
        };
        return timing.Length == 0 ? time : $"{time}, {timing}";
    }

    private void UpdateReliefChangeForecast(string timing, SiegeReliefRisk? redirect, SiegeReliefRisk? recall, bool weakens)
    {
        var lines = new List<string>(3);
        if (timing.Length > 0)
            lines.Add(timing);
        if (redirect.HasValue && redirect == recall)
        {
            lines.Add(ReliefDepartureText(redirect.Value));
        }
        else
        {
            if (redirect is { } transfer)
                lines.Add(Loc.F("배치를 바꾸면 {0}", ReliefDepartureText(transfer)));
            if (recall is { } home)
                lines.Add(Loc.F("복귀시키면 {0}", ReliefDepartureText(home)));
        }

        _reliefChangeForecast.Text = string.Join('\n', lines);
        _reliefChangeForecast.Visible = lines.Count > 0;
        _reliefChangeForecast.AddThemeColorOverride("font_color", weakens || redirect.HasValue || recall.HasValue ? UiPalette.GoldHi : UiPalette.CreamLo);
    }

    private string ReliefDepartureText(SiegeReliefRisk risk) =>
        risk.Attackers == 0 ? Loc.F("{0}에 자리를 지킬 병력이 남지 않는다. 공성 장비가 접근 중이다.", SiegeSectorName(risk.Sector))
            : Loc.F("{0}에 자리를 지킬 병력 {1}명. 적 {2}명.", SiegeSectorName(risk.Sector), risk.DefendersLeft, risk.Attackers);

    private bool HasSiegeAssignment(Squad squad) => _queue.Has(squad.Id)
        || _siegeManeuvers.ContainsKey(squad.Id) || _siegeReserves.ContainsKey(squad.Id);

    private bool CanDeployRelief(Squad squad, SiegeSector sector, FixVec2 post) => SiegeOrders.InGarrison(World, squad)
        && (!_siegeReserves.TryGetValue(squad.Id, out ReliefOrder order) || order.Returning || order.Sector != sector
            || order.Interior || SiegeOrders.CanShiftReliefPost(World, sector, order.Post, post));

    private SiegeInteriorBlock? PlanInteriorRelief(IReadOnlyList<Squad> selected, IReadOnlyList<SiegePressure> pressure)
    {
        if (SiegeOrders.InteriorThreatIn(World, _siegeSector) is not { } threat)
            return null;
        FixVec2 post = threat.Post;
        bool NearbyInteriorOrder(ReliefOrder order) => order.Interior && !order.Returning && order.Sector == _siegeSector
            && FixVec2.DistanceSquared(order.Post, post) <= Fix64.FromInt(36);
        if (_siegeReserves.Any(pair => World.Squads[pair.Key].IsFighting && !pair.Value.Returning
            && (pair.Value.InteriorTarget?.SquadId == threat.SquadId || selected.Count == 0 && NearbyInteriorOrder(pair.Value))))
            return null;

        IEnumerable<Squad> candidates = selected.Count == 0 ? SiegeOrders.Reserves(World).Where(squad => !HasSiegeAssignment(squad))
            : selected.Where(squad => !_siegeReserves.TryGetValue(squad.Id, out ReliefOrder order) || !NearbyInteriorOrder(order));
        return SiegeOrders.PlanInteriorBlock(World, threat, pressure, candidates, DepartingSiegeReserves().ToArray());
    }

    private void IssueInteriorRelief()
    {
        if (_session is not { Ready: true, AcceptsInput: true } || LocalSide != 1 || World.IsOver || !World.IsSiege)
            return;

        Squad[] selected = OwnSelected().ToArray();
        if (_selectedSquads.Count != 0 && selected.Length == 0)
            return;

        if (_fallbackRelief is { } shown)
        {
            _reliefDisplayTick = _siegeObservedTick = _reliefDeploymentTick = int.MinValue / 2;
            UpdateSiegePanel();
            if (_fallbackRelief is { } current && current.Squad.Id == shown.Squad.Id
                && current.Sector == shown.Sector && current.Post == shown.Post)
            {
                _swallowLeft = true;
                _moveTargetSquads.Clear();
                DeployRelief(current.Squad, current.Sector, current.Post, fallback: true);
                _lastOrder = Loc.F("{0}번 부대에 안쪽 방어선을 맡긴다", ReliefSquadNumber(current.Squad.Id));
                UpdateSiegePanel();
            }
            return;
        }
        if (_interiorRelief is not { } shownBlock
            || PlanInteriorRelief(selected, SiegeOrders.Inspect(World)) is not { } plan
            || plan.Threat.SquadId != shownBlock.Threat.SquadId || plan.Dispatch.Squad.Id != shownBlock.Dispatch.Squad.Id
            || FixVec2.DistanceSquared(plan.Dispatch.Post, shownBlock.Dispatch.Post) > Fix64.One)
        {
            _reliefDeploymentTick = int.MinValue / 2;
            UpdateSiegePanel();
            return;
        }

        AssignInteriorRelief(plan);
    }

    private SiegeInteriorBlock? PlanInteriorRedirect(Squad squad, ReliefOrder order, IReadOnlyList<SiegePressure> pressure)
    {
        if (order.Returning || TrackedInteriorThreat(order) is not { } threat || !InteriorTargetMoved(order, threat))
            return null;

        return SiegeOrders.PlanInteriorBlock(World, threat, pressure, [squad],
            DepartingSiegeReserves().ToArray(), reposition: true);
    }

    private void RedirectInteriorReserve()
    {
        if (_session is not { Ready: true, AcceptsInput: true } || LocalSide != 1 || World.IsOver || !World.IsSiege)
            return;

        int id = _reliefPicker.GetSelectedId();
        if (_siegeReserves.TryGetValue(id, out ReliefOrder order)
            && PlanInteriorRedirect(World.Squads[id], order, SiegeOrders.Inspect(World)) is { } plan)
            AssignInteriorRelief(plan);
    }

    private void AssignInteriorRelief(SiegeInteriorBlock block)
    {
        SiegeReliefDispatch plan = block.Dispatch;
        _swallowLeft = true;
        _moveTargetSquads.Clear();
        DeployRelief(plan.Squad, plan.Sector, plan.Post, interiorTarget: block.Threat);
        _lastOrder = Loc.F("{0}번 부대에 성 안쪽 길목을 맡긴다", ReliefSquadNumber(plan.Squad.Id));
        UpdateSiegePanel();
    }

    private SiegeReliefCoverage CoverageWithNewOrders(SiegeSector sector, IReadOnlyList<ReliefDeployment> newOrders)
    {
        var commitments = new Dictionary<int, SiegeReliefCommitment>(_reliefCommitments);
        foreach (ReliefDeployment order in newOrders)
            commitments[order.Squad.Id] = new(order.Squad, order.Post, order.Eta, Marching: true, ReinforcesWall: true);
        return SiegeOrders.ForecastReliefCoverage(World, sector, _siegePressure[(int)sector], commitments,
            opening: _reliefOpenings[(int)sector]);
    }

    private ReliefDeployment? PlanAutomaticRelief(SiegeSector sector, IReadOnlyList<SiegePressure>? pressure = null)
    {
        pressure ??= _siegePressure.Length > 0 ? _siegePressure : SiegeOrders.Inspect(World);
        var leaving = DepartingSiegeReserves().ToArray();
        SiegeReliefCoverage coverage = _reliefCoverage[(int)sector];
        var need = new SiegeReliefNeed(sector, _reliefOpenings[(int)sector])
        {
            OpeningShortfall = coverage.OpeningShortfall ?? 0,
            RemainingShortfall = coverage.RemainingShortfall,
            RequireAdditionalDefenders = coverage.OpeningShortfall is > 0 || coverage.RemainingShortfall > 0,
        };
        bool Available(Squad squad) => squad.State == SquadState.Steady && !HasSiegeAssignment(squad);
        SiegeReliefDispatch? plan = SiegeOrders.PlanWallRelief(World, need, pressure, Available, leaving);
        return plan is { } dispatch ? new ReliefDeployment(dispatch.Squad, dispatch.Post, dispatch.Seconds) : null;
    }

    private void PrepareReliefDeployments(IReadOnlyList<Squad> selected, bool force = false)
    {
        if (!force && ReferenceEquals(_reliefDeploymentWorld, World) && _reliefDeploymentSector == _siegeSector
            && World.Tick - _reliefDeploymentTick < 5
            && _reliefDeploymentSelection.SequenceEqual(selected.Select(squad => squad.Id)))
            return;

        _reliefDeploymentWorld = World;
        _reliefDeploymentTick = World.Tick;
        _reliefDeploymentSector = _siegeSector;
        _reliefDeploymentSelection.Clear();
        _reliefDeployments.Clear();
        _reliefDeploymentBlocked.Clear();
        _interiorRelief = PlanInteriorRelief(selected, _siegePressure);
        _fallbackRelief = null;
        _fallbackEnemyArrival = null;
        if (selected.Count == 0)
        {
            if (PlanAutomaticRelief(_siegeSector, force ? SiegeOrders.Inspect(World) : null) is { } deployment)
                _reliefDeployments.Add(deployment);
            PrepareFallbackRelief(selected);
            return;
        }

        FixVec2 destination = SiegeOrders.ReinforcementPost(World, _siegeSector, 5);
        foreach (Squad squad in selected)
        {
            _reliefDeploymentSelection.Add(squad.Id);
            if (!CanDeployRelief(squad, _siegeSector, destination))
                continue;

            int preferred = _reliefDeployments.Count % 3;
            bool assigned = false;
            for (int offset = 0; offset < 3; offset++)
            {
                FixVec2 post = SiegeOrders.ReinforcementPost(World, _siegeSector, 5 + (preferred + offset) % 3);
                int eta = ReliefEta(squad, post, followCurrentPath: false);
                if (eta < 0)
                    continue;

                _reliefDeployments.Add(new ReliefDeployment(squad, post, eta));
                assigned = true;
                break;
            }

            if (!assigned)
                _reliefDeploymentBlocked.Add(squad.Id);
        }
        PrepareFallbackRelief(selected);
    }

    private void PrepareFallbackRelief(IReadOnlyList<Squad> selected)
    {
        int index = (int)_siegeSector;
        int committed = _reliefWallArrival[index];
        if (_interiorRelief.HasValue || committed == 0 || _siegeReserves.Any(pair =>
            pair.Value.Fallback && !pair.Value.Returning && pair.Value.Sector == _siegeSector && World.Squads[pair.Key].IsFighting))
            return;

        int wallArrival = _reliefDeployments.Count > 0
            ? CoverageWithNewOrders(_siegeSector, _reliefDeployments).CoveredSeconds : committed;
        IEnumerable<Squad> candidates = selected.Count == 0 ? SiegeOrders.Reserves(World).Where(squad => !HasSiegeAssignment(squad)) : selected;
        _fallbackRelief = SiegeOrders.PlanFallbackRelief(World, _siegeSector, _reliefOpenings[index], wallArrival,
            _siegePressure, candidates, DepartingSiegeReserves().ToArray());
        if (_fallbackRelief is { } plan)
            _fallbackEnemyArrival = SiegeOrders.ForecastEnemyArrivalAtFallback(World, plan, _reliefRoute);
    }

    private string ReliefDeploymentSummary(bool automatic)
    {
        if (_reliefDeployments.Count == 0)
        {
            return _reliefDeploymentBlocked.Count > 0 ? Loc.F("{0}개 부대 경로 없음", _reliefDeploymentBlocked.Count)
                : automatic ? Loc.T("투입 가능한 예비대 없음") : Loc.T("투입할 성 안의 근접 부대를 고른다");
        }

        if (automatic)
        {
            ReliefDeployment plan = _reliefDeployments[0];
            return Loc.F("{0} ({1}명), 약 {2}초", Loc.Of(World.UnitTypeOf(plan.Squad).Names), plan.Squad.Alive, plan.Eta);
        }

        int firstEta = _reliefDeployments.Min(plan => plan.Eta);
        string travel = Loc.F("{0}개 투입, 첫 도착 약 {1}초", _reliefDeployments.Count, firstEta);
        if (_reliefOpenings[(int)_siegeSector] is { } opening)
            travel += ", " + ReliefTimingText(opening, firstEta);
        return _reliefDeploymentBlocked.Count == 0 ? travel
            : travel + "\n" + Loc.F("{0}개 부대 경로 없음", _reliefDeploymentBlocked.Count);
    }

    private void DeployRelief(Squad squad, SiegeSector sector, FixVec2 post, SiegeInteriorThreat? interiorTarget = null, bool fallback = false)
    {
        ReliefOrder order = _siegeReserves.GetValueOrDefault(squad.Id,
            new ReliefOrder(squad.Anchor, squad.Facing, sector, post, Returning: false));
        Give(squad.Id, new[] { QueuedStep.MoveTo(post), QueuedStep.FaceTo(Fix64.Pi) }, append: false);
        _siegeReserves[squad.Id] = order with { Sector = sector, Post = post, Returning = false, Handoff = null, InteriorTarget = interiorTarget, Fallback = fallback };
        _reliefDeploymentTick = int.MinValue / 2;
        _reliefDisplayTick = int.MinValue / 2;
    }

    private void ChangeReliefOrder(bool recall)
    {
        if (_session is not { Ready: true, AcceptsInput: true } || LocalSide != 1 || World.IsOver)
        {
            return;
        }

        int id = _reliefPicker.GetSelectedId();
        if (!_siegeReserves.TryGetValue(id, out ReliefOrder order))
        {
            return;
        }

        Squad squad = World.Squads[id];
        FixVec2 destination = recall ? order.Home : SiegeOrders.ReinforcementPost(World, _siegeSector, 5);
        if (recall ? order.Returning || !SiegeOrders.InGarrison(World, squad) : !CanDeployRelief(squad, _siegeSector, destination))
            return;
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
            RecallRelief(squad, order);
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

    private void RecallRelief(Squad squad, ReliefOrder order)
    {
        Give(squad.Id, new[] { QueuedStep.MoveTo(order.Home), QueuedStep.FaceTo(order.HomeFacing) }, append: false);
        _siegeReserves[squad.Id] = order with { Post = order.Home, Returning = true, Handoff = null };
        _reliefDeploymentTick = _reliefDisplayTick = int.MinValue / 2;
    }

    private SiegeReliefRisk? ReliefDepartureRisk(Squad guard, FixVec2 destination, IReadOnlyList<SiegePressure> pressure) =>
        SiegeOrders.ReserveDepartureRisk(World, guard, destination, pressure, staying: HoldsWallForHandoff);

    private SiegeReliefRisk? HandoffDepartureRisk(Squad guard, SiegeSector sector, IReadOnlyList<SiegePressure> pressure) =>
        SiegeOrders.HandoffDepartureRisk(World, guard, sector, pressure[(int)sector], HoldsWallForHandoff);

    private bool HoldsWallForHandoff(Squad squad) => squad.Order == SquadOrderKind.Hold && !_queue.Has(squad.Id)
        && (!_siegeReserves.TryGetValue(squad.Id, out ReliefOrder order)
            || !order.Returning && !order.Handoff.HasValue && (!order.Interior || AtReliefPost(squad, order)));

    private IEnumerable<(Squad Squad, FixVec2 Post)> DepartingSiegeReserves() =>
        _siegeReserves.Where(pair => _queue.Has(pair.Key)).Select(pair => (World.Squads[pair.Key], pair.Value.Post));

    private ReliefReplacement? FindReliefReplacement(Squad guard, ReliefOrder order, SiegeReliefRisk risk,
        IReadOnlyList<SiegePressure> pressure, int replace = -1)
    {
        if (order.Returning || order.Sector != risk.Sector || !AtReliefPost(guard, order)
            || _siegeReserves.Any(pair => pair.Value.Sector == order.Sector && pair.Value.Handoff.HasValue
                && (replace < 0 || pair.Key != guard.Id)))
            return null;

        ReliefReplacement? best = null;
        foreach ((int id, ReliefOrder incoming) in _siegeReserves)
        {
            Squad replacement = World.Squads[id];
            if (id == guard.Id || id == replace || incoming.Returning || incoming.Interior
                || incoming.Sector != order.Sector || !_queue.Has(id)
                || !SiegeOrders.CanFinishReserveTransfer(World, risk, replacement, incoming.Post, alreadyCounted: false))
                continue;

            int eta = ReliefEta(replacement, incoming.Post, followCurrentPath: true);
            if (eta > 0 && (best is null || eta < best.Value.Eta))
                best = new ReliefReplacement(id, eta);
        }

        if (best.HasValue)
            return best;

        SiegeReliefDispatch? fresh = SiegeOrders.PlanReliefReplacement(World, risk, pressure,
            squad => squad.Id != guard.Id && squad.Id != replace && !HasSiegeAssignment(squad), DepartingSiegeReserves().ToArray());
        return fresh is { } dispatch ? new ReliefReplacement(dispatch.Squad.Id, dispatch.Seconds, dispatch) : null;
    }

    private void ChangeReliefHandoff(bool recall)
    {
        if (_session is not { Ready: true, AcceptsInput: true } || LocalSide != 1 || World.IsOver)
            return;

        int id = _reliefPicker.GetSelectedId();
        if (!_siegeReserves.TryGetValue(id, out ReliefOrder order) || !SiegeOrders.InGarrison(World, World.Squads[id]))
            return;

        if (order.Handoff.HasValue)
        {
            _siegeReserves[id] = order with { Handoff = null };
            _lastOrder = Loc.T("교대 명령을 취소했다.");
        }
        else
        {
            Squad guard = World.Squads[id];
            SiegeSector? sector = recall ? null : _siegeSector;
            ReliefHandoffQuote? shown = recall ? _reliefRecallHandoffQuote : _reliefHandoffQuote;
            SiegePressure[] pressure = SiegeOrders.Inspect(World);
            if (shown is not { } quote || quote.Guard != id || quote.Destination != sector
                || HandoffMarch(guard, order, sector) is not { } march
                || ReliefDepartureRisk(guard, march.Post, pressure) is not { } risk
                || FindReliefReplacement(guard, order, risk, pressure) is not { } incoming
                || incoming.Id != quote.Replacement.Id || incoming.NewOrder?.Post != quote.Replacement.NewOrder?.Post)
            {
                _lastOrder = Loc.T("예비대 배치 예상이 바뀌었다. 다시 확인하세요.");
                _siegeObservedTick = _reliefDisplayTick = int.MinValue / 2;
                UpdateSiegePanel();
                return;
            }

            if (incoming.NewOrder is { } dispatch)
                DeployRelief(dispatch.Squad, dispatch.Sector, dispatch.Post);
            _siegeReserves[id] = order with { Handoff = new ReliefHandoff(incoming.Id, sector) };
            _lastOrder = Loc.F("{0}번 부대가 교대를 기다린다.", ReliefSquadNumber(id));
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
        if (World.Tick % 5 == 0 && _siegeReserves.Values.Any(order => order.Handoff.HasValue))
            AdvanceReliefHandoffs();
    }

    private bool TryHandoffReplacement(ReliefOrder outgoing, Squad replacement, out ReliefOrder incoming) =>
        _siegeReserves.TryGetValue(replacement.Id, out incoming) && !incoming.Returning && !incoming.Interior
        && incoming.Sector == outgoing.Sector
        && SiegeOrders.InGarrison(World, replacement) && SiegeOrders.CanHoldReliefPost(World, outgoing.Sector, incoming.Post);

    private bool SettledHandoffReplacement(Squad replacement, ReliefOrder incoming) =>
        AtReliefPost(replacement, incoming) && replacement.Order == SquadOrderKind.Hold
        && !_queue.Has(replacement.Id) && replacement.State == SquadState.Steady;

    private (FixVec2 Post, int Eta)? HandoffMarch(Squad guard, ReliefOrder order, SiegeSector? sector)
    {
        FixVec2 post = sector is { } wall ? SiegeOrders.ReinforcementPost(World, wall, 5) : order.Home;
        bool available = sector is { } destination ? CanDeployRelief(guard, destination, post)
            : !order.Returning && SiegeOrders.InGarrison(World, guard);
        return available && ReliefEta(guard, post, followCurrentPath: false) is >= 0 and var eta
            ? (post, eta) : null;
    }

    private ReliefHandoffForecast ForecastHandoff(Squad guard, ReliefOrder order, ReliefHandoff handoff,
        IReadOnlyList<SiegePressure> pressure)
    {
        if (HandoffMarch(guard, order, handoff.Destination) is not { Eta: var march })
            return new(ReliefHandoffState.DestinationBlocked);

        Squad replacement = World.Squads[handoff.Replacement];
        bool assigned = TryHandoffReplacement(order, replacement, out ReliefOrder incoming);
        bool settled = assigned && SettledHandoffReplacement(replacement, incoming);
        if (HandoffDepartureRisk(guard, order.Sector, pressure) is not { } gap)
            return new(settled ? ReliefHandoffState.Ready : ReliefHandoffState.ReadyWithOtherDefenders, Wait: 0, March: march);
        if (!assigned)
            return new(ReliefHandoffState.ReplacementLost, gap, March: march);
        if (replacement.State != SquadState.Steady)
            return new(ReliefHandoffState.ReplacementShaken, gap, March: march);
        if (settled || !SiegeOrders.CanFinishReserveTransfer(World, gap, replacement, incoming.Post, alreadyCounted: false))
            return new(ReliefHandoffState.Shortfall, gap, March: march);

        int wait = _queue.Has(replacement.Id) ? ReliefEta(replacement, incoming.Post, followCurrentPath: true) : -1;
        return wait < 0 ? new(ReliefHandoffState.ReplacementBlocked, gap, March: march)
            : new(ReliefHandoffState.Marching, Wait: wait, March: march);
    }

    private static bool StalledHandoff(ReliefHandoffState state) => state is ReliefHandoffState.ReplacementLost
        or ReliefHandoffState.ReplacementShaken or ReliefHandoffState.ReplacementBlocked or ReliefHandoffState.Shortfall;

    private string PendingHandoffStatus(ReliefHandoff handoff, ReliefHandoffForecast forecast)
    {
        int unit = ReliefSquadNumber(handoff.Replacement);
        return forecast.State switch
        {
            ReliefHandoffState.Marching => Loc.F("{0}번 교대대 도착까지 약 {1}초", unit, forecast.Wait),
            ReliefHandoffState.ReplacementLost => Loc.F("{0}번 교대대가 이탈해 수비대가 자리를 지킨다.", unit),
            ReliefHandoffState.ReplacementShaken => Loc.F("{0}번 교대대가 흔들려 수비대가 자리를 지킨다.", unit),
            ReliefHandoffState.ReplacementBlocked => Loc.F("{0}번 교대대가 방어 지점에 닿지 못하고 있다.", unit),
            ReliefHandoffState.Shortfall when forecast.Gap is { } gap =>
                Loc.F("지금 성벽에 {0}명이 더 있어야 교대할 수 있다.", Math.Max(1, gap.Attackers) - gap.DefendersLeft),
            ReliefHandoffState.ReadyWithOtherDefenders => Loc.T("다른 부대가 성벽을 지킨다. 기존 수비대가 출발할 수 있다."),
            ReliefHandoffState.DestinationBlocked => handoff.Destination.HasValue
                ? Loc.T("다음 배치 지점까지 갈 수 없어 기존 위치를 지킨다.")
                : Loc.T("복귀할 길이 막혀 지금 위치를 지킨다."),
            _ => Loc.T("교대대가 자리를 잡고 방어 병력이 충분해지면 출발한다."),
        };
    }

    private void ReplaceStalledRelief()
    {
        int id = _reliefPicker.GetSelectedId();
        if (_session is not { Ready: true, AcceptsInput: true } || LocalSide != 1 || World.IsOver
            || _reliefHandoffRetryQuote is not { } shown || shown.Guard != id
            || !_siegeReserves.TryGetValue(id, out ReliefOrder order) || order.Handoff != shown.Previous)
            return;

        Squad guard = World.Squads[id];
        SiegePressure[] pressure = SiegeOrders.Inspect(World);
        var forecast = ForecastHandoff(guard, order, shown.Previous, pressure);
        if (!StalledHandoff(forecast.State) || forecast.Gap is not { } gap
            || FindReliefReplacement(guard, order, gap, pressure, replace: shown.Previous.Replacement) is not { } replacement
            || replacement.Id != shown.Replacement.Id || replacement.NewOrder?.Post != shown.Replacement.NewOrder?.Post)
        {
            _lastOrder = Loc.T("예비대 배치 예상이 바뀌었다. 다시 확인하세요.");
            _siegeObservedTick = _reliefDisplayTick = int.MinValue / 2;
            UpdateSiegePanel();
            return;
        }

        if (replacement.NewOrder is { } dispatch)
            DeployRelief(dispatch.Squad, dispatch.Sector, dispatch.Post);
        _siegeReserves[id] = order with { Handoff = shown.Previous with { Replacement = replacement.Id } };
        _lastOrder = Loc.F("{0}번 부대는 {1}번 부대가 올 때까지 자리를 지킨다.", ReliefSquadNumber(id), ReliefSquadNumber(replacement.Id));
        _reliefDisplayTick = int.MinValue / 2;
        UpdateSiegePanel();
    }

    private void AdvanceReliefHandoffs()
    {
        SiegePressure[] pressure = SiegeOrders.Inspect(World);
        foreach ((int id, ReliefOrder order) in _siegeReserves.ToArray())
        {
            if (order.Handoff is not { } handoff)
                continue;

            Squad guard = World.Squads[id];
            ReliefHandoffState state = ForecastHandoff(guard, order, handoff, pressure).State;
            if (state is not (ReliefHandoffState.Ready or ReliefHandoffState.ReadyWithOtherDefenders))
                continue;

            if (handoff.Destination is { } wall)
            {
                DeployRelief(guard, wall, SiegeOrders.ReinforcementPost(World, wall, 5));
                _lastOrder = Loc.F("교대를 마친 {0}번 부대가 {1}으로 출발한다.", ReliefSquadNumber(id), SiegeSectorName(wall));
            }
            else
            {
                RecallRelief(guard, order);
                _lastOrder = Loc.F("교대를 마친 {0}번 부대가 원래 자리로 돌아간다.", ReliefSquadNumber(id));
            }
        }
    }

    private void ForgetReliefOrder(int squadId)
    {
        if (_siegeReserves.Remove(squadId))
        {
            _reliefDeploymentTick = int.MinValue / 2;
            _reliefDisplayTick = int.MinValue / 2;
        }
    }
}
