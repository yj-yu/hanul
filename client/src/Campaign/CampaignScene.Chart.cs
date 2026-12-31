using Godot;

namespace Hanul.Client.Campaign;

public partial class CampaignScene
{
    internal sealed record ChartTown(int Id, Vector2 Point, string Name, string Holder, bool Ours, bool Hostile,
        bool Capital, int Guard, int[] Links);
    internal sealed record WarChart(ChartTown[] Towns, int Selected, int Owned, int Total, Texture2D? Picture, Rect2 Crop);

    // Match the terrain's texture coordinates. Loading the relief again or reading its
    // pixels every frame would defeat the phone's offscreen map culling.
    private Rect2 ChartBounds()
    {
        if (_art is not { } art) return MapFrame;
        return new(_fitOrigin + (art.OriginUnits - _fitMin) * _fitScale,
            (Vector2)art.Size * (_fitScale / art.PixelsPerUnit));
    }

    internal bool PhoneInset(out Texture2D? texture, out Rect2 view, out Vector2 marker)
    {
        texture = _art?.Picture;
        view = default;
        marker = default;
        if (_run == null || PhoneHero || _run.Explorer != null || _regionPixels.Length == 0 || _fitScale <= 0) return false;
        Rect2 board = ChartBounds();
        Vector2 size = new Vector2(_phoneSpan, MapFrame.Size.Y) / _zoom / board.Size;
        view = new Rect2((_camera - board.Position) / board.Size - size / 2, size)
            .Intersection(new Rect2(0,0,1,1));
        marker = ((_armyPixels.TryGetValue(_selectedArmy, out var at) ? FitFromScreen(at) : _camera)
            - board.Position) / board.Size;
        return true;
    }

    internal WarChart? PhoneWarChart()
    {
        if (!PhoneInset(out var texture, out _, out _) || _run is not { } run) return null;
        int home = World.ArmyById(_selectedArmy) is { } unit ? (unit.Node >= 0 ? unit.Node : unit.EdgeTo) : -1;
        Rect2 board = ChartBounds();
        var strength = new int[World.RegionCount];
        foreach (var army in World.Armies)
            if (army.IsAlive && army.Node >= 0) strength[army.Node] += army.Strength;
        var towns = new List<ChartTown>();
        int owned = 0;
        for (int id = 0; id < World.RegionCount; id++)
        {
            if (World.IsSea(id) || !MapKnowsRegion(id)) continue;
            int holder = World.Regions[id].Owner;
            bool ours = holder == run.PlayerFaction;
            if (ours) owned++;
            Vector2 pos = (_regionPixels[id] - board.Position) / board.Size;
            towns.Add(new(id, pos, run.RegionName(id), holder < 0 ? Loc.T("중립") : run.FactionName(holder),
                ours, holder >= 0 && World.Hostile(run.PlayerFaction, holder), World.IsSeat(id), strength[id],
                World.TravelLinksOf(id).Where(other => other > id && !World.IsSea(other)).ToArray()));
        }
        if (towns.Count == 0) return null;
        int selected = towns.FindIndex(t => t.Id == home);
        Rect2 crop = new(0, 0, 1, 1);
        if (towns.Count <= 16)
        {
            // The frontier occupies the centre of a much larger painted island.
            // Fit its settlements, reserving enough land for the town labels.
            Rect2 visible = new(towns[0].Point, Vector2.Zero);
            foreach (var town in towns) visible = visible.Expand(town.Point);
            Vector2 span = (visible.Size * new Vector2(1.39f, 1.55f))
                .Clamp(new Vector2(.30f, .32f), Vector2.One);
            crop = new((visible.GetCenter() - span / 2).Clamp(Vector2.Zero, Vector2.One - span), span);
        }
        return new(towns.ToArray(), Math.Max(0, selected), owned, World.RegionCount, texture, crop);
    }

    internal sealed record ChartRoad(Vector2[] Points, string Duration, bool Short);

    // Called once on selection, never as the fingers pan the paused map. The same
    // forecast supplies both this line and the confirmation card, including reversals.
    internal ChartRoad? PhoneChartRoad(int target)
    {
        if (_run == null || !PhoneCan("map.march_target") || World.ArmyById(_selectedArmy) is not { } army
            || !CanPreviewArmy(army) || !MapKnowsRegion(target)
            || World.PlanMarch(army, target, directReturn: true) is not { } plan) return null;
        var board = ChartBounds();
        var origin = army.Node >= 0 ? _regionPixels[army.Node]
            : _armyPixels.TryGetValue(army.Id, out var at) ? FitFromScreen(at) : _regionPixels[army.EdgeFrom];
        var points = new List<Vector2> { (origin - board.Position) / board.Size };
        foreach (int id in plan.Path)
            if (MapKnowsRegion(id)) points.Add((_regionPixels[id] - board.Position) / board.Size);
        return new(points.ToArray(), TimeText.JourneyDuration(plan.Arrival - World.Tick), plan.Shortfall.HasValue);
    }

    internal void PhoneLookAt(int id)
    {
        if (_run == null || (uint)id >= _regionPixels.Length || !MapKnowsRegion(id)) return;
        _followedArmy = -1;
        CancelMarchTarget();
        _camera = _regionPixels[id];
        ClampCamera();
    }
}
