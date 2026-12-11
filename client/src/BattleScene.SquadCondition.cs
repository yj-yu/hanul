using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Battle;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;

namespace Hanul.Client;

public partial class BattleScene
{
    private HBoxContainer? _squadCondition;
    private Label? _squadConditionText;
    private Label? _ownRegroupText;
    private Button? _locateRouted;
    private Button? _rallyRouted;
    private Button? _selectRouted;
    private int _routedFocus = -1;
    private const int RegroupPlacementTicks = 10 * SimClock.BattleTicksPerSecond;
    private Button? _redeployRegrouped;
    private readonly List<int> _regroupedForPlacement = new();
    private readonly List<RegroupObservation> _regroupObservations = new();
    private BattleWorld? _regroupWorld;
    private int _regroupLastTick = -1;

    private readonly record struct RegroupObservation(int Rallies, int RedeployUntil);
    private readonly record struct RoutingReview(Squad? First, Squad? Nearest, int Routed, int Eligible, int InReach, Fix64 Distance,
        int Recovering, int FirstRecovery, int LastRecovery);

    private Control BuildSquadCondition()
    {
        _squadCondition = new HBoxContainer
        {
            Name = "SquadCondition",
            Alignment = BoxContainer.AlignmentMode.End,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false,
        };
        _squadCondition.AddThemeConstantOverride("separation", 5);
        _squadConditionText = Widgets.Text(string.Empty, TextStyle.Overlay, Vector2.Zero, color: UiPalette.GoldHi);
        _squadConditionText.Name = "SquadConditionSummary";
        _squadConditionText.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        _squadCondition.AddChild(_squadConditionText);

        _selectRouted = HotkeyButtons.Make(Loc.T("패주 부대만 선택"));
        _selectRouted.Name = "SelectRoutedSquads";
        _selectRouted.Pressed += SelectRoutedSquads;
        _squadCondition.AddChild(_selectRouted);

        _locateRouted = HotkeyButtons.Make(Loc.T("패주 부대 보기"));
        _locateRouted.Name = "LocateRoutedSquad";
        _locateRouted.Pressed += FocusRoutedSquad;
        _squadCondition.AddChild(_locateRouted);

        _rallyRouted = HotkeyButtons.Make(Loc.T("집결"));
        _rallyRouted.Name = "RallyRoutedSquad";
        _rallyRouted.Pressed += RallyRoutedSquads;
        _squadCondition.AddChild(_rallyRouted);

        var details = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        details.AddChild(_squadCondition);
        _ownRegroupText = Widgets.Text(string.Empty, TextStyle.Overlay, Vector2.Zero, color: UiPalette.CreamLo);
        _ownRegroupText.Name = "OwnRegroupForecast";
        _ownRegroupText.HorizontalAlignment = HorizontalAlignment.Right;
        _ownRegroupText.Hide();
        details.AddChild(_ownRegroupText);
        return details;
    }

    private Control BuildRegroupedAction()
    {
        Button button = HotkeyButtons.Make(string.Empty);
        button.Name = "RedeployRegroupedSquads";
        button.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
        button.TooltipText = Loc.T("집결한 부대를 선택합니다. 전장에서 다시 설 자리를 고르세요.");
        button.Pressed += RedeployRegroupedSquads;
        button.Hide();
        _redeployRegrouped = button;
        return button;
    }

    private void FindRegroupedForPlacement()
    {
        _regroupedForPlacement.Clear();
        if (_session is not { Ready: true, AcceptsInput: true })
            return;

        BattleWorld world = World;
        if (world != _regroupWorld || world.Tick < _regroupLastTick)
        {
            _regroupWorld = world;
            _regroupLastTick = -1;
            _regroupObservations.Clear();
        }

        bool advanced = world.Tick != _regroupLastTick;
        _regroupLastTick = world.Tick;
        for (int i = 0; i < world.Squads.Count; i++)
        {
            Squad squad = world.Squads[i];
            if (i >= _regroupObservations.Count)
                _regroupObservations.Add(new RegroupObservation(squad.Rallies, -1));

            RegroupObservation previous = _regroupObservations[i];
            if (advanced && squad.Rallies > previous.Rallies)
            {
                previous = new RegroupObservation(squad.Rallies, world.Tick + RegroupPlacementTicks);
                _regroupObservations[i] = previous;
            }
            if (!MoveTargeting && !_resultShown && !world.IsOver && previous.RedeployUntil >= world.Tick
                && squad.Side == LocalSide && squad.IsFighting && squad.Order == SquadOrderKind.Hold && !_queue.Has(squad.Id))
                _regroupedForPlacement.Add(squad.Id);
        }
    }

    private void UpdateRegroupedAction()
    {
        if (_redeployRegrouped is not { } button)
            return;

        FindRegroupedForPlacement();
        button.Visible = _regroupedForPlacement.Count > 0;
        if (button.Visible)
            button.Text = Loc.F("재집결한 {0}개 부대 재배치", _regroupedForPlacement.Count);
    }

    private void RedeployRegroupedSquads()
    {
        FindRegroupedForPlacement();
        if (_regroupedForPlacement.Count == 0)
            return;

        _selectedSquads.Clear();
        _selectedSquads.UnionWith(_regroupedForPlacement);
        ToggleMoveTarget();
    }

    private RoutingReview ReviewRouting(General? commander)
    {
        Squad? first = null;
        Squad? nearest = null;
        Fix64 closest = Fix64.Zero;
        int routed = 0, eligible = 0, inReach = 0;
        int recovering = 0, firstRecovery = int.MaxValue, lastRecovery = 0;
        foreach (Squad squad in SelectedFriendlySquads())
        {
            if (!BattleHud.IsRoutingOnField(squad))
                continue;

            first ??= squad;
            routed++;
            if (!BattleWorld.CanRally(squad))
                continue;

            eligible++;
            if (World.EstimateOwnRegroupTicks(squad) is int ticks)
            {
                recovering++;
                firstRecovery = Math.Min(firstRecovery, ticks);
                lastRecovery = Math.Max(lastRecovery, ticks);
            }
            if (commander is null)
                continue;

            FixVec2 anchor = World.RallyShoutAnchor(squad);
            Fix64 distance = FixVec2.DistanceSquared(commander.Position, anchor);
            if (nearest is null || distance < closest)
            {
                closest = distance;
                nearest = squad;
            }
            if (BattleWorld.RallyShoutReaches(commander, anchor))
                inReach++;
        }
        return new RoutingReview(first, nearest, routed, eligible, inReach, closest, recovering, firstRecovery, lastRecovery);
    }

    private void UpdateSquadCondition()
    {
        if (_squadCondition is null || _squadConditionText is null || _locateRouted is null
            || _rallyRouted is null || _selectRouted is null || _ownRegroupText is null)
            return;

        _routedFocus = -1;
        _ownRegroupText.Hide();
        if (_session is not { Ready: true, AcceptsInput: true } || World.IsOver || _selectedSquads.Count == 0)
        {
            _squadCondition.Hide();
            return;
        }

        General? commander = LivingPlayerCommander();
        RoutingReview review = ReviewRouting(commander);
        if (review.First is not { } first)
        {
            if (SelectedSquadWarning() is { } warning)
            {
                _squadConditionText.Text = warning;
                _selectRouted.Hide();
                _locateRouted.Hide();
                _rallyRouted.Hide();
                _squadCondition.Show();
            }
            else
            {
                _squadCondition.Hide();
            }
            return;
        }

        _routedFocus = (review.Nearest ?? first).Id;
        string heading = review.Routed == 1 ? Loc.T("패주") : Loc.F("패주 중인 부대 {0}개", review.Routed);
        string reason;
        if (review.Eligible == 0)
        {
            reason = review.Routed > 1 ? Loc.T("재집결할 수 있는 부대 없음")
                : first.Rallies >= Squad.MaxRallies ? Loc.T("이미 재집결한 부대") : Loc.T("남은 병력이 부족합니다.");
        }
        else if (commander is null)
        {
            reason = Loc.T("집결을 외칠 장수가 없습니다.");
        }
        else if (review.InReach == 0)
        {
            int distance = Math.Max(1, (int)Math.Ceiling((Fix64.Sqrt(review.Distance) - BattleWorld.RallyShoutRadius).ToDouble()));
            reason = Loc.F("집결 범위까지 {0}칸", distance);
        }
        else
        {
            GeneralAbilityStatus rally = commander.RallyStatus;
            reason = rally.Blocker switch
            {
                GeneralAbilityBlocker.Cooldown => Loc.F("재사용까지 {0}초", (rally.CooldownTicks + SimClock.BattleTicksPerSecond - 1) / SimClock.BattleTicksPerSecond),
                GeneralAbilityBlocker.Stamina => Loc.T("기력 부족"),
                _ => Loc.F("집결 범위 안 {0}개 부대", review.InReach),
            };
        }

        _squadConditionText.Text = $"{heading}, {reason}";
        _selectRouted.Visible = _selectedSquads.Count > review.Routed;
        _locateRouted.Show();
        bool canCast = CanRallyNow(commander, review);
        _rallyRouted.Visible = review.Eligible > 0 && commander is not null;
        _rallyRouted.Text = canCast ? Loc.T("집결") : Loc.T("집결 범위 보기");
        _squadCondition.Show();
        if (review.Eligible > 0)
        {
            _ownRegroupText.Text = OwnRegroupText(review);
            _ownRegroupText.Show();
        }
    }

    private static string OwnRegroupText(RoutingReview review)
    {
        int pursued = review.Eligible - review.Recovering;
        if (review.Recovering == 0)
            return pursued == 1 ? Loc.T("추격을 벗어나야 스스로 재집결") : Loc.F("추격 때문에 {0}개 부대의 재집결이 멈춤", pursued);

        int first = (review.FirstRecovery + SimClock.BattleTicksPerSecond - 1) / SimClock.BattleTicksPerSecond;
        int last = (review.LastRecovery + SimClock.BattleTicksPerSecond - 1) / SimClock.BattleTicksPerSecond;
        if (review.Routed == 1)
            return Loc.F("추격이 없으면 약 {0}초 뒤 스스로 재집결", first);

        string time = first == last ? Loc.F("약 {0}초", first) : Loc.F("약 {0}~{1}초", first, last);
        return pursued == 0 ? Loc.F("추격이 없으면 {1} 뒤 {0}개 부대 재집결", review.Recovering, time)
            : Loc.F("재집결 예상 {0}개, {1} / 추격 중 {2}개", review.Recovering, time, pursued);
    }

    private string? SelectedSquadWarning()
    {
        int destroyed = 0;
        int escaped = 0;
        Squad? first = null;
        foreach (Squad squad in SelectedFriendlySquads())
        {
            first ??= squad;
            if (squad.State != SquadState.Destroyed)
                return _selectedSquads.Count == 1 ? BattleHud.SquadAlert(squad) : null;

            destroyed++;
            escaped += squad.Fled;
        }

        return destroyed switch
        {
            0 => null,
            1 => BattleHud.SquadAlert(first!),
            _ when escaped == 0 => Loc.F("전멸한 부대 {0}개", destroyed),
            _ => Loc.F("전투에서 빠진 부대 {0}개, 생존 {1}명", destroyed, escaped),
        };
    }

    private void SelectRoutedSquads()
    {
        if (_session is not { Ready: true, AcceptsInput: true } || World.IsOver)
            return;

        int[] routed = SelectedFriendlySquads().Where(BattleHud.IsRoutingOnField).Select(squad => squad.Id).ToArray();
        if (routed.Length == 0)
            return;

        _selectedSquads.Clear();
        _selectedSquads.UnionWith(routed);
        _swallowLeft = true;
        UpdateSquadCondition();
    }

    private bool CanRallyNow(General? commander, RoutingReview review) =>
        commander?.RallyStatus.Ready == true && review.InReach > 0 && _session is { Paused: false };

    private void RallyRoutedSquads()
    {
        if (PreviewCaster() is not { } commander)
            return;

        RoutingReview review = ReviewRouting(commander);
        if (CanRallyNow(commander, review))
            TapSkill(0);
        else if (review.Eligible > 0)
            PinAbilityPreview(0);
    }

    private void FocusRoutedSquad()
    {
        if (_session is not { Ready: true, AcceptsInput: true } || (uint)_routedFocus >= (uint)World.Squads.Count
            || World.Squads[_routedFocus] is not { State: SquadState.Routing } squad || !_selectedSquads.Contains(squad.Id))
        {
            return;
        }

        InspectBattlePoint(ToPixels(World.RallyShoutAnchor(squad)));
    }

    private void DrawSelectedRoutingSquad(Rect2 view)
    {
        if ((uint)_routedFocus >= (uint)World.Squads.Count || World.Squads[_routedFocus] is not { State: SquadState.Routing } squad)
            return;

        Vector2 at = PresentedBattleFoot(ToPixels(World.RallyShoutAnchor(squad)));
        if (view.HasPoint(at))
        {
            DrawCircle(at, 6f / _zoom, UiPalette.Ink, filled: false, width: 3f / _zoom);
            DrawCircle(at, 6f / _zoom, UiPalette.GoldHi, filled: false, width: 1.2f / _zoom);
            DrawMarchTag(at, Loc.T("패주"), UiPalette.GoldHi, 1f / _zoom, -20f);
        }
    }
}
