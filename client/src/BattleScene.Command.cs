using Godot;
using Hanul.Client.Campaign;
using Hanul.Client.KeyMap;
using Hanul.Client.Session;
using Hanul.Client.Ui;
using Hanul.Shared.Command;
using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Client;

/// <summary>
/// Command mode (지휘 모드): the player steps back from the general's sword to lead the whole army with the mouse.
/// Click or box to pick squads, right-click to move or attack, right-drag to draw the line they form on, Shift to
/// queue, a tactical pause and slow motion for local battles, a lieutenant who takes over squads you hand him, and
/// one-key stratagems. Everything ends as ordinary squad commands, so online battles and replays stay exact.
/// </summary>
public partial class BattleScene
{
    private const float MinZoom = 0.25f;

    /// <summary>Below this zoom the host is drawn in batches.</summary>
    private const float CrowdZoom = 0.75f;

    /// <summary>More soldiers than this on screen are drawn in batches at any zoom.</summary>
    private const int CrowdSoldiers = 900;
    private const float MaxZoom = 2f;
    private const float DragThreshold = 6f;
    private const int CoordinatedAttackWaitSeconds = 32;
    private const int MaxCoordinatedAttackWaitSeconds = 64;
    private const int FlankAssemblyGraceSeconds = 4;
    private const int WithdrawalWaitSeconds = 24;
    private static readonly Color CurrentFrontColor = new("#a9f0e6");
    private static readonly Color PlanColor = new("#ffe59a");
    private static readonly Color RouteOutline = new(0.09f, 0.07f, 0.05f, 0.85f);
    private static readonly Color EnemyHover = new("#e2574c");
    private static readonly Color AideColor = new("#62c59c");

    private bool _commandMode;
    private bool _commanderWasDown;
    private bool _commandModeAfterFall;
    private CrowdLayer? _crowd;
    private int _scale = 1;
    private bool _grand;
    private bool _grandHost;

    // Sorcerer circles and monsters join a local battle's armies unless the start or a flag says otherwise.
    private bool _wonders = true;
    private bool _zoomGiven;

    /// <summary>Set by --crowd=on/off to force the batched or the single-sprite drawing (for comparisons).</summary>
    private bool? _crowdForced;
    private BattleAide? _aide;
    private OrderQueue _queue = new();
    private Vector2 _commandCam;
    private float _zoom = 1f;
    private float _zoomTarget = 1f;
    private Vector2? _leftDragFrom;
    private Vector2? _rightDragFrom;
    private Panel? _battleControls;
    private Button? _battleControlsToggle;
    private VBoxContainer? _battleControlRows;
    private PanelContainer? _commandPlate;
    private Button? _battleModeButton;
    private Button? _armyDelegationButton;
    private Button? _battlePauseButton;
    private Button? _battleSpeedButton;
    private Button? _planFold;
    private Button? _jointAttack;
    private Button? _earlyJointAttack;
    private Button? _coveredWithdrawal;
    private Label? _withdrawalActiveStatus;
    private Button? _shortenWithdrawal;
    private OrderQueue.WithdrawalReview _activeWithdrawalReview = new(0, 0, 0, []);
    private int _lastWithdrawalReviewTick = -1;
    private Button? _extendWithdrawal;
    private Button? _recallSelectedGuards;
    private Button? _deepWithdrawal;
    private Button? _confirmWithdrawal;
    private OptionButton? _withdrawalGuardPicker;
    private WithdrawalDepth _withdrawalDepth;
    private Button? _backFromWithdrawal;
    private VBoxContainer? _generalPlans;
    private Label? _withdrawalForecast;
    private WithdrawalPlan? _withdrawalPreview;
    private PanelContainer? _plansFlyout;
    private ScrollContainer? _commandScroll;
    private const float CommandColumnTop = 52f;
    private const float CommandPanelGap = 5f;
    private const int CommandPanelInset = 3;
    private string? _shotPlan;
    private int _shotPauseAt = -1;
    private int _shotPausedFrames = -1;
    private Vector2[]? _shotDrag;

    /// <summary>A fresh lieutenant and an empty queue for a new battle.</summary>
    private void ResetCommand()
    {
        ResetAbilityFeedback();
        ClearWithdrawalPreview();
        if (_commandModeAfterFall)
            _commandMode = false;

        _commanderWasDown = false;
        _commandModeAfterFall = false;
        _commandCam = Vector2.Zero;
        ClearBattleInspection();
        _drawnStandards.Clear();
        _locatedCandidates = [];
        _locatedSquad = -1;
        _moveTargetSquads.Clear();
        ClearMoveReceipt();
        _fieldScreenTick = -4;
        _fieldScreenTarget = -1;
        _fieldScreenMap = false;
        _fieldScreenPlan = null;
        _fieldScreenPostings.Clear();
        _fieldScreenPostingId = -1;
        _fieldScreenPostingMap = _fieldScreenReturnMap = false;
        _fieldScreenMarch = null;
        _fieldScreenReturnFor = null;
        _fieldScreenTransferSource = null;
        _fieldScreenTransferQuote = null;
        _fieldScreenTransferTick = -4;
        _queue = new OrderQueue();
        _siegeManeuvers.Clear();
        _interruptedAssaults.Clear();
        _assaultFallback.Clear();
        _assaultFallbackTick = int.MinValue / 2;
        _siegeReserves.Clear();
        _reliefDisplayTick = int.MinValue / 2;
        _siegeSector = SiegeSector.Gate;
        _aide = _session is { } session && session.LocalSide >= 0 ? new BattleAide(session.LocalSide, _seed ^ 0xC3UL) : null;
        _leftDragFrom = null;
        _rightDragFrom = null;
        EndBattleCameraDrag();
        _zoomAnchor = null;
        _overview?.Hide();
        SetPlansOpen(false, playSound: false);
        SetCameraAnglesOpen(false);
    }

    /// <summary>
    /// The command column down the right edge: the mode, the clock, the lieutenant and the four stratagems, each a
    /// button with its key, so every new way of leading is one click away as well as one key.
    /// </summary>
    private Control BuildCommandColumn()
    {
        var plate = new PanelContainer { Name = "BattleCommandColumn", MouseFilter = Control.MouseFilterEnum.Ignore };
        plate.AddThemeStyleboxOverride("panel", UiKit.Box("panel_glass", CommandPanelInset));
        var column = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 2);
        _commandScroll = BuildCommandScroll(column);
        plate.AddChild(_commandScroll);
        _battleModeButton = CommandButton("battle.command", Loc.T("장수 조작과 지휘를 오간다. 지휘 모드에서 Alt를 누른 채 가리키면 지형 효과를 본다"));
        _battleModeButton.Name = "BattleModeToggle";
        column.AddChild(_battleModeButton);
        _battlePauseButton = CommandButton("battle.pause", Loc.T("전투를 멈추고 차분히 명령을 내린다 (혼자 하는 전투)"));
        _battleSpeedButton = CommandButton("battle.speed", Loc.T("전투 속도를 바꾼다 (혼자 하는 전투)"));
        column.AddChild(_battlePauseButton);
        column.AddChild(_battleSpeedButton);
        column.AddChild(CommandButton("battle.aide", Loc.T("고른 부대를 부관이 알아서 지휘한다. 다시 누르면 되찾는다")));
        _armyDelegationButton = CommandButton("battle.aide.all", Loc.T("증원과 공성 장비도 부관에게 맡긴다. 직접 명령한 부대나 장비는 즉시 되찾는다."));
        column.AddChild(_armyDelegationButton);
        column.AddChild(BuildFieldAdvisorPicker());
        column.AddChild(BuildBattleCameraControls());
        _overviewButton = CommandButton("battle.overview", Loc.T("전장 전체와 카메라 위치를 본다"));
        column.AddChild(_overviewButton);
        column.AddChild(BuildOfficerRoster());

        // The stratagems fold under one 작전 button, so the column stays short until the player wants a plan.
        var plans = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        plans.AddThemeConstantOverride("separation", 2);
        Button fold = Widgets.Button(Loc.T("작전") + "  ▸", Vector2.Zero, Vector2.Zero, small: true);
        fold.Name = "BattlePlansToggle";
        fold.Alignment = HorizontalAlignment.Left;
        fold.CustomMinimumSize = new Vector2(0, 15);
        fold.TooltipText = Loc.T("전군에 내리는 작전을 펼친다") + "  [F1~F4]";
        fold.Pressed += () => SetPlansOpen(_plansFlyout is { Visible: false });
        column.AddChild(fold);
        _generalPlans = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _generalPlans.AddThemeConstantOverride("separation", 2);
        plans.AddChild(_generalPlans);
        foreach ((string id, string tip) in new[]
        {
            ("battle.plan.charge", "모두 가장 가까운 적에게 달려든다"),
            ("battle.plan.line", "보병은 적을 마주 보고 한 줄로, 궁병은 그 뒤, 기병은 양 날개에 선다"),
            ("battle.plan.envelop", "기병이 적의 양 끝을 돌아 뒤를 치고, 나머지는 정면을 친다"),
            ("battle.plan.regroup", "뒤로 물러나 방어선을 다시 짠다"),
        })
        {
            Button plan = CommandButton(id, $"{Loc.T(tip)}, {Loc.T("고른 부대가 없으면 전군")}");
            if (id == "battle.plan.regroup" && CampaignHandoff.Rally != null && CampaignHandoff.PlayerSide == 0)
            {
                plan.Text = Loc.IsEnglish ? "To wagon" : "수레 집결";
                plan.TooltipText = (Loc.IsEnglish ? "Form a line at the wagon" : "수레 앞에 방어선을 짠다")
                    + $", {Loc.T("고른 부대가 없으면 전군")}  [{Hotkeys.Caption(id)}]";
            }
            // A plan given folds the list away again.
            plan.Pressed += () => SetPlansOpen(false);
            _generalPlans.AddChild(plan);
        }

        _jointAttack = Widgets.Button(Loc.T("동시 협공"), Vector2.Zero, Vector2.Zero, small: true);
        _jointAttack.Alignment = HorizontalAlignment.Left;
        _jointAttack.TooltipText = Loc.F("기병이 우회하는 동안 정면은 대기한다. 기병이 도착하거나 최대 {0}초가 지나면 함께 공격한다.",
            MaxCoordinatedAttackWaitSeconds);
        _jointAttack.Pressed += () =>
        {
            if (_queue.AssemblyProgress(World).Total > 0)
            {
                _queue.SignalAttacks();
                _lastOrder = Loc.T("협공 신호를 보냈다");
            }
            else
            {
                PrepareJointAttack();
            }
            SetPlansOpen(false);
        };
        _generalPlans.AddChild(_jointAttack);
        _earlyJointAttack = Widgets.Button(string.Empty, Vector2.Zero, Vector2.Zero, small: true);
        _earlyJointAttack.Name = "ReleaseReadyAttackers";
        _earlyJointAttack.Alignment = HorizontalAlignment.Left;
        _earlyJointAttack.TooltipText = Loc.T("이동 중인 부대는 원래 경로를 따라가고, 준비를 마치면 남은 부대끼리 공격한다.");
        _earlyJointAttack.Pressed += () =>
        {
            if (_session is not { Ready: true, AcceptsInput: true } || World.IsOver)
                return;

            int count = _queue.SignalReadyAttacks(World);
            if (count > 0)
                _lastOrder = Loc.F("준비된 {0}개 부대에 공격 신호를 보냈다.", count);
            SetPlansOpen(false);
        };
        _earlyJointAttack.Hide();
        _generalPlans.AddChild(_earlyJointAttack);
        _withdrawalActiveStatus = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiPalette.CreamLo);
        _withdrawalActiveStatus.Name = "WithdrawalActiveStatus";
        _withdrawalActiveStatus.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _withdrawalActiveStatus.Hide();
        plans.AddChild(_withdrawalActiveStatus);
        _shortenWithdrawal = Widgets.Button(string.Empty, Vector2.Zero, Vector2.Zero, small: true);
        _shortenWithdrawal.Name = "ShortenWithdrawal";
        _shortenWithdrawal.Alignment = HorizontalAlignment.Left;
        _shortenWithdrawal.TooltipText = Loc.T("엄호 뒤 도달할 수 있는 가까운 자리로 뒤처진 부대만 보낸다. 엄호 시간은 그대로다.");
        _shortenWithdrawal.Pressed += ShortenActiveWithdrawal;
        _shortenWithdrawal.Hide();
        plans.AddChild(_shortenWithdrawal);
        _coveredWithdrawal = Widgets.Button(Loc.T("가까운 선으로 엄호 후퇴"), Vector2.Zero, Vector2.Zero, small: true);
        _coveredWithdrawal.Name = "NearCoveredWithdrawal";
        _coveredWithdrawal.Alignment = HorizontalAlignment.Left;
        _coveredWithdrawal.Pressed += () =>
        {
            if (_queue.WithdrawalProgress.Guards > 0)
            {
                _queue.CallInGuards();
                _lastOrder = Loc.T("엄호대에 후퇴 신호를 보냈다");
                SetPlansOpen(false);
            }
            else
            {
                PreviewCoveredWithdrawal(WithdrawalDepth.Near);
            }
        };
        plans.AddChild(_coveredWithdrawal);
        _recallSelectedGuards = Widgets.Button(string.Empty, Vector2.Zero, Vector2.Zero, small: true);
        _recallSelectedGuards.Name = "RecallSelectedGuards";
        _recallSelectedGuards.Alignment = HorizontalAlignment.Left;
        _recallSelectedGuards.TooltipText = Loc.T("선택한 엄호대가 후퇴하고 나머지는 선발대가 도착할 때까지 자리를 지킨다.");
        _recallSelectedGuards.Pressed += RecallSelectedGuards;
        _recallSelectedGuards.Hide();
        plans.AddChild(_recallSelectedGuards);
        _extendWithdrawal = Widgets.Button(Loc.F("엄호 {0}초 연장", OrderQueue.WithdrawalExtensionSeconds),
            Vector2.Zero, Vector2.Zero, small: true);
        _extendWithdrawal.Name = "ExtendWithdrawalCover";
        _extendWithdrawal.Alignment = HorizontalAlignment.Left;
        _extendWithdrawal.TooltipText = Loc.T("엄호대가 자리를 더 지킨다. 선발대가 도착하면 바로 복귀한다.");
        _extendWithdrawal.Pressed += () =>
        {
            if (_session is { Ready: true, AcceptsInput: true } && _queue.ExtendWithdrawal(World))
            {
                _lastWithdrawalReviewTick = -1;
                _lastOrder = Loc.F("엄호 시간을 {0}초 늘렸다", OrderQueue.WithdrawalExtensionSeconds);
            }
        };
        _extendWithdrawal.Hide();
        plans.AddChild(_extendWithdrawal);
        _deepWithdrawal = Widgets.Button(Loc.T("후방까지 엄호 후퇴"), Vector2.Zero, Vector2.Zero, small: true);
        _deepWithdrawal.Name = "DeepCoveredWithdrawal";
        _deepWithdrawal.Alignment = HorizontalAlignment.Left;
        _deepWithdrawal.TooltipText = Loc.T("먼 후방까지 물러난다. 이동하는 동안 엄호대가 더 오래 전열을 지킨다.");
        _deepWithdrawal.Pressed += () => PreviewCoveredWithdrawal(WithdrawalDepth.Deep);
        plans.AddChild(_deepWithdrawal);
        _withdrawalForecast = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiPalette.CreamLo);
        _withdrawalForecast.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _withdrawalForecast.Hide();
        plans.AddChild(_withdrawalForecast);
        _withdrawalGuardPicker = new OptionButton { Name = "WithdrawalGuardPicker", ClipText = true };
        _withdrawalGuardPicker.TooltipText = Loc.T("엄호할 보병을 고른다. 단독 엄호를 고르면 다른 부대가 먼저 물러난다.");
        _withdrawalGuardPicker.ItemSelected += _ =>
        {
            _swallowLeft = true;
            int id = _withdrawalGuardPicker.GetSelectedId();
            PreviewCoveredWithdrawal(_withdrawalDepth, id > 0 ? id - 1 : null);
        };
        _withdrawalGuardPicker.Hide();
        plans.AddChild(_withdrawalGuardPicker);
        _confirmWithdrawal = Widgets.Button(Loc.T("이 경로로 후퇴"), Vector2.Zero, Vector2.Zero, small: true);
        _confirmWithdrawal.Name = "ConfirmCoveredWithdrawal";
        _confirmWithdrawal.Alignment = HorizontalAlignment.Left;
        _confirmWithdrawal.Pressed += ConfirmCoveredWithdrawal;
        _confirmWithdrawal.Hide();
        plans.AddChild(_confirmWithdrawal);
        _backFromWithdrawal = Widgets.Button(Loc.T("작전 목록으로"), Vector2.Zero, Vector2.Zero, small: true);
        _backFromWithdrawal.Name = "BackFromWithdrawal";
        _backFromWithdrawal.Alignment = HorizontalAlignment.Left;
        _backFromWithdrawal.Pressed += ClearWithdrawalPreview;
        _backFromWithdrawal.Hide();
        plans.AddChild(_backFromWithdrawal);
        _planFold = fold;
        _plansFlyout = BuildCommandFlyout("BattlePlans", plans);
        _commandPlate = plate;
        return plate;
    }

    /// <summary>Opens or folds the stratagem list under the 작전 button.</summary>
    private void SetPlansOpen(bool open, bool playSound = true)
    {
        if (_plansFlyout is null || _planFold is null || _plansFlyout.Visible == open)
        {
            return;
        }

        if (open)
            SetCameraAnglesOpen(false);
        _plansFlyout.Visible = open;
        if (!open)
            ClearWithdrawalPreview();
        _planFold.Text = Loc.T("작전") + (open ? "  ▾" : "  ▸");
        if (open)
        {
            PositionCommandFlyout(_plansFlyout, _planFold);
            UiFx.PopIn(_plansFlyout);
        }

        if (playSound)
            GameAudio.Play("tick_001", -12f, 40);
    }

    private PanelContainer BuildCommandFlyout(string name, Control contents)
    {
        var panel = new PanelContainer { Name = name, MouseFilter = Control.MouseFilterEnum.Stop, Visible = false };
        panel.AddThemeStyleboxOverride("panel", UiKit.Box("panel_glass", CommandPanelInset));
        panel.AddChild(BuildCommandScroll(contents));
        _help!.AddChild(panel);
        return panel;
    }

    private void PositionCommandFlyout(PanelContainer panel, Control trigger)
    {
        if (_commandPlate is null || _orderPlate is null)
            return;

        float right = _commandPlate.Position.X - CommandPanelGap;
        if (_overview is { Visible: true })
            right -= BattleOverview.Width + CommandPanelGap;
        float bottom = _orderReviewPlate is { Visible: true } review
            ? review.Position.Y : _orderPlate.Position.Y;
        ResizeCommandScroll(panel.GetChild<ScrollContainer>(0), bottom);
        Vector2 size = panel.GetCombinedMinimumSize();
        panel.Size = size;
        float top = Mathf.Clamp(trigger.GlobalPosition.Y - _help!.GlobalPosition.Y,
            CommandColumnTop, Mathf.Max(CommandColumnTop, bottom - size.Y - CommandPanelGap));
        panel.Position = new Vector2(Mathf.Max(4f, right - size.X), top);
    }

    private static ScrollContainer BuildCommandScroll(Control contents)
    {
        var scroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
            FollowFocus = true,
        };
        Widgets.StyleVerticalScroll(scroll);
        contents.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        scroll.AddChild(contents);
        return scroll;
    }

    private static void ResizeCommandScroll(ScrollContainer scroll, float bottom)
    {
        Vector2 contents = scroll.GetChild<Control>(0).GetCombinedMinimumSize();
        float room = Mathf.Max(17f, bottom - CommandColumnTop - 2f * CommandPanelInset - CommandPanelGap);
        float scrollbar = contents.Y > room ? Widgets.VerticalScrollbarWidth : 0f;
        var size = new Vector2(contents.X + scrollbar, Mathf.Min(contents.Y, room));
        if (scroll.CustomMinimumSize != size)
            scroll.CustomMinimumSize = size;
    }

    private static Button CommandButton(string id, string tip)
    {
        Button button = HotkeyButtons.ForId(id);
        button.TooltipText = $"{tip}  [{Hotkeys.Caption(id)}]";
        button.Alignment = HorizontalAlignment.Left;
        return button;
    }

    /// <summary>Keeps the command column against the right edge and lights the mode button while commanding.</summary>
    private void UpdateCommandColumn()
    {
        if (_commandPlate is null)
        {
            return;
        }

        if (_session is { } session && _battlePauseButton is { } pause && _battleSpeedButton is { } speed)
        {
            string pauseText = Loc.T(session.Paused ? "전투 재개" : "전술 일시정지");
            string speedText = Loc.F("속도 {0}", BattleTopHud.SpeedMark(session.Speed));
            if (pause.Text != pauseText)
            {
                pause.Text = pauseText;
            }
            if (speed.Text != speedText)
            {
                speed.Text = speedText;
            }

            pause.Disabled = speed.Disabled = !session.CanPause;
        }

        if (_jointAttack is { } joint && _earlyJointAttack is { } early && joint.IsVisibleInTree())
        {
            var progress = _queue.AssemblyProgress(World);
            string status = progress.Total > 0
                ? Loc.F("협공 신호, 집결 {0}/{1}", progress.Ready, progress.Total)
                : Loc.T("동시 협공");
            if (joint.Text != status)
            {
                joint.Text = status;
            }
            int ready = _session is { AcceptsInput: true } && !World.IsOver ? _queue.EarlyAttackCount(World) : 0;
            early.Visible = ready > 0;
            if (ready > 0)
            {
                string release = Loc.F("준비된 {0}개 부대부터 공격", ready);
                if (early.Text != release)
                    early.Text = release;
            }
        }
        if (_coveredWithdrawal is { } cover && _deepWithdrawal is { } deep && _recallSelectedGuards is { } recall
            && _withdrawalActiveStatus is { } withdrawalStatus && _extendWithdrawal is { } extend)
        {
            (int moving, int guards) = _queue.WithdrawalProgress;
            cover.Visible = !World.IsSiege;
            deep.Visible = cover.Visible && guards == 0;
            bool active = cover.IsVisibleInTree() && guards > 0;
            bool canOrder = _session is { Ready: true, AcceptsInput: true } && !World.IsOver;
            withdrawalStatus.Visible = active;
            if (!active)
            {
                _lastWithdrawalReviewTick = -1;
                _shortenWithdrawal?.Hide();
            }
            extend.Visible = active && canOrder && _queue.CanExtendWithdrawal(World);
            int selected = active && guards > 1 && canOrder
                ? OwnSelected().Count(squad => _queue.IsWithdrawalGuard(squad.Id)) : 0;
            recall.Visible = selected > 0 && selected < guards;
            if (recall.Visible)
            {
                string label = Loc.F("선택한 엄호 부대 {0}개 복귀", selected);
                if (recall.Text != label)
                    recall.Text = label;
            }
            if (cover.IsVisibleInTree())
            {
                int wavering = _queue.WaveringWithdrawalGuards(World);
                if (active)
                {
                    if (_lastWithdrawalReviewTick < 0 || World.Tick < _lastWithdrawalReviewTick || World.Tick - _lastWithdrawalReviewTick >= 5)
                    {
                        _activeWithdrawalReview = _queue.ReviewWithdrawal(World, EnemyCentre());
                        _lastWithdrawalReviewTick = World.Tick;
                    }

                    OrderQueue.WithdrawalReview review = _activeWithdrawalReview;
                    if (_shortenWithdrawal is { } shorten)
                    {
                        shorten.Visible = canOrder && review.Shorter.Count > 0;
                        if (shorten.Visible)
                            shorten.Text = Loc.F("뒤처진 {0}개 부대 후퇴선 당기기", review.Shorter.Count);
                    }

                    int seconds = WithdrawalSeconds(_queue.WithdrawalTicksLeft(World));
                    string progress = Loc.F("이동 중 {0}개 부대, 엄호 종료까지 {1}초", moving, seconds);
                    if (review.LastArrivalTicks > 0 && review.Blocked == 0)
                        progress += "\n" + Loc.F("가장 늦는 부대 도착까지 약 {0}초", WithdrawalSeconds(review.LastArrivalTicks));
                    if (review.Late > 0)
                        progress += "\n" + Loc.F("엄호 종료 전 도착이 어려운 부대 {0}개", review.Late);
                    if (review.Blocked > 0)
                        progress += "\n" + Loc.F("현재 후퇴 경로가 막힌 부대 {0}개", review.Blocked);
                    if (wavering > 0)
                        progress += "\n" + Loc.F("엄호대 {0}개 부대의 대열이 흔들린다", wavering);
                    if (withdrawalStatus.Text != progress)
                        withdrawalStatus.Text = progress;
                    withdrawalStatus.Modulate = wavering > 0 || review.Late > 0 || review.Blocked > 0 ? UiPalette.GoldHi : Colors.White;
                }
                string status = active ? Loc.T("엄호대 복귀") : Loc.T("가까운 선으로 엄호 후퇴");
                if (cover.Text != status)
                    cover.Text = status;
                cover.Modulate = wavering > 0 ? UiPalette.GoldHi : Colors.White;
                cover.TooltipText = wavering > 0
                    ? Loc.T("엄호대 일부의 대열이 흔들린다. 지금 후퇴 신호를 보낼 수 있다.")
                    : guards > 0 ? Loc.T("이동 중인 부대를 기다리지 않고 엄호대에 복귀 신호를 보낸다.")
                    : Loc.T("정면의 근접 부대가 엄호하는 동안 가까운 후방에 새 전열을 잡는다.");
            }
        }

        _overviewButton!.Visible = _commandMode;
        _overviewButton.Modulate = _overview is { Visible: true } ? UiPalette.GoldHi : Colors.White;
        UpdateOfficerRoster();
        UpdateFieldAdvisor();
        if (_armyDelegationButton is { } delegation)
        {
            delegation.Visible = _aide is not null;
            delegation.Modulate = _aide?.LeadsArmy == true ? UiPalette.GoldHi : Colors.White;
        }
        if (_battleModeButton is { } mode)
        {
            mode.Visible = !_commanderWasDown;
            mode.Modulate = _commandMode ? UiPalette.GoldHi : Colors.White;
        }

        ResizeCommandScroll(_commandScroll!, _orderPlate?.Position.Y ?? 357f);
        Vector2 size = _commandPlate.GetCombinedMinimumSize();
        _commandPlate.Size = size;
        _commandPlate.Position = new Vector2(640 - 3 - size.X, CommandColumnTop);
        PositionOrderReview();
        if (_plansFlyout is { Visible: true } plans)
            PositionCommandFlyout(plans, _planFold!);
        if (_cameraAngles is { Visible: true } angles)
            PositionCommandFlyout(angles, _cameraAngleButton!);
        _commandPlate.Modulate = new Color(1f, 1f, 1f, _commandMode ? 1f : 0.78f);
    }

    /// <summary>Controls for the way the player is fighting now.</summary>
    private string ModeHints() => _commandMode
        ? Loc.T("좌클릭 또는 드래그:부대 선택|우클릭:이동이나 공격|우클릭 드래그:진형 선 긋기|Shift:명령 예약")
        : ShortGeneralHints();

    private void BuildBattleControls()
    {
        Button open = _battleControlsToggle = HotkeyButtons.ForId("battle.help");
        open.Name = "BattleControlsToggle";
        _help!.AddChild(open);
        open.Size = open.GetCombinedMinimumSize();
        open.Position = new Vector2(6f, 356f - open.Size.Y);

        _battleControls = Widgets.Panel("panel_title", new Vector2(6f, 216f), new Vector2(240f, 115f));
        _battleControls.MouseFilter = Control.MouseFilterEnum.Stop;
        _battleControls.AddChild(Widgets.Text(Loc.T("조작법"), TextStyle.Heading, new Vector2(11f, 7f), color: UiPalette.GoldHi));
        _battleControls.AddChild(PanelChrome.CloseButton(235f, "Esc", () => _battleControls.Hide()));
        _battleControlRows = new VBoxContainer { Position = new Vector2(11f, 27f), MouseFilter = Control.MouseFilterEnum.Ignore };
        _battleControlRows.AddThemeConstantOverride("separation", 3);
        _battleControls.AddChild(_battleControlRows);
        _help.AddChild(_battleControls);
        _battleControls.Hide();
        RefreshHints();
    }

    private void ToggleBattleControls()
    {
        if (_battleControls is { } controls)
        {
            controls.Visible = !controls.Visible;
            if (controls.Visible)
            {
                UiFx.PopIn(controls);
            }
        }
    }

    private void RefreshHints()
    {
        if (_battleControlRows is not { } rows)
        {
            return;
        }
        foreach (Node row in rows.GetChildren())
        {
            rows.RemoveChild(row);
            row.QueueFree();
        }
        foreach (string hint in ModeHints().Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            rows.AddChild(Widgets.KeyHints(hint));
        }
        if (CanExtractFieldSquads)
            rows.AddChild(Widgets.KeyHints(Loc.F("{0}:선택 편대 이탈, 전군 이탈 시 패배", Hotkeys.Caption("battle.extract"))));
        if (!_commanderWasDown)
            rows.AddChild(Widgets.KeyHints(Loc.T("Ctrl+P:기술 범위 미리보기")));
        rows.AddChild(Widgets.KeyHints(Loc.T("휠:확대와 축소|Shift+휠 드래그:카메라 이동")));
        if (_commandMode)
        {
            rows.AddChild(Widgets.KeyHints(Loc.F("{0} 또는 방향키:카메라 이동|Shift:빠르게 이동", KeyBinds.MoveLabel())));
        }
        if (!_commanderWasDown || _groundLayer?.Relief is not null)
            rows.AddChild(Widgets.KeyHints(_commanderWasDown ? Loc.T("F8:전장 시점")
                : _groundLayer?.Relief is null ? Loc.T("Home:장수 보기") : Loc.T("Home:장수 보기|F8:전장 시점")));
        if (_commandMode)
        {
            rows.AddChild(Widgets.KeyHints(Loc.T("Ctrl+A:전군 선택|Ctrl+1~9:부대 지정")));
            rows.AddChild(Widgets.KeyHints(Loc.T("F7:예약 명령|Shift+F7:다음 경유지")));
        }
        if (_groundLayer?.Relief is not null)
        {
            rows.AddChild(Widgets.KeyHints(Loc.T("휠 드래그:회전과 기울기")));
            rows.AddChild(Widgets.KeyHints(Loc.T("[ ]:회전|Shift+[ ]:기울기")));
        }
        float height = Mathf.Max(115f, rows.GetCombinedMinimumSize().Y + 35f);
        _battleControls!.Size = new Vector2(240f, height);
        _battleControls.Position = new Vector2(6f, 331f - height);
    }

    private void ToggleCommandMode()
    {
        if (PlayerCommander() is { IsAlive: false })
            return;

        SetCommandMode(!_commandMode);
        _lastOrder = _commandMode ? Loc.T("지휘 모드") : Loc.T("장수를 직접 조작한다");
        GameAudio.PlayOneOf("drawKnife", 3, -10f, 150, 0.1f);
    }

    private void SetCommandMode(bool enabled)
    {
        _commandMode = enabled;
        ClearBattleInspection();
        EndBattleCameraDrag();
        _zoomAnchor = null;
        _leftDragFrom = null;
        _rightDragFrom = null;
        if (enabled)
            _commandCam = _camPos;

        RefreshHints();
    }

    private void ContinueCommandAfterFall()
    {
        bool down = PlayerCommander() is { IsAlive: false };
        if (down == _commanderWasDown)
            return;

        _commanderWasDown = down;
        if (down && _session is { AcceptsInput: true } && !World.IsOver && !_resultShown)
        {
            if (!_commandMode)
            {
                _commandModeAfterFall = true;
                SetCommandMode(true);
            }
            else
            {
                RefreshHints();
            }

            _tapButtons = GeneralButtons.None;
            _lastOrder = Loc.T("장수가 쓰러졌습니다. 부대 지휘를 이어갑니다");
            return;
        }

        RefreshHints();
    }

    private void TogglePause()
    {
        if (_session is not { CanPause: true } session)
        {
            _lastOrder = Loc.T("온라인 전투는 멈출 수 없다");
            return;
        }

        session.SetPaused(!session.Paused);
    }

    private void CycleSpeed()
    {
        if (_session is not { CanPause: true } session)
        {
            _lastOrder = Loc.T("온라인 전투는 속도를 바꿀 수 없다");
            return;
        }

        double next = session.Speed switch
        {
            >= 2.0 => 0.5,
            >= 1.0 => 2.0,
            _ => 1.0,
        };
        session.SetSpeed(next);
    }

    private void ToggleAide()
    {
        if (_aide is null)
        {
            return;
        }

        List<int> ids = OwnSelected().Select(s => s.Id).ToList();
        if (ids.Count == 0)
        {
            _lastOrder = Loc.T("부관에게 맡길 부대를 먼저 고른다");
            return;
        }

        bool given = _aide.Toggle(ids);
        foreach (int id in ids)
        {
            ClearAideOrder(id);
        }

        _lastOrder = given ? Loc.F("부관이 {0}개 부대를 맡는다", ids.Count) : Loc.F("{0}개 부대를 되찾았다", ids.Count);
        Squad first = World.Squads[ids[0]];
        _fx.Call(ToPixels(first.Anchor) + new Vector2(0, -28), given ? Loc.T("부관 지휘") : Loc.T("직접 지휘"), AideColor);
    }

    private void ToggleArmyDelegation()
    {
        if (_aide is not { } aide || _session is not { AcceptsInput: true } || World.IsOver)
        {
            return;
        }

        bool given = !aide.LeadsArmy;
        aide.SetArmyControl(given);
        if (given)
        {
            SetCommandMode(true);
            foreach (Squad squad in World.Squads)
            {
                if (squad.Side == LocalSide && squad.IsFighting)
                {
                    ClearAideOrder(squad.Id);
                }
            }
        }

        _lastOrder = given ? Loc.T("전군을 부관에게 맡겼다") : Loc.T("전군의 지휘를 되찾았다");
    }

    private void ClearAideOrder(int squadId)
    {
        _queue.Clear(squadId);
        _fieldScreenPostings.Remove(squadId);
        _siegeManeuvers.Remove(squadId);
        ForgetInterruptedAssault(squadId);
        ForgetReliefOrder(squadId);
    }

    /// <summary>The player gives these squads an order by hand: the lieutenant lets go and their queue is dropped.</summary>
    private void TakeOver(IEnumerable<int> squadIds)
    {
        foreach (int id in squadIds)
        {
            _aide?.TakeBack(id);
            ClearAideOrder(id);
        }
    }

    /// <summary>
    /// Runs once per tick before the tick is sampled: queued orders whose turn has come, the lieutenant's orders, and
    /// the general's input when the lieutenant leads him (command mode).
    /// </summary>
    private GeneralInputCommand? CommandTick()
    {
        if (_session is LocalBattleSession && World.Tick == 0 && !World.IsOver && CampaignHandoff.TakeDefensiveOpening())
        {
            _fx.Sync(World, LocalGeneralId, LocalSide);
            RunPlan("battle.plan.line", defensiveOpening: true);
        }
        AdvanceSiegeManeuvers();
        if (_siegeReserves.Count > 0)
        {
            AdvanceReliefOrders();
        }
        foreach (SimCommand command in _queue.Pump(World))
        {
            Submit(command);
        }

        if (_aide is null)
        {
            return null;
        }

        _aide.LeadsGeneral = _commandMode && LivingPlayerCommander() is not null;
        if (!_aide.HasSquadOrders && !_aide.LeadsGeneral)
        {
            return null;
        }

        (GeneralInputCommand? general, List<SimCommand> orders) = _aide.Think(World, LocalGeneralId);
        foreach (SimCommand order in orders)
        {
            Submit(order);
        }

        return general;
    }

    /// <summary>In command mode the mouse picks and orders squads.</summary>
    private bool HandleCommandMouse(InputEvent @event)
    {
        if (!_commandMode || _panningBattle || @event is not InputEventMouseButton button)
        {
            return false;
        }

        Vector2 at = PointerToCanvas(button.Position);
        if (PointerIsSky(button.Position) && StandardUnder(at) is null)
        {
            _leftDragFrom = null;
            _rightDragFrom = null;
            return button.ButtonIndex is MouseButton.Left or MouseButton.Right;
        }

        if (button.ButtonIndex == MouseButton.Left)
        {
            if (button.Pressed)
            {
                _leftDragFrom = at;
                if (button.DoubleClick && !button.AltPressed && SquadUnder(at, own: true) is { } twin)
                {
                    SelectAlike(twin);
                    _leftDragFrom = null;
                }
            }
            else if (_leftDragFrom is { } start)
            {
                _leftDragFrom = null;
                FinishSelection(start, at, button.CtrlPressed || button.ShiftPressed, button.AltPressed);
            }

            return true;
        }

        if (button.ButtonIndex == MouseButton.Right)
        {
            if (button.Pressed)
            {
                _rightDragFrom = at;
            }
            else if (_rightDragFrom is { } start)
            {
                _rightDragFrom = null;
                bool click = start.DistanceTo(at) < DragThreshold / _zoom * 2;
                FixVec2 goal = ToTiles(GroundUnder(at));
                if (click && button.AltPressed && TryPreviewEngineDockAt(goal))
                    return true;
                if (click && !button.AltPressed && !button.ShiftPressed && TryIssueClosedGateOrder(goal))
                    return true;

                FinishOrder(start, at, button.ShiftPressed);
            }

            return true;
        }

        return false;
    }

    private void FinishSelection(Vector2 from, Vector2 to, bool add, bool preferEngine)
    {
        bool click = from.DistanceTo(to) < DragThreshold / _zoom;
        Squad? own = click ? SquadUnder(to, own: true) : null;
        if (click && !preferEngine && !add && own is null && TrySelectSiegeAlert(to))
        {
            return;
        }

        if (click && (preferEngine || (!add && own is null)) && TrySelectEngineAt(to))
        {
            return;
        }

        if (!add)
        {
            _selectedSquads.Clear();
        }

        if (click)
        {
            if (own is { } squad)
            {
                if (add && _selectedSquads.Contains(squad.Id))
                {
                    _selectedSquads.Remove(squad.Id);
                }
                else
                {
                    _selectedSquads.Add(squad.Id);
                }
            }

            return;
        }

        Rect2 box = new Rect2(ToViewAxes(from), Vector2.Zero).Expand(ToViewAxes(to));
        foreach (Squad squad in World.Squads)
        {
            if (squad.Side == LocalSide && squad.IsFighting && box.HasPoint(ToViewAxes(SquadCentre(squad))))
            {
                _selectedSquads.Add(squad.Id);
            }
        }

        _lastOrder = SquadCountLabel(_selectedSquads.Count);
    }

    /// <summary>A double click picks every squad of the same kind (all the riders, all the archers).</summary>
    private void SelectAlike(Squad like)
    {
        PlanGroup group = GroupOf(like);
        if (!Input.IsKeyPressed(Key.Ctrl))
        {
            _selectedSquads.Clear();
        }

        foreach (Squad squad in World.Squads)
        {
            if (squad.Side == LocalSide && squad.IsFighting && GroupOf(squad) == group)
            {
                _selectedSquads.Add(squad.Id);
            }
        }

        _lastOrder = Loc.F("같은 병종 {0}개 부대", _selectedSquads.Count);
    }

    /// <summary>Right click or drag released: attack the enemy under it, move the group there, or form on the drawn line.</summary>
    private void FinishOrder(Vector2 from, Vector2 to, bool queue)
    {
        List<Squad> selected = OrderableSelection();
        if (selected.Count == 0)
        {
            return;
        }

        List<PlanSquad> squads = selected.Select(ToPlan).ToList();
        if (queue)
        {
            squads.RemoveAll(squad => _queue.HasTerminalAttack(squad.Id));
            if (squads.Count == 0)
            {
                _lastOrder = Loc.T("공격을 마지막으로 예약한 부대에는 명령을 더 붙일 수 없습니다.");
                return;
            }
        }

        int afterAttack = selected.Count - squads.Count;
        bool line = from.DistanceTo(to) >= DragThreshold / _zoom * 2;
        if (!line && SquadUnder(to, own: false) is { } enemy)
        {
            foreach (PlanSquad squad in squads)
            {
                Give(squad.Id, new[] { QueuedStep.AttackSquad(enemy.Id) }, queue);
            }

            _lastOrder = QueuedOrderReceipt(Loc.F("공격 → {0}개 부대", squads.Count), 0, afterAttack);
            GameAudio.PlayOneOf("drawKnife", 3, -8f, 150, 0.1f);
            _fx.Call(SquadCentre(enemy) + new Vector2(0, -26), Loc.T("공격!"), EnemyHover);
            return;
        }

        FixVec2 a = ToTiles(GroundUnder(from));
        FixVec2 b = ToTiles(GroundUnder(to));
        if (!IsMarchTargetOnField(b) || (line && !IsMarchTargetOnField(a)))
        {
            _lastOrder = Loc.T("전장 안의 지면을 선택하세요.");
            return;
        }

        IReadOnlyList<PlannedMove> moves;
        if (line)
        {
            moves = BattlePlanner.AlongLine(squads, a, b, EnemyCentre() ?? b + (b - a));
        }
        else
        {
            // A plain click: the group goes there in the shape it stands in, facing the way it marched.
            FixVec2 centre = BattlePlanner.Centre(squads);
            moves = BattlePlanner.KeepShape(squads, b, b + (b - centre));
        }

        var route = new List<FixVec2>();
        var blocked = new List<int>();
        int issued = 0;
        foreach (PlannedMove move in moves)
        {
            Squad squad = World.Squads[move.Id];
            FixVec2 origin = queue ? QueuedMarchOrigin(squad) : squad.Anchor;
            if (FindMoveRoute(squad, move.Target, World.GroundAt(move.Target), route, origin))
            {
                Give(move.Id, new[] { QueuedStep.MoveTo(route[^1]), QueuedStep.FaceTo(move.Facing) }, queue);
                issued++;
            }
            else
            {
                blocked.Add(move.Id);
            }
        }

        if (issued == 0)
        {
            ShowMoveReceipt(QueuedOrderReceipt(BlockedMarchReason(World.GroundAt(b)), 0, afterAttack), blocked);
            return;
        }

        string receipt = line
            ? Loc.F("진형 선 → {0}개 부대", issued)
            : queue ? Loc.F("경로 예약 → {0}개 부대", issued) : Loc.F("이동 → {0}개 부대", issued);
        ShowMoveReceipt(QueuedOrderReceipt(receipt, blocked.Count, afterAttack), blocked);
        GameAudio.PlayOneOf("drawKnife", 3, -8f, 150, 0.1f);
    }

    private FixVec2 QueuedMarchOrigin(Squad squad)
    {
        FixVec2 origin = _queue.Running(squad.Id) is { Kind: QueuedStepKind.Move } running ? running.Target : squad.Anchor;
        foreach (QueuedStep step in _queue.Waiting(squad.Id))
        {
            if (step.Kind == QueuedStepKind.Move)
            {
                origin = step.Target;
            }
        }

        return origin;
    }

    private static string QueuedOrderReceipt(string receipt, int noRoute, int afterAttack)
    {
        if (noRoute > 0)
        {
            receipt = Loc.F("{0}, 경로 없음 {1}개", receipt, noRoute);
        }
        if (afterAttack > 0)
        {
            receipt = Loc.F("{0}, 공격 예약으로 {1}개 제외", receipt, afterAttack);
        }

        return receipt;
    }

    /// <summary>Sets (or with Shift appends) a squad's steps, taking it back from the lieutenant.</summary>
    private void Give(int squadId, IEnumerable<QueuedStep> steps, bool append)
    {
        _aide?.TakeBack(squadId);
        _fieldScreenPostings.Remove(squadId);
        ForgetReliefOrder(squadId);
        ForgetInterruptedAssault(squadId);
        if (!append)
        {
            _siegeManeuvers.Remove(squadId);
        }
        if (append)
        {
            _queue.Append(squadId, steps);
        }
        else
        {
            _queue.Set(squadId, steps);
        }
    }

    /// <summary>One of the four one-key stratagems, for the chosen squads or the whole army when none is chosen.</summary>
    private void RunPlan(string id, bool defensiveOpening = false)
    {
        List<Squad> own = PlanCandidates(defensiveOpening);
        if (own.Count == 0)
            return;

        FixVec2? enemyAt = EnemyCentre();
        bool wagon = id == "battle.plan.regroup" && World.GuardCart && LocalSide == 0;
        if (enemyAt is null && !defensiveOpening && !wagon)
        {
            _lastOrder = Loc.T("적이 보이지 않는다");
            return;
        }

        List<PlanSquad> squads = own.Select(ToPlan).ToList();
        FixVec2 home = wagon ? BattleWorld.CartPosition : BattlePlanner.Centre(squads);
        // With no foes in sight, face the opposing deployment edge without disclosing any hidden squad.
        FixVec2 enemy = enemyAt ?? home + (LocalSide == 0 ? FixVec2.UnitX : -FixVec2.UnitX);
        IReadOnlyList<FlankMarch> wings = Array.Empty<FlankMarch>();
        if (id == "battle.plan.envelop")
        {
            Fix64 frontage = EnemyFrontage(enemy, home);
            wings = World.IsSiege
                ? BattlePlanner.Envelop(squads, home, enemy, frontage)
                    .Select(move => new FlankMarch(move.Id, new[] { move.Target }, move.Facing, Fix64.Zero)).ToArray()
                : BattlePlanner.PlanFieldEnvelopment(World, squads, home, enemy, frontage);
            if (wings.Count == 0 && squads.Any(squad => squad.Group == PlanGroup.Horse))
            {
                _lastOrder = Loc.T("기병이 돌아갈 길을 찾지 못했다");
                return;
            }
            var riders = wings.Select(wing => wing.Id).ToHashSet();
            squads.RemoveAll(squad => squad.Group == PlanGroup.Horse && !riders.Contains(squad.Id));
        }

        TakeOver(squads.Select(s => s.Id));
        string name;
        switch (id)
        {
            case "battle.plan.line":
            case "battle.plan.regroup":
            {
                bool back = id == "battle.plan.regroup";
                foreach (PlannedMove move in BattlePlanner.HoldLine(squads, home, enemy, Fix64.FromInt(back && !wagon ? -12 : 3)))
                {
                    if (GroupOf(World.Squads[move.Id]) == PlanGroup.Foot && World.Squads[move.Id].Formation != FormationKind.Line)
                    {
                        Submit(new SquadFormationCommand { Tick = 0, PlayerId = 0, Sequence = 0, SquadId = move.Id, Formation = FormationKind.Line });
                    }

                    _queue.Set(move.Id, new[] { QueuedStep.MoveTo(move.Target), QueuedStep.FaceTo(move.Facing) });
                }

                name = wagon ? (Loc.IsEnglish ? "Form up at the wagon!" : "수레 곁에 모여라!")
                    : back ? Loc.T("물러나 재정비!") : Loc.T("방어선을 쳐라!");
                break;
            }

            case "battle.plan.envelop":
            {
                foreach (FlankMarch wing in wings)
                {
                    int target = NearestEnemy(wing.Target)?.Id ?? -1;
                    _queue.Set(wing.Id, wing.Waypoints.Select(QueuedStep.MoveTo).Append(QueuedStep.AttackSquad(target)));
                }

                foreach (PlanSquad squad in squads.Where(s => s.Group != PlanGroup.Horse))
                {
                    _queue.Set(squad.Id, new[] { QueuedStep.AttackSquad(-1) });
                }

                name = wings.Count == 0 ? Loc.T("기병이 없다: 정면 공격!") : Loc.T("양익 포위!");
                break;
            }

            default:
            {
                foreach (PlanSquad squad in squads)
                {
                    _queue.Set(squad.Id, new[] { QueuedStep.AttackSquad(-1) });
                }

                name = Loc.T("전군 돌격!");
                break;
            }
        }

        _lastOrder = Loc.F("{0} → {1}개 부대", name, squads.Count);
        _fx.Call(ToPixels(home) + new Vector2(0, -30), name, PlanColor, 2.2f);
        GameAudio.PlayOneOf("drawKnife", 3, -4f, 150, 0.1f);
    }

    private void PrepareJointAttack()
    {
        if (World.IsSiege)
        {
            _lastOrder = Loc.T("동시 협공은 야전에서만 가능하다");
            return;
        }
        if (EnemyCentre() is not { } enemy)
        {
            _lastOrder = Loc.T("적이 보이지 않는다");
            return;
        }

        List<Squad> own = PlanCandidates();
        if (own.Count == 0)
            return;

        List<PlanSquad> squads = own.Select(ToPlan).ToList();
        FixVec2 home = BattlePlanner.Centre(squads);
        if (squads.Count < 2 || !squads.Any(squad => squad.Group == PlanGroup.Horse))
        {
            _lastOrder = Loc.T("동시 협공에는 기병을 포함해 두 부대 이상 필요하다");
            return;
        }

        var wings = BattlePlanner.PlanFieldEnvelopment(World, squads, home, enemy, EnemyFrontage(enemy, home))
            .Where(wing => wing.Seconds <= Fix64.FromInt(MaxCoordinatedAttackWaitSeconds - FlankAssemblyGraceSeconds))
            .ToDictionary(wing => wing.Id);
        squads.RemoveAll(squad => squad.Group == PlanGroup.Horse && !wings.ContainsKey(squad.Id));
        if (wings.Count == 0 || squads.Count < 2)
        {
            _lastOrder = Loc.T("제때 우회할 기병이 부족해 협공할 수 없다");
            return;
        }

        TakeOver(squads.Select(s => s.Id));
        var targets = new Dictionary<int, int>(squads.Count);
        foreach (PlanSquad squad in squads)
        {
            if (wings.TryGetValue(squad.Id, out FlankMarch wing))
            {
                _queue.Set(squad.Id, wing.Waypoints.Select(QueuedStep.MoveTo).Append(QueuedStep.FaceTo(wing.Facing)));
                targets[squad.Id] = NearestEnemy(wing.Target)?.Id ?? -1;
            }
            else
            {
                _queue.Set(squad.Id, new[] { QueuedStep.StandFast() });
                targets[squad.Id] = -1;
            }
        }

        int travel = Fix64.Ceiling(wings.Values.Max(wing => wing.Seconds)).FloorToInt();
        int wait = Math.Max(CoordinatedAttackWaitSeconds, travel + FlankAssemblyGraceSeconds);
        _queue.CoordinateAttacks(targets, World.Tick + SimClock.BattleTicks(wait));
        _lastOrder = Loc.F("{0}개 부대 협공 준비, 우회 약 {1}초", squads.Count, travel);
        _fx.Call(ToPixels(home) + new Vector2(0, -30), Loc.T("동시 협공"), PlanColor, 2.2f);
        GameAudio.PlayOneOf("drawKnife", 3, -4f, 150, 0.1f);
    }

    private void ClearWithdrawalPreview()
    {
        _withdrawalPreview = null;
        _withdrawalForecast?.Hide();
        _withdrawalGuardPicker?.Hide();
        _confirmWithdrawal?.Hide();
        _backFromWithdrawal?.Hide();
        _generalPlans?.Show();
    }

    private void PreviewCoveredWithdrawal(WithdrawalDepth depth, int? soloGuard = null)
    {
        ClearWithdrawalPreview();
        if (_session is not { Ready: true, AcceptsInput: true } || World.IsSiege || World.IsOver)
            return;
        if (EnemyCentre() is not { } enemy)
        {
            ShowWithdrawalForecast(Loc.T("적이 보이지 않는다"));
            return;
        }

        List<Squad> squads = PlanCandidates();
        Squad[] eligible = squads.Where(squad => squad.State == SquadState.Steady && GroupOf(squad) == PlanGroup.Foot).ToArray();
        if (squads.Count < 2 || eligible.Length == 0)
        {
            ShowWithdrawalForecast(Loc.T("엄호 후퇴에는 대열을 지킬 근접 부대와 먼저 물러날 부대가 필요하다"));
            return;
        }

        _withdrawalDepth = depth;
        UpdateWithdrawalGuardPicker(eligible, soloGuard);
        if (soloGuard is int id && !eligible.Any(squad => squad.Id == id))
        {
            ShowWithdrawalForecast(Loc.T("고른 부대가 엄호할 수 없다. 다른 부대를 고르자."));
            return;
        }

        _withdrawalPreview = BattlePlanner.PlanCoveredWithdrawal(World, squads.Select(ToPlan).ToArray(), enemy, depth, soloGuard);
        if (_withdrawalPreview is not { } plan)
        {
            ShowWithdrawalForecast(depth == WithdrawalDepth.Deep ? Loc.T("먼 후방까지 갈 길이 없다. 가까운 선을 시도해 보자.")
                : Loc.T("모든 부대가 물러날 길을 찾지 못했다."));
            return;
        }

        string target = Loc.T(depth == WithdrawalDepth.Deep ? "먼 후방" : "가까운 방어선");
        int posts = BattlePlanner.ShelteredWithdrawalPosts(World, plan, enemy);
        string shelter = posts > 0 ? Loc.F("화살을 피할 엄폐 지점 {0}/{1}", posts, plan.Guards.Count + plan.FirstWave.Count)
            : Loc.T("도착 지점에 화살을 피할 엄폐물이 없다");
        string wait = Loc.F("엄호대는 선발대가 도착할 때까지 최대 {0}초 대기", WithdrawalHoldSeconds(plan.TravelSeconds));
        string forecast = $"{target}\n{WithdrawalSummary(plan, plan.TravelSeconds)}\n{shelter}\n{wait}\n"
            + Loc.T("금색은 엄호대, 청록색은 먼저 이동할 부대");
        if (soloGuard.HasValue)
        {
            FixVec2 guardPost = World.Squads[plan.Guards[0].Id].Anchor;
            FixVec2 facing = (enemy - guardPost).Normalized();
            if (plan.FirstWave.Any(move => FixVec2.Dot(World.Squads[move.Id].Anchor - guardPost, facing) > Fix64.One))
                forecast += "\n" + Loc.T("일부 부대는 엄호선보다 앞에 있어 물러나기 시작할 때 노출된다.");
        }
        ShowWithdrawalForecast(forecast);
        _confirmWithdrawal!.Show();
    }

    private void UpdateWithdrawalGuardPicker(IReadOnlyList<Squad> eligible, int? soloGuard)
    {
        if (_withdrawalGuardPicker is not { } picker || eligible.Count < 2 && soloGuard is null)
            return;

        picker.Clear();
        picker.AddItem(Loc.T("엄호대 자동 배치"), 0);
        int selected = soloGuard is null ? 0 : -1;
        foreach (Squad squad in eligible.OrderBy(squad => squad.Id))
        {
            picker.AddItem(Loc.F("{0}번 {1} 단독 엄호", ReliefSquadNumber(squad.Id), Loc.Of(World.UnitTypeOf(squad).Names)), squad.Id + 1);
            if (squad.Id == soloGuard)
                selected = picker.ItemCount - 1;
        }
        picker.Select(selected);
        picker.Show();
    }

    private void ShowWithdrawalForecast(string text)
    {
        if (_withdrawalForecast is not { } forecast)
            return;

        _generalPlans?.Hide();
        forecast.Text = text;
        forecast.Show();
        _backFromWithdrawal?.Show();
    }

    private void RecallSelectedGuards()
    {
        if (_session is not { Ready: true, AcceptsInput: true } || World.IsOver)
            return;

        int count = _queue.CallInSelectedGuards(World, OwnSelected().Select(squad => squad.Id));
        if (count == 0)
            return;

        _lastOrder = Loc.F("엄호대 {0}개 부대에 먼저 후퇴하라고 지시했다", count);
        SetPlansOpen(false);
    }

    private void ShortenActiveWithdrawal()
    {
        if (_session is not { Ready: true, AcceptsInput: true } || World.IsOver)
            return;

        int[] affected = _activeWithdrawalReview.Shorter.Select(move => move.Id).ToArray();
        _lastOrder = EnemyCentre() is { } enemy && _queue.ShortenWithdrawal(World, enemy, affected)
            ? Loc.F("뒤처진 {0}개 부대를 가까운 후퇴선으로 보낸다.", affected.Length)
            : Loc.T("전열이 바뀌었다. 남은 후퇴 경로를 다시 확인하자.");
        _lastWithdrawalReviewTick = -1;
    }

    private void ConfirmCoveredWithdrawal()
    {
        if (_withdrawalPreview is not { } plan || _session is not { Ready: true, AcceptsInput: true } || World.IsOver)
            return;

        int[] ids = plan.Guards.Concat(plan.FirstWave).Select(move => move.Id).ToArray();
        if (!ids.ToHashSet().SetEquals(PlanCandidates().Select(squad => squad.Id))
            || EnemyCentre() is not { } enemy || BattlePlanner.RecheckCoveredWithdrawal(World, plan, enemy) is not int seconds)
        {
            ClearWithdrawalPreview();
            ShowWithdrawalForecast(Loc.T("전열이나 지형 상태가 바뀌었다. 후퇴선을 다시 고르자."));
            return;
        }

        TakeOver(ids);
        int hold = WithdrawalHoldSeconds(seconds);
        _queue.CoverWithdrawal(plan.Guards, plan.FirstWave, World.Tick + SimClock.BattleTicks(hold));
        _lastWithdrawalReviewTick = -1;
        _lastOrder = WithdrawalSummary(plan, seconds);
        FixVec2 rally = plan.FirstWave.Select(move => move.Target).Aggregate(FixVec2.Zero, (sum, point) => sum + point) / plan.FirstWave.Count;
        _fx.Call(ToPixels(rally) + new Vector2(0, -30), Loc.T("엄호 후퇴"), PlanColor, 2.2f);
        GameAudio.PlayOneOf("drawKnife", 3, -4f, 150, 0.1f);
        SetPlansOpen(false);
    }

    private static int WithdrawalSeconds(int ticks) => (ticks + SimClock.BattleTicksPerSecond - 1) / SimClock.BattleTicksPerSecond;

    private static int WithdrawalHoldSeconds(int travelSeconds) => Math.Clamp(travelSeconds + 4, 6, WithdrawalWaitSeconds);

    private static string WithdrawalSummary(WithdrawalPlan plan, int seconds) =>
        Loc.F("엄호 {0}개 부대, 후퇴 {1}개 부대, 이동 약 {2}초", plan.Guards.Count, plan.FirstWave.Count, seconds);

    /// <summary>Zoom easing and, in command mode, the free camera: WASD pans it, Home brings it back to the general.</summary>
    private void UpdateCommandCamera(double delta)
    {
        AdvanceBattleView((float)delta);
        AdvanceBattleZoom((float)delta);
        UpdateCommandColumn();
        UpdateOddsCard();

        if (_commandMode && _commandCam == Vector2.Zero && _fx.Bound)
        {
            if (_lookAt is { } look)
            {
                _commandCam = look;
            }
            else
            {
                LookAtGeneral();
            }
        }

        if (!_commandMode)
        {
            return;
        }

        _commandCam = ClampToField(_commandCam);
        if (_panningBattle || Input.IsKeyPressed(Key.Ctrl) || Input.IsKeyPressed(Key.Meta))
        {
            return;
        }

        var pan = Vector2.Zero;
        if (KeyBinds.Held(GeneralKey.Up) || Input.IsKeyPressed(Key.Up))
        {
            pan.Y -= 1;
        }

        if (KeyBinds.Held(GeneralKey.Down) || Input.IsKeyPressed(Key.Down))
        {
            pan.Y += 1;
        }

        if (KeyBinds.Held(GeneralKey.Left) || Input.IsKeyPressed(Key.Left))
        {
            pan.X -= 1;
        }

        if (KeyBinds.Held(GeneralKey.Right) || Input.IsKeyPressed(Key.Right))
        {
            pan.X += 1;
        }

        if (pan != Vector2.Zero)
        {
            ClearBattleInspection();
            float speed = Input.IsKeyPressed(Key.Shift) ? 700f : 420f;
            Vector2 motion = pan.Normalized().Rotated(_viewYawRadians) * (float)(speed * delta) / _zoom;
            _commandCam = ClampToField(_commandCam + (_groundLayer?.Relief?.ExpandBattleDepth(motion) ?? motion));
        }
    }

    /// <summary>The estimate card by the cursor while the chosen squads hover over an enemy.</summary>
    private BattleOddsCard? _oddsCard;

    /// <summary>Screenshot tooling (--odds): aim the estimate at the nearest enemy without a mouse.</summary>
    private bool _shotOdds;

    private void UpdateOddsCard()
    {
        if (_oddsCard is null)
        {
            return;
        }

        Vector2 cursor = GetViewport().GetMousePosition();
        if (!_commandMode || _panningBattle || Input.IsKeyPressed(Key.Alt) || _leftDragFrom is not null || _rightDragFrom is not null
            || (!_shotOdds && (!GetViewportRect().HasPoint(cursor)
                || PointerIsSky(cursor) && StandardUnder(PointerToCanvas(cursor)) is null)))
        {
            _oddsCard.Show(null, Vector2.Zero);
            return;
        }

        List<Squad> own = OwnSelected().ToList();
        Squad? foe = own.Count == 0 ? null : SquadUnder(GetGlobalMousePosition(), own: false);
        if (_shotOdds && foe is null && own.Count > 0)
        {
            Vector2 from = SquadCentre(own[0]);
            foe = World.Squads.Where(s => s.Side != LocalSide && s.IsFighting).OrderBy(s => SquadCentre(s).DistanceSquaredTo(from)).FirstOrDefault();
            cursor = foe is null ? cursor : GetViewport().GetCanvasTransform() * SquadCentre(foe);
        }

        _oddsCard.Show(foe is null ? null : BattleOddsEstimator.Estimate(World, own, foe), cursor);
    }

    /// <summary>Puts the camera back on the general (Home).</summary>
    private void LookAtGeneral()
    {
        _commandCam = GeneralViewPoint(_session!.TickFraction);
    }

    /// <summary>The last viewport mouse position, including motion handled by the HUD.</summary>
    private Vector2? _marchPointerInViewport;

    public override void _Input(InputEvent input)
    {
        if (input is InputEventMouse mouse)
        {
            _marchPointerInViewport = mouse.Position;
        }

        // Keep the drag's motion, release and wheel above HUD input.
        if (_panningBattle && (input is InputEventMouseMotion or InputEventMouseButton) && HandleBattleCamera(input))
        {
            GetViewport().SetInputAsHandled();
        }
    }

    private void ConfirmMoveTarget(Vector2 pointer, bool requestDetour = false)
    {
        if (PointerIsSky(pointer))
        {
            _lastOrder = Loc.T("전장 안의 지면을 선택하세요.");
            return;
        }

        FixVec2 goal = ToTiles(PointerToGround(pointer));
        if (!IsMarchTargetOnField(goal))
        {
            _lastOrder = Loc.T("전장 안의 지면을 선택하세요.");
            return;
        }

        List<Squad> selected = OrderableSelection();
        if (selected.Count == 0)
        {
            return;
        }

        if (requestDetour && selected.Count == 1)
        {
            ConfirmMarchDetour(selected[0], goal);
            return;
        }

        if (TryIssueClosedGateOrder(goal))
            return;

        Ground ground = World.GroundAt(goal);
        var route = new List<FixVec2>();
        var reachable = new List<int>();
        var blocked = new List<int>();
        foreach (Squad squad in selected)
        {
            if (FindMoveRoute(squad, goal, ground, route))
                reachable.Add(squad.Id);
            else
                blocked.Add(squad.Id);
        }
        if (reachable.Count == 0)
        {
            ShowMoveReceipt(BlockedMarchReason(ground), blocked);
            return;
        }

        _moveTargetSquads.Clear();
        IssueSquadOrders(SquadOrderKind.MoveTo, goal, reachable);
        ShowMoveReceipt(blocked.Count == 0 ? Loc.F("{0} → {1}개 부대", OrderName(SquadOrderKind.MoveTo), reachable.Count)
            : Loc.F("{0}개 부대 이동, {1}개는 경로 없음", reachable.Count, blocked.Count), blocked);
    }

    private void ConfirmMarchDetour(Squad squad, FixVec2 goal)
    {
        if (_marchPreview is not { Complete: true, Sources: [var source], Detour: { } detour } preview
            || preview.World != World || source.Squad != squad || !InSameTile(preview.Goal, goal)
            || !World.CanFollowMarchDetour(squad, squad.Anchor, detour))
        {
            ShowMoveReceipt(Loc.T("이 지점에서 이용할 우회로가 없습니다."), []);
            return;
        }

        _moveTargetSquads.Clear();
        TakeOver([squad.Id]);
        _queue.Set(squad.Id, [QueuedStep.MoveTo(detour.Entry), QueuedStep.MoveTo(detour.Exit), QueuedStep.MoveTo(detour.Destination)]);
        GameAudio.PlayOneOf("drawKnife", 3, -8f, 150, 0.1f);
        ShowMoveReceipt(Loc.T("우회 이동을 명령했다."), []);
    }

    private bool IsMarchTargetOnField(FixVec2 goal) =>
        (uint)goal.X.FloorToInt() < World.FieldSize && (uint)goal.Y.FloorToInt() < World.FieldSize;

    private bool FindMoveRoute(Squad squad, FixVec2 goal, Ground ground, List<FixVec2> route, FixVec2? from = null)
    {
        FixVec2 origin = from ?? squad.Anchor;
        World.PreviewMarchRoute(squad, origin, goal, route);
        if (ground == Ground.Cliff && route.Count > 0 && route[^1] == origin)
            route.Clear();
        return route.Count > 0;
    }

    private static string BlockedMarchReason(Ground ground) => ground switch
    {
        Ground.Gate => Loc.T("성문이 닫혀 통과할 수 없다"),
        Ground.Cliff => Loc.T("절벽은 통과할 수 없다"),
        _ => Loc.T("이 지점까지 이동 경로 없음"),
    };

    private bool IsClosedGateTarget(FixVec2 goal) =>
        World.GateStands && IsMarchTargetOnField(goal) && World.GroundAt(goal) == Ground.Gate;

    private bool TryIssueClosedGateOrder(FixVec2 goal)
    {
        if (!IsClosedGateTarget(goal))
            return false;

        Squad[] selected = OwnSelected().ToArray();
        if (selected.Length == 0)
            _lastOrder = Loc.T("부대를 먼저 고른다 (좌클릭 또는 드래그)");
        else if (LocalSide != 0)
            _lastOrder = BlockedMarchReason(Ground.Gate);
        else
        {
            int issued = IssueSiegeAssault(selected, SiegeSector.Gate);
            if (issued > 0)
            {
                _siegeSector = SiegeSector.Gate;
                _moveTargetSquads.Clear();
                _lastOrder = Loc.F("성문 돌파에 {0}개 부대 투입", issued);
                GameAudio.PlayOneOf("drawKnife", 3, -8f, 150, 0.1f);
            }
        }
        return true;
    }

    private void DrawClosedGateTarget(Vector2 point, float unit, bool direct)
    {
        if (LocalSide != 0)
            DrawBlockedMarchTarget(point, BlockedMarchReason(Ground.Gate), unit);
        else if (!OwnSelected().Any(CanStormSelectedGate))
            DrawBlockedMarchTarget(point, Loc.T("성문 돌파에 투입할 부대가 없다"), unit);
        else
        {
            DrawMarchEndpoint(point, UiPalette.GoldHi, unit);
            DrawMarchTag(point, direct ? Loc.T("우클릭으로 성문 돌파") : Loc.T("클릭해 성문 돌파 명령"), UiPalette.GoldHi, unit, 10f);
        }
    }

    private void DrawBlockedMarchTarget(Vector2 point, string label, float unit)
    {
        DrawCircle(point, 7f * unit, RouteOutline, filled: false, width: 3f * unit);
        DrawCircle(point, 7f * unit, EnemyHover, filled: false, width: 1.2f * unit);
        Vector2 first = new Vector2(2.4f, 2.4f).Rotated(_viewYawRadians) * unit;
        Vector2 second = new(-first.Y, first.X);
        DrawLine(point - first, point + first, EnemyHover, 1.4f * unit, antialiased: true);
        DrawLine(point - second, point + second, EnemyHover, 1.4f * unit, antialiased: true);
        DrawMarchTag(point, label, UiPalette.Cream, unit, 10f);
    }

    private void DrawCommandOverlay()
    {
        // One screen pixel of the 640x360 canvas, in world units: overlays keep their weight at any zoom.
        float px = 1f / _zoom;
        float thin = 1.5f * px;
        Rect2 overlayView = BattleRenderBounds().Grow(96f * px);
        bool compactOrders = CompactBattleRoutes;
        int routeStride = compactOrders ? (_selectedRouteCount + CompactRouteLimit - 1) / CompactRouteLimit : 1;
        int routeIndex = 0;
        int focusedRoute = VisiblePendingMove?.Squad ?? -1;
        DrawTerrainContour(px);
        DrawWithdrawalPreview(overlayView, px);
        DrawFieldScreen(px);
        foreach (Squad squad in World.Squads)
        {
            if (squad.Side != LocalSide || !squad.IsFighting)
            {
                continue;
            }

            Vector2 anchor = PresentedBattleFoot(ToPixels(squad.Anchor));
            bool selected = _commandMode && _selectedSquads.Contains(squad.Id);
            bool executingMove = selected && squad.Order == SquadOrderKind.MoveTo;
            bool queued = selected && _queue.Has(squad.Id);
            // Sample only selected squads which have something to draw. Inspection always shows the clicked route.
            bool drawRoute = (executingMove || queued) && (routeIndex++ % routeStride == 0 || squad.Id == focusedRoute);
            if (_queue.IsWithdrawalGuard(squad.Id))
            {
                Vector2 marker = anchor + new Vector2(0, -22f * px);
                DrawCircle(marker, 5f * px, RouteOutline);
                DrawCircle(marker, 4.5f * px, PlanColor, filled: false, width: 1.3f * px);
                DrawLine(marker - new Vector2(2f * px, 0), marker + new Vector2(2f * px, 0), PlanColor, thin);
            }
            if (selected && _visibleSquadForOverlay[squad.Id])
            {
                Rect2 bounds = SquadBoundsInView(squad);
                DrawBrackets(bounds, compactOrders && !drawRoute ? new Color(SelectionColor, 0.43f) : SelectionColor, px);
                if (_selectedSquads.Count == 1 && squad.Formation != FormationKind.Square)
                {
                    DrawCurrentFront(squad, bounds, px);
                }
            }

            if (_aide?.Leads(squad.Id) == true && TryStandardPosition(squad, out Vector2 standard) && overlayView.HasPoint(standard))
            {
                // A jade diamond over the bearer: the lieutenant has this squad.
                Vector2 top = standard + new Vector2(3, -27);
                float r = 3f * Mathf.Max(1f, px);
                DrawColoredPolygon(new[] { top + new Vector2(0, -r), top + new Vector2(r, 0), top + new Vector2(0, r), top + new Vector2(-r, 0) }, AideColor);
            }

            if (!drawRoute)
                continue;

            if (executingMove)
                DrawExecutedMove(squad, anchor, px, overlayView);

            if (!queued)
            {
                continue;
            }

            Vector2 previous = anchor;
            Color routeColor = PlanColor;
            QueuedStep? last = null;
            IEnumerable<QueuedStep> steps = _queue.Waiting(squad.Id);
            if (_queue.Running(squad.Id) is { } running)
            {
                if (executingMove && running.Kind == QueuedStepKind.Move && running.Target == squad.TargetPosition)
                {
                    previous = PresentedBattleFoot(ToPixels(running.Target));
                }
                else
                {
                    steps = new[] { running }.Concat(steps);
                }
            }
            foreach (QueuedStep step in steps)
            {
                if (step.Kind == QueuedStepKind.Move)
                {
                    Vector2 next = PresentedBattleFoot(ToPixels(step.Target));
                    if (OrderLegInView(previous, next, overlayView))
                    {
                        DrawDashedLine(previous, next, RouteOutline, 3.5f * px, 5);
                        DrawDashedLine(previous, next, routeColor, thin, 5);
                    }
                    if (overlayView.HasPoint(next))
                    {
                        DrawCircle(next, 1.5f * px, routeColor);
                    }
                    previous = next;
                }
                else if (step.Kind == QueuedStepKind.Attack)
                {
                    DrawQueuedAttack(step, previous, overlayView, px);
                }

                last = step;
                if (step.Kind == QueuedStepKind.Attack)
                    break;
            }

            if (last is { Kind: QueuedStepKind.Face } face && overlayView.HasPoint(previous))
            {
                if (compactOrders && squad.Id != focusedRoute)
                {
                    DrawCircle(previous, 2.5f * px, routeColor);
                }
                else
                {
                    DrawGhost(previous, face.Facing, BattlePlanner.FrontageOf(squad.Formation, squad.Alive), routeColor, px);
                }
            }
            else if (last is { Kind: QueuedStepKind.Move } && overlayView.HasPoint(previous))
            {
                DrawCircle(previous, 5f * px, RouteOutline, false, 3f * px);
                DrawCircle(previous, 5f * px, routeColor, false, thin);
            }

            if (last is not { Kind: QueuedStepKind.Attack } && _queue.CoordinatedAttack(squad.Id) is { } coordinated)
                DrawQueuedAttack(coordinated, previous, overlayView, px);
            if (_selectedSquads.Count == 1 || squad.Id == focusedRoute)
                DrawOrderSequence(squad, anchor, overlayView, px, routeColor);
        }

        if (!_commandMode)
        {
            return;
        }

        Vector2 cursor = _marchPointerInViewport ?? GetViewport().GetMousePosition();
        Vector2 mouse = PointerToCanvas(cursor);
        DrawTerrainInspectorPointer(px);
        if (!_panningBattle && _leftDragFrom is null && _rightDragFrom is null
            && GetViewportRect().HasPoint(cursor) && (!PointerIsSky(cursor) || StandardUnder(mouse) != null))
        {
            if (ShouldDrawDirectGateHint(cursor, out Vector2 gateAt))
                DrawClosedGateTarget(gateAt, px, direct: true);
            else if (DrawnSquadUnder(mouse) is { } hover)
            {
                Color ring = hover.Side == LocalSide ? SelectionColor : EnemyHover;
                DrawBrackets(SquadBoundsInView(hover), new Color(ring, 0.7f), px);
            }
        }

        if (_leftDragFrom is { } boxFrom && boxFrom.DistanceTo(mouse) >= DragThreshold / _zoom)
        {
            Rect2 box = new Rect2(ToViewAxes(boxFrom), Vector2.Zero).Expand(ToViewAxes(mouse));
            DrawSetTransform(Vector2.Zero, _viewYawRadians, Vector2.One);
            DrawRect(box, new Color(SelectionColor, 0.12f));
            DrawRect(box, new Color(SelectionColor, 0.8f), false, thin);
            DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
        }

        if (_rightDragFrom is { } lineFrom && lineFrom.DistanceTo(mouse) >= DragThreshold / _zoom * 2)
        {
            List<PlanSquad> squads = OwnSelected().Select(ToPlan).ToList();
            FixVec2 a = ToTiles(GroundUnder(lineFrom));
            FixVec2 b = ToTiles(GroundUnder(mouse));
            DrawLine(lineFrom, mouse, new Color(PlanColor, 0.6f), thin);
            bool compactPreview = !_showDetailedRoutes && squads.Count > CompactRouteLimit;
            int previewStride = compactPreview ? (squads.Count + CompactRouteLimit - 1) / CompactRouteLimit : 1;
            int previewIndex = 0;
            foreach (PlannedMove move in BattlePlanner.AlongLine(squads, a, b, EnemyCentre() ?? b + (b - a)))
            {
                Squad squad = World.Squads[move.Id];
                Vector2 spot = PresentedBattleFoot(ToPixels(move.Target));
                Vector2 anchor = PresentedBattleFoot(ToPixels(squad.Anchor));
                if (previewIndex++ % previewStride != 0)
                    continue;
                if (OrderLegInView(anchor, spot, overlayView))
                {
                    DrawDashedLine(anchor, spot, new Color(PlanColor, 0.35f), thin, 4);
                }
                if (overlayView.HasPoint(spot))
                {
                    if (compactPreview)
                    {
                        DrawCircle(spot, 2.5f * px, PlanColor);
                    }
                    else
                    {
                        DrawGhost(spot, move.Facing, BattlePlanner.FrontageOf(squad.Formation, squad.Alive), PlanColor, px);
                    }
                }
            }
        }
    }

    private void DrawWithdrawalPreview(Rect2 view, float px)
    {
        if (_plansFlyout is not { Visible: true } || _withdrawalPreview is not { } plan)
            return;

        DrawWave(plan.Guards, UiPalette.GoldHi, guards: true);
        DrawWave(plan.FirstWave, UiPalette.Jade, guards: false);

        void DrawWave(IReadOnlyList<PlannedMove> moves, Color color, bool guards)
        {
            int stride = Math.Max(1, (moves.Count + 9) / 10);
            for (int i = 0; i < moves.Count; i++)
            {
                PlannedMove move = moves[i];
                Squad squad = World.Squads[move.Id];
                Vector2 at = PresentedBattleFoot(ToPixels(squad.Anchor));
                if (guards && view.HasPoint(at))
                {
                    Vector2 mark = at + new Vector2(0, -22f * px);
                    DrawCircle(mark, 5f * px, RouteOutline);
                    DrawCircle(mark, 4f * px, color, filled: false, width: 1.3f * px);
                }

                if (i % stride == 0)
                {
                    foreach (FixVec2 point in plan.Routes[move.Id])
                    {
                        Vector2 next = PresentedBattleFoot(ToPixels(point));
                        if (OrderLegInView(at, next, view))
                        {
                            DrawDashedLine(at, next, RouteOutline, 3.5f * px, 6);
                            DrawDashedLine(at, next, color, 1.4f * px, 6);
                        }
                        at = next;
                    }
                }

                Vector2 target = PresentedBattleFoot(ToPixels(move.Target));
                if (view.HasPoint(target))
                    DrawGhost(target, move.Facing, BattlePlanner.FrontageOf(squad.Formation, squad.Alive), color, px);
            }
        }
    }

    private bool ShouldDrawDirectGateHint(Vector2 pointer, out Vector2 at)
    {
        at = default;
        if (!World.GateStands || MoveTargeting || _selectedSquads.Count == 0
            || _session is not { AcceptsInput: true } || World.IsOver
            || Input.IsKeyPressed(Key.Shift) || Input.IsKeyPressed(Key.Alt)
            || GetViewport().GuiGetHoveredControl() is not null)
            return false;

        Vector2 ground = PointerToGround(pointer);
        if (!IsClosedGateTarget(ToTiles(ground)) || !OwnSelected().Any())
            return false;

        at = PresentedBattleFoot(ground);
        return true;
    }

    private static bool OrderLegInView(Vector2 from, Vector2 to, Rect2 view) =>
        Mathf.Max(from.X, to.X) >= view.Position.X && Mathf.Min(from.X, to.X) <= view.End.X
        && Mathf.Max(from.Y, to.Y) >= view.Position.Y && Mathf.Min(from.Y, to.Y) <= view.End.Y;

    private void DrawExecutedMove(Squad squad, Vector2 from, float pixel, Rect2 overlayView)
    {
        Color color = new(UiPalette.Jade, 0.83f);
        Vector2 goal = PresentedBattleFoot(ToPixels(squad.TargetPosition));
        Vector2 previous = from;
        if (squad.PathGoal == squad.TargetPosition)
        {
            for (int i = squad.PathIndex; i < squad.Path.Count; i++)
                DrawLeg(PresentedBattleFoot(ToPixels(squad.Path[i])));
        }
        DrawLeg(goal);
        if (overlayView.HasPoint(goal))
        {
            DrawCircle(goal, 4f * pixel, RouteOutline, filled: false, width: 3f * pixel);
            DrawCircle(goal, 4f * pixel, color, filled: false, width: 1.4f * pixel);
        }

        void DrawLeg(Vector2 to)
        {
            if (OrderLegInView(previous, to, overlayView) && previous.DistanceSquaredTo(to) > 0.25f)
            {
                DrawLine(previous, to, RouteOutline, 3.5f * pixel);
                DrawLine(previous, to, color, 1.5f * pixel);
            }
            previous = to;
        }
    }

    /// <summary>A squad's planned place: a bar as wide as its front and a tick the way it will face.</summary>
    private void DrawGhost(Vector2 centre, Fix64 facing, Fix64 frontage, Color color, float px)
    {
        float angle = (float)facing.ToDouble();
        var ahead = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        var across = new Vector2(-ahead.Y, ahead.X);
        float half = (float)frontage.ToDouble() * PixelsPerTile / 2f;
        float depth = 2.5f * PixelsPerTile;

        // The block the squad will fill (front rank bright, the ranks behind it faint) and an arrow the way it faces.
        Vector2[] block = { centre - across * half, centre + across * half, centre + across * half - ahead * depth, centre - across * half - ahead * depth };
        DrawColoredPolygon(block, new Color(color, 0.16f));
        DrawLine(block[0], block[1], color, 2.5f * px);
        DrawLine(block[2], block[3], new Color(color, 0.4f), px);
        float tip = Mathf.Max(10f, 8f * px);
        DrawLine(centre, centre + ahead * tip, color, 1.5f * px);
        DrawArrowHead(centre, centre + ahead * (tip + 3f * px), color, px);
    }

    private void DrawArrowHead(Vector2 from, Vector2 to, Color color, float px)
    {
        Vector2 direction = (to - from).Normalized();
        if (direction == Vector2.Zero)
        {
            return;
        }

        Vector2 side = new(-direction.Y, direction.X);
        float length = 4f * Mathf.Max(1f, px);
        float width = 2.5f * Mathf.Max(1f, px);
        DrawSetTransform(to, 0f, Vector2.One);
        DrawColoredPolygon(new[] { Vector2.Zero, -direction * length + side * width, -direction * length - side * width }, color);
        DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }

    private void DrawCurrentFront(Squad squad, Rect2 bounds, float px)
    {
        Vector2 ahead = ToViewAxes(new Vector2((float)squad.FacingCos.ToDouble(), (float)squad.FacingSin.ToDouble()));
        Vector2 half = bounds.Size / 2f;
        float edge = Mathf.Min(half.X / Mathf.Max(Mathf.Abs(ahead.X), 0.0001f), half.Y / Mathf.Max(Mathf.Abs(ahead.Y), 0.0001f));
        Vector2 front = bounds.GetCenter() + ahead * (edge + 4f * px);
        Vector2 bar = new Vector2(-ahead.Y, ahead.X) * (5f * px);
        Vector2 inset = ahead * (3f * px);

        // A short double bar sits on the current selection. Route arrows keep their own endpoints and colours.
        DrawSetTransform(Vector2.Zero, _viewYawRadians, Vector2.One);
        DrawLine(front - bar, front + bar, RouteOutline, 4f * px);
        DrawLine(front - bar, front + bar, CurrentFrontColor, 2f * px);
        DrawLine(front - inset - bar * 0.65f, front - inset + bar * 0.65f, CurrentFrontColor, px);
        DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }

    /// <summary>Corner brackets round a box: the mark of a chosen (or hovered) squad that reads at any zoom.</summary>
    private void DrawBrackets(Rect2 box, Color color, float px)
    {
        float arm = Mathf.Min(6f * px, Mathf.Min(box.Size.X, box.Size.Y) / 2f);
        float w = 1.5f * px;
        Vector2 a = box.Position;
        Vector2 b = box.End;
        DrawSetTransform(Vector2.Zero, _viewYawRadians, Vector2.One);
        foreach ((Vector2 corner, Vector2 dx, Vector2 dy) in new[]
        {
            (a, Vector2.Right, Vector2.Down),
            (new Vector2(b.X, a.Y), Vector2.Left, Vector2.Down),
            (new Vector2(a.X, b.Y), Vector2.Right, Vector2.Up),
            (b, Vector2.Left, Vector2.Up),
        })
        {
            DrawLine(corner, corner + dx * arm, color, w);
            DrawLine(corner, corner + dy * arm, color, w);
        }
        DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }

    /// <summary>The box round a squad's living soldiers as drawn, padded a little.</summary>
    private Rect2 SquadBoundsInView(Squad squad)
    {
        ReadOnlySpan<Soldier> soldiers = World.Soldiers;
        float alpha = _session!.TickFraction;
        Rect2? box = null;
        var view = new Transform2D(-_viewYawRadians, Vector2.Zero);
        for (int i = squad.FirstSoldier; i < squad.FirstSoldier + squad.SoldierCount && i < soldiers.Length; i++)
        {
            if (soldiers[i].State != SoldierState.Fighting)
            {
                continue;
            }

            Vector2 p = view * PresentedBattleFoot(_fx.SoldierAt(i, alpha));
            box = box is { } b ? b.Expand(p) : new Rect2(p, Vector2.Zero);
        }

        Rect2 found = box ?? new Rect2(view * PresentedBattleFoot(ToPixels(squad.Anchor)), Vector2.Zero);
        return found.Grow(6f).GrowSide(Side.Top, 10f);
    }

    /// <summary>Pick a visible standard first, then the nearest living soldier within reach.</summary>
    private Squad? SquadUnder(Vector2 at, bool own)
    {
        if (StandardUnder(at) is { } marked)
            return (marked.Side == LocalSide) == own ? marked : null;

        float best = 9f * 9f / Mathf.Max(_zoom * _zoom, 0.36f);
        Vector2 feetAt = at + new Vector2(0, 4).Rotated(_viewYawRadians);
        int found = -1;
        ReadOnlySpan<Soldier> soldiers = World.Soldiers;
        float alpha = _session!.TickFraction;
        foreach (Squad squad in World.Squads)
        {
            if ((squad.Side == LocalSide) != own || !squad.IsFighting || Unseen(squad))
            {
                continue;
            }

            for (int i = squad.FirstSoldier; i < squad.FirstSoldier + squad.SoldierCount; i++)
            {
                if (soldiers[i].State != SoldierState.Fighting)
                {
                    continue;
                }

                float d = PresentedBattleFoot(_fx.SoldierAt(i, alpha)).DistanceSquaredTo(feetAt);
                if (d < best)
                {
                    best = d;
                    found = squad.Id;
                }
            }
        }

        return found >= 0 ? World.Squads[found] : null;
    }

    // Hover only needs the soldiers already submitted for this frame. Clicks still use the authoritative pick.
    private Squad? DrawnSquadUnder(Vector2 at)
    {
        if (StandardUnder(at) is { } marked) return marked;

        float reachSquared = 9f * 9f / Mathf.Max(_zoom * _zoom, 0.36f);
        float best = reachSquared;
        Vector2 feetAt = at + new Vector2(0, 4).Rotated(_viewYawRadians);
        int found = -1;
        bool ownFound = false;
        ReadOnlySpan<Soldier> soldiers = World.Soldiers;
        float alpha = _session!.TickFraction;
        foreach (var (_, kind, id) in _drawOrder)
        {
            if (kind != 0 || soldiers[id].State != SoldierState.Fighting)
            {
                continue;
            }

            ref readonly Soldier soldier = ref soldiers[id];
            bool own = soldier.Side == LocalSide;
            if ((ownFound && !own) || !World.Squads[soldier.SquadId].IsFighting)
            {
                continue;
            }

            float d = PresentedBattleFoot(_fx.SoldierAt(id, alpha)).DistanceSquaredTo(feetAt);
            float limit = own && !ownFound ? reachSquared : best;
            if (d < limit || (found >= 0 && own == ownFound && d == limit && id < found))
            {
                best = d;
                found = id;
                ownFound = own;
            }
        }
        return found >= 0 ? World.Squads[soldiers[found].SquadId] : null;
    }

    /// <summary>The middle of a squad's living soldiers as drawn (its anchor when none stands).</summary>
    private Vector2 SquadCentre(Squad squad)
    {
        var sum = Vector2.Zero;
        int count = 0;
        ReadOnlySpan<Soldier> soldiers = World.Soldiers;
        float alpha = _session!.TickFraction;
        for (int i = squad.FirstSoldier; i < squad.FirstSoldier + squad.SoldierCount && i < soldiers.Length; i++)
        {
            if (soldiers[i].State == SoldierState.Fighting)
            {
                sum += PresentedBattleFoot(_fx.SoldierAt(i, alpha));
                count++;
            }
        }

        return count > 0 ? sum / count : PresentedBattleFoot(ToPixels(squad.Anchor));
    }

    private IEnumerable<Squad> SelectedFriendlySquads() =>
        _selectedSquads.OrderBy(id => id)
            .Where(id => id >= 0 && id < World.Squads.Count)
            .Select(id => World.Squads[id])
            .Where(squad => squad.Side == LocalSide);

    private IEnumerable<Squad> OwnSelected() => SelectedFriendlySquads().Where(squad => squad.IsFighting);

    private List<Squad> OrderableSelection()
    {
        List<Squad> squads = OwnSelected().ToList();
        if (squads.Count == 0)
            _lastOrder = _selectedSquads.Count > 0 ? Loc.T("지휘할 수 있는 부대가 없습니다.") : Loc.T("선택한 부대 없음");
        return squads;
    }

    private List<Squad> PlanCandidates(bool wholeArmy = false) => wholeArmy || _selectedSquads.Count == 0
        ? World.Squads.Where(squad => squad.Side == LocalSide && squad.IsFighting).ToList() : OrderableSelection();

    private PlanSquad ToPlan(Squad squad) =>
        new(squad.Id, squad.Anchor, BattlePlanner.FrontageOf(squad.Formation, Math.Max(1, squad.Alive)), GroupOf(squad));

    private PlanGroup GroupOf(Squad squad)
    {
        UnitType unit = World.UnitTypeOf(squad);
        if ((unit.Traits & UnitTraits.Mounted) != 0)
        {
            return PlanGroup.Horse;
        }

        return unit.Stats.IsRanged ? PlanGroup.Ranged : PlanGroup.Foot;
    }

    /// <summary>The middle of the enemy squads the player can see, or null when none stands.</summary>
    private FixVec2? EnemyCentre()
    {
        FixVec2 sum = FixVec2.Zero;
        int count = 0;
        foreach (Squad squad in World.Squads)
        {
            if (squad.Side != LocalSide && squad.IsFighting && !Unseen(squad))
            {
                sum += squad.Anchor;
                count++;
            }
        }

        return count > 0 ? sum / count : null;
    }

    /// <summary>How wide the enemy army stands across the line from <paramref name="home"/> to it, in tiles.</summary>
    private Fix64 EnemyFrontage(FixVec2 enemy, FixVec2 home)
    {
        FixVec2 toward = enemy - home;
        FixVec2 ahead = toward.IsZero ? FixVec2.UnitX : toward.Normalized();
        var across = new FixVec2(-ahead.Y, ahead.X);
        Fix64 widest = Fix64.FromInt(6);
        foreach (Squad squad in World.Squads)
        {
            if (squad.Side != LocalSide && squad.IsFighting && !Unseen(squad))
            {
                Fix64 reach = Fix64.Abs(FixVec2.Dot(squad.Anchor - enemy, across)) * 2 + BattlePlanner.FrontageOf(squad.Formation, squad.Alive);
                widest = Fix64.Max(widest, reach);
            }
        }

        return widest;
    }

    private Squad? NearestEnemy(FixVec2 at)
    {
        Squad? best = null;
        Fix64 bestDistance = Fix64.MaxValue;
        foreach (Squad squad in World.Squads)
        {
            if (squad.Side == LocalSide || !squad.IsFighting || Unseen(squad))
            {
                continue;
            }

            Fix64 d = FixVec2.DistanceSquared(squad.Anchor, at);
            if (d < bestDistance)
            {
                bestDistance = d;
                best = squad;
            }
        }

        return best;
    }

    private Vector2 BattleViewHalfExtent()
    {
        Vector2 half = GetViewportRect().Size / (2f * _zoom);
        return new Vector2(Mathf.Abs(Mathf.Cos(_viewYawRadians)), Mathf.Abs(Mathf.Sin(_viewYawRadians))) * half.X
            + new Vector2(Mathf.Abs(Mathf.Sin(_viewYawRadians)), Mathf.Abs(Mathf.Cos(_viewYawRadians))) * half.Y;
    }

    private Vector2 ClampToField(Vector2 centre)
    {
        var extent = Vector2.One * (World.FieldSize * PixelsPerTile);
        Vector2 halfView = BattleViewHalfExtent().Min(extent * 0.5f);
        return centre.Clamp(halfView, extent - halfView);
    }
}
