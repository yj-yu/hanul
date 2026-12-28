using System.Collections.Generic;
using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;
using Hanul.Shared.Time;
using Hanul.Sim.Campaign;
using Hanul.Sim.Numerics;

namespace Hanul.Client.Campaign;

/// <summary>
/// The march preview (ui-principles 6): with one of the player's armies chosen, the region under the mouse shows
/// the road the army would take as a faint dashed line, and a card at the foot of the map says how long the march is, whose
/// ground it is, and who stands there, weighed against the army as the generals weigh it, before the right click.
/// </summary>
public partial class CampaignScene
{
    private const float PreviewAlpha = 0.5f;

    private PreviewCard? _marchCard;
    private (int Army, int From, int To, int Via, int Day, bool Reverse) _marchKey = (-1, -1, -1, -1, -1, false);
    private IReadOnlyList<int>? _marchPath;
    private (int Army, int Tick, IReadOnlyList<int> Path, bool NewOrder)? _marchForecastKey;
    private ArmyMarchForecast? _marchForecast;
    private int _forcedPreview = -1;

    private static int MarchOrigin(Army army) => army.Node >= 0 ? army.Node : army.EdgeTo;

    private bool CanPreviewArmy(Army? army) =>
        army is { IsAlive: true, State: not ArmyState.InBattle } && MarchOrigin(army) >= 0
        && _run!.Commands(army) && !World.IsDazed(army);

    /// <summary>The army whose march is previewed, or null when there is nothing to preview.</summary>
    private Army? PreviewArmy(out int target)
    {
        target = _forcedPreview >= 0 ? _forcedPreview : _hoverRegion;
        Army? army = World.ArmyById(_selectedArmy);
        if (CampaignOverlayOpen || ExploringLocally || _run!.AwaitingBattle is not null || !CanPreviewArmy(army)
            || target < 0 || !MapKnowsRegion(target) || target == MarchOrigin(army!))
        {
            return null;
        }

        SavedArmyManeuver? pending = _run.PendingArmyManeuver(army!.Id);
        int activeTarget = pending is null && army.Pursuing < 0 && army.Path.Count > 0 ? army.Path[^1] : -1;
        if (WaypointFor(army) < 0 && (pending is { Kind: SavedArmyManeuverKind.March } ? pending.Value.Target : activeTarget) == target)
        {
            // A route around the hill and an immediate reversal can end in the same town.
            if (target != army.EdgeFrom || !World.CanTurnMarchBack(army) || pending?.FixedPath is { Count: 1 })
                return null;
        }

        return army;
    }

    /// <summary>Works out the route once per army, start, target and day.</summary>
    private bool PlanPreview(Army army, int target, int via, bool refresh = false, bool pending = false)
    {
        int from = MarchOrigin(army);
        // Non-fixed orders in older saves retain the original route search.
        bool reverse = !pending && via < 0 && target == army.EdgeFrom && World.CanTurnMarchBack(army);
        var key = (army.Id, from, target, via, World.Day, reverse);
        if (refresh || key != _marchKey)
        {
            _marchKey = key;
            if (via >= 0)
            {
                _marchPath = World.MarchThrough(army, from, via, target)?.Path;
            }
            else
            {
                _marchPath = reverse ? [target] : World.FindPath(army, from, target);
            }
        }

        return _marchPath is not null;
    }

    private bool PlanPendingMarch(Army army, SavedArmyManeuver pending)
    {
        if (pending.FixedPath is not { } path)
            return PlanPreview(army, pending.Target, pending.Via, pending: true);

        _marchKey = (-1, -1, -1, -1, -1, false);
        _marchPath = path;
        return true;
    }

    private bool OrderMapMarch(int armyId, int target, int via = -1)
    {
        Army? army = World.ArmyById(armyId);
        if (!CanPreviewArmy(army))
        {
            _run!.Note(Loc.T("선택한 부대는 지금 행군할 수 없습니다."));
            return false;
        }
        if ((uint)target >= (uint)World.RegionCount || !MapKnowsRegion(target) || !PlanPreview(army!, target, via, refresh: true))
        {
            _run!.Note(via >= 0 ? Loc.T("경유지에서 닿을 수 있는 목적지를 고른다.")
                : Loc.T("부대가 지금 닿을 수 있는 목적지를 고르세요."));
            return false;
        }

        if (_marchKey.Reverse)
        {
            if (!_run!.TurnMarchBack(army!)) return false;
        }
        else _run!.March(armyId, World.RegionData(target).Id, via >= 0 ? World.RegionData(via).Id : null);
        GameAudio.UiConfirm();
        return true;
    }

    private bool DrawPendingArmyRoute(CanvasItem canvas, Army army)
    {
        if (_run!.AwaitingBattle is not null || _run.PendingArmyManeuver(army.Id) is not { } pending)
            return false;

        if (pending.Kind == SavedArmyManeuverKind.March && MarchOrigin(army) >= 0 && PlanPendingMarch(army, pending))
        {
            DrawProposedRoute(canvas, army, pending.Target, UiPalette.Sky);
        }
        else if (army.Node < 0)
        {
            DrawMarchPath(canvas, army, Array.Empty<int>(), UiPalette.Gold, proposed: false);
        }
        return true;
    }

    private void DrawProposedRoute(CanvasItem canvas, Army army, int target, Color color)
    {
        DrawMarchPath(canvas, army, _marchPath!, color, proposed: true);
        Vector2 at = Screen(_regionPixels[target]);
        canvas.DrawArc(at, 7, 0, Mathf.Tau, 20, new Color(PathColor, PreviewAlpha), 3f);
        canvas.DrawArc(at, 7, 0, Mathf.Tau, 20, color, 1.5f);
    }

    private void DrawMarchPath(CanvasItem canvas, Army army, IReadOnlyList<int> path, Color color, bool proposed)
    {
        int previous = army.Node;
        int startLeg = 0;
        if (previous < 0)
        {
            bool reverse = proposed && CampaignWorld.MarchTurnsBack(army, path);
            int from = reverse ? army.EdgeTo : army.EdgeFrom;
            previous = reverse ? army.EdgeFrom : army.EdgeTo;
            if (!MapKnowsRegion(from) || !MapKnowsRegion(previous))
                return;

            float progress = ArmyLinkProgress(army);
            DrawMapRouteLeg(canvas, from, previous, color, 2f, reverse ? 1f - progress : progress, proposed);
            if (path.Count > 0 && path[0] == previous)
                startLeg++;
        }

        for (int i = startLeg; i < path.Count; i++)
        {
            int next = path[i];
            if (!MapKnowsRegion(next))
                break;
            DrawMapRouteLeg(canvas, previous, next, color, 2f, 0f, proposed);
            previous = next;
        }
    }

    private void DrawMarchPreview(CanvasItem canvas)
    {
        if (_swallowInk is { Visible: true } && (!_swallowPerched || _restingPost != null))
        {
            bool closed = _swallowCaption is { SeasonalClosed: true };
            DrawMapRouteLeg(canvas, _swallowFrom, _swallowTo, _swallowThread, 2f, 0f, preview: closed || _swallowPerched);
            if (!closed && _restingPost is { Beyond: >= 0 } bypass && KnownMapRoad(_swallowTo, bypass.Beyond))
                DrawMapRouteLeg(canvas, _swallowTo, bypass.Beyond, new Color(_swallowThread, .72f), 1.5f, 0f, preview: true);
            if (closed)
            {
                // Stay on the real bend and below the gate, army and label layers.
                Vector2 stop = Screen(MapTravelPoint(_swallowFrom, _swallowTo, .5f));
                Vector2 a = new(4, 4), b = new(4, -4);
                canvas.DrawLine(stop - a, stop + a, UiPalette.Void, 5);
                canvas.DrawLine(stop - b, stop + b, UiPalette.Void, 5);
                canvas.DrawLine(stop - a, stop + a, _swallowThread, 2);
                canvas.DrawLine(stop - b, stop + b, _swallowThread, 2);
            }
        }

        DrawMarchWaypoint(canvas);
        DrawCommandAtlas(canvas);
        if (_pointedQuarry < 0 && PreviewArmy(out int target) is { } army && PlanPreview(army, target, WaypointFor(army)))
        {
            DrawProposedRoute(canvas, army, target, new Color(UiPalette.GoldHi, PreviewAlpha + 0.3f));
        }
    }

    private bool ShowPendingArmyManeuver()
    {
        CampaignRun run = _run!;
        if (CampaignOverlayOpen || ExploringLocally || run.AwaitingBattle is not null
            || World.ArmyById(_selectedArmy) is not { IsAlive: true } army
            || run.PendingArmyManeuver(army.Id) is not { } order)
        {
            return false;
        }

        string action = order.Kind switch
        {
            SavedArmyManeuverKind.March => order.Via >= 0
                ? Loc.F("{0} 경유, 목적지 {1}", run.RegionName(order.Via), run.RegionName(order.Target))
                : Loc.F("행군 목적지 {0}", run.RegionName(order.Target)),
            SavedArmyManeuverKind.Pursue => World.ArmyById(order.Target) is { } rival
                ? QuarryName(rival) : run.ArmyLabel(order.Target),
            _ => Loc.T("부대 정지"),
        };
        string timing = run.Time.PlayerPaused ? Loc.T("시간을 재개하면 명령을 실행합니다.") : Loc.T("다음 차례에 명령을 실행합니다.");
        var lines = new List<(string Text, Color Colour)> { (timing, UiPalette.CreamLo) };
        if (order.Kind == SavedArmyManeuverKind.March && MarchOrigin(army) >= 0 && PlanPendingMarch(army, order))
            AddMarchForecast(lines, army, _marchPath!, newOrder: true);

        string status = order.Kind == SavedArmyManeuverKind.Pursue
            ? Loc.IsEnglish ? "Chase queued" : "추격 대기"
            : Loc.T("명령 대기");
        _marchCard!.Show(action, status, lines,
            order.Kind == SavedArmyManeuverKind.March ? MarchCardFrame(order.Target)
                : order.Kind == SavedArmyManeuverKind.Pursue && _outbound?.Id == order.Target
                    ? MarchCardFrame(_outbound.EdgeTo) : MapFrame);
        return true;
    }

    private bool ShowColumnPursuit()
    {
        if (_commandView is not { } view || _outbound is not { } other || _chaseForecast?.Chase == null
            || _pointedQuarry != other.Id && view.Army.Pursuing != other.Id) return false;

        bool en = Loc.IsEnglish;
        bool active = view.Army.Pursuing == other.Id;
        string action = active ? en ? "In pursuit" : "추격 중" : en ? "Pursue" : "추격";
        var lines = new List<(string Text, Color Colour)>
        {
            (en ? $"Ours {view.Army.Strength}  Enemy {other.Strength}"
                : $"아군 {view.Army.Strength}명  적군 {other.Strength}명", UiPalette.Cream),
            (en ? "Follow even if they turn" : "적이 길을 바꿔도 따라간다", UiPalette.CreamLo),
        };
        if (_chaseForecast.Value.EarliestClash is int tick)
            lines.Add(((en ? "Earliest clash " : "가장 빠른 조우 ") + MarchDate(tick), UiPalette.Gold));
        _marchCard!.Show(QuarryName(other), action, lines, MarchCardFrame(other.EdgeTo));
        return true;
    }

    private bool ShowActiveArmyMarch()
    {
        CampaignRun run = _run!;
        if (CampaignOverlayOpen || ExploringLocally || run.AwaitingBattle is not null
            || World.ArmyById(_selectedArmy) is not { State: ArmyState.Marching, Pursuing: < 0 } army)
        {
            return false;
        }

        int target = army.Path.Count > 0 ? army.Path[^1] : army.EdgeTo;
        if ((uint)target >= (uint)World.RegionCount || !MapKnowsRegion(target))
            return false;

        var lines = new List<(string Text, Color Colour)>();
        AddMarchForecast(lines, army, army.Path, newOrder: false);
        _marchCard!.Show(run.RegionName(target), Loc.T("행군 중"), lines, MarchCardFrame(target));
        return true;
    }

    private int? AddMarchForecast(List<(string Text, Color Colour)> lines, Army army, IReadOnlyList<int> path, bool newOrder)
    {
        var key = (army.Id, World.Tick, path, newOrder);
        if (_marchForecastKey != key)
        {
            _marchForecastKey = key;
            _marchForecast = World.ForecastMarch(army, path, newOrder);
        }
        if (_marchForecast is not { } forecast)
        {
            lines.Add((Loc.T("현재 경로의 도착 시각을 예상하기 어렵습니다."), UiPalette.Vermilion));
            return null;
        }

        int duration = forecast.ArrivalTick - World.Tick;
        if (duration == 0)
            return duration;

        lines.Add((Loc.F("예상 도착 {0}", MarchDate(forecast.ArrivalTick)), UiPalette.Cream));
        if (forecast.FirstShortfallTick is int shortfall)
        {
            lines.Add((Loc.F("보급이 없으면 {0}부터 군량 부족", MarchDate(shortfall)), UiPalette.Vermilion));
        }
        lines.Add((Loc.F("군량 {0:0.##}일분 필요, {1:0.##}일분 보유",
            forecast.RationsNeeded.ToDouble(), army.Food.ToDouble()), UiPalette.CreamLo));
        if (forecast.ArrivalFatigue > Fix64.Zero)
        {
            bool exhausted = forecast.ArrivalFatigue >= Fix64.FromInt(CampaignBattles.SiegeCrewFatigueLimit);
            lines.Add((Loc.F("피로 {0} → 도착 시 {1}", army.Fatigue.FloorToInt(), forecast.ArrivalFatigue.FloorToInt()),
                exhausted ? UiPalette.Gold : UiPalette.CreamLo));
        }
        return duration;
    }

    private string MarchDate(int tick)
    {
        WorldDate date = WorldDate.Of(World, tick);
        return $"{TimeText.DayName(date)} {date.Hour:00}:{date.Minute:00}";
    }

    private void UpdateMarchCard()
    {
        UpdateSwallowRoad();
        UpdateCommandAtlas();

        // These three cards share the foot of the map. A standing route can resume after the letter.
        if (_witnessLetter is { Visible: true } || _visitCard is { Visible: true })
        {
            _marchCard?.Clear();
            return;
        }
        if (_marchCard is null)
        {
            if (_hudView is null)
            {
                return;
            }

            _marchCard = new PreviewCard();
            _hudView.AddChild(_marchCard);
        }

        if (_pointedQuarry >= 0 && (ShowPendingArmyManeuver() || ShowColumnPursuit())) return;
        if (PreviewArmy(out int target) is not { } army || !PlanPreview(army, target, WaypointFor(army)))
        {
            if (!ShowPendingArmyManeuver() && !ShowColumnPursuit() && !ShowActiveArmyMarch())
                _marchCard.Clear();
            return;
        }

        var lines = new List<(string Text, Color Colour)>();
        int? ticks = AddMarchForecast(lines, army, _marchPath!, newOrder: true);
        string length = string.Empty;
        if (ticks is int duration)
        {
            var (days, hours) = MarchPreviewDuration.FromTicks(duration);
            length = days == 0 ? TimeText.Duration(duration) : Loc.F("{0}일 {1}시간", days, hours);
        }
        string destination = _run!.RegionName(target);
        string passing = _marchPath!.Count switch
        {
            1 => Loc.T("바로 이웃한 땅"),
            2 => Loc.T("한 곳을 지나간다"),
            _ => Loc.F("{0}곳을 지나간다", _marchPath.Count - 1),
        };
        int via = WaypointFor(army);
        lines.Add((via >= 0 ? Loc.F("{0} 경유, {1}", _run.RegionName(via), passing) : passing, UiPalette.CreamLo));

        int owner = World.Regions[target].Owner;
        if (owner >= 0 && owner != army.Faction)
        {
            bool war = World.Hostile(army.Faction, owner);
            lines.Add((war ? Loc.F("{0}의 땅: 들어가 차지하거나 약탈할 수 있다", _run.FactionName(owner)) : Loc.F("{0}의 땅: 싸우는 사이가 아니다", _run.FactionName(owner)),
                war ? UiPalette.Gold : UiPalette.Muted));
        }

        int foes = 0;
        foreach (Army other in World.Armies)
        {
            if (other.IsAlive && other.Id != army.Id && other.Node == target && World.Hostile(army, other))
            {
                foes += other.Strength;
            }
        }

        if (foes > 0)
        {
            int ours = army.Strength;
            (string word, Color colour) = ours * 4 >= foes * 5 ? (Loc.T("유리"), UiPalette.Jade)
                : foes * 4 >= ours * 5 ? (Loc.T("불리"), UiPalette.Vermilion)
                : (Loc.T("백중"), UiPalette.Gold);
            lines.Add((Loc.F("적 {0}명이 있다, 우리 {1}명 → {2}", foes, ours, word), colour));
        }

        _marchCard.Show(destination, length, lines, MarchCardFrame(target));
    }
}
