using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    // The region list belongs to the story content. Do not maintain a second
    // map of towers and wells, or light every tower after visiting just one.
    private enum ReachSite { None, Tower, GreatWell, WildWell }
    private ReachSite _reachSite;
    private int _reachBeat, _reachChecked, _reachHero;
    private bool _reachAwake;

    private void PlanReachSite(CampaignWorld world, ContentId region)
    {
        _reachSite = ReachSite.None;
        _reachAwake = false;
        _reachHero = -1;
        _reachChecked = 0;
        for (int i = 0; i < world.SagaBeats.Count; i++)
        {
            var beat = world.SagaBeats[i];
            if (beat.When.Reach.Count == 0) continue;
            var kind = beat.Id.Value switch
            {
                "core:saga/h06_tower" => ReachSite.Tower,
                "core:saga/h07_great_well" => ReachSite.GreatWell,
                "core:saga/h08_wild_well" => ReachSite.WildWell,
                _ => ReachSite.None,
            };
            if (kind == ReachSite.None || !beat.When.Reach.Contains(region)) continue;
            _reachSite = kind;
            _reachBeat = i;
            break;
        }
    }

    private bool RefreshReach(CampaignRun run)
    {
        if (OnWay || !_hasTown || _reachSite == ReachSite.None) return false;
        var log = run.World.SagaLog;
        bool before = _reachAwake;
        if (_reachHero != run.HeroId || log.Count < _reachChecked)
        {
            _reachAwake = false;
            _reachHero = run.HeroId;
            _reachChecked = 0;
        }
        for (int i = log.Count - 1; i >= _reachChecked && !_reachAwake; i--)
        {
            var entry = log[i];
            _reachAwake = entry.Hero == _reachHero && entry.Region == _region && entry.Beat == _reachBeat;
        }
        _reachChecked = log.Count;
        return before != _reachAwake;
    }

    // The stone echoes a place this traveller already knows. Never disclose
    // hidden locations, mark them as visited or spend an expedition order.
    private FieldSite? ReachDestination()
    {
        if (!_reachAwake || !TownWalkAllowed || _onTownRoad || _guide != null || AtGuideKnot
            || _hero.DistanceSquaredTo(_gate) > 120f * 120f || _run?.Explorer is not { } explorer) return null;
        var world = _run.World;
        int best = 0;
        FieldSite? destination = null;
        foreach (var site in _sites)
        {
            if (explorer.Sites[site.Id] < SiteKnowledge.Found) continue;
            var place = world.Sites[site.Id];
            if (world.IsEmptied(place)) continue;
            int priority = world.KindOf(place).Category switch
            {
                SiteCategory.Ruin when _reachSite == ReachSite.Tower => site.OldTower ? 6 : 5,
                SiteCategory.Shard when _reachSite == ReachSite.GreatWell => 6,
                SiteCategory.Lair when _reachSite == ReachSite.WildWell => 6,
                SiteCategory.Cave when _reachSite == ReachSite.WildWell => 5,
                SiteCategory.Shard => 4,
                SiteCategory.Wonder => 3,
                SiteCategory.Ruin => 2,
                SiteCategory.Shrine => 1,
                _ => 0,
            };
            if (priority <= best) continue;
            destination = site;
            best = priority;
        }
        return destination;
    }

    private bool PointedReach(Vector2 point)
    {
        if (!_reachAwake || OnWay || !AcceptsWorldInput || _postcardFrame || _spatialDirty && SpatialActive
            || point.Y < FieldHeaderHeight || _captionClockBounds.HasPoint(point)
            || FieldActionOverlaps(new Rect2(point, Vector2.One))) return false;
        Vector2 mark = SpatialActive ? _spatial!.ReachSiteMark : FlatReachMark;
        return mark.IsFinite() && Math.Abs(point.X - mark.X) <= 14 && Math.Abs(point.Y - mark.Y) <= 17;
    }

    private bool ShowReachHint(Vector2 point)
    {
        if (!PointedReach(point) || PointedSign(point) != null || ExitAtTag(point) != null
            || ReachDestination() is not { } site) return false;
        string name = ExploreText.SiteName(_run!.World, _run.World.Sites[site.Id]);
        string key = CanFollowGateGuide || CanCallCarp ? "" : "Shift+E   ";
        BirdCaption(point + Vector2.Down * 22, key +
            (Loc.IsEnglish ? $"Follow the echo to {name}" : $"{name}까지 울림 따라가기"));
        return true;
    }

    private FieldSite? _chart;
    private bool _seaChart;

    // The chart and the awakened monument are separate guides. A new hero can
    // follow a known entrance without diverting the courier or learning a secret.
    private FieldSite? ChartDestination()
    {
        if (!TownWalkAllowed || JourneyHeader || _onTownRoad || OnContact || _run?.Explorer is not { } explorer
            || _postcardFrame) return null;
        var world = _run.World;
        FieldSite? nearest = null;
        float distance = float.PositiveInfinity;
        foreach (var site in _sites)
        {
            if (explorer.Sites[site.Id] < SiteKnowledge.Found) continue;
            if (explorer.DelveSite == site.Id) return site;
            var data = world.Sites[site.Id];
            if (explorer.DelveSite >= 0 || world.RoomsOf(data) <= 0 || world.IsEmptied(data)) continue;
            float d = site.Feet.DistanceSquaredTo(_gate);
            if (d >= distance) continue;
            nearest = site;
            distance = d;
        }
        return nearest;
    }

    private void ChartClick(InputEvent input)
    {
        if (_seaChart && input is InputEventMouseButton { Pressed: true, DoubleClick: false, ButtonIndex: MouseButton.Left }
            && CanGlanceAtMap && AcceptsWorldInput && !InteractionOpen)
        {
            _headerFacts!.AcceptEvent();
            LeaveField(mapGlance: true);
            return;
        }
        if (input is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }
            || _chart == null || ChartDestination() != _chart) return;
        _headerFacts!.AcceptEvent();
        FollowReach(_chart, echo: false);
    }

    private void FollowReach(FieldSite site, bool echo = true)
    {
        int region = _region;
        void Arrive()
        {
            _onTownRoad = false;
            _townLook = Vector2.Zero;
            if (region == _region && LocalFieldHero is { TravelTo: < 0 } && site.Shown(_run!))
                OpenCard(site);
        }

        if (!WalkToFieldPoint(site.Feet + Vector2.Down * 6, Arrive, approach: true)) return;
        _onTownRoad = true;
        LightPlannedWalk();
        if (echo) SoundReach();
    }
}
