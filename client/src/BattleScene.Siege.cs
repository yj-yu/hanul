using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Command;
using Hanul.Sim.Battle;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Client;

public partial class BattleScene
{

    private static readonly SiegeSector[] Sectors = { SiegeSector.North, SiegeSector.Gate, SiegeSector.South };
    private readonly Dictionary<int, SiegeManeuver> _siegeManeuvers = new();
    private long _siegeOrderSequence;
    private readonly Button[] _siegeRows = new Button[3];
    private StyleBox? _siegeRowSkin;
    private StyleBox? _siegeSelectedRowSkin;
    private PanelContainer? _siegePanel;
    private ScrollContainer _siegeScroll = null!;
    private Label _siegeTitle = null!;
    private Label _siegeDetail = null!;
    private Button _siegeLead = null!;
    private Button _siegeCounter = null!;
    private Button _siegeCounterRecall = null!;
    private Button _siegeBrace = null!;
    private readonly Button[] _assaultProgressButtons = new Button[3];
    private SiegeSector _siegeSector = SiegeSector.Gate;
    private int _localSiegeSide;
    private BattleWorld? _siegeObservedWorld;
    private SiegePressure[] _siegePressure = Array.Empty<SiegePressure>();
    private readonly FixVec2?[] _siegeAlertPosts = new FixVec2?[3];
    private int _siegeObservedTick;
    private readonly WallTerrain[] _siegeWallTerrain = new WallTerrain[3];

    private readonly record struct WallTerrain(int? Thickness, bool Water, FixVec2? Ford, FixVec2? WeakSection);

    private readonly record struct SiegeManeuver(SiegeEngine? Engine, SiegeSector Sector, int TargetId, FixVec2 ReturnTo,
        bool Crossing = false, long QueueOrder = 0, FixVec2? Staging = null, bool FollowsEngine = false, bool Withdrawing = false,
        bool AwaitingBreach = false, bool EnteringGate = false, SiegeCounterattack? Counterattack = null, bool EntryHeld = false);

    private void BuildSiegePanel()
    {
        _siegePanel = new PanelContainer
        {
            Name = "SiegeOrders",
            Position = new Vector2(3, BattleTopHud.BelowTechniqueBar),
            Visible = false,
        };
        _siegePanel.AddThemeStyleboxOverride("panel", UiKit.Box("panel_glass", 4));
        var column = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 2);
        _siegeScroll = BuildCommandScroll(column);
        _siegeScroll.Name = "SiegeOrderScroll";
        _siegePanel.AddChild(_siegeScroll);
        _siegeTitle = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiPalette.GoldHi);
        column.AddChild(_siegeTitle);
        _siegeRowSkin = UiKit.Box("button");
        _siegeSelectedRowSkin = UiKit.Box("button_selected");
        foreach (SiegeSector sector in Sectors)
        {
            Button row = Widgets.Button(string.Empty, Vector2.Zero, new Vector2(156, 16), small: true);
            row.Name = $"{sector}SiegeSector";
            row.CustomMinimumSize = new Vector2(156, 16);
            row.Alignment = HorizontalAlignment.Left;
            row.Pressed += () => SelectSiegeSector(sector);
            row.AddThemeStyleboxOverride("normal", _siegeRowSkin);
            _siegeRows[(int)sector] = row;
            column.AddChild(row);
            var note = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiPalette.CreamLo);
            note.Name = $"{sector}ReliefNote";
            note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            note.MouseFilter = Control.MouseFilterEnum.Stop;
            note.Visible = false;
            _reliefNotes[(int)sector] = note;
            column.AddChild(note);
            Button progress = Widgets.Button(string.Empty, Vector2.Zero, Vector2.Zero, small: true);
            progress.Name = $"{sector}AssaultProgress";
            progress.Alignment = HorizontalAlignment.Left;
            progress.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            progress.Pressed += () =>
            {
                if (LocalSide == 1)
                    SelectSectorReserve(sector);
                else
                    SelectAssaultSquads(sector);
            };
            progress.Hide();
            _assaultProgressButtons[(int)sector] = progress;
            column.AddChild(progress);
        }

        _siegeDetail = Widgets.Text(string.Empty, TextStyle.Muted, Vector2.Zero);
        _siegeDetail.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(_siegeDetail);
        var actions = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _siegeLead = Widgets.Button(string.Empty, Vector2.Zero, Vector2.Zero, primary: true, small: true);
        _siegeLead.Name = "IssuePrimarySiegeOrder";
        _siegeLead.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _siegeLead.Pressed += () => IssueSiegeOrder(counter: false);
        actions.AddChild(_siegeLead);
        _siegeCounter = Widgets.Button(Loc.T("역습"), Vector2.Zero, Vector2.Zero, small: true);
        _siegeCounter.Name = "IssueSecondarySiegeOrder";
        _siegeCounter.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _siegeCounter.Pressed += () => IssueSiegeOrder(counter: true);
        actions.AddChild(_siegeCounter);
        column.AddChild(actions);
        BuildReliefExchangeControls(column);
        _siegeCounterRecall = Widgets.Button(string.Empty, Vector2.Zero, Vector2.Zero, small: true, padding: 3);
        _siegeCounterRecall.Name = "RecallSiegeCounterattack";
        _siegeCounterRecall.Pressed += RecallSiegeCounterattack;
        _siegeCounterRecall.Hide();
        column.AddChild(_siegeCounterRecall);
        _interiorReliefButton = Widgets.Button(string.Empty, Vector2.Zero, Vector2.Zero, small: true, padding: 3);
        _interiorReliefButton.Name = "IssueInteriorRelief";
        _interiorReliefButton.Pressed += IssueInteriorRelief;
        _interiorReliefButton.Hide();
        column.AddChild(_interiorReliefButton);
        _siegeBrace = Widgets.Button(string.Empty, Vector2.Zero, Vector2.Zero, small: true);
        _siegeBrace.Name = "BraceGate";
        _siegeBrace.Pressed += IssueGateBrace;
        _siegeBrace.Hide();
        column.AddChild(_siegeBrace);
        BuildAssaultFallbackControls(column);
        BuildBridgeheadControls(column);
        BuildSplitReliefControls(column);
        BuildReliefControls(column);
        _help!.AddChild(_siegePanel);
        BuildEnginePanel();
    }

    private static string SiegeSectorName(SiegeSector sector) => sector switch
    {
        SiegeSector.North => Loc.T("북쪽 성벽"),
        SiegeSector.South => Loc.T("남쪽 성벽"),
        _ => Loc.T("성문"),
    };

    private void SelectSiegeSector(SiegeSector sector)
    {
        _siegeSector = sector;
        _reliefDisplayTick = int.MinValue / 2;
        _swallowLeft = true;
        SiegeEngine? threat = LocalSide == 1 ? SiegeOrders.ThreateningEngine(World, sector) : null;
        if (threat is not null && ReferenceEquals(_engineWorld, World))
        {
            int index = Array.IndexOf(_engineChoices, threat.Id);
            if (index >= 0)
            {
                _enginePicker.Select(index);
            }
        }

        if (_commandMode)
        {
            int? postern = LocalSide == 1 ? SiegeOrders.PosternIn(World, sector) : null;
            WallTerrain terrain = _siegeWallTerrain[(int)sector];
            FixVec2 focus = postern is int row ? World.SortieApron(row)
                : terrain.Ford ?? terrain.WeakSection ?? SiegeOrders.Post(World, sector, depth: 0);
            if (LocalSide == 1 && sector == SiegeSector.Gate && !World.GateStands)
            {
                focus = SiegeOrders.ReinforcementPost(World, sector, depth: 0);
            }

            _commandCam = ToPixels(SiegeAlertTarget(sector) ?? threat?.Position ?? focus);
        }

        UpdateSiegePanel();
        if (_reliefControls.Visible)
        {
            UpdateReliefButtons();
        }
    }

    private void UpdateSiegePanel()
    {
        if (_siegePanel is null)
        {
            return;
        }

        _siegePanel.Visible = World.IsSiege && !World.IsOver && LocalSide is 0 or 1;
        if (!_siegePanel.Visible)
        {
            _enginePanel!.Hide();
            return;
        }

        bool defending = LocalSide == 1;
        bool canOrder = _session!.AcceptsInput;
        bool newBattle = !ReferenceEquals(World, _siegeObservedWorld);
        if (newBattle)
        {
            _siegeWallTerrain[(int)SiegeSector.North] = ScanWallTerrain(SiegeSector.North);
            _siegeWallTerrain[(int)SiegeSector.South] = ScanWallTerrain(SiegeSector.South);
        }

        if (newBattle || World.Tick - _siegeObservedTick >= 5)
        {
            _siegePressure = SiegeOrders.Inspect(World);
            foreach (SiegeSector sector in Sectors)
            {
                int index = (int)sector;
                _siegeAlertPosts[index] = defending && _siegePressure[index].Attackers > 0
                    ? SiegeOrders.ReinforcementPost(World, sector, depth: 0) : null;
            }

            _siegeObservedWorld = World;
            _siegeObservedTick = World.Tick;
        }

        if (defending)
            UpdateReliefOverview(newBattle);
        _siegeTitle.Text = defending ? Loc.T("성곽 수비") : Loc.T("성곽 공격");
        int peakUrgency = defending ? _reliefPriority.Max() : 0;
        foreach (SiegeSector sector in Sectors)
        {
            Button row = _siegeRows[(int)sector];
            SiegePressure pressure = _siegePressure[(int)sector];
            string name = SiegeSectorName(sector);
            string status;
            Color tint;
            if (defending)
            {
                string? engineStatus = pressure.ThreateningEngine switch
                {
                    { Kind: SiegeEngineKind.Ram, State: SiegeEngineState.Docked } => Loc.T("충차 타격 중"),
                    { Kind: SiegeEngineKind.Ram, State: SiegeEngineState.Moving } => Loc.T("충차 접근 중"),
                    { State: SiegeEngineState.Docked, BridgeDamaged: true } => Loc.T("공성탑 다리 손상"),
                    { Kind: SiegeEngineKind.Tower, State: SiegeEngineState.Docked } => Loc.T("공성탑 다리 연결"),
                    { Kind: SiegeEngineKind.Tower, State: SiegeEngineState.Moving } => Loc.T("공성탑 접근 중"),
                    _ => null,
                };
                bool breach = sector == SiegeSector.Gate && !World.GateStands;
                bool shortOfSteadyDefenders = pressure.Attackers > 0 && _reliefCoverage[(int)sector].Shortfall > 0;
                status = pressure.Intruders > 0 ? Loc.F("성 안에 적 {0}명", pressure.Intruders)
                    : breach ? Loc.T("돌파됨")
                    : engineStatus is not null ? engineStatus
                    : pressure.Critical || shortOfSteadyDefenders ? Loc.F("위험 (적 {0}명)", pressure.Attackers)
                    : pressure.Attackers > 0 ? Loc.F("적 {0}명 접근", pressure.Attackers) : Loc.T("안정");
                tint = breach || pressure.Critical || shortOfSteadyDefenders ? UiPalette.Vermilion
                    : pressure.Attackers > 0 || engineStatus is not null ? UiPalette.GoldHi : UiPalette.CreamLo;
                row.TooltipText = Loc.F("인근 병력, 적 {0}명 / 아군 {1}명", pressure.Attackers, pressure.Defenders);
                if (engineStatus is not null)
                {
                    row.TooltipText += "\n" + Loc.T("선택하면 위협 장비를 장비 지휘창에 표시한다.");
                }

                if (pressure.ThreateningEngine is { State: SiegeEngineState.Docked, BridgeDamaged: true })
                {
                    row.TooltipText += "\n" + Loc.T("손상된 다리에서는 병력이 성벽을 더 느리게 건넌다.");
                }

                if (_commandMode && SiegeAlertTarget(sector).HasValue)
                {
                    row.TooltipText += "\n" + Loc.T("전장의 경고 표시를 누르면 이 구역으로 이동한다.");
                }
            }
            else
            {
                status = sector == SiegeSector.Gate
                    ? World.GateStands ? Loc.F("내구도 {0}%", GatePercent()) : Loc.T("돌파됨")
                    : WallRouteStatus(sector);
                tint = sector == SiegeSector.Gate ? UiPalette.GoldHi : pressure.Open ? UiPalette.Jade : UiPalette.Muted;
                row.TooltipText = Loc.T("구역 선택, 지휘 모드에서는 카메라 이동");
            }

            if (sector == SiegeSector.Gate)
            {
                int gateRow = World.GateCentre.Y.FloorToInt();
                row.TooltipText += "\n" + Loc.F("성문 폭 {0}칸, 문루 두께 {1}칸",
                    SiegeOrders.GateWidth(World), World.WallInsideX(gateRow) - World.WallFaceX(gateRow));
                if (World.GateBraceHp > 0)
                {
                    row.TooltipText += "\n" + Loc.F("성문 보강 {0}/{1}", World.GateBraceHp, World.GateBraceMaxHp);
                }

                if (World.GateStands && World.OrdinaryGateDamagePercent < 100)
                {
                    row.TooltipText += "\n" + Loc.F("견고한 성문, 일반 무기 피해 {0}% 적용, 충차와 공병은 감소 없음", World.OrdinaryGateDamagePercent);
                }
            }
            else
            {
                WallTerrain terrain = _siegeWallTerrain[(int)sector];
                if (terrain.Thickness is int thickness)
                {
                    row.TooltipText += "\n" + Loc.F("가장 얇은 성벽 구간 {0}칸", thickness);
                }

                if (terrain.Water)
                {
                    row.TooltipText += "\n" + (terrain.Ford.HasValue ? Loc.T("성벽 앞 수로, 여울로 건널 수 있다.") : Loc.T("성벽 앞에 수로가 있다."));
                }

                if (defending && SiegeOrders.PosternIn(World, sector) is not null)
                {
                    row.TooltipText += "\n" + Loc.T("샛문으로 보병 예비대가 출격할 수 있다.");
                }
            }

            bool current = _siegeSector == sector;
            if (defending && peakUrgency > 0 && _reliefPriority[(int)sector] == peakUrgency)
            {
                name = Loc.F("{0} (우선)", name);
                if (tint != UiPalette.Vermilion)
                    tint = UiPalette.GoldHi;
                row.TooltipText = Loc.T("지금 방어가 가장 시급한 구역") + "\n" + row.TooltipText;
            }
            row.Text = (current ? "▸ " : "   ") + name + "    " + status;
            StyleBox skin = (current ? _siegeSelectedRowSkin : _siegeRowSkin)!;
            if (row.GetThemeStylebox("normal") != skin)
            {
                row.AddThemeStyleboxOverride("normal", skin);
            }
            if (row.GetThemeColor("font_color") != tint)
            {
                row.AddThemeColorOverride("font_color", tint);
                row.AddThemeColorOverride("font_hover_color", tint);
                row.AddThemeColorOverride("font_pressed_color", tint);
            }
        }

        List<Squad> selected = OwnSelected().ToList();
        bool canOrderSelection = _selectedSquads.Count == 0 || selected.Count > 0;
        bool gate = _siegeSector == SiegeSector.Gate;
        if (defending && canOrderSelection)
            PrepareReliefDeployments(selected);

        _interiorReliefButton.Visible = defending && canOrder && canOrderSelection && (_interiorRelief.HasValue || _fallbackRelief.HasValue);
        _interiorOrderWeakensWall = false;
        if (_interiorReliefButton.Visible && _interiorRelief is { } interior)
        {
            SiegeReliefDispatch dispatch = interior.Dispatch;
            _interiorReliefButton.Text = Loc.F(interior.DeeperPost ? "뒤쪽 길목 선점 (약 {0}초)"
                : interior.Timing == SiegeReliefTiming.AfterOpening ? "성 안쪽 길목에서 맞서기 (약 {0}초)" : "성 안쪽 차단 (약 {0}초)", dispatch.Seconds);
            _interiorReliefButton.TooltipText = Loc.F("{0} ({1}명), 안쪽 길목 도착 약 {2}초",
                Loc.Of(World.UnitTypeOf(dispatch.Squad).Names), dispatch.Squad.Alive, dispatch.Seconds)
                + "\n" + InteriorBlockTimingText(interior);
            AppendInteriorReassignment(dispatch);
        }

        else if (_interiorReliefButton.Visible && _fallbackRelief is { } fallback)
        {
            _interiorReliefButton.Text = Loc.F("안쪽 방어선 배치 (약 {0}초)", fallback.Seconds);
            _interiorReliefButton.TooltipText = Loc.F("{0}번 부대가 돌파에 대비해 안쪽 길목에 선다.", ReliefSquadNumber(fallback.Squad.Id));
            if (_fallbackEnemyArrival is { } arrival)
                _interiorReliefButton.TooltipText += "\n" + InteriorBlockTimingText(Fix64.Ceiling(arrival).FloorToInt(),
                    SiegeOrders.CompareInteriorArrival(arrival, fallback.Seconds));
            else if (_reliefOpenings[(int)_siegeSector] is { } opening)
                _interiorReliefButton.TooltipText += "\n" + ReliefTimingText(opening, fallback.Seconds);
            AppendInteriorReassignment(fallback);
        }

        bool hasCounterTarget = defending && HasSiegeCounterattackTarget();
        var counterReserve = hasCounterTarget && selected.Count == 0 ? ChooseCounterReserve() : null;
        bool hasSelectedGarrison = defending && selected.Any(CanLaunchSiegeCounterattack);
        _siegeDetail.Text = selected.Count switch
        {
            0 when !canOrderSelection => Loc.T("지휘할 수 있는 부대가 없습니다."),
            _ when defending => ReliefDeploymentSummary(automatic: selected.Count == 0),
            0 => Loc.T("부대를 고르지 않으면 알맞은 부대를 보낸다"),
            1 => Loc.T("선택한 부대 1개"),
            _ => Loc.F("선택한 부대 {0}개", selected.Count),
        };
        _siegeLead.Text = defending ? Loc.T("예비대 투입") : gate
            ? World.GateStands ? Loc.T("성문 공격") : Loc.T("성문 진입")
            : Loc.T("성벽 우회");
        _siegeLead.TooltipText = defending ? Loc.T("선택한 근접 부대를 성 안쪽에 배치한다. 선택이 없으면 해당 위치에 먼저 도착할 대기 부대를 보낸다.")
            : gate ? World.GateStands ? Loc.T("돌파 부대를 성문으로 보낸다. 문이 무너지면 안으로 진격한다.")
                : Loc.T("부대를 성문 앞의 차선별로 정렬한 뒤 안으로 진입시킨다.")
            : Loc.T("도보 부대를 사다리나 공성탑으로 보낸다. 공성탑이 닿을 때까지 대기한다.");
        if (defending && gate && !World.GateStands)
        {
            FixVec2 post = SiegeOrders.ReinforcementPost(World, SiegeSector.Gate, depth: 5);
            string direction = post.Y < World.GateCentre.Y ? Loc.T("북쪽")
                : post.Y > World.GateCentre.Y ? Loc.T("남쪽") : Loc.T("성문 중앙");
            _siegeLead.TooltipText += "\n" + Loc.F("예비대 배치 방향, {0}", direction);
        }

        string? blockedAssault = !defending && canOrderSelection ? AssaultBlockedReason(selected, _siegeSector) : null;
        _siegeLead.Disabled = !canOrder || !canOrderSelection
            || (defending ? _reliefDeployments.Count == 0 : blockedAssault is not null);
        if (!canOrderSelection)
            _siegeLead.TooltipText = Loc.T("지휘할 수 있는 부대가 없습니다.");
        else if (blockedAssault is not null)
            _siegeLead.TooltipText = blockedAssault;
        bool canCancel = !defending && selected.Any(CanCancelBridgeAssault);
        _siegeCounter.Visible = defending || canCancel;
        _siegeCounter.Text = defending ? Loc.T("역습") : Loc.T("우회 명령 취소");
        _siegeCounter.Disabled = !canOrder || !canOrderSelection
            || (defending ? !hasCounterTarget || (!hasSelectedGarrison && counterReserve is null) : !canCancel);
        _siegeCounter.TooltipText = defending
            ? Loc.T("성벽이나 열린 성문 주변의 적과 짧게 교전하고 복귀한다. 적이 물러나면 추격하지 않는다.")
            : Loc.T("선택한 부대의 우회 명령을 취소한다. 건너던 부대는 성벽 밖으로 물린다.");
        if (counterReserve is { } plan)
        {
            int seconds = Math.Max(1, Fix64.Ceiling(plan.Seconds).FloorToInt());
            _siegeCounter.TooltipText += "\n" + Loc.F("{0} ({1}명)이 약 {2}초 뒤 적에게 닿는다.",
                Loc.Of(World.UnitTypeOf(plan.Reserve).Names), plan.Reserve.Alive, seconds);
        }

        UpdateSiegeCounterRecall(defending && canOrder);
        if (!defending)
        {
            UpdateAssaultFallback(canOrder);
            UpdateBridgehead(canOrder && canOrderSelection, selected);
            UpdateWallEntryControl(canOrder);
            _reliefControls.Hide();
            _reliefExchangeControls.Hide();
            foreach (Button button in _splitReliefButtons)
                button.Hide();
            foreach (Button button in _singleReliefButtons)
                button.Hide();
            _splitReliefForecast.Hide();
            UpdateAssaultEntryForecasts(canOrder && canOrderSelection, selected, newBattle);
            foreach (SiegeSector sector in Sectors)
                UpdateAssaultProgress(sector);
        }

        else
        {
            _assaultFallbackButton.Hide();
            _assaultFallbackNotice.Hide();
            _bridgeheadControls.Hide();
            UpdateWallEntryControl(canOrder: false);
        }

        UpdateGateBracePanel(defending && gate, canOrder && canOrderSelection, selected);
        UpdateEnginePanel(canOrder, defending);
        ResizeSiegePanel();
        _enginePanel!.Position = _siegePanel.Position + new Vector2(_siegePanel.GetCombinedMinimumSize().X + 8, 0);
    }

    private void ResizeSiegePanel()
    {
        PanelContainer panel = _siegePanel!;
        Vector2 contents = _siegeScroll.GetChild<Control>(0).GetCombinedMinimumSize();
        float insets = panel.GetThemeStylebox("panel").GetMinimumSize().Y;
        float room = Mathf.Max(18f, _help!.Size.Y - panel.Position.Y - insets - 4f);
        float scrollbar = contents.Y > room ? Widgets.VerticalScrollbarWidth : 0f;
        var size = new Vector2(contents.X + scrollbar, Mathf.Min(contents.Y, room));
        if (_siegeScroll.CustomMinimumSize != size)
        {
            _siegeScroll.CustomMinimumSize = size;
            panel.ResetSize();
        }
    }

    private void UpdateAssaultProgress(SiegeSector sector)
    {
        int approaching = 0, waiting = 0, crossing = 0, held = 0;
        bool gate = sector == SiegeSector.Gate;
        foreach ((int id, SiegeManeuver order) in _siegeManeuvers)
        {
            Squad squad = World.Squads[id];
            if (!IsActiveAssault(squad, order, sector))
                continue;

            if (gate)
            {
                if (order.EntryHeld)
                    held++;
                else if (order.EnteringGate)
                    crossing++;
                else if (World.HasTroopsAtClosedGate(squad))
                    waiting++;
                else
                    approaching++;
            }
            else if (order.Crossing)
            {
                crossing++;
            }
            else if (order.EntryHeld)
            {
                held++;
            }
            else if (order.Staging is { } staging && !_queue.Has(id)
                && FixVec2.DistanceSquared(squad.Anchor, staging) <= Fix64.One)
            {
                waiting++;
            }
            else
            {
                approaching++;
            }
        }

        Button progress = _assaultProgressButtons[(int)sector];
        bool visible = approaching + waiting + crossing + held > 0;
        if (progress.Visible != visible)
        {
            progress.Visible = visible;
            _siegePanel!.CallDeferred(Control.MethodName.ResetSize);
        }
        if (!progress.Visible)
            return;

        progress.TooltipText = gate ? Loc.T("클릭하면 성문에 접근하거나 진입 중인 부대를 모두 선택합니다.")
            : Loc.T("클릭하면 이 성벽을 우회 중인 부대를 모두 선택합니다.");

        if (gate)
        {
            string gateStatus = World.GateStands ? Loc.F("접근 {0}개, 성문 앞 {1}개", approaching, waiting)
                : crossing > 0 ? Loc.F("성문 진입 중 {0}개 부대", crossing) : string.Empty;
            if (held > 0)
                gateStatus = gateStatus.Length == 0 ? Loc.F("진입 보류 {0}개", held) : gateStatus + ", " + Loc.F("진입 보류 {0}개", held);
            progress.Text = gateStatus;
            return;
        }

        var status = new List<string>(4);
        if (approaching > 0)
            status.Add(Loc.F("접근 {0}개", approaching));
        if (waiting > 0)
            status.Add(Loc.F("대기 {0}개", waiting));
        if (crossing > 0)
            status.Add(Loc.F("건너는 중 {0}개", crossing));
        if (held > 0)
            status.Add(Loc.F("진입 보류 {0}개", held));
        progress.Text = string.Join(", ", status);
    }

    private bool IsActiveAssault(Squad squad, SiegeManeuver order, SiegeSector sector)
    {
        if (squad.Side != 0 || !squad.IsFighting || order.Sector != sector)
            return false;
        if (sector == SiegeSector.Gate)
            return World.GateStands ? order.AwaitingBreach
                : !World.InsideWalls(squad.Anchor) && (order.EntryHeld || order.EnteringGate && PendingGateRow(squad) is not null);

        return order.Engine is { Stands: true, HasReleasedApproach: false } && !order.Withdrawing && !World.InsideWalls(squad.Anchor);
    }

    private void SelectAssaultSquads(SiegeSector sector)
    {
        if (_session is not { Ready: true, AcceptsInput: true } || World.IsOver || LocalSide != 0)
            return;

        Squad[] assault = _siegeManeuvers.Select(pair => (Squad: World.Squads[pair.Key], Order: pair.Value))
            .Where(entry => IsActiveAssault(entry.Squad, entry.Order, sector))
            .Select(entry => entry.Squad).ToArray();
        if (assault.Length == 0)
            return;

        _selectedSquads.Clear();
        _selectedSquads.UnionWith(assault.Select(squad => squad.Id));
        _siegeSector = sector;
        _swallowLeft = true;
        Squad closest = assault.OrderBy(squad => FixVec2.DistanceSquared(squad.Anchor, _siegeManeuvers[squad.Id].Engine?.Dock ?? World.GateCentre))
            .ThenBy(squad => squad.Id).First();
        FocusOffscreenSiegeSquad(closest);
        _lastOrder = sector == SiegeSector.Gate ? Loc.F("성문 돌파 부대 {0}개 선택", assault.Length)
            : Loc.F("{0} 우회 부대 {1}개 선택", SiegeSectorName(sector), assault.Length);
        UpdateOrderBar();
        UpdateSiegePanel();
    }

    private void FocusOffscreenSiegeSquad(Squad squad)
    {
        Vector2 point = ToPixels(squad.Anchor);
        if (!_commandMode || BattleRenderBounds().HasPoint(PresentedBattleFoot(point)))
            return;

        EndBattleCameraDrag();
        _zoomAnchor = null;
        _commandCam = ClampToField(point);
    }

    private void UpdateGateBracePanel(bool show, bool canOrder, List<Squad> selected)
    {
        _siegeBrace.Visible = show && World.GateStands && !World.GateBraceBuilt;
        if (!_siegeBrace.Visible)
        {
            return;
        }

        Squad? builder = World.GateBraceBuilder;
        _siegeBrace.Disabled = !canOrder || builder is not null || ChooseGateBraceBuilder(selected) is null;
        _siegeBrace.Text = builder is null ? Loc.T("성문 보강")
            : World.GateBraceUnderThreat ? Loc.T("교전으로 보강 중단")
            : builder.Anchor != World.GateBracePost ? Loc.T("보강 부대 이동 중")
            : Loc.F("보강 작업 {0}%", World.GateBraceWorkTicks * 100 / BattleWorld.GateBraceDuration);
        _siegeBrace.TooltipText = Loc.F("보병이 성문 안에서 {0}초 동안 작업한다. 전투 중 한 번, 추가 피해 {1}을 막는다.",
            BattleWorld.GateBraceDuration / SimClock.BattleTicksPerSecond, World.GateBraceMaxHp);
        if (builder is not null)
        {
            _siegeBrace.TooltipText += "\n" + Loc.T("성문에 적이 접근하면 작업이 멈춘다. 다른 이동이나 공격 명령을 내리면 작업을 취소한다.");
        }
        else if (_siegeBrace.Disabled && canOrder)
        {
            _siegeBrace.TooltipText += "\n" + Loc.T("성 안에 있는 도보 예비대가 필요하다.");
        }
    }

    private Squad? ChooseGateBraceBuilder(IReadOnlyCollection<Squad> selected)
    {
        IEnumerable<Squad> candidates = selected.Count > 0 ? selected : World.Squads.Where(squad =>
            squad.Order == SquadOrderKind.Hold && !HasSiegeAssignment(squad));
        return candidates.Where(World.CanBuildGateBrace)
            .OrderBy(squad => FixVec2.DistanceSquared(squad.Anchor, World.GateBracePost))
            .ThenBy(squad => squad.Id).FirstOrDefault();
    }

    private void IssueGateBrace()
    {
        if (_session is not { Ready: true, AcceptsInput: true } || LocalSide != 1 || _siegeSector != SiegeSector.Gate)
            return;

        Squad[] selected = OwnSelected().ToArray();
        if ((_selectedSquads.Count > 0 && selected.Length == 0) || ChooseGateBraceBuilder(selected) is not { } builder)
        {
            return;
        }

        _moveTargetSquads.Clear();
        _swallowLeft = true;
        _queue.Clear(builder.Id);
        _siegeManeuvers.Remove(builder.Id);
        ForgetReliefOrder(builder.Id);
        Submit(new SquadOrderCommand
        {
            Tick = 0, PlayerId = 0, Sequence = 0, SquadId = builder.Id, Order = SquadOrderKind.BraceGate,
        });
        _lastOrder = Loc.T("성문 보강");
    }

    private FixVec2? SiegeAlertTarget(SiegeSector sector)
    {
        int index = (int)sector;
        if (LocalSide != 1 || !ReferenceEquals(World, _siegeObservedWorld))
        {
            return null;
        }

        return _siegePressure[index].ThreateningEngine?.Position ?? _siegeAlertPosts[index]
            ?? (sector == SiegeSector.Gate && !World.GateStands ? World.GateCentre : null);
    }

    private Vector2 SiegeAlertPosition(FixVec2 target) => ToPixels(target) - new Vector2(15f, 11f) / _zoom;

    private bool TrySelectSiegeAlert(Vector2 at)
    {
        if (!_commandMode || _siegePanel is not { Visible: true } || LocalSide != 1)
        {
            return false;
        }

        SiegeSector? closest = null;
        float radius = 8f / _zoom;
        float best = radius * radius;
        foreach (SiegeSector sector in Sectors)
        {
            if (SiegeAlertTarget(sector) is not { } target)
            {
                continue;
            }

            float distance = at.DistanceSquaredTo(SiegeAlertPosition(target));
            if (distance < best)
            {
                best = distance;
                closest = sector;
            }
        }

        if (closest is not SiegeSector selected)
        {
            return false;
        }

        SelectSiegeSector(selected);
        return true;
    }

    private void DrawSiegeAlerts()
    {
        if (LocalSide != 1)
        {
            return;
        }

        float radius = 6.5f / _zoom;
        foreach (SiegeSector sector in Sectors)
        {
            if (SiegeAlertTarget(sector) is not { } target)
            {
                continue;
            }

            Vector2 at = SiegeAlertPosition(target);
            bool critical = _siegePressure[(int)sector].Critical || (sector == SiegeSector.Gate && !World.GateStands);
            Color tint = critical ? UiPalette.Vermilion : UiPalette.GoldHi;
            DrawCircle(at, radius, UiPalette.Ink);
            DrawArc(at, radius, 0, Mathf.Tau, 16, tint, 1f / _zoom);
            DrawLine(at + new Vector2(0, -3.2f / _zoom), at + new Vector2(0, 0.9f / _zoom), tint, 1.2f / _zoom);
            DrawCircle(at + new Vector2(0, 2.8f / _zoom), 0.75f / _zoom, tint);
            if (critical)
            {
                DrawArc(at, radius + 2f / _zoom, 0, Mathf.Tau, 16, tint, 0.9f / _zoom);
            }
        }
    }

    private void DrawSiegeLandmarks()
    {
        if (!_commandMode || _siegePanel is not { Visible: true })
        {
            return;
        }

        DrawSiegeAlerts();
        WallTerrain terrain = _siegeWallTerrain[(int)_siegeSector];
        if (terrain.Ford is { } ford)
        {
            DrawArc(ToPixels(ford), 7f, 0, Mathf.Tau, 16, UiPalette.Jade, 1.5f / _zoom);
        }

        if (terrain.WeakSection is { } wall)
        {
            int row = wall.Y.FloorToInt();
            DrawLine(ToPixels(wall), ToPixels(FixVec2.FromInts(World.WallInsideX(row), row)), UiPalette.GoldHi, 2f / _zoom);
        }

        if (LocalSide != 1)
        {
            DrawBridgeheadPreview();
            DrawWallEntryPreview();
            return;
        }

        if (_interiorReliefButton.Visible && (_interiorRelief?.Dispatch ?? _fallbackRelief) is { } innerLine)
        {
            Vector2 point = ToPixels(innerLine.Post);
            var timing = _interiorRelief?.Timing ?? SiegeOrders.CompareInteriorArrival(_fallbackEnemyArrival, innerLine.Seconds);
            Color tint = !_interiorOrderWeakensWall && timing == SiegeReliefTiming.BeforeOpening ? UiPalette.Jade : UiPalette.GoldHi;
            DrawArc(point, 8f / _zoom, 0, Mathf.Tau, 20, tint, 1.5f / _zoom);
            DrawLine(point + new Vector2(0f, -5f / _zoom), point + new Vector2(0f, 5f / _zoom), tint, 1.5f / _zoom);
        }

        if (_siegeSector == SiegeSector.Gate && World.GateBraceBuilder is { } builder)
        {
            Vector2 post = ToPixels(World.GateBracePost);
            Color tint = World.GateBraceUnderThreat ? UiPalette.Vermilion : UiPalette.Jade;
            DrawDashedLine(ToPixels(builder.Anchor), post, tint, 1f / _zoom, 5f);
            DrawArc(post, 7f, 0, Mathf.Tau, 16, tint, 1.5f / _zoom);
        }

        foreach (int row in World.PosternRows)
        {
            if (_sortiePreview.ContainsKey(row) || _sortieReturns.ContainsKey(row))
            {
                continue;
            }

            Vector2 position = ToPixels(World.SortieApron(row));
            DrawArc(position, 5f, 0, Mathf.Tau, 12, UiPalette.Jade, 1.5f / _zoom);
        }
    }

    private void AppendInteriorReassignment(SiegeReliefDispatch dispatch)
    {
        (string coverage, bool weakens) = InteriorReassignmentText(dispatch);
        if (coverage.Length > 0)
            _interiorReliefButton.TooltipText += "\n" + coverage;
        _interiorOrderWeakensWall = weakens;
        if (weakens)
            _interiorReliefButton.Text = Loc.F("{0} / 성벽 방어 약화", _interiorReliefButton.Text);
    }

    private static string InteriorBlockTimingText(SiegeInteriorBlock block) => InteriorBlockTimingText(block.EnemySeconds, block.Timing);

    private static string InteriorBlockTimingText(int? enemySeconds, SiegeReliefTiming result)
    {
        string timing = result switch
        {
            SiegeReliefTiming.BeforeOpening => Loc.T("예비대가 먼저 자리를 잡을 수 있다."),
            SiegeReliefTiming.NearOpening => Loc.T("양쪽이 거의 동시에 닿을 수 있다."),
            SiegeReliefTiming.AfterOpening => Loc.T("적이 먼저 닿을 수 있다."),
            _ => Loc.T("적의 도착 시각을 가늠할 수 없다."),
        };
        return enemySeconds switch
        {
            0 => Loc.T("적이 이미 이 방어선보다 깊이 들어왔다."),
            int eta => Loc.F("적이 곧장 오면 약 {0}초. {1}", eta, timing),
            _ => timing,
        };
    }

    private int GatePercent()
    {
        int max = World.GateStartingHp;
        return (int)Math.Ceiling(100.0 * World.GateHp / Math.Max(1, max));
    }

    private WallTerrain ScanWallTerrain(SiegeSector sector)
    {
        int middle = World.GateCentre.Y.FloorToInt();
        int start = sector == SiegeSector.North ? 0 : middle + 1;
        int end = sector == SiegeSector.North ? middle : World.FieldSize;
        int thickness = int.MaxValue;
        int narrowRow = -1;
        int fordRow = -1;
        bool water = false;
        for (int row = start; row < end; row++)
        {
            int face = World.WallFaceX(row);
            if (face <= 0 || World.Field.At(face, row) != Ground.Wall)
            {
                continue;
            }

            int width = World.WallInsideX(row) - face;
            if (width < thickness || (width == thickness && Math.Abs(row - middle) < Math.Abs(narrowRow - middle)))
            {
                thickness = width;
                narrowRow = row;
            }

            Ground approach = World.Field.At(face - 1, row);
            water |= approach == Ground.Water;
            if (approach == Ground.Ford && (fordRow < 0 || Math.Abs(row - middle) < Math.Abs(fordRow - middle)))
            {
                fordRow = row;
            }
        }

        int gateDepth = World.WallInsideX(middle) - World.WallFaceX(middle);
        FixVec2? ford = water && fordRow >= 0 ? FixVec2.FromInts(World.WallFaceX(fordRow) - 1, fordRow) : null;
        FixVec2? wall = narrowRow >= 0 && thickness < gateDepth ? FixVec2.FromInts(World.WallFaceX(narrowRow), narrowRow) : null;
        return new WallTerrain(narrowRow >= 0 ? thickness : null, water, ford, wall);
    }

    private string WallRouteStatus(SiegeSector sector)
    {
        IEnumerable<SiegeEngine> engines = SiegeOrders.WallEngines(World, sector);
        IEnumerable<SiegeEngine> towers = engines.Where(e => e.Kind == SiegeEngineKind.Tower && e.State == SiegeEngineState.Docked);
        if (towers.Any(t => !t.BridgeDamaged))
        {
            return Loc.T("공성탑 연결");
        }

        if (towers.Any())
        {
            return Loc.T("공성탑 다리 손상");
        }

        if (engines.Any(e => e.Kind == SiegeEngineKind.Ladder))
        {
            return Loc.T("사다리 설치");
        }

        return engines.Any(e => e.State == SiegeEngineState.Moving) ? Loc.T("공성탑 접근 중")
            : engines.Any() ? Loc.T("공성탑 대기") : Loc.T("등반 장비 없음");
    }

    private void IssueSiegeOrder(bool counter)
    {
        if (_session is not { Ready: true, AcceptsInput: true } || World.IsOver || !World.IsSiege || LocalSide is not (0 or 1))
        {
            return;
        }

        Squad[] selected = OwnSelected().ToArray();
        if (_selectedSquads.Count > 0 && selected.Length == 0)
        {
            _lastOrder = Loc.T("지휘할 수 있는 부대가 없습니다.");
            return;
        }

        _swallowLeft = true;
        if (LocalSide == 0 && counter)
        {
            Squad[] cancelled = selected.Where(CanCancelBridgeAssault).ToArray();
            foreach (Squad squad in cancelled)
            {
                CancelBridgeAssault(squad, _siegeManeuvers[squad.Id]);
            }

            if (cancelled.Length > 0)
            {
                _moveTargetSquads.Clear();
                _lastOrder = Loc.F("우회 명령 취소, {0}개 부대", cancelled.Length);
            }

            return;
        }

        int issued = LocalSide == 0 ? IssueSiegeAssault(selected, _siegeSector) : IssueSiegeDefense(selected, counter);
        if (issued == 0)
        {
            return;
        }

        _moveTargetSquads.Clear();
        string action = counter ? Loc.T("역습") : _siegeLead.Text;
        string sector = SiegeSectorName(_siegeSector);
        string receipt = issued == 1 ? Loc.F("{0}, {1}, 부대 1개", action, sector)
            : Loc.F("{0}, {1}, {2}개 부대", action, sector, issued);
        if (LocalSide == 1 && !counter)
        {
            if (_reliefDeploymentBlocked.Count > 0)
                receipt = Loc.F("{0}, {1}개 부대는 경로 없음", receipt, _reliefDeploymentBlocked.Count);
            ShowMoveReceipt(receipt, _reliefDeploymentBlocked);
        }
        else
        {
            _lastOrder = receipt;
            if (LocalSide == 0)
                _assaultRaceTick = int.MinValue / 2;
        }
        if (LocalSide == 1 && counter)
        {
            _reliefDeploymentTick = _reliefDisplayTick = int.MinValue / 2;
            UpdateSiegePanel();
        }
        GameAudio.PlayOneOf("drawKnife", 3, -8f, 150, 0.1f);
    }

    private bool CanStormSelectedGate(Squad squad) =>
        !World.InsideWalls(squad.Anchor) && SiegeOrders.CanStormGate(World, World.UnitTypeOf(squad));

    private IEnumerable<Squad> AssaultCandidates(IReadOnlyList<Squad> selected) => selected.Count > 0
        ? selected : World.Squads.Where(squad => squad.Side == 0 && squad.IsFighting && !World.UnitTypeOf(squad).Stats.IsRanged);

    private bool CanClimbSelectedWall(Squad squad) =>
        !World.InsideWalls(squad.Anchor) && SiegeOrders.CanClimb(World.UnitTypeOf(squad));

    private string GateOrderBlockedReason(bool alreadyAssigned) => (alreadyAssigned, World.GateStands) switch
    {
        (true, true) => Loc.T("이미 성문 돌파를 지시한 부대입니다."),
        (true, false) => Loc.T("투입한 부대가 이미 성문으로 진입 중"),
        (false, true) => Loc.T("성문 돌파에 투입할 부대가 없다"),
        _ => Loc.T("성문으로 들어갈 부대가 없다"),
    };

    private bool GateAssaultAlreadyAssigned(Squad squad, bool automatic)
    {
        bool ordered = _siegeManeuvers.TryGetValue(squad.Id, out SiegeManeuver order);
        return World.GateStands ? ordered && order.AwaitingBreach
            : (automatic || (ordered && order.EnteringGate)) && PendingGateRow(squad).HasValue;
    }

    private string? AssaultBlockedReason(IReadOnlyList<Squad> selected, SiegeSector sector)
    {
        IEnumerable<Squad> candidates = AssaultCandidates(selected);
        if (sector != SiegeSector.Gate)
        {
            if (!SiegeOrders.WallEngines(World, sector).Any())
                return Loc.T("이 성벽에 쓸 등반 장비가 없다");
            return candidates.Any(CanClimbSelectedWall) ? null : Loc.T("성벽을 오를 도보 부대가 없다");
        }

        bool hasEligible = false;
        bool automatic = selected.Count == 0;
        foreach (Squad squad in candidates)
        {
            if (!CanStormSelectedGate(squad))
                continue;

            hasEligible = true;
            if (!GateAssaultAlreadyAssigned(squad, automatic))
                return null;
        }

        return GateOrderBlockedReason(hasEligible);
    }

    private int IssueSiegeAssault(Squad[] selected, SiegeSector sector, bool breachOpened = false)
    {
        bool gate = sector == SiegeSector.Gate;
        if (!gate && !SiegeOrders.WallEngines(World, sector).Any())
        {
            _lastOrder = Loc.T("이 성벽에 쓸 등반 장비가 없다");
            return 0;
        }

        IEnumerable<Squad> candidates = AssaultCandidates(selected);
        int issued = 0;
        int alreadyAssigned = 0;
        var usedGateRows = new List<int>();
        var entering = new HashSet<int>();
        if (gate && !World.GateStands)
        {
            foreach (Squad other in World.Squads)
            {
                if (other.Side != 0 || !other.IsFighting || World.InsideWalls(other.Anchor))
                {
                    continue;
                }
                if (selected.Contains(other)
                    && (!_siegeManeuvers.TryGetValue(other.Id, out SiegeManeuver assignment) || !assignment.EnteringGate))
                    continue;

                if (PendingGateRow(other) is int row)
                {
                    usedGateRows.Add(row);
                    entering.Add(other.Id);
                }
            }
        }

        foreach (Squad squad in candidates)
        {
            if (World.InsideWalls(squad.Anchor))
            {
                continue;
            }
            if (entering.Contains(squad.Id))
            {
                alreadyAssigned++;
                continue;
            }

            if (gate && CanStormSelectedGate(squad))
            {
                if (World.GateStands && GateAssaultAlreadyAssigned(squad, automatic: false))
                {
                    alreadyAssigned++;
                    continue;
                }

                int depth = 7 + issued % 3;
                FixVec2 target = SiegeOrders.Post(World, SiegeSector.Gate, depth);
                QueuedStep[] steps;
                if (World.GateStands)
                {
                    steps = new[] { QueuedStep.MoveTo(target) };
                }
                else
                {
                    (int row, steps) = SiegeOrders.GateEntry(World, squad, usedGateRows, depth);
                    usedGateRows.Add(row);
                }

                if (breachOpened)
                {
                    IEnumerable<QueuedStep> waiting = _queue.Waiting(squad.Id);
                    if (_queue.Running(squad.Id) is null)
                    {
                        waiting = waiting.Skip(1);
                    }

                    steps = steps.Concat(waiting).ToArray();
                }

                Give(squad.Id, steps, append: false);
                _siegeManeuvers[squad.Id] = new SiegeManeuver(null, sector, -1, target,
                    AwaitingBreach: World.GateStands, EnteringGate: !World.GateStands);
                issued++;
            }
            else if (!gate && CanClimbSelectedWall(squad))
            {
                if (SiegeOrders.WallEngineFor(World, sector, squad) is { } engine)
                {
                    QueueBridgeAssault(squad, engine, sector, followsEngine: false);
                    issued++;
                }
            }
        }

        if (issued == 0)
        {
            _lastOrder = gate ? GateOrderBlockedReason(alreadyAssigned > 0) : Loc.T("성벽을 오를 도보 부대가 없다");
        }

        return issued;
    }

    private int? PendingGateRow(Squad squad)
    {
        bool IsLanding(FixVec2 at) => World.InsideWalls(at) && SiegeOrders.SectorOf(World, at) == SiegeSector.Gate;
        if (_queue.Running(squad.Id) is { Kind: QueuedStepKind.Move } running && IsLanding(running.Target))
        {
            return running.Target.Y.FloorToInt();
        }

        foreach (QueuedStep step in _queue.Waiting(squad.Id).Take(2))
        {
            if (step.Kind == QueuedStepKind.Move && IsLanding(step.Target))
            {
                return step.Target.Y.FloorToInt();
            }
        }

        return squad.Order == SquadOrderKind.MoveTo && IsLanding(squad.TargetPosition) ? squad.TargetPosition.Y.FloorToInt() : null;
    }

    private void QueueBridgeAssault(Squad squad, SiegeEngine engine, SiegeSector sector, bool followsEngine, bool entryHeld = false)
    {
        if (_siegeManeuvers.TryGetValue(squad.Id, out SiegeManeuver current) && current.Engine == engine && !current.Withdrawing)
        {
            // Reissuing the same destination keeps the squad's place in line and any crossing already under way.
            _siegeManeuvers[squad.Id] = current with { Sector = sector, FollowsEngine = followsEngine || current.FollowsEngine };
            return;
        }

        TakeOver(new[] { squad.Id });
        _siegeManeuvers[squad.Id] = new SiegeManeuver(engine, sector, -1, engine.Dock,
            QueueOrder: _siegeOrderSequence++, FollowsEngine: followsEngine, EntryHeld: entryHeld);
    }

    private bool CanCancelBridgeAssault(Squad squad) => !World.InsideWalls(squad.Anchor)
        && _siegeManeuvers.TryGetValue(squad.Id, out SiegeManeuver order) && order is { Engine: not null, Withdrawing: false };

    private bool CancelBridgeAssault(Squad squad, SiegeManeuver order)
    {
        TakeOver(new[] { squad.Id });
        if (order.Crossing && (World.GroundAt(squad.Anchor) == Ground.Wall || World.SquadHasTroopsOnSiegeWall(squad)))
        {
            FixVec2 outside = World.SquadWallWithdrawalPoint(squad);
            _siegeManeuvers[squad.Id] = order with { Crossing = false, Withdrawing = true };
            _queue.Set(squad.Id, new[] { QueuedStep.MoveTo(outside) });
            return true;
        }

        Submit(new SquadOrderCommand { Tick = 0, PlayerId = 0, Sequence = 0, SquadId = squad.Id, Order = SquadOrderKind.Hold });
        return false;
    }

    private bool HasSiegeCounterattackTarget()
    {
        FixVec2 post = SiegeOrders.ReinforcementPost(World, _siegeSector, depth: 5);
        return World.Squads.Any(s => SiegeCounterattack.CanTarget(World, s, _siegeSector, post));
    }

    private (Squad Reserve, Squad Enemy, Fix64 Seconds)? ChooseCounterReserve()
    {
        FixVec2 post = SiegeOrders.ReinforcementPost(World, _siegeSector, depth: 5);
        return SiegeCounterattack.FirstReserve(World, AvailableSiegeReserves(post, counter: true), _siegeSector, post);
    }

    private IEnumerable<Squad> AvailableSiegeReserves(FixVec2 post, bool counter) =>
        SiegeOrders.ReservesFor(World, post, counter).Where(squad => !HasSiegeAssignment(squad));

    private int IssueSiegeDefense(Squad[] selected, bool counter)
    {
        if (!counter)
        {
            PrepareReliefDeployments(selected, force: true);
            foreach (ReliefDeployment plan in _reliefDeployments)
                DeployRelief(plan.Squad, _siegeSector, plan.Post);

            if (_reliefDeployments.Count == 0)
                ShowMoveReceipt(ReliefDeploymentSummary(automatic: selected.Length == 0), _reliefDeploymentBlocked);

            return _reliefDeployments.Count;
        }

        IEnumerable<Squad> candidates = selected;
        Squad? automaticTarget = null;
        if (selected.Length == 0 && ChooseCounterReserve() is { } automatic)
        {
            automaticTarget = automatic.Enemy;
            candidates = new[] { automatic.Reserve };
        }

        int issued = 0;
        foreach (Squad squad in candidates.Where(CanLaunchSiegeCounterattack))
        {
            FixVec2 post = SiegeOrders.ReinforcementPost(World, _siegeSector, 5 + issued % 3);
            if ((automaticTarget ?? SiegeCounterattack.FirstContact(World, squad, _siegeSector, post)?.Enemy) is { } enemy)
            {
                TakeOver(new[] { squad.Id });
                _queue.Set(squad.Id, new[] { QueuedStep.AttackSquad(enemy.Id) });
                _siegeManeuvers[squad.Id] = new SiegeManeuver(null, _siegeSector, enemy.Id, post,
                    Counterattack: SiegeCounterattack.Start(World.Tick));
                issued++;
            }
        }

        if (issued == 0)
        {
            _lastOrder = Loc.T("투입할 성 안의 근접 부대를 고른다");
        }

        return issued;
    }

    private bool CanLaunchSiegeCounterattack(Squad squad) => SiegeOrders.InGarrison(World, squad)
        && (!_siegeManeuvers.TryGetValue(squad.Id, out var maneuver) || !maneuver.Counterattack.HasValue)
        && (!_siegeReserves.TryGetValue(squad.Id, out var relief) || !relief.Returning);

    private IEnumerable<KeyValuePair<int, SiegeManeuver>> ActiveSiegeCounterattacks(SiegeSector sector) =>
        _siegeManeuvers.Where(pair => pair.Value.Counterattack.HasValue && pair.Value.Sector == sector
            && World.Squads[pair.Key].IsFighting && World.Squads[pair.Key].Side == LocalSide);

    private IEnumerable<KeyValuePair<int, SiegeManeuver>> RecallableSiegeCounterattacks() =>
        ActiveSiegeCounterattacks(_siegeSector).Where(pair => _selectedSquads.Count == 0 || _selectedSquads.Contains(pair.Key));

    private void UpdateSiegeCounterRecall(bool canOrder)
    {
        int count = canOrder ? RecallableSiegeCounterattacks().Count() : 0;
        _siegeCounterRecall.Visible = count > 0;
        if (count == 0)
            return;

        _siegeCounterRecall.Text = _selectedSquads.Count == 0
            ? Loc.F("이 구역 역습대 {0}개 복귀", count)
            : Loc.F("선택한 역습대 {0}개 복귀", count);
        _siegeCounterRecall.TooltipText = Loc.T("추격을 끝내고 출격 전에 정한 수비 위치로 돌아간다.");
    }

    private void RecallSiegeCounterattack()
    {
        if (_session is not { Ready: true, AcceptsInput: true } || LocalSide != 1 || World.IsOver)
            return;

        var recalls = RecallableSiegeCounterattacks().OrderBy(pair => pair.Key).ToArray();
        if (recalls.Length == 0)
            return;

        _swallowLeft = true;
        _moveTargetSquads.Clear();
        foreach ((int id, SiegeManeuver order) in recalls)
            ReturnSiegeCounterattack(id, order);

        _lastOrder = Loc.F("{0} 역습대 {1}개 복귀 명령", SiegeSectorName(_siegeSector), recalls.Length);
        UpdateSiegePanel();
        UpdateOrderBar();
    }

    private void ReturnSiegeCounterattack(int id, SiegeManeuver order)
    {
        _siegeManeuvers.Remove(id);
        _queue.Set(id, new[] { QueuedStep.MoveTo(order.ReturnTo), QueuedStep.FaceTo(Fix64.Pi) });
        _siegeReserves[id] = new ReliefOrder(order.ReturnTo, Fix64.Pi, order.Sector, order.ReturnTo, Returning: true);
        _reliefDeploymentTick = _reliefDisplayTick = int.MinValue / 2;
    }

    private void AdvanceSiegeManeuvers()
    {
        if (_siegeManeuvers.Count == 0 || World.IsOver)
        {
            return;
        }

        var laneSetbacks = new Dictionary<int, Fix64>();
        List<Squad>? breachedGateAssault = null;
        int[] active = _siegeManeuvers.OrderByDescending(entry => entry.Value.Withdrawing || entry.Value.Crossing)
            .ThenBy(entry => entry.Value.QueueOrder).ThenBy(entry => entry.Key).Select(entry => entry.Key).ToArray();
        foreach (int id in active)
        {
            Squad squad = World.Squads[id];
            SiegeManeuver order = _siegeManeuvers[id];
            if (!squad.IsFighting)
            {
                _siegeManeuvers.Remove(id);
            }
            else if (order.AwaitingBreach)
            {
                if (!World.GateStands)
                {
                    _siegeManeuvers.Remove(id);
                    if (!World.InsideWalls(squad.Anchor))
                    {
                        (breachedGateAssault ??= new List<Squad>()).Add(squad);
                    }
                }
            }
            else if (order.EnteringGate)
            {
                if (World.InsideWalls(squad.Anchor) || PendingGateRow(squad) is null)
                    _siegeManeuvers.Remove(id);
            }
            else if (order.Withdrawing)
            {
                if (World.InsideWalls(squad.Anchor) || (World.OutsideSiegeWall(squad.Anchor) && !World.SquadHasTroopsOnSiegeWall(squad)))
                {
                    _siegeManeuvers.Remove(id);
                }
                else
                {
                    int row = order.ReturnTo.Y.FloorToInt();
                    laneSetbacks[row] = laneSetbacks.GetValueOrDefault(row) + SiegeRules.AssaultQueueSpacing(squad);
                }
            }
            else if (order.Engine is { } engine)
            {
                SiegeSector dockSector = SiegeOrders.SectorOf(World, engine.Dock);
                if (World.InsideWalls(squad.Anchor))
                {
                    _siegeManeuvers.Remove(id);
                }
                else if (!engine.Stands || engine.HasReleasedApproach
                    || (order.Crossing && (engine.Dock != order.ReturnTo || engine.State != SiegeEngineState.Docked))
                    || (!order.FollowsEngine && dockSector != order.Sector))
                {
                    if (CancelBridgeAssault(squad, order))
                    {
                        int row = order.ReturnTo.Y.FloorToInt();
                        laneSetbacks[row] = laneSetbacks.GetValueOrDefault(row) + SiegeRules.AssaultQueueSpacing(squad);
                    }
                    _interruptedAssaults[id] = order.EntryHeld;
                    _assaultFallbackTick = int.MinValue / 2;

                    _lastOrder = !engine.Stands ? Loc.F("{0} 등반 장비 파괴, 다른 경로를 고른다", SiegeSectorName(order.Sector))
                        : engine.HasReleasedApproach ? Loc.T("장비 후퇴, 진입 명령 취소")
                        : engine.State == SiegeEngineState.Holding ? Loc.T("공성탑 다리 접힘, 진입 명령 취소")
                        : Loc.T("공성탑 위치 변경, 우회 경로를 다시 고른다");
                }
                else
                {
                    int row = engine.Dock.Y.FloorToInt();
                    Fix64 setback = laneSetbacks.GetValueOrDefault(row);
                    laneSetbacks[row] = setback + SiegeRules.AssaultQueueSpacing(squad);
                    if (order.Crossing)
                    {
                        continue;
                    }

                    FixVec2 staging = SiegeOrders.Staging(World, engine, setback);
                    if (order.Staging != staging || order.ReturnTo != engine.Dock)
                    {
                        _siegeManeuvers[id] = order with { Sector = dockSector, ReturnTo = engine.Dock, Staging = staging };
                        _queue.Set(id, new[] { QueuedStep.MoveTo(staging) });
                    }
                    else if (!order.EntryHeld && setback == Fix64.Zero && engine.State == SiegeEngineState.Docked && !_queue.Has(id)
                        && FixVec2.DistanceSquared(squad.Anchor, staging) <= Fix64.One)
                    {
                        _siegeManeuvers[id] = order with { Crossing = true };
                        _queue.Set(id, new[] { QueuedStep.MoveTo(SiegeOrders.Landing(World, engine)) });
                    }
                }
            }
            else if (order.EntryHeld)
            {
                if (World.InsideWalls(squad.Anchor))
                    _siegeManeuvers.Remove(id);
            }
            else if (order.Counterattack is { } counter)
            {
                SiegeCounterattack? next = counter.Advance(World, squad, World.Squads[order.TargetId], order.Sector, order.ReturnTo);
                if (next is null)
                {
                    ReturnSiegeCounterattack(id, order);
                    _lastOrder = Loc.F("{0} 역습 종료, 수비 위치로 복귀", SiegeSectorName(order.Sector));
                }
                else if (next.Value != counter)
                {
                    _siegeManeuvers[id] = order with { Counterattack = next };
                }
            }
        }

        if (breachedGateAssault is { Count: > 0 })
        {
            IssueSiegeAssault(breachedGateAssault.ToArray(), SiegeSector.Gate, breachOpened: true);
        }
    }
}
