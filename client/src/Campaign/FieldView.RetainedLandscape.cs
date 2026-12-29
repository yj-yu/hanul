using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    // The field already owns the terrain, road meshes, trees and picking
    // surfaces. Keep only the inputs of the last completed land build.
    private sealed record LandscapeBuild(CampaignRun Run, CampaignWorld World, Character Hero, int Region,
        TownSpatialView View, Mesh Terrain, GateSurvey? Gate, int? Fork, GameOptions.GraphicsMode Quality,
        GroundArt Ground, TownArt Town, SiteSheet Sites, UnitSprites? Sprites, ImageTexture? Tile, ImageTexture? Water,
        (TownPlan Plan, ulong Signature, string? Season) Street, (int X, int Y, bool Walled) Square,
        (int Owner, int Development, bool Seat, int? Tier) City, TownLot[] Lots, int[] Buildings,
        int? CacheRegion, SiteState[] Places);

    private readonly record struct SiteState(Site Place, int Emptied, int By, int Found, SiteKnowledge? Knowledge)
    {
        internal static SiteState Read(CampaignRun run, int id)
        {
            var place = run.World.Sites[id];
            return new(place, place.EmptiedDay, place.EmptiedBy, place.FirstFoundBy, run.Explorer?.Sites[id]);
        }
    }

    private LandscapeBuild? _landscapeBuild;
    private int? _retainedTick;

    private static (int Owner, int Development, bool Seat, int? Tier) LandscapeCity(CampaignWorld world, int region) =>
        (world.Regions[region].Owner, world.RealmOf(region).Development, world.IsSeat(region), world.CityAt(region)?.Tier);

    // Both the hidden atlas and a direct visit finish here. A later pause
    // must still match what was built, even if the clock never advanced.
    private void StampLandscape(CampaignWorld world, TownSpatialView view)
    {
        _retainedTick = null;
        _landscapeBuild = null;
        if (!OnTownGround || !UseSpatial || _spatialDirty || _spatialWarmup != null || !world.HasTown(_region)
            || _run is not { Hero: { } hero } run || !ReferenceEquals(world, run.World)
            || _ground == null || _town == null || _art == null || view.LandscapeMesh is not { } mesh) return;
        (TownPlan Plan, ulong Signature, string? Season) street = TownView.GateStamp(world, _region);
        var plan = street.Plan;
        var gate = view.SurveyedGate;
        if (gate != null && (!ReferenceEquals(gate.Plan, plan) || gate.Stamp != street.Signature)) return;
        var places = new SiteState[_sites.Count];
        for (int i = 0; i < places.Length; i++) places[i] = SiteState.Read(run, _sites[i].Id);
        _landscapeBuild = new(run, world, hero, _region, view, mesh, gate, gate?.Fork.Revision, GameOptions.Graphics,
            _ground, _town, _art, _sprites, _tile, _waterTile, street, (plan.CenterX, plan.CenterY, plan.Walled),
            LandscapeCity(world, _region), plan.Lots.ToArray(), world.RealmOf(_region).Buildings.ToArray(),
            world.LifeOf(hero.Id)?.CacheRegion, places);
    }

    private void RememberLandscape(CampaignRun run)
    {
        _retainedTick = null;
        // CaptureLocalStep has already validated the foot. A personal
        // waypost can be restored from its road, never from a live callback.
        if (!Active || !Visible || !SpatialActive || _paintedWorldTick != run.World.Tick
            || _mapWaypost is not { } step || step.Hero != run.HeroId || step.Region != _region
            || step.Tick != run.World.Tick || _guide != null && step.Waypost == null
            || _gateGuide != null || _onTownRoad || _spatial!.OrbitDragging || !LandscapeMatches(run, _region)) return;
        _retainedTick = run.World.Tick;
    }

    // A rejected entry also consumes the return. Only a subsequent live
    // field can offer its terrain again, never a load or another destination.
    private bool TakeLandscape(CampaignRun run, int region, bool eligible)
    {
        int? left = _retainedTick;
        _retainedTick = null;
        return eligible && left == run.World.Tick && !Active && !Visible && LandscapeMatches(run, region);
    }

    private bool LandscapeMatches(CampaignRun run, int region)
    {
        if (_landscapeBuild is not { } saved || saved.Region != region || _region != region
            || !ReferenceEquals(saved.Run, run) || !ReferenceEquals(_run, run) || !ReferenceEquals(saved.World, run.World)
            || !ReferenceEquals(saved.Hero, run.Hero) || !run.Time.PlayerPaused || !run.CanResumeWalk
            || run.RulesCourt || run.RoadPlan != null || run.StationaryTownOf(saved.Hero) != region
            || !OnTownGround || JourneyHeader || _march != null || _voyage.HasValue || _postcardFrame) return false;

        if (saved.Quality != GameOptions.Graphics || !ReferenceEquals(saved.Sprites, _sprites)
            || _openingLandscape != null || _spatialDirty || _spatialWarmup != null || !UseSpatial
            || !ReferenceEquals(_spatial, saved.View) || !GodotObject.IsInstanceValid(saved.View)
            || !saved.View.LandscapeSettled || !ReferenceEquals(saved.Terrain, saved.View.LandscapeMesh)
            || !ReferenceEquals(saved.Gate, saved.View.SurveyedGate) || saved.Fork != saved.Gate?.Fork.Revision) return false;

        if (!ReferenceEquals(saved.Tile, _tile) || !ReferenceEquals(saved.Water, _waterTile)
            || (_tile != null && !GodotObject.IsInstanceValid(_tile))
            || (_waterTile != null && !GodotObject.IsInstanceValid(_waterTile))
            || !ReferenceEquals(saved.Ground, _ground) || !ReferenceEquals(saved.Town, _town)
            || !ReferenceEquals(saved.Sites, _art) || !GodotObject.IsInstanceValid(saved.Ground.Decor)
            || !GodotObject.IsInstanceValid(saved.Town.Sheet) || !GodotObject.IsInstanceValid(saved.Sites.Sheet)) return false;

        var world = saved.World;
        var plan = saved.Street.Plan;
        // GateStamp covers paving and lot transforms. A replacement lot can
        // keep those values while invalidating the roof's click destination.
        if (saved.City != LandscapeCity(world, region) || saved.Street != TownView.GateStamp(world, region)
            || saved.Square != (plan.CenterX, plan.CenterY, plan.Walled) || !plan.Lots.SequenceEqual(saved.Lots)
            || !world.RealmOf(region).Buildings.SequenceEqual(saved.Buildings)
            || saved.CacheRegion != world.LifeOf(saved.Hero.Id)?.CacheRegion) return false;

        // The world owns immutable region coordinates and terrain. Recheck
        // its seasonal connections in order, along with local discoveries.
        var links = world.TravelLinksOf(region);
        if (links.Count != _exits.Count || links.Count != _roads.Count || links.Count != _roadIsHighway.Count) return false;
        for (int i = 0; i < links.Count; i++)
        {
            var exit = _exits[i];
            if (links[i] != exit.Region || exit.ToSea != world.IsSea(exit.Region)
                || exit.Road != (!exit.ToSea && world.IsRoad(region, exit.Region))
                || _roadIsHighway[i] != exit.Road || _roads[i].Length < 2) return false;
        }
        var ids = world.SitesIn(region);
        if (ids.Count != saved.Places.Length || ids.Count != _sites.Count) return false;
        for (int i = 0; i < ids.Count; i++)
            if (ids[i] != _sites[i].Id || saved.Places[i] != SiteState.Read(run, ids[i])) return false;
        return true;
    }
}

internal sealed partial class TownSpatialView
{
    // The field viewport is deliberately hidden during the map pause.
    internal Mesh? LandscapeMesh => IsInsideTree() && IsNodeReady() && !IsQueuedForDeletion()
        && _fieldRelief != null && _gateTerrain != null && GodotObject.IsInstanceValid(_gateTerrain) && _gateRoofs.Count != 0
        && GodotObject.IsInstanceValid(_fortifications) && _fortifications.GetChildCount() > 0
        && GodotObject.IsInstanceValid(_ground) && _ground.Mesh is { } mesh && GodotObject.IsInstanceValid(mesh)
        ? mesh : null;

    internal bool LandscapeSettled => _firstView == null && _firstPaving == null && _streetBuild == null;
}
