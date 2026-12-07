using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Command;
using Hanul.Sim.Battle;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Client;

public partial class BattleScene
{
    private PanelContainer? _enginePanel;
    private Button _engineDisclosure = null!;
    private VBoxContainer _engineDetails = null!;
    private OptionButton _enginePicker = null!;
    private OptionButton _engineDestinations = null!;
    private OptionButton _sortieExitPicker = null!;
    private int[] _sortieExitRows = Array.Empty<int>();
    private (BattleWorld? World, int EngineId) _sortieExitOwner;
    private Label _engineReadout = null!;
    private Label _sortieReadout = null!;
    private Label _sortieWarning = null!;
    private Label _sortieReturnReadout = null!;
    private Button _engineLead = null!;
    private Button _engineSecond = null!;
    private Button _engineWithdraw = null!;
    private Button _engineRecall = null!;
    private Button _engineAssault = null!;
    private Button _engineBastion = null!;
    private Button _engineRecommend = null!;
    private BattleWorld? _engineWorld;
    private int[] _engineChoices = Array.Empty<int>();
    private int[] _engineRows = Array.Empty<int>();
    private readonly List<int> _engineDockCandidates = new();
    private (BattleWorld? World, int Engine, int Tick, int MapRow) _engineDockRowsKey;
    private (BattleWorld? World, int Engine, int Row) _mapDockSelection;
    private readonly List<FixVec2> _enginePreview = new();
    private readonly List<EngineRouteThreats.Span> _engineFireSpans = new();
    private readonly EngineRouteThreats _engineRouteThreats = new();
    private bool _engineDockUnderFire;
    private Fix64 _engineTravelSeconds;
    private (FixVec2 Staging, FixVec2 Landing)? _engineCrossingPreview;
    private (BattleWorld? World, int Engine, int[]? Rows, int Interval) _engineAdviceKey;
    private int _recommendedEngineRow = -1;
    private int[] _engineAdviceSquadIds = Array.Empty<int>();
    private readonly Dictionary<int, (int Squads, SortieThreat Threat, Squad Example)> _sortiePreview = new();
    private readonly Dictionary<(int Exit, int Squad), SortieMarch> _sortieMarchLines = new();
    private readonly EngineRouteThreats _sortieArchers = new();
    private (BattleWorld? World, int Tick) _sortieArchersKey;
    private sealed record SortieMarch(List<FixVec2> Points, List<EngineRouteThreats.Span> FireSpans);
    private (BattleWorld? World, int Engine, int Interval) _sortieMarchKey;
    private readonly SortedDictionary<int, (int Squads, bool Screened)> _sortieReturns = new();
    private readonly List<Squad> _sortieReturnMarches = new();
    private readonly Dictionary<int, SortieMarch> _sortieReturnPaths = new();
    private (BattleWorld? World, int Tick) _sortieReturnPathKey;
    private readonly Dictionary<int, FixVec2> _bastionAssignments = new();
    private readonly List<(Squad Squad, bool InRange)> _engineVolleys = new();
    private readonly Dictionary<int, bool> _engineVolleyReach = new();
    private (BattleWorld? World, int Engine, int Tick) _engineVolleyReachKey;
    private (BattleWorld? World, int Engine, int Row, int Interval, bool Withdrawing) _enginePreviewKey;

    private void BuildEnginePanel()
    {
        _enginePanel = new PanelContainer { Name = "SiegeEngines", Position = new Vector2(175, 58), Visible = false };
        _enginePanel.AddThemeStyleboxOverride("panel", UiKit.Box("panel_glass", 4));
        var column = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 2);
        _enginePanel.AddChild(column);
        _engineDisclosure = Widgets.Button(string.Empty, Vector2.Zero, new Vector2(116, 17), small: true);
        _engineDisclosure.CustomMinimumSize = new Vector2(116, 17);
        _engineDisclosure.Name = "SiegeEngineDetails";
        _engineDisclosure.Alignment = HorizontalAlignment.Left;
        _engineDisclosure.FocusMode = Control.FocusModeEnum.None;
        _engineDisclosure.Pressed += () =>
        {
            _swallowLeft = true;
            SetEngineDetailsExpanded(!_engineDetails.Visible);
        };
        column.AddChild(_engineDisclosure);
        _engineDetails = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        _engineDetails.AddThemeConstantOverride("separation", 2);
        column.AddChild(_engineDetails);
        _enginePicker = EnginePicker(Loc.T("지휘하거나 저지할 장비를 고른다") + "\n"
            + Loc.T("지휘 모드에서 장비를 클릭한다. 부대와 겹치면 Alt를 누른 채 클릭한다."));
        _enginePicker.ItemSelected += _ =>
        {
            _swallowLeft = true;
            if (_commandMode && SelectedEngine is { } chosen)
            {
                _commandCam = ToPixels(chosen.Position);
            }
        };
        _engineDetails.AddChild(_enginePicker);
        _engineReadout = Widgets.Text(string.Empty, TextStyle.Muted, Vector2.Zero);
        _engineDetails.AddChild(_engineReadout);
        _sortieReadout = Widgets.Text(string.Empty, TextStyle.Muted, Vector2.Zero);
        _engineDetails.AddChild(_sortieReadout);
        _engineDestinations = EnginePicker(Loc.T("장비를 보낼 접안 지점을 고른다") + "\n"
            + Loc.T("지휘 모드에서 성벽 발밑을 Alt+우클릭하면 접안 지점을 미리 볼 수 있다."));
        _engineDetails.AddChild(_engineDestinations);
        _sortieExitPicker = EnginePicker(Loc.T("출격과 복귀에 사용할 문을 고른다."));
        _sortieExitPicker.Name = "SortieExit";
        _sortieExitPicker.ItemSelected += _ => _swallowLeft = true;
        _engineDetails.AddChild(_sortieExitPicker);
        _engineRecommend = Widgets.Button(Loc.T("추천 접안 지점 보기"), Vector2.Zero, Vector2.Zero, small: true);
        _engineRecommend.Name = "RecommendedEngineDock";
        _engineRecommend.TooltipText = Loc.T("장비 이동과 성벽 통과 시간, 망루 사격, 수비군과 선택한 부대 위치를 비교한다.");
        _engineRecommend.Pressed += ShowRecommendedEngineDock;
        _engineDetails.AddChild(_engineRecommend);
        var actions = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _engineLead = Widgets.Button(string.Empty, Vector2.Zero, Vector2.Zero, primary: true, small: true);
        _engineLead.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _engineLead.Pressed += () => IssueEngineOrder(primary: true);
        _engineSecond = Widgets.Button(string.Empty, Vector2.Zero, Vector2.Zero, small: true);
        _engineSecond.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _engineSecond.Pressed += () => IssueEngineOrder(primary: false);
        actions.AddChild(_engineLead);
        actions.AddChild(_engineSecond);
        _engineWithdraw = Widgets.Button(Loc.T("장비 후퇴"), Vector2.Zero, Vector2.Zero, small: true);
        _engineWithdraw.Name = "WithdrawEngine";
        _engineWithdraw.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _engineWithdraw.Pressed += IssueEngineWithdrawal;
        _engineWithdraw.Hide();
        actions.AddChild(_engineWithdraw);
        _engineRecall = Widgets.Button(Loc.T("복귀 명령"), Vector2.Zero, Vector2.Zero, small: true);
        _engineRecall.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _engineRecall.TooltipText = Loc.T("선택한 출격 부대를 원래 자리로 돌려보낸다. 부대를 고르지 않으면 이 장비를 치는 부대가 복귀한다.");
        _engineRecall.Pressed += RecallEngineSortie;
        actions.AddChild(_engineRecall);
        _engineDetails.AddChild(actions);
        _sortieWarning = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiPalette.Vermilion);
        _sortieWarning.Name = "SortieWarning";
        _sortieWarning.Hide();
        _engineDetails.AddChild(_sortieWarning);
        _sortieReturnReadout = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero);
        _sortieReturnReadout.Name = "SortieReturnRoute";
        _sortieReturnReadout.Hide();
        _engineDetails.AddChild(_sortieReturnReadout);
        _engineAssault = Widgets.Button(Loc.T("이 다리로 진입"), Vector2.Zero, Vector2.Zero, small: true);
        _engineAssault.Name = "TowerAssault";
        _engineAssault.Pressed += IssueTowerAssault;
        _engineDetails.AddChild(_engineAssault);
        _engineBastion = Widgets.Button(Loc.T("궁병 망루 배치"), Vector2.Zero, Vector2.Zero, small: true);
        _engineBastion.Name = "BastionArchers";
        _engineBastion.Pressed += IssueBastionPosts;
        _engineDetails.AddChild(_engineBastion);
        _help!.AddChild(_enginePanel);
    }

    private void UpdateEngineDisclosure(int sorties, int returning)
    {
        string title = Loc.T("공성 장비 지휘");
        if (sorties + returning > 0 && !_engineDetails.Visible)
        {
            title = Loc.F("공성 장비 및 출격 {0}", sorties + returning);
        }

        string text = (_engineDetails.Visible ? "▾ " : "▸ ") + title;
        if (_engineDisclosure.Text != text)
        {
            _engineDisclosure.Text = text;
        }
    }

    private void SetEngineDetailsExpanded(bool expanded)
    {
        if (_engineDetails.Visible == expanded)
        {
            return;
        }
        _engineDetails.Visible = expanded;
        UpdateEngineDisclosure(
            LocalSide == 1 ? World.Squads.Count(World.CanRecallSortie) : 0,
            LocalSide == 1 ? World.Squads.Count(s => s.IsFighting && World.IsSortieReturning(s)) : 0);
        _enginePanel!.CallDeferred(Control.MethodName.ResetSize);
    }

    private static OptionButton EnginePicker(string hint)
    {
        var picker = new OptionButton
        {
            CustomMinimumSize = new Vector2(148, 17),
            FocusMode = Control.FocusModeEnum.None,
            TooltipText = hint,
            FitToLongestItem = true,
        };
        picker.AddThemeStyleboxOverride("normal", UiKit.Box("button"));
        picker.AddThemeStyleboxOverride("hover", UiKit.Box("button_hover"));
        picker.AddThemeStyleboxOverride("pressed", UiKit.Box("button_pressed"));
        picker.AddThemeFontOverride("font", PixelFont.Bold);
        picker.AddThemeFontSizeOverride("font_size", PixelFont.SmallSize);
        return picker;
    }

    private SiegeEngine? SelectedEngine =>
        _enginePicker.Selected >= 0 ? World.EngineById(_enginePicker.GetSelectedId()) : null;

    private bool TrySelectEngineAt(Vector2 point)
    {
        if (_enginePanel is not { Visible: true })
        {
            return false;
        }

        int picked = -1;
        float closest = float.PositiveInfinity;
        for (int i = 0; i < _engineChoices.Length; i++)
        {
            if (World.EngineById(_engineChoices[i]) is not { Stands: true } engine)
            {
                continue;
            }

            float? distance = _groundLayer?.Relief is { HasSiegeEquipment: true } relief
                ? relief.SiegeEquipmentHit(engine, point)
                : PaintedEngineHit(engine, point);
            if (distance is { } depth && depth < closest)
            {
                picked = i;
                closest = depth;
            }
        }

        if (picked < 0)
        {
            return false;
        }

        _enginePicker.Select(picked);
        SetEngineDetailsExpanded(true);
        UpdateEnginePanel(_session!.AcceptsInput, defending: LocalSide == 1);
        return true;
    }

    private static string EngineName(SiegeEngineKind kind) => kind switch
    {
        SiegeEngineKind.Ram => Loc.T("충차"),
        SiegeEngineKind.Tower => Loc.T("공성탑"),
        _ => Loc.T("사다리"),
    };

    private static string EngineDisplayName(SiegeEngine engine) => Loc.F("{0} {1}호", EngineName(engine.Kind), engine.Id + 1);

    private void UpdateEnginePanel(bool canOrder, bool defending)
    {
        _sortiePreview.Clear();
        _sortieReturns.Clear();
        _sortieReturnMarches.Clear();
        _bastionAssignments.Clear();
        _engineVolleys.Clear();
        _engineBastion.Hide();
        _engineWithdraw.Hide();
        int[] choices = World.Engines.Where(e => e.Stands && (defending || e.Kind != SiegeEngineKind.Ladder)).Select(e => e.Id).ToArray();
        bool hasEngines = choices.Length > 0;
        int sorties = defending ? World.Squads.Count(World.CanRecallSortie) : 0;
        int returning = defending ? World.Squads.Count(s => s.IsFighting && World.IsSortieReturning(s)) : 0;
        UpdateEngineDisclosure(sorties, returning);
        _sortieReadout.Visible = sorties + returning > 0;
        if (_sortieReadout.Visible)
        {
            _sortieReadout.Text = Loc.F("출격 {0}, 복귀 중 {1}", sorties, returning);
        }
        _enginePanel!.Visible = hasEngines || _sortieReadout.Visible;
        _enginePicker.Visible = hasEngines;
        _engineReadout.Visible = hasEngines;
        _engineLead.Visible = hasEngines;
        _engineSecond.Visible = hasEngines;
        _engineDestinations.Visible = hasEngines && !defending;
        if (!hasEngines)
        {
            RefreshSortieReturnPreview(defending, engine: null);
            _sortieExitPicker.Hide();
            _sortieWarning.Hide();
            _engineRecall.Hide();
            _engineAssault.Hide();
            _engineRecommend.Hide();
            return;
        }

        if (!ReferenceEquals(_engineWorld, World) || !_engineChoices.SequenceEqual(choices))
        {
            bool sameWorld = ReferenceEquals(_engineWorld, World);
            int oldId = sameWorld && _enginePicker.Selected >= 0 ? _enginePicker.GetSelectedId() : -1;
            _engineWorld = World;
            _engineChoices = choices;
            _enginePicker.Clear();
            foreach (int id in choices)
            {
                SiegeEngine listed = World.Engines[id];
                _enginePicker.AddItem(EngineDisplayName(listed), id);
            }

            int index = Array.IndexOf(choices, oldId);
            // If the target was destroyed, wait for an explicit selection before issuing another order.
            _enginePicker.Select(sameWorld ? index : Math.Max(0, index));
        }

        if (defending)
        {
            for (int i = 0; i < choices.Length; i++)
            {
                SiegeEngine listed = World.Engines[choices[i]];
                string sector = SiegeSectorName(SiegeOrders.SectorOf(World, listed.Dock));
                string label = $"{EngineDisplayName(listed)}, {sector}";
                if (_enginePicker.GetItemText(i) != label)
                {
                    _enginePicker.SetItemText(i, label);
                }
            }
        }

        if (SelectedEngine is not { } engine)
        {
            RefreshSortieReturnPreview(defending, engine: null);
            _sortieExitPicker.Hide();
            _sortieWarning.Hide();
            _engineReadout.Text = defending ? Loc.T("저지할 장비를 고른다") : Loc.T("지휘할 장비를 고른다");
            _engineReadout.TooltipText = string.Empty;
            _engineDestinations.Hide();
            _engineLead.Hide();
            _engineSecond.Hide();
            _engineRecall.Hide();
            _engineAssault.Hide();
            _engineRecommend.Hide();
            return;
        }

        RefreshSortieReturnPreview(defending, engine);
        bool reachable = World.EngineHasRoute(engine);
        bool withdrawing = engine.State == SiegeEngineState.Withdrawing;
        _engineWithdraw.Visible = !defending && engine.Kind != SiegeEngineKind.Ladder;
        _engineWithdraw.Text = Loc.T("장비 후퇴");
        _engineWithdraw.Disabled = !canOrder || !World.CanWithdrawEngine(engine);
        _engineWithdraw.TooltipText = Loc.T("장비를 성벽에서 떼어 후방으로 보낸다.");
        _engineAssault.Visible = !defending && engine.Kind == SiegeEngineKind.Tower;
        if (_engineAssault.Visible)
        {
            bool hasFoot = TowerAssaultSquads().Any();
            _engineAssault.Disabled = !canOrder || !reachable || !hasFoot || engine.HasReleasedApproach;
            _engineAssault.TooltipText = withdrawing ? Loc.T("장비 후퇴 중")
                : !reachable || engine.HasReleasedApproach ? Loc.T("장비를 보낼 접안 지점을 고른다")
                : !hasFoot ? Loc.T("성 밖의 도보 부대를 선택한다")
                : Loc.T("선택한 부대가 이 탑을 따라가고 다리가 내려오면 차례로 건넌다.");
        }

        bool contested = World.IsEngineContested(engine);
        string status = !reachable && !engine.HasReleasedApproach ? Loc.T("통과할 길 없음")
            : contested ? Loc.T("수비군과 교전 중") : engine.State switch
        {
            SiegeEngineState.Docked when engine.Kind == SiegeEngineKind.Ram && World.GateStands => Loc.T("충차 타격 중"),
            SiegeEngineState.Docked when engine.BridgeDamaged => Loc.T("공성탑 다리 손상"),
            SiegeEngineState.Docked when engine.Kind == SiegeEngineKind.Tower => Loc.T("공성탑 다리 연결"),
            SiegeEngineState.Docked => Loc.T("접안"),
            SiegeEngineState.Holding => Loc.T("대기"),
            SiegeEngineState.Withdrawing => Loc.T("장비 후퇴 중"),
            SiegeEngineState.Withdrawn => Loc.T("후방 대기"),
            _ => Loc.T("이동 중"),
        };
        string readout = Loc.F("{0}, 내구도 {1}/{2}", status, engine.Hp, SiegeRules.MaxHp(engine.Kind));
        _engineReadout.TooltipText = Loc.F("현재 위치 {0}, 목표 {1}",
            SiegeSectorName(SiegeOrders.SectorOf(World, engine.Position)), SiegeSectorName(SiegeOrders.SectorOf(World, engine.Dock)));
        int? ramBreachTicks = null;
        if (engine.Kind == SiegeEngineKind.Ram)
        {
            readout += "\n" + (World.GateStands
                ? Loc.F("성문 {0}/{1}, 충차 단독 {2}회", World.GateHp, World.GateStartingHp, SiegeRules.RamBlowsToBreach(World.GateResistance))
                : Loc.T("성문 돌파 완료"));
            if (World.GateStands)
            {
                _engineReadout.TooltipText += "\n" + (contested ? Loc.T("수비군에게 저지된 동안 충차는 성문을 타격할 수 없다.")
                    : Loc.T("충차가 접안하고 방해받지 않을 때의 타격 횟수다."));
                ramBreachTicks = World.PreviewRamBreachTicks(engine);
                if (ramBreachTicks is int breachTicks)
                {
                    readout += "\n" + RamBreachForecast(breachTicks);
                }
            }
        }

        if (engine.BridgeDamaged)
        {
            _engineReadout.TooltipText += "\n" + Loc.T("손상된 다리에서는 병력이 성벽을 더 느리게 건넌다.");
        }
        if (!defending && engine.Kind != SiegeEngineKind.Ladder && World.IncomingEngineArrowDamage(engine) >= engine.Hp)
        {
            readout += "\n" + Loc.T("명중하면 장비 파괴");
            _engineReadout.TooltipText += "\n" + Loc.T("장비가 현재 위치에 머무를 경우의 피해다.");
            if (!_engineWithdraw.Disabled && World.PreviewEngineWithdrawalArrowDamage(engine) is int afterWithdrawal)
            {
                _engineWithdraw.TooltipText += "\n" + (afterWithdrawal >= engine.Hp
                    ? Loc.T("지금 후퇴해도 날아오는 화살이 장비를 파괴할 수 있다.")
                    : Loc.T("지금 후퇴하면 날아오는 화살의 치명상을 피할 수 있다."));
            }
        }

        int bridgeOccupants = 0;
        if (!defending && engine.Kind == SiegeEngineKind.Tower)
        {
            bridgeOccupants = World.TowerCrossingOccupants(engine);
            if (bridgeOccupants > 0)
            {
                readout += "\n" + Loc.F("성벽 위 아군 {0}명", bridgeOccupants);
            }

            int waiting = 0;
            int crossing = 0;
            foreach ((int squadId, SiegeManeuver maneuver) in _siegeManeuvers)
            {
                Squad squad = World.Squads[squadId];
                if (maneuver.Engine != engine || maneuver.Withdrawing || !squad.IsFighting || World.InsideWalls(squad.Anchor))
                {
                    continue;
                }

                if (maneuver.Crossing)
                {
                    crossing++;
                }
                else
                {
                    waiting++;
                }
            }

            if (waiting + crossing > 0)
            {
                _engineReadout.TooltipText += "\n" + Loc.F("다리 앞 대기 {0}, 진입 중 {1}", waiting, crossing);
            }
        }

        if (defending && engine.Kind != SiegeEngineKind.Ladder)
        {
            int inRange = 0;
            foreach (Squad squad in World.Squads)
            {
                if (squad.Side != 1 || !squad.IsFighting || squad.Order != SquadOrderKind.BurnEngine || squad.TargetSquadId != engine.Id)
                {
                    continue;
                }

                bool canReach = EngineArcherInRange(squad, engine);
                _engineVolleys.Add((squad, canReach));
                inRange += canReach ? 1 : 0;
            }

            if (_engineVolleys.Count > 0)
            {
                readout += "\n" + Loc.F("집중 사격, 사정권 {0}, 대기 {1}", inRange, _engineVolleys.Count - inRange);
            }
        }

        _engineReadout.MouseFilter = Control.MouseFilterEnum.Stop;
        _engineRecall.Visible = defending && EngineSortiesToRecall(engine).Any();
        _engineRecall.Disabled = !canOrder;
        if (defending)
        {
            _engineRecommend.Hide();
            bool hasSelection = false;
            _engineBastion.Visible = engine.Kind != SiegeEngineKind.Ladder;
            if (_engineBastion.Visible && canOrder)
            {
                Squad[] selected = OwnSelected().ToArray();
                hasSelection = selected.Length > 0;
                AssignBastionPosts(engine, selected);
            }

            _engineBastion.Disabled = !canOrder || _bastionAssignments.Count == 0;
            _engineBastion.TooltipText = !hasSelection ? Loc.T("성벽이나 성 안의 궁병을 선택한다")
                : _bastionAssignments.Count == 0 ? Loc.T("이 접안 지점을 엄호할 망루가 없다")
                : Loc.T("선택한 궁병을 장비의 접안 지점이 사정거리에 드는 망루로 보낸다.");

            _engineLead.Text = Loc.T("불화살 집중");
            Squad[] archers = canOrder ? EngineDefenseSquads(engine, SquadOrderKind.BurnEngine).ToArray() : Array.Empty<Squad>();
            _engineLead.Disabled = archers.Length == 0;
            _engineLead.TooltipText = archers.Length > 0
                ? Loc.T("궁병이 선택한 장비에 불화살을 쏜다. 불이 붙지 않는 날씨에는 일반 화살을 쏜다.")
                    + "\n" + Loc.T("돌출 망루에서는 장비를 더 멀리서 쏘고 피해를 더 준다.")
                : engine.Kind == SiegeEngineKind.Ladder ? Loc.T("사다리는 근접 부대가 무너뜨린다.") : Loc.T("화살이 남은 궁병을 고른다");
            if (archers.Length > 0)
            {
                int inRange = archers.Count(squad => EngineArcherInRange(squad, engine));
                _engineLead.TooltipText += "\n" + Loc.F("명령 대상, 사정권 안 {0}부대 / 밖 {1}부대", inRange, archers.Length - inRange);
            }

            _engineSecond.Text = Loc.T("장비 파괴");
            RefreshSortieExitPicker(engine, canOrder);
            Squad[] reserves = canOrder ? EngineDefenseSquads(engine, SquadOrderKind.SabotageEngine, SelectedSortieExit).ToArray()
                : Array.Empty<Squad>();
            RefreshSortiePreview(engine, reserves);
            int incomingDamage = World.IncomingEngineArrowDamage(engine);
            if (incomingDamage > 0)
            {
                string forecast = Loc.F("날아가는 화살, 예상 피해 {0}", incomingDamage);
                bool lethal = incomingDamage >= engine.Hp;
                string? timing = null;
                if (lethal && ramBreachTicks is int deadline)
                {
                    timing = World.IncomingEngineArrowDamage(engine, deadline) >= engine.Hp
                        ? Loc.T("날아가는 화살로 돌파 저지 가능")
                        : Loc.T("화살이 닿기 전에 성문이 무너질 수 있다");
                }

                readout += "\n" + (timing ?? (lethal ? Loc.T("명중하면 장비 파괴") : forecast));
                _engineReadout.TooltipText += "\n" + forecast
                    + "\n" + Loc.T("장비가 현재 위치에 머무를 경우의 피해다.");
                if (lethal)
                {
                    _engineSecond.TooltipText += "\n" + (timing ?? Loc.T("이미 쏜 화살이 명중하면 이 장비가 파괴된다."));
                }
            }
        }
        else
        {
            _sortieExitPicker.Hide();
            _sortieWarning.Hide();
            UpdateDestinations(engine);
            RefreshEngineAdvice(engine);
            _engineRecommend.Visible = _recommendedEngineRow >= 0;
            RefreshEngineRoutePreview(engine);
            _engineLead.Text = Loc.T("장비 전진");
            _engineLead.TooltipText = Loc.T("장비를 고른 접안 지점으로 보낸다.");
            if (_engineTravelSeconds > Fix64.Zero)
            {
                int seconds = Fix64.Ceiling(_engineTravelSeconds).FloorToInt();
                if (withdrawing)
                {
                    readout += "\n" + Loc.F("방해 없이 후방까지 약 {0}초", seconds);
                }
                else
                {
                    _engineLead.TooltipText += "\n" + Loc.F("방해 없이 접안까지 약 {0}초", seconds);
                }
            }
            if (!withdrawing && engine.Kind == SiegeEngineKind.Ram && _engineDestinations.Selected >= 0
                && (_engineTravelSeconds > Fix64.Zero || (World.TryEngineDock(engine, _engineDestinations.GetSelectedId(), out FixVec2 dock)
                    && engine.Position == dock)))
            {
                int approachTicks = Fix64.Ceiling(_engineTravelSeconds * SimClock.BattleTicksPerSecond).FloorToInt();
                if ((approachTicks > 0 || engine.State != SiegeEngineState.Docked)
                    && World.PreviewRamBreachTicks(engine, approachTicks) is int breachTicks)
                {
                    _engineLead.TooltipText += "\n" + RamBreachForecast(breachTicks);
                }
            }
            if (!withdrawing && _engineDockUnderFire)
            {
                _engineLead.TooltipText += "\n" + Loc.T("접안 지점이 확인된 망루 궁병의 사정거리에 있다.");
            }
            else if (_engineFireSpans.Count > 0)
            {
                string fireHint = "\n" + Loc.T("붉은 경로는 확인된 망루 궁병의 사정거리다.");
                if (withdrawing)
                    _engineReadout.TooltipText += fireHint;
                else
                    _engineLead.TooltipText += fireHint;
            }
            if (engine.Kind == SiegeEngineKind.Tower && _engineDestinations.Selected >= 0)
            {
                int row = _engineDestinations.GetSelectedId();
                if (World.Engines.Any(other => other.Id != engine.Id && other.Kind == SiegeEngineKind.Tower && other.Stands && !other.HasReleasedApproach))
                {
                    _engineLead.TooltipText += "\n" + Loc.T("회색 점선은 다른 공성탑이 쓰는 진입로다.");
                }

                if (_engineCrossingPreview.HasValue)
                {
                    int thickness = World.WallInsideX(row) - World.WallFaceX(row);
                    _engineLead.TooltipText += "\n" + Loc.F("집결지에서 성 안까지 진입로 표시, 성벽 폭 {0}칸", thickness);
                    Fix64 crossingSeconds = Fix64.Zero;
                    foreach (Squad squad in TowerAssaultSquads())
                    {
                        crossingSeconds = Fix64.Max(crossingSeconds,
                            SiegeOrders.EstimateTowerCrossingSeconds(World, squad, row, engine.BridgeDamaged) ?? Fix64.Zero);
                    }

                    if (crossingSeconds > Fix64.Zero)
                    {
                        string crossingHint = Loc.F("선택 부대 선두의 성벽 통과 약 {0}초, 가장 느린 부대 기준",
                            Fix64.Ceiling(crossingSeconds).FloorToInt());
                        _engineLead.TooltipText += "\n" + crossingHint;
                        if (row == engine.Dock.Y.FloorToInt())
                        {
                            _engineAssault.TooltipText += "\n" + crossingHint;
                        }
                    }
                }

                int guards = EngineRouteThreats.TowerLandingGuards(World, row);
                if (guards > 0)
                {
                    _engineLead.TooltipText += "\n" + Loc.F("진입 지점의 수비 병력 {0}명", guards);
                }
            }

            if (_engineDestinations.Selected < 0 && _engineRows.Length > 0)
            {
                string chooseAgain = Loc.T("접안 지점이 막혔다. 새 지점을 고른다.");
                readout += "\n" + chooseAgain;
                _engineLead.TooltipText = chooseAgain;
            }

            _engineLead.Disabled = !canOrder || _engineDestinations.Selected < 0;
            _engineSecond.Text = Loc.T("장비 정지");
            _engineSecond.TooltipText = Loc.T("장비를 현재 위치에 세운다. 공성탑의 다리는 걷어 올린다.");
            _engineSecond.Disabled = !canOrder || engine.State is SiegeEngineState.Holding or SiegeEngineState.Withdrawn;
            if (bridgeOccupants > 0)
            {
                string warning = Loc.F("성벽 위 아군 {0}명, 다리를 걷어 올린다.", bridgeOccupants);
                _engineSecond.TooltipText += "\n" + warning;
                _engineWithdraw.TooltipText += "\n" + warning;
                if (!_engineLead.Disabled && _engineDestinations.GetSelectedId() != engine.Dock.Y.FloorToInt())
                {
                    _engineLead.TooltipText += "\n" + warning;
                }
            }
        }

        _engineReadout.Text = readout;
    }

    private static string RamBreachForecast(int ticks) => Loc.F("방해 없이 성문 돌파까지 약 {0}초",
        Fix64.Ceiling(Fix64.FromFraction(ticks, SimClock.BattleTicksPerSecond)).FloorToInt());

    private void AssignBastionPosts(SiegeEngine engine, IEnumerable<Squad> selected)
    {
        _bastionAssignments.Clear();
        foreach (Squad squad in selected)
        {
            FixVec2? post = World.EngineBastionPosts(squad, engine)
                .Where(tile => !_bastionAssignments.ContainsValue(tile))
                .OrderBy(tile => FixVec2.DistanceSquared(tile, squad.Anchor))
                .Select(tile => (FixVec2?)tile).FirstOrDefault();
            if (post is { } destination)
            {
                _bastionAssignments.Add(squad.Id, destination);
            }
        }
    }

    private void IssueBastionPosts()
    {
        if (_session is not { Ready: true, AcceptsInput: true } || LocalSide != 1 || World.IsOver
            || SelectedEngine is not { Stands: true } engine)
        {
            return;
        }

        AssignBastionPosts(engine, OwnSelected());
        foreach ((int id, FixVec2 post) in _bastionAssignments)
        {
            Give(id, new[] { QueuedStep.MoveTo(post) }, append: false);
        }

        if (_bastionAssignments.Count > 0)
        {
            _moveTargetSquads.Clear();
            _swallowLeft = true;
            _lastOrder = Loc.F("궁병 망루 배치, {0}개 부대", _bastionAssignments.Count);
        }
    }

    private IEnumerable<Squad> TowerAssaultSquads() => OwnSelected()
        .Where(squad => !World.InsideWalls(squad.Anchor) && SiegeOrders.CanClimb(World.UnitTypeOf(squad)));

    private void IssueTowerAssault()
    {
        if (_session is not { Ready: true, AcceptsInput: true } || LocalSide != 0 || World.IsOver
            || SelectedEngine is not { Kind: SiegeEngineKind.Tower, Stands: true } tower
            || tower.HasReleasedApproach || !World.EngineHasRoute(tower))
        {
            return;
        }

        Squad[] squads = TowerAssaultSquads().ToArray();
        if (squads.Length == 0)
        {
            return;
        }

        SiegeSector sector = SiegeOrders.SectorOf(World, tower.Dock);
        foreach (Squad squad in squads)
        {
            QueueBridgeAssault(squad, tower, sector, followsEngine: true);
        }

        _moveTargetSquads.Clear();
        _swallowLeft = true;
        _lastOrder = Loc.F("공성탑 {0}호, 진입 명령 {1}개 부대", tower.Id + 1, squads.Length);
        UpdateEnginePanel(canOrder: true, defending: false);
    }

    private bool TryPreviewEngineDockAt(FixVec2 point)
    {
        if (!World.IsSiege || LocalSide != 0 || _enginePanel is not { Visible: true }
            || SelectedEngine is not { Stands: true } engine)
        {
            return false;
        }

        int row = point.Y.FloorToInt();
        int face = World.WallFaceX(row);
        bool atWall = face >= 0 && point.X >= Fix64.FromInt(face - 4) && point.X < Fix64.FromInt(World.WallInsideX(row));
        if (!atWall || !World.TryEngineDock(engine, row, out _))
        {
            _lastOrder = atWall && World.TowerLaneInUse(engine, row)
                ? Loc.T("다른 공성탑과 진입로가 겹칩니다.") : Loc.T("이 지점에는 장비를 댈 수 없다");
            return true;
        }

        _mapDockSelection = (World, engine.Id, row);
        SetEngineDetailsExpanded(true);
        UpdateDestinations(engine);
        _engineDestinations.Select(Array.IndexOf(_engineRows, row));
        UpdateEnginePanel(_session!.AcceptsInput, defending: false);
        _lastOrder = Loc.F("접안 지점 선택, {0}", EngineDockLabel(row));
        return true;
    }

    private void UpdateDestinations(SiegeEngine engine)
    {
        int centre = World.GateCentre.Y.FloorToInt();
        int scan = engine.Kind == SiegeEngineKind.Ram ? 10 : 42;
        int step = engine.Kind == SiegeEngineKind.Ram ? 1 : 6;
        int mapRow = ReferenceEquals(_mapDockSelection.World, World) && _mapDockSelection.Engine == engine.Id
            ? _mapDockSelection.Row : -1;
        var key = (World, engine.Id, World.Tick, mapRow);
        if (key == _engineDockRowsKey)
        {
            return;
        }

        bool sameEngine = ReferenceEquals(_engineDockRowsKey.World, World) && _engineDockRowsKey.Engine == engine.Id;
        _engineDockRowsKey = key;
        World.CollectEngineDockRows(engine, centre - scan, centre + scan, step, _engineDockCandidates);
        if (mapRow >= 0 && !_engineDockCandidates.Contains(mapRow) && World.TryEngineDock(engine, mapRow, out _))
        {
            _engineDockCandidates.Add(mapRow);
            _engineDockCandidates.Sort();
        }

        if (sameEngine && _engineRows.SequenceEqual(_engineDockCandidates))
        {
            return;
        }

        int[] rows = _engineDockCandidates.ToArray();

        int preferred = !sameEngine ? engine.Dock.Y.FloorToInt()
            : _engineDestinations.Selected >= 0 ? _engineDestinations.GetSelectedId() : -1;
        _engineRows = rows;
        _engineDestinations.Clear();
        foreach (int row in rows)
        {
            _engineDestinations.AddItem(EngineDockLabel(row), row);
        }

        int index = Array.IndexOf(rows, preferred);
        if (rows.Length > 0)
        {
            _engineDestinations.Select(sameEngine ? index : Math.Max(0, index));
        }
        else
        {
            _engineDestinations.AddItem(Loc.T("도달할 수 있는 접안 지점 없음"));
            _engineDestinations.SetItemDisabled(0, true);
            _engineDestinations.Select(-1);
        }
    }

    private string EngineDockLabel(int row)
    {
        int centre = World.GateCentre.Y.FloorToInt();
        string name = row == centre ? Loc.T("성문 중앙") : row < centre ? Loc.T("북쪽") : Loc.T("남쪽");
        string label = Loc.F("{0}, {1}칸", name, Math.Abs(row - centre));
        return row == _recommendedEngineRow ? Loc.F("{0}, 추천 지점", label) : label;
    }

    private void RefreshEngineAdvice(SiegeEngine engine, bool refresh = false)
    {
        var key = (World, engine.Id, _engineRows, World.Tick / SimClock.BattleTicks(2));
        Squad[] assault = engine.Kind == SiegeEngineKind.Tower ? TowerAssaultSquads().ToArray() : Array.Empty<Squad>();
        if (!refresh && key == _engineAdviceKey && assault.Select(squad => squad.Id).SequenceEqual(_engineAdviceSquadIds))
        {
            return;
        }

        int previous = _recommendedEngineRow;
        _engineAdviceKey = key;
        _engineAdviceSquadIds = assault.Select(squad => squad.Id).ToArray();
        _recommendedEngineRow = _engineRouteThreats.RecommendDock(World, engine, _engineRows, assault);
        int previousIndex = Array.IndexOf(_engineRows, previous);
        if (previousIndex >= 0)
        {
            _engineDestinations.SetItemText(previousIndex, EngineDockLabel(previous));
        }

        int recommendedIndex = Array.IndexOf(_engineRows, _recommendedEngineRow);
        if (recommendedIndex >= 0 && recommendedIndex != previousIndex)
        {
            _engineDestinations.SetItemText(recommendedIndex, EngineDockLabel(_recommendedEngineRow));
        }
    }

    private void ShowRecommendedEngineDock()
    {
        if (_session is not { Ready: true } || LocalSide != 0 || World.IsOver || SelectedEngine is not { } engine)
        {
            return;
        }

        UpdateDestinations(engine);
        RefreshEngineAdvice(engine, refresh: true);
        int index = Array.IndexOf(_engineRows, _recommendedEngineRow);
        if (index >= 0)
        {
            _swallowLeft = true;
            _engineDestinations.Select(index);
            RefreshEngineRoutePreview(engine);
            if (_commandMode && _enginePreview.Count > 0)
            {
                _commandCam = ToPixels(_enginePreview[^1]);
            }
        }
    }

    private void IssueEngineOrder(bool primary)
    {
        if (_session is not { Ready: true, AcceptsInput: true } || World.IsOver || SelectedEngine is not { Stands: true } engine)
        {
            return;
        }

        _moveTargetSquads.Clear();
        _swallowLeft = true;
        if (LocalSide == 0)
        {
            int row = _engineDestinations.Selected >= 0 ? _engineDestinations.GetSelectedId() : -1;
            if (primary && !World.TryEngineDock(engine, row, out _))
            {
                _lastOrder = Loc.T("이 지점에는 장비를 댈 수 없다");
                return;
            }

            _aide?.TakeBackEngine(engine.Id);
            Submit(new SiegeEngineOrderCommand
            {
                Tick = 0, PlayerId = 0, Sequence = 0, EngineId = engine.Id, Row = row,
                Order = primary ? SiegeEngineOrderKind.Deploy : SiegeEngineOrderKind.Hold,
            });
            string action = primary ? Loc.T("장비 전진") : Loc.T("장비 정지");
            _lastOrder = $"{EngineName(engine.Kind)}, {action}";
        }
        else if (LocalSide == 1)
        {
            IssueEngineDefense(engine, primary);
        }
    }

    private void IssueEngineWithdrawal()
    {
        if (_session is not { Ready: true, AcceptsInput: true } || World.IsOver || LocalSide != 0
            || SelectedEngine is not { } engine || !World.CanWithdrawEngine(engine))
        {
            return;
        }

        _moveTargetSquads.Clear();
        _swallowLeft = true;
        _aide?.TakeBackEngine(engine.Id);
        Submit(new SiegeEngineOrderCommand
        {
            Tick = 0, PlayerId = 0, Sequence = 0, EngineId = engine.Id, Row = -1, Order = SiegeEngineOrderKind.Withdraw,
        });
        _lastOrder = $"{EngineDisplayName(engine)}, {Loc.T("장비 후퇴")}";
    }

    private IEnumerable<Squad> EngineDefenseSquads(SiegeEngine engine, SquadOrderKind order, int exitRow = -1, bool all = false)
    {
        bool Eligible(Squad squad) => World.CanTargetEngine(squad, engine, order)
            && (exitRow < 0 || World.CanChooseSortieExit(squad, exitRow));
        Squad[] selected = OwnSelected().ToArray();
        if (selected.Length > 0)
        {
            return selected.Where(Eligible);
        }

        bool Available(Squad squad) => Eligible(squad) && squad != World.GateBraceBuilder
            && !HasSiegeAssignment(squad);
        Fix64 Distance(Squad squad) => FixVec2.DistanceSquared(squad.Anchor, engine.Position);
        IEnumerable<Squad> candidates = order == SquadOrderKind.BurnEngine
            ? World.Squads.Where(s => s.Order == SquadOrderKind.Hold && Available(s))
                .OrderByDescending(s => EngineArcherInRange(s, engine)).ThenBy(Distance).ThenBy(s => s.Id)
            : SiegeOrders.Reserves(World).Where(Available).OrderByDescending(s => s.Morale).ThenByDescending(s => s.Alive)
                .ThenBy(Distance);
        return all ? candidates : candidates.Take(1);
    }

    private bool EngineArcherInRange(Squad squad, SiegeEngine engine)
    {
        var key = (World, engine.Id, World.Tick);
        if (key != _engineVolleyReachKey)
        {
            _engineVolleyReachKey = key;
            _engineVolleyReach.Clear();
        }

        if (!_engineVolleyReach.TryGetValue(squad.Id, out bool inRange))
        {
            inRange = World.CanVolleyReachEngine(squad, engine);
            _engineVolleyReach.Add(squad.Id, inRange);
        }

        return inRange;
    }

    private IEnumerable<Squad> EngineSortiesToRecall(SiegeEngine engine)
    {
        Squad[] selected = OwnSelected().ToArray();
        return selected.Length > 0 ? selected.Where(World.CanRecallSortie)
            : World.Squads.Where(s => s.TargetSquadId == engine.Id && World.CanRecallSortie(s));
    }

    private void RecallEngineSortie()
    {
        if (_session is not { Ready: true, AcceptsInput: true } || LocalSide != 1 || SelectedEngine is not { } engine)
        {
            return;
        }

        Squad[] squads = EngineSortiesToRecall(engine).ToArray();
        TakeOver(squads.Select(s => s.Id));
        _moveTargetSquads.Clear();
        _swallowLeft = true;
        foreach (Squad squad in squads)
        {
            Submit(new SquadOrderCommand { Tick = 0, PlayerId = 0, Sequence = 0, SquadId = squad.Id, Order = SquadOrderKind.RecallSortie });
        }

        if (squads.Length > 0)
        {
            _lastOrder = Loc.F("{0}개 부대 복귀 중", squads.Length);
        }
    }

    private int SelectedSortieExit => _sortieExitPicker.Visible && _sortieExitPicker.Selected > 0
        ? _sortieExitPicker.GetSelectedId() : -1;

    private void RefreshSortieExitPicker(SiegeEngine engine, bool canOrder)
    {
        Squad[] candidates = canOrder ? EngineDefenseSquads(engine, SquadOrderKind.SabotageEngine, all: true).ToArray()
            : Array.Empty<Squad>();
        int[] rows = World.PosternRows.Append(World.GateCentre.Y.FloorToInt())
            .Where(row => candidates.Any(squad => World.CanChooseSortieExit(squad, row))).Order().ToArray();
        var owner = (World, engine.Id);
        if (owner != _sortieExitOwner || !_sortieExitRows.SequenceEqual(rows))
        {
            int old = owner == _sortieExitOwner && _sortieExitPicker.Selected > 0 ? _sortieExitPicker.GetSelectedId() : -1;
            _sortieExitOwner = owner;
            _sortieExitRows = rows;
            _sortieExitPicker.Clear();
            _sortieExitPicker.AddItem(Loc.T("출격로 자동 선택"));
            foreach (int row in rows)
            {
                _sortieExitPicker.AddItem(SortieRouteName(row), row);
            }

            _sortieExitPicker.Select(Array.IndexOf(rows, old) + 1);
        }

        _sortieExitPicker.Visible = rows.Length > 1;
    }

    private void RefreshSortiePreview(SiegeEngine engine, Squad[] reserves)
    {
        int requestedExit = SelectedSortieExit;
        foreach (Squad reserve in reserves)
        {
            int? exit = requestedExit >= 0 ? requestedExit : World.PreviewSortieExitRow(reserve, engine);
            int key = exit ?? -1;
            if (_sortiePreview.TryGetValue(key, out var route))
            {
                _sortiePreview[key] = (route.Squads + 1, route.Threat, route.Example);
            }
            else
            {
                _sortiePreview.Add(key, (1, World.AssessSortieThreat(engine, exit, includeDock: true), reserve));
            }
        }

        _engineSecond.Disabled = reserves.Length == 0;
        _engineSecond.TooltipText = reserves.Length == 0
            ? Loc.T("출격할 보병을 고른다. 측문이 없으면 성문이 열려야 한다.")
            : string.Join(", ", _sortiePreview.OrderBy(entry => entry.Key).Select(entry =>
                Loc.F("{0} {1}개 부대", SortieRouteName(entry.Key), entry.Value.Squads)
                + (entry.Value.Threat.ExitScreened ? ", " + Loc.T("출구 앞 적군") : string.Empty)))
                + "\n" + Loc.T("선택한 장비를 부순 뒤 복귀한다.");
        if (_sortiePreview.Keys.Any(exit => exit >= 0))
        {
            _engineSecond.TooltipText += "\n" + Loc.T("지도 점선은 성 밖의 예상 출격로다.");
        }

        bool screened = _sortiePreview.Values.Any(route => route.Threat.ExitScreened);
        bool guarded = _sortiePreview.Values.Any(route => route.Threat.EquipmentGuarded);
        bool underFire = _sortiePreview.Any(entry => entry.Key >= 0
            && SortieMarchLine(engine, entry.Key, entry.Value.Example).FireSpans.Count > 0);
        _sortieWarning.Visible = screened || guarded || underFire;
        if (_sortieWarning.Visible)
        {
            var warnings = new List<string>(2);
            if (screened || guarded)
            {
                warnings.Add(screened && guarded ? Loc.T("출구와 장비 주변에 적군")
                    : screened ? Loc.T("출구 앞 적군") : Loc.T("장비 주변 적군"));
            }

            if (underFire)
            {
                warnings.Add(Loc.T("출격로가 적 궁병의 사정권에 들어갑니다."));
            }

            _sortieWarning.Text = string.Join("\n", warnings);
        }
    }

    private void RefreshSortieReturnPreview(bool defending, SiegeEngine? engine)
    {
        if (defending)
        {
            Squad[] selected = OwnSelected().ToArray();
            IEnumerable<Squad> candidates = selected.Length > 0 ? selected : World.Squads;
            foreach (Squad squad in candidates)
            {
                if (squad.Side != 1 || (selected.Length == 0 && engine is not null && squad.TargetSquadId != engine.Id
                        && !World.IsSortieReturning(squad))
                    || World.PreviewSortieReturnRow(squad) is not int exit
                    || World.EngineById(squad.TargetSquadId) is not { } target)
                {
                    continue;
                }

                if (_sortieReturns.TryGetValue(exit, out var route))
                {
                    _sortieReturns[exit] = (route.Squads + 1, route.Screened);
                }
                else
                {
                    _sortieReturns.Add(exit, (1, World.AssessSortieThreat(target, exit, includeDock: false).ExitScreened));
                }

                if (World.IsSortieReturning(squad) && World.OutsideSiegeWall(squad.Anchor))
                {
                    _sortieReturnMarches.Add(squad);
                }
            }
        }

        _sortieReturnReadout.Visible = _sortieReturns.Count > 0;
        if (_sortieReturnReadout.Visible)
        {
            string routes = string.Join("\n", _sortieReturns.Select(entry =>
                Loc.F("복귀로, {0}", Loc.F("{0} {1}개 부대", SortieRouteName(entry.Key), entry.Value.Squads))
                + (entry.Value.Screened ? ", " + Loc.T("출구 앞 적군") : string.Empty)));
            bool underFire = _sortieReturnMarches.Any(squad => SortieReturnMarchLine(squad).FireSpans.Count > 0);
            _sortieReturnReadout.Text = underFire ? routes + "\n" + Loc.T("복귀로가 적 궁병의 사정권에 들어갑니다.") : routes;
            _sortieReturnReadout.AddThemeColorOverride("font_color",
                underFire || _sortieReturns.Values.Any(route => route.Screened) ? UiPalette.Vermilion : UiPalette.Jade);
        }
    }

    private string SortieRouteName(int row)
    {
        int middle = World.GateCentre.Y.FloorToInt();
        return row < 0 ? Loc.T("성 외곽") : row == middle ? Loc.T("성문")
            : row < middle ? Loc.T("북쪽 측문") : Loc.T("남쪽 측문");
    }

    private void IssueEngineDefense(SiegeEngine engine, bool fire)
    {
        SquadOrderKind order = fire ? SquadOrderKind.BurnEngine : SquadOrderKind.SabotageEngine;
        int exitRow = fire ? -1 : SelectedSortieExit;
        Squad[] eligible = EngineDefenseSquads(engine, order, exitRow).ToArray();
        if (eligible.Length == 0)
        {
            _lastOrder = fire ? Loc.T("화살이 남은 궁병을 고른다") : Loc.T("출격할 근접 부대를 고른다");
            return;
        }

        TakeOver(eligible.Select(s => s.Id));
        foreach (Squad squad in eligible)
        {
            Submit(new SquadOrderCommand
            {
                Tick = 0, PlayerId = 0, Sequence = 0, SquadId = squad.Id, Order = order,
                TargetSquadId = engine.Id, SortieExitRow = exitRow,
            });
        }

        string action = fire ? Loc.T("불화살 집중") : Loc.T("장비 파괴");
        if (!fire && eligible.Length == 1)
        {
            action += ", " + SortieRouteName(exitRow >= 0 ? exitRow : World.PreviewSortieExitRow(eligible[0], engine) ?? -1);
        }
        _lastOrder = Loc.F("{0}, {1}, {2}개 부대", action, EngineDisplayName(engine), eligible.Length);
    }

    private void RefreshEngineRoutePreview(SiegeEngine engine)
    {
        int row = _engineDestinations.Selected >= 0 ? _engineDestinations.GetSelectedId() : -1;
        bool withdrawing = engine.State == SiegeEngineState.Withdrawing;
        var key = (World, engine.Id, row, World.Tick / 5, withdrawing);
        if (key == _enginePreviewKey)
        {
            return;
        }

        _enginePreviewKey = key;
        _engineFireSpans.Clear();
        _engineDockUnderFire = false;
        _engineTravelSeconds = Fix64.Zero;
        _engineCrossingPreview = null;
        bool found = withdrawing ? World.PreviewEngineWithdrawal(engine, _enginePreview, out _engineTravelSeconds)
            : World.PreviewEngineTravel(engine, row, _enginePreview, out _engineTravelSeconds);
        if (!found)
        {
            _enginePreview.Clear();
            return;
        }

        _engineRouteThreats.Observe(World);
        _engineRouteThreats.CollectExposedSpans(engine.Position, _enginePreview, _engineFireSpans);
        _engineDockUnderFire = _engineRouteThreats.Covers(_enginePreview.Count > 0 ? _enginePreview[^1] : engine.Position);
        if (!withdrawing && engine.Kind == SiegeEngineKind.Tower)
        {
            _engineCrossingPreview = (SiegeOrders.Staging(World, row), SiegeOrders.Landing(World, row));
        }
    }

    private SortieMarch SortieMarchLine(SiegeEngine engine, int exit, Squad squad)
    {
        var key = (World, engine.Id, World.Tick / 5);
        if (key != _sortieMarchKey)
        {
            _sortieMarchKey = key;
            _sortieMarchLines.Clear();
        }

        if (!_sortieMarchLines.TryGetValue((exit, squad.Id), out SortieMarch? march))
        {
            var points = new List<FixVec2>();
            var fireSpans = new List<EngineRouteThreats.Span>();
            World.PreviewSortieExterior(squad, engine, exit, points);
            SortieArchers().CollectExposedSpans(World.SortieApron(exit), points, fireSpans);
            march = new SortieMarch(points, fireSpans);
            _sortieMarchLines.Add((exit, squad.Id), march);
        }

        return march;
    }

    private EngineRouteThreats SortieArchers()
    {
        var key = (World, World.Tick);
        if (key != _sortieArchersKey)
        {
            _sortieArchersKey = key;
            _sortieArchers.ObserveSortieArchers(World);
        }

        return _sortieArchers;
    }

    private SortieMarch SortieReturnMarchLine(Squad squad)
    {
        var key = (World, World.Tick);
        if (key != _sortieReturnPathKey)
        {
            _sortieReturnPathKey = key;
            _sortieReturnPaths.Clear();
        }

        if (!_sortieReturnPaths.TryGetValue(squad.Id, out SortieMarch? march))
        {
            var points = new List<FixVec2>();
            var fireSpans = new List<EngineRouteThreats.Span>();
            World.PreviewSortieReturnExterior(squad, points);
            SortieArchers().CollectExposedSpans(squad.Anchor, points, fireSpans);
            march = new SortieMarch(points, fireSpans);
            _sortieReturnPaths.Add(squad.Id, march);
        }

        return march;
    }

    private void DrawSortieMarch(FixVec2 start, SortieMarch march, Color color)
    {
        Vector2 from = ToPixels(start);
        foreach (FixVec2 point in march.Points)
        {
            Vector2 next = ToPixels(point);
            if (from.DistanceSquaredTo(next) > 0.01f)
            {
                DrawDashedLine(from, next, color, 1f / _zoom, 5f);
            }

            from = next;
        }

        foreach (EngineRouteThreats.Span span in march.FireSpans)
        {
            DrawLine(ToPixels(span.From), ToPixels(span.To), UiPalette.Vermilion, 1.5f / _zoom);
        }
    }

    private static float? PaintedEngineHit(SiegeEngine engine, Vector2 point)
    {
        Vector2 origin = ToPixels(engine.Position);
        Rect2 body = engine.Kind switch
        {
            SiegeEngineKind.Tower => new Rect2(origin + new Vector2(-25, -76), new Vector2(50, 93)),
            SiegeEngineKind.Ram => new Rect2(origin + new Vector2(-24, -21), new Vector2(54, 37)),
            _ => new Rect2(origin + new Vector2(-9, -28), new Vector2(28, 38)),
        };
        return body.HasPoint(point) ? point.DistanceSquaredTo(body.GetCenter()) : null;
    }

    private void DrawSiegeEquipmentEffects()
    {
        if (_groundLayer?.Relief is not { HasSiegeEquipment: true } relief || _fxArt is not { } art)
        {
            return;
        }

        float seconds = (World.Tick + _session!.TickFraction) / Hanul.Sim.Core.SimClock.BattleTicksPerSecond;
        foreach (SiegeEngine engine in World.Engines)
        {
            if (engine.Stands && engine.Hp * 2 >= SiegeRules.MaxHp(engine.Kind))
            {
                continue;
            }

            Vector3 height = new(-3f, !engine.Stands ? 4f : engine.Kind == SiegeEngineKind.Tower ? 25f : 15f, 0f);
            if (relief.SiegeEquipmentEffectAt(engine, height) is not { } anchor)
            {
                continue;
            }

            string name = engine.Stands ? "flame" : "smoke";
            int frame = art.FrameAt(name, seconds + engine.Id * 0.53f, loop: true);
            DrawSetTransform(anchor.Round(), _viewYawRadians, Vector2.One);
            art.DrawStanding(this, name, frame, Vector2.Zero, engine.Stands ? Colors.White : new Color(1f, 1f, 1f, 0.65f),
                engine.Stands ? 0.85f : 0.72f);
            DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
        }
    }

    private void DrawSelectedEngine()
    {
        if (_enginePanel is not { Visible: true })
        {
            return;
        }

        foreach (Squad squad in _sortieReturnMarches)
        {
            DrawSortieMarch(squad.Anchor, SortieReturnMarchLine(squad), UiPalette.Jade);
        }

        foreach (var (exit, route) in _sortieReturns)
        {
            DrawArc(ToPixels(World.SortieApron(exit)), 10f, 0, Mathf.Tau, 20,
                route.Screened ? UiPalette.Vermilion : UiPalette.Jade, 1.5f / _zoom);
        }

        if (!_engineDetails.Visible || SelectedEngine is not { Stands: true } engine)
        {
            return;
        }

        Color tint = LocalSide == 0
            ? engine.State == SiegeEngineState.Withdrawing ? UiPalette.Jade : UiPalette.GoldHi : UiPalette.Vermilion;
        Vector2 from = ToPixels(engine.Position);
        DrawArc(from, 15f, 0, Mathf.Tau, 24, tint, 1.5f / _zoom);
        if (LocalSide != 0)
        {
            foreach (var (exit, route) in _sortiePreview)
            {
                if (exit >= 0)
                {
                    Vector2 post = ToPixels(World.SortieApron(exit));
                    Color passageTint = route.Threat.ExitScreened ? UiPalette.Vermilion : UiPalette.GoldHi;
                    Color marchTint = route.Threat.EquipmentGuarded ? UiPalette.Vermilion : UiPalette.GoldHi;
                    Vector2 inside = ToPixels(FixVec2.FromInts(World.WallInsideX(exit), exit));
                    DrawLine(inside, post, passageTint, 1.5f / _zoom);
                    DrawArc(post, 7f, 0, Mathf.Tau, 16, passageTint, 1.5f / _zoom);
                    DrawSortieMarch(World.SortieApron(exit), SortieMarchLine(engine, exit, route.Example), marchTint);
                }
            }

            foreach (FixVec2 post in _bastionAssignments.Values)
            {
                DrawArc(ToPixels(post), 6f, 0, Mathf.Tau, 16, UiPalette.Jade, 1.5f / _zoom);
            }

            foreach (var (squad, inRange) in _engineVolleys)
            {
                DrawArc(ToPixels(squad.Anchor), 9f, 0, Mathf.Tau, 18,
                    inRange ? UiPalette.Jade : UiPalette.GoldHi, 1.5f / _zoom);
            }

            return;
        }

        RefreshEngineRoutePreview(engine);
        foreach (FixVec2 point in _enginePreview)
        {
            Vector2 next = ToPixels(point);
            DrawDashedLine(from, next, tint, 1f / _zoom, 5f);
            from = next;
        }

        foreach (EngineRouteThreats.Span danger in _engineFireSpans)
        {
            DrawLine(ToPixels(danger.From), ToPixels(danger.To), UiPalette.Vermilion, 1.5f / _zoom);
        }

        if (_enginePreview.Count > 0)
        {
            DrawArc(from, 8f, 0, Mathf.Tau, 18, _engineDockUnderFire ? UiPalette.Vermilion : tint, 1.5f / _zoom);
        }

        if (engine.Kind == SiegeEngineKind.Tower)
        {
            foreach (SiegeEngine other in World.Engines)
            {
                if (other.Id == engine.Id || other.Kind != SiegeEngineKind.Tower || !other.Stands || other.HasReleasedApproach)
                {
                    continue;
                }

                int otherRow = other.Dock.Y.FloorToInt();
                Vector2 otherStart = ToPixels(SiegeOrders.Staging(World, otherRow));
                Vector2 otherEnd = ToPixels(SiegeOrders.Landing(World, otherRow));
                DrawDashedLine(otherStart, otherEnd, UiPalette.Muted, 1.5f / _zoom, 3f);
                DrawArc(otherEnd, 4f, 0, Mathf.Tau, 12, UiPalette.Muted, 1f / _zoom);
            }
        }

        if (_engineCrossingPreview is { } crossing)
        {
            bool bridgeDown = engine.State == SiegeEngineState.Docked
                && crossing.Landing.Y.FloorToInt() == engine.Dock.Y.FloorToInt();
            Color bridgeTint = engine.BridgeDamaged ? UiPalette.Vermilion : bridgeDown ? UiPalette.Jade : UiPalette.GoldHi;
            Vector2 staging = ToPixels(crossing.Staging);
            Vector2 landing = ToPixels(crossing.Landing);
            DrawDashedLine(staging, landing, bridgeTint, 2f / _zoom, 3f);
            DrawArc(staging, 4f, 0, Mathf.Tau, 12, bridgeTint, 1.5f / _zoom);
            DrawArc(landing, 5f, 0, Mathf.Tau, 14, bridgeTint, 1.5f / _zoom);
        }
    }
}
