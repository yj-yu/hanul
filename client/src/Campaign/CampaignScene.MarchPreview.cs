using System.Collections.Generic;
using Godot;
using Hanul.Client.Ui;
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
    private (int Army, int From, int To, int Via, int Day) _marchKey = (-1, -1, -1, -1, -1);
    private List<int>? _marchPath;
    private int _marchTicks;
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
        int activeTarget = pending is null && army.Path.Count > 0 ? army.Path[^1] : -1;
        if (WaypointFor(army) < 0 && (pending is { Kind: SavedArmyManeuverKind.March } ? pending.Value.Target : activeTarget) == target)
            return null;

        return army;
    }

    /// <summary>Works out the route once per army, start, target and day.</summary>
    private bool PlanPreview(Army army, int target, int via, bool refresh = false)
    {
        int from = MarchOrigin(army);
        var key = (army.Id, from, target, via, World.Day);
        if (refresh || key != _marchKey)
        {
            _marchKey = key;
            if (via >= 0)
            {
                var route = World.MarchThrough(army, from, via, target);
                _marchPath = route?.Path;
                _marchTicks = route is { } data ? Fix64.Ceiling(data.Cost).FloorToInt() : 0;
            }
            else
            {
                MarchTable routes = World.MarchTable(army, from);
                _marchPath = routes.PathTo(target);
                _marchTicks = _marchPath is { Count: > 0 } ? Fix64.Ceiling(routes.Cost[target]).FloorToInt() : 0;
            }
        }

        return _marchPath is not null;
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

        _run!.March(armyId, World.RegionData(target).Id, via >= 0 ? World.RegionData(via).Id : null);
        GameAudio.PlayOneOf("footstep0", 4, -6f, 120, 0.1f, first: 0);
        return true;
    }

    private bool DrawPendingArmyRoute(CanvasItem canvas, Army army)
    {
        if (_run!.AwaitingBattle is not null || _run.PendingArmyManeuver(army.Id) is not { } pending)
            return false;

        int from = MarchOrigin(army);
        if (army.Node < 0 && MapKnowsRegion(army.EdgeFrom) && MapKnowsRegion(army.EdgeTo))
        {
            DrawMapRouteLeg(canvas, army.EdgeFrom, army.EdgeTo, UiPalette.Gold, 2f, ArmyLinkProgress(army), preview: false);
        }
        if (pending.Kind == SavedArmyManeuverKind.March && from >= 0 && PlanPreview(army, pending.Target, pending.Via))
        {
            DrawProposedRoute(canvas, from, pending.Target, UiPalette.Sky);
        }
        return true;
    }

    private void DrawProposedRoute(CanvasItem canvas, int from, int target, Color color)
    {
        int previous = from;
        foreach (int region in _marchPath!)
        {
            if (!MapKnowsRegion(previous) || !MapKnowsRegion(region))
                return;
            DrawMapRouteLeg(canvas, previous, region, color, 2f, 0f, preview: true);
            previous = region;
        }

        Vector2 at = Screen(_regionPixels[target]);
        canvas.DrawArc(at, 7, 0, Mathf.Tau, 20, new Color(PathColor, PreviewAlpha), 3f);
        canvas.DrawArc(at, 7, 0, Mathf.Tau, 20, color, 1.5f);
    }

    private void DrawMarchPreview(CanvasItem canvas)
    {
        DrawMarchWaypoint(canvas);
        if (PreviewArmy(out int target) is { } army && PlanPreview(army, target, WaypointFor(army)))
        {
            DrawProposedRoute(canvas, MarchOrigin(army), target, new Color(UiPalette.GoldHi, PreviewAlpha + 0.3f));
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
            SavedArmyManeuverKind.Pursue => Loc.F("{0} 추격", run.ArmyLabel(order.Target)),
            _ => Loc.T("부대 정지"),
        };
        string timing = run.Time.PlayerPaused ? Loc.T("시간을 재개하면 명령을 실행합니다.") : Loc.T("다음 차례에 명령을 실행합니다.");
        _marchCard!.Show(action, Loc.T("명령 대기"), [(timing, UiPalette.CreamLo)], MapFrame);
        return true;
    }

    private void UpdateMarchCard()
    {
        if (_marchCard is null)
        {
            if (_hudView is null)
            {
                return;
            }

            _marchCard = new PreviewCard();
            _hudView.AddChild(_marchCard);
        }

        if (PreviewArmy(out int target) is not { } army || !PlanPreview(army, target, WaypointFor(army)))
        {
            if (!ShowPendingArmyManeuver())
                _marchCard.Clear();
            return;
        }

        var lines = new List<(string Text, Color Colour)>();
        int days = _marchTicks / CampaignWorld.TicksPerDay;
        int hours = (_marchTicks % CampaignWorld.TicksPerDay + CampaignWorld.TicksPerHour - 1) / CampaignWorld.TicksPerHour;
        string length = days > 0 ? Loc.F("{0}일 {1}시간", days, hours) : Loc.F("{0}시간", hours);
        string destination = _run!.RegionName(target);
        string passing = _marchPath!.Count switch
        {
            1 => Loc.T("바로 이웃한 땅"),
            2 => Loc.T("한 곳을 지나간다"),
            _ => Loc.F("{0}곳을 지나간다", _marchPath.Count - 1),
        };
        int via = WaypointFor(army);
        lines.Add((via >= 0 ? Loc.F("{0} 경유, {1}", _run.RegionName(via), passing) : passing, UiPalette.CreamLo));

        Fix64 rations = World.MarchRationsNeeded(_marchTicks);
        bool shortOfFood = army.Food < rations;
        lines.Add((shortOfFood
            ? Loc.F("보급 필요, 휴대 {0:0.##} / 소모 {1:0.##}일분", army.Food.ToDouble(), rations.ToDouble())
            : Loc.F("군량, 휴대 {0:0.##} / 소모 {1:0.##}일분", army.Food.ToDouble(), rations.ToDouble()),
            shortOfFood ? UiPalette.Vermilion : UiPalette.CreamLo));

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

        _marchCard.Show(destination, length, lines, MapFrame);
    }
}
