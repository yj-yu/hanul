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

    /// <summary>The army whose march is previewed, or null when there is nothing to preview.</summary>
    private Army? PreviewArmy(out int target)
    {
        target = _forcedPreview >= 0 ? _forcedPreview : _hoverRegion;
        Army? army = _selectedArmy >= 0 ? World.ArmyById(_selectedArmy) : null;
        if (army is not { IsAlive: true } || target < 0 || !MapKnowsRegion(target) || army.Node < 0 || target == army.Node || !_run!.Commands(army)
            || (WaypointFor(army) < 0 && army.Path.Count > 0 && army.Path[^1] == target))
        {
            return null;
        }

        return army;
    }

    /// <summary>Works out the route once per army, start, target and day.</summary>
    private bool PlanPreview(Army army, int target)
    {
        int via = WaypointFor(army);
        var key = (army.Id, army.Node, target, via, World.Day);
        if (key != _marchKey)
        {
            _marchKey = key;
            if (via >= 0)
            {
                var route = World.MarchThrough(army, army.Node, via, target);
                _marchPath = route?.Path;
                _marchTicks = route is { } data ? Fix64.Ceiling(data.Cost).FloorToInt() : 0;
            }
            else
            {
                MarchTable routes = World.MarchTable(army, army.Node);
                _marchPath = routes.PathTo(target);
                _marchTicks = _marchPath is { Count: > 0 } ? Fix64.Ceiling(routes.Cost[target]).FloorToInt() : 0;
            }
        }

        return _marchPath is { Count: > 0 };
    }

    private void DrawMarchPreview(CanvasItem canvas)
    {
        DrawMarchWaypoint(canvas);
        if (PreviewArmy(out int target) is not { } army || !PlanPreview(army, target))
        {
            return;
        }

        // A light dash over a dark one reads on both snow and forest; the planned road is fainter than a given order.
        Color shade = new(PathColor, PreviewAlpha);
        Color light = new(UiPalette.GoldHi, PreviewAlpha + 0.3f);
        int previous = army.Node;
        foreach (int region in _marchPath!)
        {
            if (!MapKnowsRegion(previous) || !MapKnowsRegion(region))
            {
                return;
            }
            DrawMapRouteLeg(canvas, previous, region, light, 2f, 0f, preview: true);
            previous = region;
        }

        Vector2 at = Screen(_regionPixels[target]);
        canvas.DrawArc(at, 7, 0, Mathf.Tau, 20, shade, 3f);
        canvas.DrawArc(at, 7, 0, Mathf.Tau, 20, light, 1.5f);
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

        if (PreviewArmy(out int target) is not { } army || !PlanPreview(army, target))
        {
            _marchCard.Clear();
            return;
        }

        var lines = new List<(string Text, Color Colour)>();
        int days = _marchTicks / CampaignWorld.TicksPerDay;
        int hours = (_marchTicks % CampaignWorld.TicksPerDay + CampaignWorld.TicksPerHour - 1) / CampaignWorld.TicksPerHour;
        string length = days > 0 ? Loc.F("{0}일 {1}시간", days, hours) : Loc.F("{0}시간", hours);
        string title = Loc.F("{0}까지 행군 {1}", _run!.RegionName(target), length);
        string passing = _marchPath!.Count switch
        {
            1 => Loc.T("바로 이웃한 땅"),
            2 => Loc.T("한 곳을 지나간다"),
            _ => Loc.F("{0}곳을 지나간다", _marchPath.Count - 1),
        };
        int via = WaypointFor(army);
        lines.Add((via >= 0 ? Loc.F("{0} 경유 · {1}", _run.RegionName(via), passing) : passing, UiPalette.CreamLo));

        Fix64 rations = World.MarchRationsNeeded(_marchTicks);
        bool shortOfFood = army.Food < rations;
        lines.Add((shortOfFood
            ? Loc.F("보급 필요 · 휴대 {0:0.##} / 소모 {1:0.##}일분", army.Food.ToDouble(), rations.ToDouble())
            : Loc.F("군량 · 휴대 {0:0.##} / 소모 {1:0.##}일분", army.Food.ToDouble(), rations.ToDouble()),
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

        Color titleColour = UiPalette.Cream;
        if (foes > 0)
        {
            int ours = army.Strength;
            (string word, Color colour) = ours * 4 >= foes * 5 ? (Loc.T("유리"), UiPalette.Jade)
                : foes * 4 >= ours * 5 ? (Loc.T("불리"), UiPalette.Vermilion)
                : (Loc.T("백중"), UiPalette.Gold);
            lines.Add((Loc.F("적 {0}명이 있다 · 우리 {1}명 → {2}", foes, ours, word), colour));
            titleColour = colour;
        }

        _marchCard.Show(title, titleColour, lines, MapFrame);
    }
}
