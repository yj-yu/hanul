using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;
using Hanul.Shared.Time;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    private sealed partial class MapLayer : IMapStandards
    {
        public Vector2 TownStandardOffset => _scene.StandardOffset;
    }

    // Cap the pole distance with the actual roof width. Keep the unscaled
    // cloth and pole on integral pixels, including when zooming with a wheel.
    private Vector2 StandardOffset
    {
        get
        {
            if (!_atlasActive) return Vector2.Zero;
            float roof = Atlas.TownScale(_fitScale * _zoom) * 10f;
            float excess = Mathf.Round(Mathf.Max(0, 2 * _zoom - roof));
            return new Vector2(-excess, excess);
        }
    }

    private readonly List<Rect2> _commandClearance = new();
    private readonly List<MapRegionLabels.Road> _commandSigns = new();
    private (Army Army, int Tick, Vector2[] Regions, Vector2 Camera, float Zoom, string Language, bool ReturnQueued, int Quarry)? _commandView;
    private Army? _inbound;
    private Army? _rearInbound;
    private Army? _outbound;
    private Army? _oncoming;
    private Army? _separating;
    private int _homeTrail = -1;
    private readonly record struct GateWatch(int Region, int Militia, int Garrison, bool Raised,
        bool Fighting, int Invader, bool EnemyHeld)
    {
        public bool Capturing => Invader >= 0;
    }
    private GateWatch? _gateWatch;
    private ArmyPursuitForecast? _chaseForecast;
    private int _pointedQuarry = -1;
    private float CommandMapZoom => Math.Min(MaxZoom,
        _fitScale * BaseMaxZoom < .9f ? BaseMaxZoom * ZoomStep : BaseMaxZoom);

    private bool CanReadOrders() => !ExploringLocally && !CampaignOverlayOpen && !CampaignHandoff.Active
        && _run is { Autoplay: false, AwaitingBattle: null, AutoResolvingBattle: null }
        && ShowArmyBanners && _pickingWaypointArmy < 0 && !_marchWaypoint.HasValue;

    private static bool ReturnQueued(Army army, SavedArmyManeuver? pending) => army.Node < 0
        && pending is { Kind: SavedArmyManeuverKind.March, FixedPath.Count: 1 } order
        && order.Target == army.EdgeFrom;

    private void UpdateCommandAtlas()
    {
        _pointedQuarry = _regionLabels.PointedQuarry = -1;
        Army? selected = _selectedArmy >= 0 && CanReadOrders() ? World.ArmyById(_selectedArmy) : null;
        if (selected is not { AtSea: false } army || !CanPreviewArmy(army) || !MapKnowsRegion(MarchOrigin(army)))
        {
            _commandView = null;
            _inbound = _rearInbound = _outbound = _oncoming = _separating = null;
            _gateWatch = null;
            ClearGateTargets();
            if (_commandSigns.Count > 0 || _commandClearance.Count > 0 || _selectedArmy >= 0)
            {
                _commandClearance.Clear();
                _commandSigns.Clear();
                _regionLabels.ReserveFormations(_commandClearance);
                if (_selectedArmy >= 0 || !_run!.HeroMode) _regionLabels.SetRoads(_commandSigns);
            }
            return;
        }

        var pending = _run!.PendingArmyManeuver(army.Id);
        bool queued = ReturnQueued(army, pending);
        int quarry = pending is { Kind: SavedArmyManeuverKind.Pursue } order ? order.Target : -1;
        var view = (army, World.Tick, _regionPixels, _camera, _zoom, Loc.Language, queued, quarry);
        if (view != _commandView)
        {
            // Panning, zooming or moving the cursor doesn't change which
            // branch a new order would use. A seasonal closure can.
            if (_commandView is not { } prior || prior.Army != army || prior.Tick != World.Tick)
                _homeTrail = HomeTrail(army);
            _commandView = view;
            ProjectRegions();
            ResolveMarchMarkers();
            BuildCommandSigns(army, queued, quarry);
        }
        if (_waitingForMapPointer)
        {
            _regionLabels.PointedRoad = -1;
            return;
        }
        Vector2 point = GetLocalMousePosition();
        int to = CommandSignAt(point, army);
        if (to < 0 && PointsAtRearGate(point, army)) to = army.EdgeFrom;
        _regionLabels.PointedRoad = to;
        if (to >= 0 && _pickingMarchArmy < 0)
            _pointedQuarry = _regionLabels.PointedQuarry = _regionLabels.PursuitAt(point, _camera, _zoom);
        else if (to < 0 && _pickingMarchArmy < 0 && DepartingFlagAt(point) is { } leaving)
            _pointedQuarry = _regionLabels.PointedQuarry = leaving.Id;
        if (to >= 0 && _hoverRegion != to)
        {
            _hoverRegion = to;
            UpdateMapInfo(_run!);
        }
    }

    private int HomeTrail(Army army)
    {
        if (_run?.Hero is not { IsAlive: true } hero || hero.Army != army.Id
            || army.General != hero.Id || army.Raiding || army.Pursuing >= 0) return -1;
        int from = ArmyRoad.ReturnFrom(World, army);
        // A neighbouring town may now be faster via a different gate.
        return from >= 0 && MapKnowsRegion(from) && World.MarchTable(army, army.Node).Previous[from] == army.Node
            ? from : -1;
    }

    // A raised militia is a real army. The pool drops to zero when it
    // musters, and receives only the survivors when a beaten watch disbands.
    private GateWatch? ReadGateWatch(Army army, int place, out Army? enemy)
    {
        enemy = null;
        if ((uint)place >= (uint)World.RegionCount || !MapKnowsRegion(place) || World.IsSea(place)) return null;
        RegionState town = World.Regions[place];
        int side = World.SideOf(army);
        if (side < 0 || town.Owner < 0) return null;
        if (town.Owner != side)
            return World.HostileTo(army, town.Owner) ? new GateWatch(place, 0, 0, false, false, -1, true) : null;

        int militia = 0, garrison = 0;
        bool fighting = false;
        Army? opponent = null;
        int invader = town.CapturingFaction;
        foreach ((Army other, _) in _armyDrawOrder)
        {
            if (other == army || !other.IsAlive || other.Node != place || other.State == ArmyState.Marching) continue;
            if (World.SideOf(other) == side)
            {
                if (other.Militia) militia += other.Strength;
                else garrison += other.Strength;
                if (other.State != ArmyState.InBattle) continue;
                fighting = true;
                // A larger column can stand beside the actual attacker.
                // Match the defender at the gate, not a battle on a nearby road.
                foreach (PendingBattle battle in World.PendingBattles)
                {
                    if (battle.Region != place) continue;
                    int id = battle.ArmyA == other.Id ? battle.ArmyB : battle.ArmyB == other.Id ? battle.ArmyA : -1;
                    if (id < 0 || World.ArmyById(id) is not { IsAlive: true } foe
                        || foe.Node < 0 && (!MapKnowsRegion(foe.EdgeFrom) || !MapKnowsRegion(foe.EdgeTo))) continue;
                    if (opponent == null || foe.Strength > opponent.Strength) opponent = foe;
                }
            }
            else if (World.Hostile(army, other) && (invader < 0 || World.SideOf(other) == invader)
                && (enemy == null || other.Strength > enemy.Strength))
                enemy = other;
        }
        if (fighting) enemy = opponent;
        return new GateWatch(place, militia > 0 ? militia : town.Recruits, garrison,
            militia > 0, fighting, invader, false);
    }

    private static string GateDefence(GateWatch watch, bool departed)
    {
        bool en = Loc.IsEnglish;
        if (watch.EnemyHeld) return en ? "Enemy-held" : "적 점령지";
        if (watch.Raised || watch.Garrison == 0 && watch.Militia >= CampaignWorld.MilitiaMinimum)
            return en ? $"{watch.Militia} militia" : $"향병 {watch.Militia}명";
        if (watch.Garrison > 0) return en ? $"{watch.Garrison} guards" : $"수비군 {watch.Garrison}명";
        if (watch.Militia > 0) return en ? $"{watch.Militia} locals" : $"장정 {watch.Militia}명";
        if (!departed) return en ? "No militia" : "향병 없음";
        return en ? "Empty gate" : "빈 성문";
    }

    private string GateAlert(GateWatch watch, Army? enemy)
    {
        bool en = Loc.IsEnglish;
        if (enemy == null) return watch.Fighting ? en ? "Battle" : "격전"
            : watch.Capturing ? en ? "Being captured" : "적이 점령 중" : "";
        string who = en ? $"{QuarryName(enemy)} ({enemy.Strength})" : $"{QuarryName(enemy)} {enemy.Strength}명";
        if (watch.Fighting) return en ? $"{who} · Battle" : $"{who} · 격전";
        if (watch.Capturing) return en ? $"{who} · Capturing" : $"{who} · 점령 중";
        return en ? $"{who} at gate" : $"{who} 성문 앞";
    }

    private string ApproachAlert(Army army, Army threat, int arrival)
    {
        if (army.Pursuing == threat.Id)
            return Loc.IsEnglish ? $"Chasing {QuarryName(threat)}" : $"{QuarryName(threat)} 추격 중";
        WorldDate date = WorldDate.Of(World, arrival);
        string when = date.Day == World.Day ? $"{date.Hour:00}:{date.Minute:00}" : MarchDate(arrival);
        return Loc.IsEnglish ? $"{QuarryName(threat)} ETA {when}" : $"{QuarryName(threat)} · {when} 도착 예상";
    }

    private void BuildCommandSigns(Army army, bool queued, int queuedQuarry)
    {
        _commandSigns.Clear();
        _commandClearance.Clear();
        _inbound = _rearInbound = _outbound = _oncoming = _separating = null;
        // New orders start at the junction ahead. The town we have
        // actually left is at the opposite end of the current leg.
        int junction = MarchOrigin(army);
        int preferredQuarry = queuedQuarry >= 0 ? queuedQuarry : army.Pursuing;
        int rear = army.Node < 0 ? army.EdgeFrom : -1;
        bool turn = World.CanTurnMarchBack(army);
        bool compact = _fitScale * _zoom < .55f;
        int arrival = int.MaxValue, rearArrival = int.MaxValue;
        Army? leading = null;
        foreach ((Army other, _) in _armyDrawOrder)
        {
            Vector2 p = _armyPixels[other.Id];
            if (MapFrame.Grow(38).HasPoint(p))
                _commandClearance.Add(FormationBounds(other, p));

            // Show only the next edge already being marched on revealed land.
            // Subsequent orders, pursuits and targets remain private.
            if (other.Node >= 0 || other.State != ArmyState.Marching || other.AtSea
                || !World.Hostile(army, other) || !MapKnowsRegion(other.EdgeFrom) || !MapKnowsRegion(other.EdgeTo))
                continue;
            // A column coming straight at us is already on our road. Its
            // destination is our way back, not an invitation to chase it.
            if (ArmyRoad.Oncoming(World, army, other))
            {
                if (_oncoming == null || other.Progress > _oncoming.Progress
                    || other.Progress == _oncoming.Progress && other.Id < _oncoming.Id)
                    _oncoming = other;
                continue;
            }
            // The nearest passing column need not be the first one due at
            // the rear gate. Keep the gate's ETA and the road files independent.
            if (ShowArmyFigures && ArmyRoad.Separating(World, army, other)
                && (_separating == null || other.Progress < _separating.Progress
                    || other.Progress == _separating.Progress && other.Id < _separating.Id))
                _separating = other;
            // Once through the gate the quarry shares our link. Keep the
            // identity on this road even if we cannot yet see the next gate.
            if (other.Id == preferredQuarry && rear >= 0 && other.EdgeFrom == rear && other.EdgeTo == junction)
                leading = other;
            // A player can follow a known column leaving the junction ahead.
            // Prioritise the current quarry, then the strongest, not the draw order.
            if (other.EdgeFrom == junction && other.EdgeTo != rear && !World.IsSea(other.EdgeTo)
                && (_outbound == null || other.Id == preferredQuarry || _outbound.Id != preferredQuarry
                    && (other.Strength > _outbound.Strength || other.Strength == _outbound.Strength && other.Id < _outbound.Id)))
                _outbound = other;
            if (other.EdgeTo != junction && other.EdgeTo != rear
                || World.ForecastMarch(other, Array.Empty<int>()) is not { } eta) continue;
            if (other.EdgeTo == junction && eta.ArrivalTick < arrival)
            {
                _inbound = other;
                arrival = eta.ArrivalTick;
            }
            if (other.EdgeTo == rear && eta.ArrivalTick < rearArrival)
            {
                _rearInbound = other;
                rearArrival = eta.ArrivalTick;
            }
        }

        GateWatch? behind = ReadGateWatch(army, rear, out Army? rearEnemy);
        GateWatch? ahead = ReadGateWatch(army, junction, out Army? frontEnemy);
        // On a reversal the two ends swap. Keep the defended town in
        // view even when the army is now riding towards its relief.
        bool relief = ahead is { EnemyHeld: false } && (behind is not { EnemyHeld: false }
            || behind is { Fighting: false, Capturing: false } && rearEnemy == null && _rearInbound == null
            && (frontEnemy != null || _inbound != null || _outbound != null));
        _gateWatch = relief ? ahead : behind ?? ahead;
        void Sign(int place, string text, string alert = "", int quarry = -1)
        {
            Vector2 p = _projectedRegions[place];
            // Keep the actual target for routing and stale-click checks. When
            // it lies outside the map, hang its sign from the departing flag.
            Vector2? standard = null;
            if (quarry >= 0 && !MapFrame.Grow(-12).HasPoint(p)
                && _armyPixels.TryGetValue(quarry, out Vector2 feet) && MapFrame.HasPoint(feet))
            {
                standard = feet;
                text = Loc.IsEnglish ? $"To {text}" : $"{text} 방면";
            }
            if (standard == null && !MapFrame.HasPoint(p)) return;
            // Only the existing town row retraces the road. The separate
            // pursuit row can still follow its quarry to a different town.
            if (place == _homeTrail && standard == null) text = "↩ " + text;
            var radius = World.RegionData(place).Capital || _seats.Contains(place) ? 14 : 11;
            if (_gateWatch?.Region == place && ShowArmyFigures) radius = 30;
            bool fixedSign = place == junction || place == rear && !turn;
            _commandSigns.Add(new(place, p, radius, text, alert, null, March: true, Origin: fixedSign, Quarry: quarry,
                NextGate: place == rear ? _projectedRegions[junction] : null, Standard: standard));
        }
        if (rear >= 0 && MapKnowsRegion(rear) && !World.IsSea(rear))
        {
            string back = _run!.RegionName(rear);
            string alert = "";
            if (behind is { } guard)
            {
                back += " · " + GateDefence(guard, departed: true);
                alert = GateAlert(guard, rearEnemy);
            }
            if (alert.Length == 0 && _rearInbound != null)
                alert = ApproachAlert(army, _rearInbound, rearArrival);
            if (turn)
            {
                string order = queued ? Loc.IsEnglish ? "↩ Return queued" : "↩ 회군 대기"
                    : Loc.IsEnglish ? "↩ Turn back" : "↩ 회군";
                if (alert.Length == 0) alert = order;
                else back += "  " + order;
            }
            Sign(rear, back, alert);
        }
        string name = _run!.RegionName(junction);
        string warning = "";
        if (ahead is { } front && (!front.EnemyHeld || _gateWatch == front))
        {
            name += " · " + GateDefence(front, army.Node < 0);
            warning = GateAlert(front, frontEnemy);
        }
        if (warning.Length == 0 && _inbound != null)
            warning = ApproachAlert(army, _inbound, arrival);
        int invader = World.Regions[junction].CapturingFaction;
        if (invader >= 0 && World.HostileTo(army, invader) && ahead is not { EnemyHeld: false })
            warning = Loc.IsEnglish ? "Being captured" : "적이 점령 중";
        if (_oncoming is { } approaching)
        {
            string sight = ArmyRoad.Approach(_run, approaching);
            warning = warning.Length > 0 ? warning + " · " + sight : sight;
        }
        if (leading != null && warning.Length == 0)
        {
            string who = QuarryName(leading);
            warning = Loc.IsEnglish ? $"Following {who} ({leading.Strength})" : $"{who} {leading.Strength}명 추격 중";
        }
        Sign(junction, name, warning);
        int chase = -1;
        _chaseForecast = _outbound != null && !army.Militia ? World.ForecastPursuit(army, _outbound) : null;
        if (_outbound is { } leaving && _chaseForecast?.Chase != null)
        {
            chase = leaving.EdgeTo;
            string enemy = QuarryName(leaving);
            string action = queuedQuarry == leaving.Id
                ? Loc.IsEnglish ? $"Chase queued · {enemy}" : $"{enemy} 추격 대기"
                : army.Pursuing == leaving.Id
                ? Loc.IsEnglish ? $"Following {enemy}" : $"{enemy} 추격 중"
                : Loc.IsEnglish ? $"Pursue {enemy}" : $"{enemy} 추격";
            Sign(chase, _run.RegionName(chase), action, leaving.Id);
        }
        if (_homeTrail >= 0 && _homeTrail != chase)
            Sign(_homeTrail, _run.RegionName(_homeTrail));
        foreach (int to in World.LinksOf(junction))
            if (to != rear && to != chase && to != _homeTrail && (!compact || to == army.EdgeFrom || to == _inbound?.EdgeFrom)
                && MapKnowsRegion(to) && !World.IsSea(to))
                Sign(to, _run.RegionName(to));
        if (_tokens is { Column: { } lead } tokens && lead.Army == army)
            foreach (var file in tokens.Files) _commandClearance.Add(file.Bounds);
        if (_gateWatch is { } watch) ReserveGateWatch(watch);
        _regionLabels.ReserveFormations(_commandClearance);
        _regionLabels.SetRoads(_commandSigns);
    }

    private string QuarryName(Army other) =>
        other.General >= 0 ? _run!.PersonName(other.General) : _run!.ArmyLabel(other.Id);

    private int CommandSignAt(Vector2 point, Army army)
    {
        if (!MapFrame.HasPoint(point) || _commandView is not { } view || view.Army != army || view.Tick != World.Tick
            || _regionLabels.RoadAt(point, _camera, _zoom) is not { March: true, Origin: false } sign
            || !MapKnowsRegion(sign.Region) || !MapKnowsRegion(MarchOrigin(army))
            || !World.LinksOf(MarchOrigin(army)).Contains(sign.Region)
            || army.Node < 0 && sign.Region == army.EdgeFrom && !World.CanTurnMarchBack(army)
            || sign.Point != _projectedRegions[sign.Region]) return -1;
        return sign.Region;
    }

    // Use the same flag and rider as the token renderer. The normal wide
    // selection radius can span both the gate and an adjacent company.
    private Army? DepartingFlagAt(Vector2 point)
    {
        if (_outbound is not { } other || _chaseForecast?.Chase == null || !MapFrame.HasPoint(point)
            || !_armyPixels.TryGetValue(other.Id, out var at)
            || _marchCard is { Visible: true } card && card.GetRect().HasPoint(point)) return null;
        bool hit = ShowArmyFigures
            ? _tokens?.Covers(point, at, other.Militia, ArmyHeading(other).X < 0, false) == true
            : new Rect2(at.X - 6, at.Y - 11, 12, 12).HasPoint(point);
        return hit && ArmyAt(point, hostile: true) == other.Id ? other : null;
    }

    private bool TryCommandSign(Vector2 point, MouseButton button)
    {
        bool sign = _regionLabels.RoadAt(point, _camera, _zoom) is { March: true };
        Army? flag = !sign && button == MouseButton.Right ? DepartingFlagAt(point) : null;
        bool gate = !sign && flag == null && button == MouseButton.Left && _commandView is { } command
            && PointsAtRearGate(point, command.Army);
        if (!sign && flag == null && !gate) return false;
        if (_pickingMarchArmy >= 0 && button == MouseButton.Right) return false;
        // Never send a rejected sign click through to an army or town underneath.
        if (_marchCard is { Visible: true } card && card.GetRect().HasPoint(point)
            || _commandView is not { } view || view.Army.Id != _selectedArmy || view.Tick != World.Tick
            || view.Camera != _camera || view.Zoom != _zoom || _dragging || SceneFade.Busy || !CanReadOrders() || _selectedArmy < 0
            || _pickingMarchArmy >= 0 && _pickingMarchArmy != _selectedArmy
            || World.ArmyById(_selectedArmy) is not { AtSea: false } army || !CanPreviewArmy(army)) return true;
        int to = gate ? army.EdgeFrom : flag?.EdgeTo ?? CommandSignAt(point, army);
        int quarry = gate ? -1 : flag?.Id ?? _regionLabels.PursuitAt(point, _camera, _zoom);
        if (quarry >= 0)
        {
            // Don't retarget a stale click to the ground or to another column.
            if (_pickingMarchArmy < 0 && to >= 0 && _outbound is { IsAlive: true, Node: < 0 } other
                && other.Id == quarry && other.EdgeFrom == MarchOrigin(army) && other.EdgeTo == to
                && other.State == ArmyState.Marching && MapKnowsRegion(other.EdgeFrom) && MapKnowsRegion(other.EdgeTo)
                && World.ForecastPursuit(army, other)?.Chase != null)
            {
                var pending = _run!.PendingArmyManeuver(army.Id);
                if (pending is { Kind: SavedArmyManeuverKind.Pursue } order && order.Target == quarry
                    || pending == null && army.Pursuing == quarry) return true;
                _run.Pursue(army.Id, other.Id);
                GameAudio.UiConfirm();
                CancelMarchTarget();
            }
            return true;
        }
        if (to < 0) return true;
        if ((to == army.EdgeFrom && ReturnQueued(army, _run!.PendingArmyManeuver(army.Id))) || OrderMapMarch(army.Id, to)) CancelMarchTarget();
        return true;
    }

    // The preview ignores input but still hides the very name it offers.
    // Give it the opposite corner on the local map. Preserve its full height
    // for translated text, including when the march is queued while paused.
    private Rect2 MarchCardFrame(int target)
    {
        if ((uint)target >= (uint)_regionPixels.Length || !ShowArmyBanners) return MapFrame;
        Vector2 to = Screen(_regionPixels[target]);
        if (!MapFrame.HasPoint(to) && _outbound?.EdgeTo == target
            && _armyPixels.TryGetValue(_outbound.Id, out Vector2 feet)) to = feet;
        if (!MapFrame.HasPoint(to)) return MapFrame;
        float width = _inbound != null || _rearInbound != null || _outbound != null || _oncoming != null ? 192 : 216;
        float x = to.X >= MapFrame.GetCenter().X ? MapFrame.Position.X : MapFrame.End.X - width;
        Rect2 frame = new(x, MapFrame.Position.Y, width, MapFrame.Size.Y);
        float height = Mathf.Clamp((_marchCard?.Size.Y ?? 0) + 12, 84, MapFrame.Size.Y);
        Rect2 lower = new(x, MapFrame.End.Y - height, width, height);
        Rect2 upper = new(x, MapFrame.Position.Y, width, height);
        int lowerCost = _regionLabels.MarchObstructions(lower);
        int upperCost = upper.HasPoint(to) ? int.MaxValue : _regionLabels.MarchObstructions(upper);
        int bestCost = Math.Min(lowerCost, upperCost);
        // A switchback can put both gates on the same side of the map.
        // Prefer a free opposite corner over covering the return command.
        if (bestCost >= 12 && _gateWatch.HasValue)
        {
            float other = x == MapFrame.Position.X ? MapFrame.End.X - width : MapFrame.Position.X;
            Rect2 low = new(other, lower.Position.Y, width, height);
            Rect2 high = new(other, upper.Position.Y, width, height);
            if (!low.HasPoint(to) && _regionLabels.MarchObstructions(low) < bestCost) return low;
            if (!high.HasPoint(to) && _regionLabels.MarchObstructions(high) < bestCost) return high;
        }
        return upperCost < lowerCost ? upper : frame;
    }

    private void DrawCommandAtlas(CanvasItem canvas)
    {
        // A flying standard without a visible settlement suggests an extra army.
        // The atlas refreshes the projected list when new territory comes into view.
        if (_atlasActive && _run?.Explorer != null)
        {
            if (_regionsInView.RemoveAll(r => !MapKnowsRegion(r)) > 0)
            {
                _lastRegionPick = null;
                if (_hoverRegion >= 0 && !MapKnowsRegion(_hoverRegion)) _hoverRegion = -1;
            }
        }
        if (_atlasActive && ShowArmyBanners)
        {
            Vector2 offset = StandardOffset;
            foreach (int r in _regionsInView)
            {
                int owner = World.Regions[r].Owner;
                if (owner < 0 || !_factionColor.ContainsKey(owner)) continue;
                Vector2 p = _projectedRegions[r];
                Vector2 post = (p + new Vector2(3 + 2 * _zoom, -1 - 2 * _zoom)).Round() + offset;
                Vector2 baseAt = new(post.X, Mathf.Round(p.Y - 2));
                canvas.DrawLine(post, baseAt, UiPalette.Ink, 3);
                canvas.DrawLine(post, baseAt, UiPalette.GoldLo, 1);
                canvas.DrawLine(baseAt, baseAt + Vector2.Left * 4, new Color("#1a1621bd"), 2);
            }
        }
        if (_commandView is not { } view || view.Army.Id != _selectedArmy) return;
        if (_homeTrail >= 0 && view.Tick == World.Tick && _run!.PendingArmyManeuver(view.Army.Id) == null
            && _pointedQuarry < 0 && PreviewArmy(out _) == null)
            DrawHomeTrail(canvas, view.Army.Node, _homeTrail);
        if (_inbound is { } arriving) DrawColumnCourse(canvas, arriving, true);
        if (_rearInbound is { } returning) DrawColumnCourse(canvas, returning, true);
        if (_outbound is { } leaving) DrawColumnCourse(canvas, leaving, true);
        if (_oncoming is { } approaching) DrawColumnCourse(canvas, approaching, true);
        if (view.Army.Node < 0)
        {
            if (_run!.PendingArmyManeuver(view.Army.Id) == null)
                DrawColumnCourse(canvas, view.Army, false);
            if (_separating is { } passed && view.Tick == World.Tick)
                DrawPartingFiles(canvas, view.Army, passed);
        }
        if (_gateWatch is { } watch && MapKnowsRegion(watch.Region))
            DrawGateWatch(canvas, watch, _projectedRegions[watch.Region]);
    }

    // Static heel marks on the shoulder of the actual road. The centre is
    // reserved for march orders, which can point back along the same bend.
    private void DrawHomeTrail(CanvasItem canvas, int gate, int from)
    {
        Vector2 a = _projectedRegions[gate], b = _projectedRegions[from];
        float length = a.DistanceTo(b);
        if (length < 46 || !MapFrame.HasPoint(a) || !MapFrame.HasPoint(b)) return;
        int steps = Math.Clamp((int)((length - 30) / 5), 3, 16);
        var mint = new Color("#8de7ce");
        for (int i = 0; i < steps; i++)
        {
            float t = Mathf.Lerp(22 / length, 1 - 13 / length, i / (steps - 1f));
            Vector2 p = Screen(MapTravelPoint(gate, from, t));
            Vector2 dir = p.DirectionTo(Screen(MapTravelPoint(gate, from, t + .03f)));
            Vector2 toe = (p + dir.Orthogonal() * (i % 2 == 0 ? 5 : 8)).Round();
            if (dir == Vector2.Zero || !MapFrame.Grow(-4).HasPoint(toe)) continue;
            Vector2 heel = (toe - dir * 2.5f).Round();
            canvas.DrawLine(heel, toe, UiPalette.Ink, 4);
            canvas.DrawLine(heel, toe, mint, 2);
        }
    }

    // The nameplates can slide to the same side of a crowded gate. Put
    // the files on opposite shoulders of the actual bend, under all pins.
    private void DrawPartingFiles(CanvasItem canvas, Army own, Army other)
    {
        if (!ShowArmyFigures || _sprites is not { } sprites || !ArmyRoad.Separating(World, own, other)
            || !MapKnowsRegion(own.EdgeFrom) || !MapKnowsRegion(own.EdgeTo)
            || !_armyPixels.ContainsKey(own.Id) || !_armyPixels.ContainsKey(other.Id)) return;
        float here = ArmyLinkProgress(own), there = ArmyLinkProgress(other);
        if (here + there - 1 > .25f) return;
        Vector2 a = Screen(MapTravelPoint(own.EdgeFrom, own.EdgeTo, here));
        Vector2 b = Screen(MapTravelPoint(other.EdgeFrom, other.EdgeTo, there));
        if (!MapFrame.HasPoint(a) || !MapFrame.HasPoint(b) || a.DistanceSquaredTo(b) > 36 * 36) return;
        DrawFile(other, there, new Color("#ff684d"));
        DrawFile(own, here, UiPalette.GoldHi);

        void DrawFile(Army army, float progress, Color light)
        {
            int from = army.EdgeFrom, to = army.EdgeTo;
            Vector2 Road(float t) => Screen(MapTravelPoint(from, to, t));
            float length = _projectedRegions[from].DistanceTo(_projectedRegions[to]);
            if (length < 48) return;
            // Close ranks on approach. Keep half the forward motion even
            // as the commander passes the scouts at the gate.
            float remaining = (1 - progress) * length;
            float front = Mathf.Min(20, remaining * .5f - 12);
            Span<int> ranks = stackalloc int[2];
            int count = CompanyRanks.Fill(army, ranks);
            if (count == 0) return;
            float walked = MapWalkDistance.AtProgress((float)army.Progress.ToDouble(), _fitScale);
            bool north = _projectedRegions[to].Y < _projectedRegions[from].Y;
            for (int i = 0; i < ranks.Length; i++)
            {
                int slot = north ? i : ranks.Length - 1 - i;
                if (ranks[slot] < 0) continue;
                float t = progress + (front - (count == 1 ? 0 : slot * 9)) / length;
                if (t < 0) continue;
                Vector2 dir = Road(t - .01f).DirectionTo(Road(t + .01f));
                Vector2 across = dir.Orthogonal();
                Vector2 foot = (Road(t) - across * 9).Round();
                if (!MapFrame.Grow(-7).HasPoint(foot)) continue;
                var unit = army.Squads[ranks[slot]].Unit;
                var facing = ProjectedSpriteFacing.Resolve(dir.X, dir.Y, dir.X < 0, north);
                var directional = sprites.ForDirectionalUnit(unit, facing.Rear);
                var sheet = directional ?? sprites.ForUnit(unit);
                if (sheet == null) continue;
                int pose = UnitSprites.WalkFrame(walked, directional != null, phaseOffset: slot * 2);
                Rect2 source = sprites.FrameRect(pose, sheet, slot);
                // Stagger the heels behind the file. The prints move only
                // with the world tick, including while reading a paused map.
                if (slot == 1 || count == 1)
                    for (int step = 1; step <= 3 && step * 4 < t * length; step++)
                    {
                        Vector2 toe = foot - dir * (step * 4) + across * (step % 2 == 0 ? 1 : -1);
                        canvas.DrawLine(toe - dir * 2, toe, UiPalette.Ink, 3);
                        canvas.DrawLine(toe - dir * 2, toe, light, 1);
                    }
                canvas.DrawRect(new Rect2(foot.X - 4, foot.Y, 8, 2), UiPalette.Ink);
                canvas.DrawRect(new Rect2(foot.X - 3, foot.Y, 6, 1), light);
                canvas.DrawTextureRectRegion(sheet, new Rect2(foot.X - 7, foot.Y - 13,
                    facing.Left ? -14 : 14, 14), source);
            }
        }
    }

    private void DrawColumnCourse(CanvasItem canvas, Army army, bool hostile)
    {
        int from = army.EdgeFrom, to = army.EdgeTo;
        if (army.Node >= 0 || !MapKnowsRegion(from) || !MapKnowsRegion(to)) return;
        float progress = ArmyLinkProgress(army);
        Color light = hostile ? new Color("#ff684d") : UiPalette.GoldHi;
        if (hostile) DrawMapRouteLeg(canvas, from, to, light, 2, progress, preview: false);
        // Paint direction into the same bend as the marching feet. Leave the
        // last chevron behind the unit when it has almost reached the gate.
        float length = _projectedRegions[from].DistanceTo(_projectedRegions[to]);
        if (length < 20) return;
        int count = Math.Clamp((int)(length / 31), 1, 5);
        for (int i = 1; i <= count; i++)
        {
            float t = i / (count + 1f);
            if (t < progress && i != count) continue;
            Vector2 tip = Screen(MapTravelPoint(from, to, t));
            if (!MapFrame.HasPoint(tip) || ShowArmyFigures && _gateWatch is { } watched
                && tip.DistanceSquaredTo(_projectedRegions[watched.Region]) < 26 * 26) continue;
            Vector2 dir = (Screen(MapTravelPoint(from, to, t + .06f))
                - Screen(MapTravelPoint(from, to, t - .06f))).Normalized();
            Vector2 wing = dir.Orthogonal() * 3.5f;
            Vector2 back = tip - dir * 4;
            for (int pass = 0; pass < 2; pass++)
            {
                Color stroke = pass == 0 ? UiPalette.Ink : light;
                int width = pass == 0 ? 4 : 2;
                canvas.DrawLine(back + wing, tip, stroke, width);
                canvas.DrawLine(back - wing, tip, stroke, width);
            }
        }
    }
}
