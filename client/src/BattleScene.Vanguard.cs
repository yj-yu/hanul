using Godot;
using Hanul.Client.KeyMap;
using Hanul.Client.Ui;
using Hanul.Sim.Battle;
using Hanul.Sim.Numerics;

namespace Hanul.Client;

public partial class BattleScene
{
    private CanvasLayer? _vanguardLayer;
    private Label? _vanguardStatus;
    private Button? _guardButton, _vanguardButton;
    private (float Pitch, float Yaw, float Zoom, bool Command) _savedView;
    private int _escortId = -1;
    private FixVec2 _escortOffset;
    private int _guardReadoutTick = -1;
    private bool InVanguard => _vanguardLayer is { Visible: true };

    private void ToggleVanguard()
    {
        if (InVanguard)
        {
            LeaveVanguard();
            if (_savedView.Command) SetCommandMode(true);
            return;
        }
        if (_session is not { AcceptsInput: true } || World.IsOver || LivingPlayerCommander() is null)
            return;

        _savedView = (_viewPitchTarget, _viewYawTarget, _zoomTarget, _commandMode);
        if (MoveTargeting) CancelMoveTarget(string.Empty);
        CancelBattleGroupPick();
        CloseOrderReview();
        SetCameraAnglesOpen(false);
        SetPlansOpen(false, playSound: false);
        _overview?.Hide();
        _battleControls?.Hide();
        if (_pinnedAbilitySlot >= 0) PinAbilityPreview(-1);
        SetCommandMode(false);
        _lookAt = null;
        if (_groundLayer?.Relief is not null)
            AdjustView(0f, LowBattlePitch - _viewPitchTarget);
        _zoomTarget = 1.65f;
        if (_vanguardLayer is null)
        {
            _vanguardLayer = new CanvasLayer { Name = "Vanguard", Layer = 2 };
            AddChild(_vanguardLayer);
            var strip = Widgets.Panel("panel_title", new Vector2(7, 312), new Vector2(626, 42), 0.9f);
            _vanguardLayer.AddChild(strip);
            _vanguardStatus = Widgets.Text("", TextStyle.Small, new Vector2(8, 5), new Vector2(174, 32),
                UiPalette.Cream, HorizontalAlignment.Center);
            _vanguardStatus.VerticalAlignment = VerticalAlignment.Center;
            strip.AddChild(_vanguardStatus);
            _guardButton = HotkeyButtons.ForId("battle.guard");
            _guardButton.Name = "CloseGuard";
            _guardButton.Position = new Vector2(186, 5);
            _guardButton.Size = new Vector2(205, 32);
            strip.AddChild(_guardButton);
            _meetButton = HotkeyButtons.ForId("battle.meet_guard");
            _meetButton.Name = "MeetGuard";
            _meetButton.Position = new Vector2(395, 5);
            _meetButton.Size = new Vector2(128, 32);
            _meetButton.Disabled = true;
            strip.AddChild(_meetButton);
            var exit = HotkeyButtons.ForId("battle.vanguard");
            exit.Text = Loc.T("시점 복귀");
            exit.TooltipText = exit.Text;
            exit.Position = new Vector2(527, 5);
            exit.Size = new Vector2(93, 32);
            strip.AddChild(exit);
        }
        _guardReadoutTick = -1;
        _hudLayer!.Visible = false;
        _vanguardLayer.Visible = true;
    }

    private void LeaveVanguard()
    {
        if (!InVanguard) return;
        CancelMeeting();
        _vanguardLayer!.Visible = false;
        _hudLayer!.Visible = true;
        EndBattleCameraDrag();
        _lookAt = null;
        AdjustView(_savedView.Yaw - _viewYawTarget, _savedView.Pitch - _viewPitchTarget);
        _zoomTarget = _savedView.Zoom;
    }

    // Reuse Follow and Hold. A reserve with an assignment must never silently abandon it.
    private bool GuardAvailable(Squad squad) => squad.Side == LocalSide && squad.IsFighting && squad.Alive > 0
        && !_queue.Has(squad.Id) && !_queue.IsWithdrawalGuard(squad.Id)
        && !_fieldScreenPostings.ContainsKey(squad.Id) && !_siegeManeuvers.ContainsKey(squad.Id)
        && !_siegeReserves.ContainsKey(squad.Id) && _aide?.Leads(squad.Id) != true;

    private Squad? GuardCandidate(General leader, out bool escorting)
    {
        escorting = false;
        if ((uint)_escortId < (uint)World.Squads.Count)
        {
            Squad current = World.Squads[_escortId];
            if (FollowingCommander(current) && GuardAvailable(current))
            {
                escorting = true;
                return current;
            }
        }
        Squad? nearest = null;
        Fix64 distance = default;
        foreach (Squad squad in World.Squads)
        {
            if (squad.Order is not (SquadOrderKind.Hold or SquadOrderKind.MoveTo or SquadOrderKind.Attack)
                || !GuardAvailable(squad) || World.UnitTypeOf(squad).Stats.IsRanged) continue;
            Fix64 next = (squad.Anchor - leader.Position).LengthSquared;
            if (nearest is null || next < distance)
            {
                nearest = squad;
                distance = next;
            }
        }
        return nearest;
    }

    private bool FollowingCommander(Squad squad) => squad.Id == _escortId && squad.IsFighting
        && squad.Order == SquadOrderKind.Follow && squad.TargetSquadId == LocalGeneralId
        && squad.TargetPosition == _escortOffset;

    // A gold knot links the escort's banner to the personal standard. Its two tails take the same wind as the flag.
    private void DrawGuardKnot(General leader, Vector2 top, float beat, bool left)
    {
        GuardRendezvous sight = SightGuard(World.Squads[_escortId], leader);
        if (!sight.Joined)
        {
            // The two loose ends hang apart until the escort really reaches the player.
            Color loose = sight.Engaged ? new Color("#ff9164") : UiPalette.GoldHi;
            float sway = MathF.Sin(beat * 4f) * 1.5f;
            DrawLine(top, top + new Vector2(-5f + sway, 4f), loose, 1.5f);
            DrawLine(top, top + new Vector2(5f + sway, 4f), loose, 1.5f);
            return;
        }
        float dir = left ? -1 : 1;
        Vector2 bend = top + new Vector2(dir * 5f, MathF.Sin(beat * 5f) - 1f);
        Vector2 tip = top + new Vector2(dir * 11f, 1.1f * MathF.Sin(beat * 5f - 1.7f));
        DrawLine(top, bend, UiPalette.GoldHi, 1.5f);
        DrawLine(bend, tip, UiPalette.GoldHi, 1.5f);
        DrawLine(bend, tip + new Vector2(-dir * 1.8f, 2f), UiPalette.Gold, 0.85f);
        DrawRect(new Rect2(top - Vector2.One * 1.3f, Vector2.One * 2.6f), UiPalette.GoldHi);
    }

    private void CallGuard()
    {
        if (LivingPlayerCommander() is not { } leader || World.IsOver) return;
        if (GuardCandidate(leader, out bool escorting) is not { } squad)
        {
            _lastOrder = Loc.T("부를 수 있는 근접 부대가 없다");
            return;
        }
        CancelMeeting();
        FixVec2 offset = squad.Anchor - leader.Position;
        Fix64 reach = Fix64.FromInt(3);
        _escortOffset = offset.Length > reach ? offset.Normalized() * reach : offset;
        _escortId = escorting ? -1 : squad.Id;
        IssueSquadOrders(escorting ? SquadOrderKind.Hold : SquadOrderKind.Follow,
            escorting ? FixVec2.Zero : _escortOffset, [squad.Id]);
        string order = escorting ? Loc.T("여기를 지켜라!") : Loc.T("내 곁으로!");
        _lastOrder = $"{Loc.Of(World.UnitTypeOf(squad).Names)}    {order}";
        _fx.Call(ToPixels(leader.Position) + new Vector2(0, -30), order, UiPalette.GoldHi, 1.5f);
    }

    private void UpdateVanguard()
    {
        General? leader = LivingPlayerCommander();
        if (_vanguardButton is { } camera)
            camera.Visible = !_commandMode && leader is not null && _session!.AcceptsInput && _battleControlsToggle!.Visible;
        if (!InVanguard) return;
        if (leader is null || World.IsOver || _commandMode || !_session!.AcceptsInput)
        {
            LeaveVanguard();
            return;
        }
        string place = _session.Paused ? Loc.T("전술 일시정지") : _topHud?.Location ?? Loc.T("선봉 시점");
        string status = Loc.F("{0}    체력 {1}   기력 {2}", place, leader.Hp, leader.Stamina.FloorToInt());
        bool canMeet = false;
        if ((uint)_escortId < (uint)World.Squads.Count && FollowingCommander(World.Squads[_escortId]))
        {
            Squad escort = World.Squads[_escortId];
            GuardRendezvous sight = SightGuard(escort, leader);
            string state = _meetingId >= 0 ? Loc.T("마중 가는 중") : sight.Engaged ? Loc.T("교전 중")
                : sight.Joined ? Loc.T("호위 합류") : Loc.T("뒤처진 호위대");
            status += "\n" + Loc.F("{0}    곁에 {1}명", state, sight.Present);
            canMeet = !leader.InDuel && GuardAvailable(escort) && sight.Needed > 0 && (!sight.Joined || _meetingId >= 0);
        }
        _meetButton!.Disabled = !canMeet;
        _vanguardStatus!.Text = status;
        // Picking a unit for the label need not scan a large host at the render rate. The key always resolves live.
        if (World.Tick < _guardReadoutTick) return;
        _guardReadoutTick = World.Tick + 3;
        _meetButton.Text = _meetingId >= 0 ? Loc.T("마중 중지") : Loc.T("마중 나가기");
        _meetButton.Modulate = _meetingId >= 0 ? UiPalette.Jade : canMeet ? UiPalette.GoldHi : Colors.White;
        _meetButton.TooltipText = Loc.T("호위대가 뒤처지면 장수가 직접 마중을 갑니다. 이동 키로 멈출 수 있습니다.");
        Squad? squad = GuardCandidate(leader, out bool escorting);
        _guardButton!.Disabled = squad is null;
        _guardButton.Text = squad is null ? Loc.T("부를 수 있는 근접 부대가 없다")
            : $"{(escorting ? Loc.T("자리 사수") : Loc.T("호위 부르기"))}   {Loc.Of(World.UnitTypeOf(squad).Names)} {squad.Alive}";
        _guardButton.TooltipText = _guardButton.Text;
        _guardButton.Modulate = escorting ? UiPalette.GoldHi : Colors.White;
    }
}
