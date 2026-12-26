using Godot;
using Hanul.Client.KeyMap;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private Button? _marchMapButton;
    private Button? _marchHaltButton;
    private Button? _returnColumnButton;
    private (Army Army, int Home, int Ahead)? _offeredTurn;
    private bool _reliefNeeded;
    private (int Home, bool Relief, string Language, string Key)? _returnLabel;
    private (int Stop, string Language)? _marchCaption;
    private bool _mayHaltMarch;
    private bool _turnQueued;
    private bool ShowOutwardPath => OnGateMarch && !GateInbound && !ReturningOrder && !_turnQueued;

    private bool CanUseMarchControls => CanUseRoadControls || OnGateMarch && !_postcardFrame
        && Active && Visible && AcceptsWorldInput && !InteractionOpen && _run is { AwaitingBattle: null };

    private bool HandleMarchKey(InputEventKey key)
    {
        if (CanAdjustCamera && (_spatial!.HandleOrbitKey(key) || _spatial.HandleFieldZoomKey(key)))
            return true;

        // Keep the campaign clock, save/load and character shortcuts. Never let
        // an order fall through to a different unit still selected on the map.
        string? command = Hotkeys.Match(key, HotkeyScope.Map, HotkeyScope.HeroMap);
        if (key.Keycode == Key.Escape || command == "hero.fields")
        {
            if (!key.Echo) Leave();
            return true;
        }
        if (command == "hero.town" && _offeredTurn.HasValue)
        {
            if (!key.Echo) TurnColumn();
            return true;
        }
        if (command == "map.follow")
        {
            if (!key.Echo) FollowDepartingFlag();
            return true;
        }
        if (command == "map.halt")
        {
            if (!key.Echo && !key.CtrlPressed && !key.AltPressed && !key.MetaPressed) HaltMarch();
            return true;
        }
        if (command is "hero.town" or "hero.town_guide" or "hero.market" or "hero.recruit"
            or "map.raid" or "map.merge" or "map.next_army"
            or "map.march_target" or "map.march_waypoint")
            return true;

        return command == null && key.Keycode is Key.W or Key.A or Key.S or Key.D
            or Key.Up or Key.Down or Key.Left or Key.Right or Key.E;
    }

    // ArmyHaltCommand clears the route after the current leg. An army already
    // bound for just this one destination will stop there without an order.
    private bool CanHaltMarch(Army army, SavedArmyManeuver? pending) =>
        pending == null && _run is { Autoplay: false, AutoResolvingBattle: null } run
        && run.Commands(army) && army.State == ArmyState.Marching
        && (army.Node >= 0 || army.Pursuing >= 0 || army.Path.Count > 1
            || army.Path.Count == 1 && army.Path[0] != army.EdgeTo);

    private void HaltMarch()
    {
        // The clock can advance to a new leg between press and release.
        if (!_mayHaltMarch || !CanUseMarchControls || ArmyRoad.Current(_run) is not { } leg || leg.Army != MarchArmy
            || (leg.Army.Node >= 0 ? leg.Army.Node : leg.To) != _marchCaption?.Stop
            || !CanHaltMarch(leg.Army, _run!.PendingArmyManeuver(leg.Army.Id))) return;
        _run!.Halt(leg.Army.Id);
        _mayHaltMarch = false;
        _marchHaltButton?.Hide();
        _wayHeaderStamp = null;
        GameAudio.UiConfirm();
    }

    private bool MayReturn(Army army) => army is { Node: < 0, State: ArmyState.Marching }
        && _run is { Autoplay: false, AutoResolvingBattle: null, AwaitingBattle: null } run
        && run.Commands(army) && run.World.CanTurnMarchBack(army) && run.PendingArmyManeuver(army.Id) == null;

    private void UpdateReturnOrder(Army army)
    {
        _offeredTurn = null;
        Button button = _returnColumnButton!;
        if (MayReturn(army))
        {
            _offeredTurn = (army, _wayFrom, _wayTo);
            string key = Hotkeys.Caption("hero.town");
            var label = (_wayFrom, _reliefNeeded, Loc.Language, key);
            if (_returnLabel == label)
            {
                button.Show();
                return;
            }
            _returnLabel = label;
            string town = _run!.RegionName(_wayFrom);
            bool en = Loc.IsEnglish;
            string action = _reliefNeeded
                ? en ? $"Relieve {town}" : $"{town} 구원"
                : en ? $"Back to {town}" : $"{town} 회군";
            button.Text = $"{key}  {action}";
            button.TooltipText = en ? "Turn back along this road and cancel further orders."
                : "지금 걷는 길로 되돌아가며 이후 행군과 추격을 취소한다.";
        }
        button.Visible = _offeredTurn.HasValue;
    }

    // The visible watch belongs to the closest end of the road. Never
    // turn around for a guard at the destination or through a pursuit flag.
    private bool PointsAtRearWatch(Vector2 point)
    {
        // The column still walks on the town's streets for its first paces.
        // Never take a click on the arriving gate as a request to turn back.
        if (_offeredTurn is not { } turn || !CanUseMarchControls || !JourneyHeader || OnContact
            || OnGateMarch && GateInbound || _postKey.OnWay != OnWay
            || _postKey.Region != turn.Home || WatchedTown() != turn.Home
            || _postKey.Road != (OnWay ? _wayRoad : _roads.FirstOrDefault())
            || _run is not { ViewFaction: >= 0 } run
            || run.World.Regions[turn.Home].Owner != run.ViewFaction
            || point.Y < WayHeaderHeight || _captionClockBounds.HasPoint(point)
            || FieldActionOverlaps(new Rect2(point, Vector2.One)) || _spatialDirty && SpatialActive
            || _chaseOffer is { } offer && offer.Hint.HasPoint(point)) return false;
        if (_departingFlag is { } flag)
        {
            Vector2 offset = FlagOffset(flag.Side);
            if (SpatialActive ? _spatial!.TrySpritePixel(point, flag.Feet, new Vector2(19, 21), offset, out _, out _)
                : new Rect2(flag.Feet - _camera + offset - new Vector2(10, 11), new Vector2(20, 22)).HasPoint(point))
                return false;
        }
        foreach (var at in _watchFeet)
            if (at is { } feet && (SpatialActive
                ? _spatial!.TrySpritePixel(point, feet, new Vector2(15, 21), Vector2.Up * 10, out _, out _)
                : new Rect2(feet - _camera - new Vector2(8, 21), new Vector2(16, 22)).HasPoint(point))) return true;
        foreach (var post in _posts)
            if (post?.Fire is { } pit && point.DistanceSquaredTo(Geometry2D.GetClosestPointToSegment(point,
                RackPoint(pit, 15), RackPoint(pit, 1))) <= 9 * 9) return true;
        return false;
    }

    private void TurnColumn()
    {
        if (!CanUseMarchControls || _offeredTurn is not { } seen || ArmyRoad.Current(_run) is not { } leg
            || seen != (leg.Army, leg.From, leg.To) || !MayReturn(leg.Army) || !_run!.TurnMarchBack(leg.Army)) return;
        _offeredTurn = null;
        _returnColumnButton?.Hide();
        _wayHeaderStamp = null;
        GameAudio.UiConfirm();
    }

    private void HideMarchOrders()
    {
        _returnLabel = null;
        _offeredTurn = null;
        _returnColumnButton?.Hide();
        _marchCaption = null;
        _marchMapButton?.Hide();
        _marchHaltButton?.Hide();
    }

    private void UpdateMarchOrders(Army army)
    {
        UpdateWayHeader(_run!.World, _run.Hero!, false, false, null);
        if (!CanUseMarchControls)
        {
            HideMarchOrders();
            return;
        }
        if (_marchMapButton == null)
        {
            _marchHaltButton = Widgets.Button("", Vector2.Zero, new Vector2(0, 16), small: true);
            _marchHaltButton.Pressed += HaltMarch;
            _marchMapButton = Widgets.Button("", Vector2.Zero, new Vector2(0, 16), small: true);
            _marchMapButton.Pressed += () =>
            {
                if (CanUseMarchControls && MarchArmy != null) Leave();
            };
            _returnColumnButton = Widgets.Button("", Vector2.Zero, new Vector2(0, 16), small: true);
            _returnColumnButton.Pressed += TurnColumn;
            RoadActionRow().AddChild(_returnColumnButton);
            RoadActionRow().AddChild(_marchHaltButton);
            RoadActionRow().AddChild(_marchMapButton);
        }

        UpdateReturnOrder(army);
        _marchMapButton.Show();
        _marchHaltButton!.Visible = _mayHaltMarch;
        int stop = _mayHaltMarch ? (army.Node >= 0 ? army.Node : _wayTo) : -1;
        var caption = (Stop: stop, Language: Loc.Language);
        if (_marchCaption != caption)
        {
            _marchCaption = caption;
            bool en = Loc.IsEnglish;
            _marchMapButton.Text = en ? "Esc  War map" : "Esc  작전 지도";
            _marchMapButton.TooltipText = en ? "Change the route on the map." : "지도에서 행군 경로를 바꾼다.";
            if (_mayHaltMarch)
            {
                string where = _run.RegionName(stop);
                string key = Hotkeys.Caption("map.halt");
                _marchHaltButton.Text = en ? $"{key}  Stop at {where}" : $"{key}  {where}에서 정지";
                _marchHaltButton.TooltipText = en ? "Cancel the rest of the march." : "이후 행군과 추격을 취소한다.";
            }
        }
        LayoutRoadActionRow();
    }

    // The existing progress track marks the current pair of towns, even
    // when the army has several more stops beyond the one in view.
    private void SetMarchHeader(Army army)
    {
        CampaignRun run = _run!;
        bool en = Loc.IsEnglish;
        string title = army.Free || army.Militia ? run.ArmyLabel(army.Id) : Loc.F("{0}군", army.Id + 1);
        string facts = en ? $"{army.Strength} troops" : $"{army.Strength}명";
        // Read the order queue once per header update, even while paused.
        var pending = run.PendingArmyManeuver(army.Id);
        _mayHaltMarch = CanHaltMarch(army, pending);
        int quarry = pending is { Kind: SavedArmyManeuverKind.Pursue } chase ? chase.Target
            : pending == null ? army.Pursuing : -1;
        var nearby = NearbyColumn();
        if (nearby is { } incoming && (incoming.Approaching || incoming.Behind) && incoming.Company.Id != quarry)
            facts += UiTheme.JourneyFactSeparator + ArmyRoad.Approach(run, incoming.Company, incoming.Behind);
        _turnQueued = pending is { Kind: SavedArmyManeuverKind.March, FixedPath.Count: 1 } back
            && back.Target == army.EdgeFrom && army.Node < 0;
        if (_turnQueued)
            facts += UiTheme.JourneyFactSeparator + (en ? "Turning back" : "회군 대기");
        else if (quarry >= 0 && run.World.ArmyById(quarry) is { IsAlive: true } rival)
        {
            string who = rival.General >= 0 ? run.PersonName(rival.General) : run.ArmyLabel(rival.Id);
            int grace = Math.Max(army.GraceTicks, rival.GraceTicks);
            if (pending == null && nearby is { } line && line.Company == rival && line.Behind)
                facts += UiTheme.JourneyFactSeparator + ArmyRoad.Approach(run, rival, behind: true);
            else if (pending == null && grace > 0 && nearby is { Approaching: false } front && front.Company == rival
                && rival.Progress > army.Progress && (rival.Progress - army.Progress).ToDouble() < 2)
            {
                long until = ((long)run.World.Tick + grace) % CampaignWorld.TicksPerDay;
                string time = $"{until / CampaignWorld.TicksPerHour:00}:{until % CampaignWorld.TicksPerHour * 60 / CampaignWorld.TicksPerHour:00}";
                facts += UiTheme.JourneyFactSeparator + (en
                    ? $"Trailing {who} ({rival.Strength}) · Can engage at {time}"
                    : $"{who} 뒤를 밟는 중 ({rival.Strength}명) · {time}부터 교전 가능");
            }
            else
                facts += UiTheme.JourneyFactSeparator + (pending != null
                    ? en ? $"Pursue {who} · queued" : $"{who} 추격 대기"
                    : en ? $"Chasing {who} ({rival.Strength})" : $"{who} 추격 중 ({rival.Strength}명)");
        }
        else if (pending is { } order)
            facts += UiTheme.JourneyFactSeparator + (order.Kind == SavedArmyManeuverKind.Halt
                ? Loc.T("정지 명령이 대기 중입니다.") : en ? "Orders pending" : "명령 대기");
        else if (army.Pursuing >= 0)
            facts += UiTheme.JourneyFactSeparator + (en ? "Pursuit" : "추격 중");
        else if (army.Path.Count > 0 && army.Path[^1] != _wayTo)
            facts += UiTheme.JourneyFactSeparator + (en ? "To " : "목표 ") + run.RegionName(army.Path[^1]);
        string? report = RearGuard.Report(run, army, _wayFrom, out _reliefNeeded);
        if (report != null) facts += UiTheme.JourneyFactSeparator + report;

        int left = Math.Max(1, 100 - Mathf.RoundToInt(MarchProgress * 100f));
        string state = en ? $"{left}% left" : $"{left}% 남음";
        if (MarchProgress > .99f) state = en ? "Approaching" : "도착 임박";
        if (ContactEnemy != null) state = en ? "Contact" : "조우";
        else if (run.Time.PlayerPaused)
            state = Hotkeys.Caption("map.pause") + (en ? "  Resume" : "  재개") + UiTheme.JourneyFactSeparator + state;
        SetFieldHeader(title, state, facts, run.Time.PlayerPaused ? UiPalette.Gold : UiPalette.Cream,
            en ? "Distance to the next stop" : "다음 지점까지 남은 거리", run.ArmyName(army.Id));
    }
}
