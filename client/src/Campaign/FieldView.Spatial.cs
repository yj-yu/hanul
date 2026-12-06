using Godot;
using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private static readonly ContentId FujigamaLanternRoad = ContentId.Parse("core:landmark/lantern_road_fujigama");
    private static readonly ContentId ZaiganSaltMirror = ContentId.Parse("core:landmark/salt_mirror");
    private TownSpatialView? _spatial;
    private readonly HashSet<int> _stagedFieldActors = new(MaxVisualFollowers + 1);
    private readonly (int Person, (bool Left, bool Rear)? Facing)[] _fieldSpriteFacings = new
        (int, (bool, bool)?)[MaxVisualFollowers + 1];
    private FieldRelief? _mountainRelief;
    private readonly List<(FieldSite Site, Node3D Model, bool Visible)> _spatialLandmarks = new();
    private readonly Dictionary<int, Aabb?> _spatialLandmarkBounds = new();
    private readonly HashSet<int> _spatialExitRegions = new();
    private readonly Dictionary<int, Vector2> _spatialLandingBoats = new();
    private bool _spatialDirty = true;
    private readonly Dictionary<WayNode, Node3D> _spatialGatherModels = new();
    private readonly List<WayNode> _spatialGatherSprites = new();
    private const float RoadClearanceMargin = 29f;
    private const float TerrainBlendMargin = 45f;
    private const float TerrainRoadReach = RoadClearanceMargin + TerrainBlendMargin;
    private const float TerrainRoadCellSize = 128f;
    private readonly List<ClearanceSegment> _terrainRoadSegments = new();
    private readonly record struct ClearanceSegment(Vector2 Start, Vector2 Direction, float LengthSquared, Rect2 Bounds);
    private List<int>?[] _terrainRoadCells = Array.Empty<List<int>?>();
    private Vector2I _terrainRoadOrigin;
    private Vector2I _terrainRoadSize;
    private bool _spatialSupported;
    private bool UseSpatial => _spatialSupported;
    private bool SpatialActive => _spatial is { Visible: true };

    internal bool HasPostcardViewport => SpatialActive;
    internal Image? PostcardImage() => HasPostcardViewport ? _spatial!.PostcardImage() : null;

    private bool _postcardFrame;

    internal void SetPostcardFrame(bool enabled)
    {
        _postcardFrame = enabled;
        if (enabled)
        {
            _fieldActionCaption!.Hide();
        }
        _fieldNotice!.Visible = !enabled && _toastLeft > 0;
        QueueRedraw();
    }

    internal void PlaceHeader(float right)
    {
        float headerRight = right - 6f;
        if (_headerRight == headerRight && _fieldHeader!.Scale == Vector2.One / Scale)
        {
            return;
        }
        _headerRight = headerRight;
        FitFieldHeader();
    }

    private TownSpatialView CreateSpatial()
    {
        var view = new TownSpatialView { Visible = false, ShowBehindParent = true };
        AddChild(view);
        return view;
    }

    private readonly record struct FieldClockVisuals(float Hour, Color Tint, float Moon,
        Color GroundTint, Color ActorTint, string? Season, int Tide);

    private CampaignWorld? _fieldClockWorld;
    private int _fieldClockTick;
    private FieldClockVisuals _fieldClock;

    private ref readonly FieldClockVisuals FieldClock(CampaignWorld world)
    {
        int tick = world.Tick;
        if (!ReferenceEquals(_fieldClockWorld, world) || _fieldClockTick != tick)
        {
            // The camera and scenery still animate between simulation ticks. Their lighting inputs need only one sample.
            float hour = tick % CampaignWorld.TicksPerDay / (float)CampaignWorld.TicksPerHour;
            Color tint = Daylight.Tint(hour);
            float moon = TownSpatialView.OutdoorNightStrength(hour);
            _fieldClock = new FieldClockVisuals(hour, tint, moon, TownSpatialView.OutdoorGroundMoonlight(tint, moon),
                TownSpatialView.OutdoorActorMoonlight(tint, moon), world.CurrentSeason?.Id, world.TideAt(tick));
            _fieldClockTick = tick;
            _fieldClockWorld = world;
        }

        return ref _fieldClock;
    }

    private void UpdateSpatial(CampaignWorld world, float delta, bool visualStateChanged)
    {
        bool active = UseSpatial;
        if (_spatial is null)
        {
            return;
        }

        _spatial.SetActive(active);
        if (!active)
        {
            return;
        }

        Way? way = _way >= 0 ? world.Ways[_way] : null;
        bool rebuilt = _spatialDirty;
        if (rebuilt)
        {
            _spatialDirty = false;
            BuildSpatial(world, _spatial);
        }
        if (way is not null)
        {
            _spatial.SetWayPaving(way.Paved, way.OldRoad);
        }

        ref readonly var clock = ref FieldClock(world);
        _spatial.SetOutdoorNightAmbient(clock.Moon);
        _spatial.UpdateAutumnLeaves(clock.Season);
        string? visualSeason = TownView.SeasonOverride ?? clock.Season;
        _spatial.UpdateFieldGroundSeason(visualSeason);
        _spatial.SetRegionalBackdropSeason(visualSeason);
        _spatial.SetCoastalTide(clock.Tide);
        _spatial.SetSeaMist(_seaMist);
        _spatial.SetSkyMoon(world.MoonCycleDay, clock.Hour);
        float rain = visualSeason?.EndsWith("summer", StringComparison.Ordinal) == true ? 1f : 0f;
        Color groundTint = clock.GroundTint;
        if (_way >= 0 && _waySea && clock.Tint.R > clock.Tint.G)
        {
            // Let direct sunlight supply the warm edge while the ambient ground stays closer to neutral.
            float value = 0.2126f * groundTint.R + 0.7152f * groundTint.G + 0.0722f * groundTint.B;
            groundTint = groundTint.Lerp(new Color(value, value, value), 0.55f);
        }
        // Keep boat steering and position-dependent UI current even when the viewport reuses its last frame.
        bool stageOnIdle = _sea || rebuilt || visualStateChanged;
        if (!_spatial.BeginFrame(-_camera, 1f, groundTint, clock.Hour, delta, rain, stageOnIdle))
        {
            return;
        }
        StageFieldActors(_spatial, world, clock.ActorTint, delta);
        StageFieldBeasts(_spatial, world, clock.Tint);
        StageSettledMonster(_spatial, clock.Tint);
        StageFieldWayNodes(_spatial);
        StageRoadPassers(_spatial, world, clock.ActorTint);
        StageTravelCamps(_spatial, world, clock.Tint, clock.Hour);
        StageMemorial(_spatial);
        UpdateSpatialLandmarks();
        _spatial.EndFrame();
    }

    private void UpdateSpatialLandmarks()
    {
        Explorer? explorer = _spatialLandmarks.Count == 0 || Peek ? null : _run?.Explorer;
        for (int i = 0; i < _spatialLandmarks.Count; i++)
        {
            (FieldSite site, Node3D model, bool shown) = _spatialLandmarks[i];
            bool visible = Peek || (explorer is not null && explorer.Sites[site.Id] >= SiteKnowledge.Found);
            if (visible != shown)
            {
                model.Visible = visible;
                _spatialLandmarks[i] = (site, model, visible);
            }
        }
    }

    private void BuildSpatial(CampaignWorld world, TownSpatialView spatial)
    {
        PrepareTerrainRoadSegments();
        bool onWay = _way >= 0;
        Texture2D? fromTile = null;
        Texture2D? toTile = null;
        Terrain? fromBiome = null;
        Terrain? toBiome = null;
        Vector2 bearing = Vector2.Right;
        Terrain biome = onWay && _wayCliffDetour ? Terrain.Mountain : world.RegionData(_region).Terrain;
        bool riverWay = false;
        bool marshWay = false;
        if (onWay)
        {
            Region from = world.RegionData(_wayFrom);
            Region to = world.RegionData(_wayTo);
            WildDef wild = world.WildOf(world.Ways[_way]);
            biome = Enum.TryParse(wild.Ground, ignoreCase: true, out Terrain terrain) ? terrain : Terrain.Plain;
            riverWay = _wayRiver;
            marshWay = wild.Id.Name == "marsh";
            bearing = new Vector2(to.Position.X - from.Position.X, to.Position.Y - from.Position.Y);
            fromBiome = from.Terrain;
            toBiome = to.Terrain;
            fromTile = _ground?.Tile(from.Terrain.ToString().ToLowerInvariant());
            toTile = _ground?.Tile(to.Terrain.ToString().ToLowerInvariant());
        }

        Vector2 size = new(FieldWidth, FieldHeight);
        _spatialLandmarks.Clear();
        _spatialLandmarkBounds.Clear();
        _spatialExitRegions.Clear();
        _spatialLandingBoats.Clear();
        _spatialGatherModels.Clear();
        _spatialGatherSprites.Clear();
        _memorialModel = null;
        FieldRiverChannel? channel = _river ? new FieldRiverChannel(RiverX, RiverHalfAt) : null;
        FieldRelief? relief = _sea ? null :
            _mountainRelief ?? new FieldRelief(biome, Array.Empty<Vector2>(), 1f, TerrainClearance, channel,
                FindFujigamaRidge(world));
        Vector2 towardShore = !_sea && biome == Terrain.Coast && _seas.Count > 0
            ? _seas.MaxBy(bay => bay.Radii.LengthSquared()).Centre - size * 0.5f
            : Vector2.Zero;
        if (relief is not null && onWay && biome == Terrain.Forest)
        {
            ContentId fromId = world.RegionData(_wayFrom).Id;
            ContentId toId = world.RegionData(_wayTo).Id;
            bool fromBirchwood = fromId == ForestTrailBank.Birchwood && toId == ForestTrailBank.Dawnwood;
            if (fromBirchwood || fromId == ForestTrailBank.Dawnwood && toId == ForestTrailBank.Birchwood)
            {
                relief.ForestBank = new ForestTrailBank(_wayRoad, fromBirchwood, WayWidth);
            }
        }
        if (relief is not null && riverWay)
        {
            relief.TravelBank = new FieldTravelBank(_seas[0].Centre, _seas[0].Radii, _wayRoad);
        }
        spatial.PresentField(size, _tile, fromTile, toTile, bearing, _sea, biome, relief, fromBiome, toBiome, towardShore);
        if (!onWay && !_sea)
        {
            for (int i = 0; i < _roads.Count; i++)
            {
                Vector2[] road = _roads[i];
                DressFieldExit(spatial, _exits[i], (road[^1] - road[^2]).Normalized());
            }
        }

        for (int i = 0; i < _seas.Count; i++)
        {
            (Vector2 centre, Vector2 radii) = _seas[i];
            bool sideChannel = riverWay && i == 0;
            if (riverWay && i > 0)
            {
                var main = _seas[0];
                Vector2 outside = ((centre - main.Centre).Abs() + radii) / main.Radii;
                if (outside.LengthSquared() <= 0.98f)
                {
                    continue;
                }
            }
            bool shore = !sideChannel && (biome == Terrain.Coast || (radii.X >= 180f && !riverWay));
            Color water = sideChannel ? new Color("#406e67") : WaterColor;
            spatial.AddFieldPool(centre, radii, _waterTile, water, shore: shore, sideChannel: sideChannel, marsh: marshWay);
            if (shore)
            {
                Vector2 inland = (size * 0.5f - centre).Normalized();
                spatial.AddFieldSurf(centre, radii, coast: true);
                spatial.AddCoastalHeadland(centre, radii, inland, onWay, _spatialLandingBoats.Values);
            }
        }
        if (riverWay)
        {
            var basin = _seas[0];
            spatial.AddTravelChannelRiffle(basin.Centre + new Vector2(-size.X * 0.25f, basin.Radii.Y * 0.70f),
                new Vector2(1f, 0.12f).Normalized(), 17f);
            spatial.AddTravelChannelRiffle(basin.Centre + new Vector2(size.X * 0.23f, basin.Radii.Y * 0.56f),
                Vector2.Right, 13f);
            spatial.AddTravelChannelBank(_seas, _wayRoad, size.X, point => !NearRoad(point, 28f),
                point => Walkable(point) && !NearRoad(point, 33f)
                    && !_nodes.Exists(node => node.Feet.DistanceSquaredTo(point) < 21f * 21f));
            spatial.AddWetlandReeds(basin.Centre, basin.Radii, size.X, point => !NearRoad(point, 20f));
        }
        foreach ((Vector2 centre, Vector2 radii) in _mud)
        {
            spatial.AddFieldPool(centre, radii, _ground?.Tile("marsh"), new Color("#66513f"), muddy: true);
        }

        if (channel is not null)
        {
            var river = new Vector2[121];
            for (int i = 0; i < river.Length; i++)
            {
                float y = (i - 30) * 10f;
                river[i] = new Vector2(RiverX(y), y);
            }
            spatial.AddFieldRiver(river, channel, WaterColor, point => !NearRoad(point, 35f));
            spatial.AddRiverBankGroundcover(channel, size.Y, point =>
                !NearRoad(point, 22f) && !_solid.Exists(rect => rect.Grow(7f).HasPoint(point)));
            spatial.AddRiverReeds(river, channel, point => !NearRoad(point, 31f));
            if (world.RegionData(_region).Culture.Name is "cheonwon" or "hanmoe" or "garam_thrones" or "amanagi")
            {
                spatial.AddRiverBamboo(river, channel, point => !NearRoad(point, 39f) && !_solid.Exists(rect => rect.Grow(9f).HasPoint(point)));
            }
            AddUpstreamRiffle(spatial);
            foreach (Vector2 bridge in _bridges)
            {
                spatial.AddFieldBridge(RiverBridgeAt(bridge));
            }
            spatial.AddFieldBridgeWakes(channel);
        }

        if (onWay)
        {
            Way way = world.Ways[_way];
            float width = 4f + way.Worn * 0.009f;
            spatial.AddFieldRoad(_wayRoad, width, world.IsRoad(_wayFrom, _wayTo), true, span: WayWidth);
            DressFieldExit(spatial, _exits[0], (_wayRoad[0] - _wayRoad[1]).Normalized());
            DressFieldExit(spatial, _exits[1], (_wayRoad[^1] - _wayRoad[^2]).Normalized());
            if (_wayCliffs)
            {
                spatial.AddMountainPassScenery(_mountainRelief!, WayWidth);
            }
        }
        else
        {
            for (int i = 0; i < _roads.Count; i++)
            {
                bool highway = _roadIsHighway[i];
                Vector2[] road = RegionalRoadPath(i);
                Exit exit = _exits[i];
                Vector2 beyond = FieldRelief.ContinueRoad(road[^1], road[^2]);
                bool extend = !exit.ToSea && (_seas.Count == 0 || Shore(road[^1], beyond, bayOnly: true) == beyond);
                spatial.AddFieldRoad(road, highway ? 11f : 6f, highway, false, extend);
            }
            if (_hasTown)
            {
                if (_roads.Count > 1)
                {
                    spatial.AddFieldGateApron(_gate);
                }
                spatial.AddFieldTown(_townPieces, _townAt, _gate, world.Content.TownStyleOf(world.RegionData(_region).Culture));
            }
        }

        if (!onWay && biome == Terrain.Mountain)
        {
            spatial.AddMountainRidge(new Vector2(-100f, -8f), FieldWidth + 200f, foreground: false);
        }
        foreach (FieldSite site in _sites)
        {
            ContentId? landmark = world.LandmarkOf(world.Sites[site.Id])?.Id;
            Node3D? model = site.Cave ? spatial.AddFieldCave(site.Feet, SiteFacingRoad(site.Feet),
                    world.KindOf(world.Sites[site.Id]).Id.Name, TownGround.Hash(site.Id, _region, world.Seed), keepMouthInView: true)
                : site.Cascade ? spatial.AddCascadeLandmark(site.Feet)
                : spatial.AddFieldSite(site.Piece, site.Feet, site.Hit.Size.X, SiteFacingRoad(site.Feet),
                    TownGround.Hash(site.Id, _region, world.Seed),
                    oldTower: site.OldTower,
                    fujigamaLanternRoad: landmark == FujigamaLanternRoad,
                    saltMirror: site.SaltMirror);
            if (model is not null)
            {
                _spatialLandmarks.Add((site, model, model.Visible));
                _spatialLandmarkBounds.Add(site.Id, TownSpatialView.SiteClickVolume(model));
            }
        }
        foreach (WayNode node in _nodes)
        {
            uint key = TownGround.Hash((int)node.Feet.X, (int)node.Feet.Y, world.Seed);
            if (spatial.AddWayGatherModel(node.Look, node.Feet, key, node.Water) is { } model)
            {
                model.Visible = !node.Used;
                _spatialGatherModels.Add(node, model);
            }
            else
            {
                _spatialGatherSprites.Add(node);
            }
        }

        // The clearing belongs to the road. Its camp can appear or empty while the landscape stays in place.
        Vector2? campClearing = onWay && !_waySea ? CampPos : null;

        bool ClearForDecoration(Vector2 at)
        {
            if (campClearing is { } clearing)
            {
                Vector2 fromCamp = at - clearing;
                if (Mathf.Abs(fromCamp.X) < 59f && Mathf.Abs(fromCamp.Y) < 42f)
                {
                    return false;
                }
            }
            foreach (WayNode node in _spatialGatherModels.Keys)
            {
                if (node.Feet.DistanceSquaredTo(at) < 31f * 31f)
                {
                    return false;
                }
            }
            return true;
        }

        if (!_sea && (_waySea || !onWay && biome == Terrain.Coast))
        {
            Vector2[] route = onWay ? _wayRoad : Array.Empty<Vector2>();
            foreach ((Vector2 centre, Vector2 radii) in _seas)
            {
                if (radii.X >= 180f)
                {
                    spatial.AddCoastalGroundcover(centre, radii, (size * 0.5f - centre).Normalized(),
                        world.Seed, CanPlaceCoastalPlant);
                }
            }

            if (onWay && biome == Terrain.Coast)
            {
                spatial.AddCoastalPathGrass(route, world.Seed ^ (ulong)_way,
                    at => CanPlaceCoastalPlant(at) && !IsWater(at));
            }

            bool CanPlaceCoastalPlant(Vector2 at)
            {
                if (!Walkable(at) || !ClearForDecoration(at)
                    || _exits.Exists(exit => exit.Point.DistanceSquaredTo(at) < 38f * 38f))
                {
                    return false;
                }
                if (!onWay)
                {
                    return !NearRoad(at, 21f);
                }
                for (int i = 1; i < route.Length; i++)
                {
                    if (Geometry2D.GetClosestPointToSegment(at, route[i - 1], route[i]).DistanceSquaredTo(at) < 23f * 23f)
                    {
                        return false;
                    }
                }
                return true;
            }
        }

        if (!onWay || biome != Terrain.Mountain)
        {
            bool inlandOutcrop = !onWay && _hasTown && biome is (Terrain.Desert or Terrain.Hills or Terrain.Mountain);
            float landmarkTownMargin = inlandOutcrop ? 110f : 165f;
            spatial.AddBiomeLandmarks(biome, size, onWay ? _wayRoad : Array.Empty<Vector2>(), bearing,
                !onWay && _hasTown ? _townAt : null,
                point => TerrainClearance(point, landmarkTownMargin) >= 0.96f && !IsWater(point) && ClearForDecoration(point));
        }
        if (onWay && biome == Terrain.Hills)
        {
            spatial.AddFoothillVerges(_wayRoad, world.Seed ^ (ulong)_way, point =>
                Walkable(point) && !NearRoad(point, 24f) && ClearForDecoration(point));
        }
        IReadOnlyList<GroundArt.Decoration> decor = campClearing.HasValue || _spatialGatherModels.Count > 0
            ? _decor.Where(piece => ClearForDecoration(piece.Feet)).ToArray() : _decor;
        spatial.AddFieldNature(decor, biome, towardShore);
        spatial.AddFieldUnderstory(decor);
        spatial.AddTerrainDetails(biome, _decor);
    }

    private void DressFieldExit(TownSpatialView view, Exit exit, Vector2 outward)
    {
        if (!exit.ToSea)
        {
            view.AddFieldMilestone(exit.Point, outward);
            _spatialExitRegions.Add(exit.Region);
            return;
        }
        // The command target is the dry path. The model can extend past it to the first wet part of the bay.
        for (float radius = 4f; radius <= 36f; radius += 4f)
        {
            for (int fan = 0; fan < 5; fan++)
            {
                float turn = (fan % 2 == 0 ? 1f : -1f) * ((fan + 1) / 2) * 0.26f;
                Vector2 direction = outward.Rotated(turn);
                Vector2 shore = exit.Point + direction * radius;
                if (!IsInBay(shore))
                {
                    continue;
                }
                Vector2 mooring = shore + direction * 9f;
                Vector2 along = direction.Orthogonal();
                Vector2[] berths = { mooring + along * 12f, mooring - along * 12f, mooring, shore };
                Vector2 boat = berths.First(IsInBay);
                view.AddFieldLanding(exit.Point, shore, boat);
                _spatialLandingBoats.Add(exit.Region, boat);
                _spatialExitRegions.Add(exit.Region);
                return;
            }
        }
    }

    private bool HitFieldSite(FieldSite site, Vector2 ground, Vector2 screen)
    {
        if (!SpatialActive)
        {
            return site.Hit.Grow(4f).HasPoint(ground);
        }

        if (_spatialLandmarkBounds.TryGetValue(site.Id, out Aabb? bounds) && bounds is { } volume
            && _spatial!.HitsSiteVolume(screen, volume))
        {
            return true;
        }

        return _spatial!.TryProjectFieldGround(site.Feet, out Vector2 feet)
            && new Rect2(feet + site.Hit.Position - site.Feet, site.Hit.Size).Grow(4f).HasPoint(screen);
    }

    private Vector2 SiteFacingRoad(Vector2 feet)
    {
        float nearest = 160f * 160f;
        Vector2 outward = Vector2.Down;
        foreach (Vector2[] road in _roads)
        {
            for (int i = 1; i < road.Length; i++)
            {
                Vector2 toward = Geometry2D.GetClosestPointToSegment(feet, road[i - 1], road[i]) - feet;
                if (toward.LengthSquared() < nearest && toward.LengthSquared() > 16f)
                {
                    nearest = toward.LengthSquared();
                    outward = toward.Normalized();
                }
            }
        }
        return outward;
    }

    private void PrepareTerrainRoadSegments()
    {
        _terrainRoadSegments.Clear();
        if (_gateApproach is { } approach)
        {
            for (int i = 1; i < approach.Length; i++)
            {
                Add(approach[i - 1], approach[i]);
            }
        }

        for (int index = 0; index < _roads.Count; index++)
        {
            Vector2[] road = _roads[index];
            for (int i = 1; i < road.Length; i++)
            {
                Add(road[i - 1], road[i]);
            }
            // Grade beyond walkable endpoints so the visible trail still meets the surrounding terrain.
            if (_way >= 0)
            {
                Add(road[0], FieldRelief.ContinueRoad(road[0], road[1]));
            }
            if (_way >= 0 || !_exits[index].ToSea)
            {
                Add(road[^1], FieldRelief.ContinueRoad(road[^1], road[^2]));
            }
        }

        IndexTerrainRoadSegments();

        void Add(Vector2 start, Vector2 end)
        {
            Vector2 direction = end - start;
            // Keep a small margin beyond the actual falloff so float rounding at the edge cannot alter grading.
            var bounds = new Rect2(start.Min(end), direction.Abs()).Grow(TerrainRoadReach + 1f);
            _terrainRoadSegments.Add(new ClearanceSegment(start, direction, direction.LengthSquared(), bounds));
        }
    }

    private void IndexTerrainRoadSegments()
    {
        if (_terrainRoadSegments.Count == 0)
        {
            _terrainRoadSize = Vector2I.Zero;
            return;
        }

        Rect2 firstBounds = _terrainRoadSegments[0].Bounds;
        Vector2I lower = TerrainRoadCell(firstBounds.Position);
        Vector2I upper = TerrainRoadCell(firstBounds.End);
        foreach (ClearanceSegment segment in _terrainRoadSegments)
        {
            lower = lower.Min(TerrainRoadCell(segment.Bounds.Position));
            upper = upper.Max(TerrainRoadCell(segment.Bounds.End));
        }

        _terrainRoadOrigin = lower;
        _terrainRoadSize = upper - lower + Vector2I.One;
        int count = _terrainRoadSize.X * _terrainRoadSize.Y;
        if (_terrainRoadCells.Length < count)
        {
            _terrainRoadCells = new List<int>?[count];
        }
        else
        {
            for (int i = 0; i < count; i++)
            {
                _terrainRoadCells[i]?.Clear();
            }
        }

        // Store the existing expanded bounds in each intersecting cell. Queries still test the exact bounds.
        for (int i = 0; i < _terrainRoadSegments.Count; i++)
        {
            Rect2 segment = _terrainRoadSegments[i].Bounds;
            Vector2I first = TerrainRoadCell(segment.Position) - _terrainRoadOrigin;
            Vector2I last = TerrainRoadCell(segment.End) - _terrainRoadOrigin;
            for (int y = first.Y; y <= last.Y; y++)
            {
                for (int x = first.X; x <= last.X; x++)
                {
                    (_terrainRoadCells[y * _terrainRoadSize.X + x] ??= new List<int>()).Add(i);
                }
            }
        }
    }

    private static Vector2I TerrainRoadCell(Vector2 point) =>
        new(Mathf.FloorToInt(point.X / TerrainRoadCellSize), Mathf.FloorToInt(point.Y / TerrainRoadCellSize));

    private float TerrainRoadDistanceSquared(Vector2 at)
    {
        const float maxDistance = TerrainRoadReach * TerrainRoadReach;
        Vector2I cell = TerrainRoadCell(at) - _terrainRoadOrigin;
        if ((uint)cell.X >= (uint)_terrainRoadSize.X || (uint)cell.Y >= (uint)_terrainRoadSize.Y
            || _terrainRoadCells[cell.Y * _terrainRoadSize.X + cell.X] is not { } candidates)
        {
            return maxDistance;
        }

        float search = maxDistance;
        foreach (int index in candidates)
        {
            ClearanceSegment segment = _terrainRoadSegments[index];
            if (!segment.Bounds.HasPoint(at))
            {
                continue;
            }

            Vector2 nearest = segment.LengthSquared > 0.0001f
                ? segment.Start + segment.Direction * Mathf.Clamp((at - segment.Start).Dot(segment.Direction) / segment.LengthSquared, 0f, 1f)
                : segment.Start;
            search = Mathf.Min(search, nearest.DistanceSquaredTo(at));
        }
        return search;
    }

    private float TerrainClearance(Vector2 at) => TerrainClearance(at, 165f);

    private float TerrainClearance(Vector2 at, float townMargin)
    {
        float clearance = _hasTown ? at.DistanceTo(_townAt) - townMargin : float.PositiveInfinity;
        if (_river)
        {
            clearance = Mathf.Min(clearance, Mathf.Abs(at.X - RiverX(at.Y)) - RiverHalfAt(at.Y) - 16f);
        }
        foreach ((Vector2 centre, Vector2 radii) in _seas)
        {
            clearance = Mathf.Min(clearance, ShoreClearance(centre, radii));
        }
        foreach ((Vector2 centre, Vector2 radii) in _mud)
        {
            clearance = Mathf.Min(clearance, ShoreClearance(centre, radii));
        }
        foreach (FieldSite site in _sites)
        {
            clearance = Mathf.Min(clearance, at.DistanceTo(site.Feet) - (site.SaltMirror ? 84f : 49f));
        }
        foreach (Exit exit in _exits)
        {
            clearance = Mathf.Min(clearance, at.DistanceTo(exit.Point) - 32f);
        }
        if (clearance <= 0f)
        {
            return 0f;
        }

        clearance = Mathf.Min(clearance, Mathf.Sqrt(TerrainRoadDistanceSquared(at)) - RoadClearanceMargin);
        return Mathf.SmoothStep(0f, TerrainBlendMargin, clearance);

        float ShoreClearance(Vector2 centre, Vector2 radii)
        {
            float relativeDistance = ((at - centre) / radii).Length();
            return (relativeDistance - 1f) * Mathf.Min(radii.X, radii.Y) - 12f;
        }
    }

    private Action?[] _flatDecorationDrawers = Array.Empty<Action>();
    private Vector2 _flatDecorationOffset;

    private void OrderFlatDecorations(List<(float Y, Action Draw)> order, Vector2 offset)
    {
        if (SpatialActive || _ground is not { } ground)
        {
            return;
        }

        _flatDecorationOffset = offset;
        if (_flatDecorationDrawers.Length != _decor.Count)
        {
            _flatDecorationDrawers = new Action?[_decor.Count];
        }

        const float margin = 40f;
        float left = _camera.X - margin;
        float right = _camera.X + Width + margin;
        float top = _camera.Y - margin;
        float bottom = _camera.Y + Height + margin * 2f;
        // Both field layouts keep the list sorted by the feet of the decorations.
        int first = 0;
        int end = _decor.Count;
        while (first < end)
        {
            int middle = first + (end - first) / 2;
            if (_decor[middle].Feet.Y <= top)
            {
                first = middle + 1;
            }
            else
            {
                end = middle;
            }
        }

        for (int i = first; i < _decor.Count; i++)
        {
            GroundArt.Decoration piece = _decor[i];
            if (piece.Feet.Y >= bottom)
            {
                break;
            }
            if (piece.Feet.X <= left || piece.Feet.X >= right)
            {
                continue;
            }
            order.Add((piece.Feet.Y, _flatDecorationDrawers[i] ??= PrepareFlatDecoration(ground, piece)));
        }
    }

    private void AddUpstreamRiffle(TownSpatialView spatial)
    {
        for (float y = FieldHeight * 0.38f; y > 40f; y -= 24f)
        {
            Vector2 plunge = new(RiverX(y), y);
            if (!NearRoad(plunge, 34f) && !_bridges.Exists(bridge => bridge.DistanceTo(plunge) < 58f))
            {
                var downhill = new Vector2(RiverX(y + 6f) - RiverX(y - 6f), 12f);
                spatial.AddRiverRiffle(plunge, downhill.Normalized(), RiverHalfAt(y));
                return;
            }
        }
    }

    private void StageFieldBeasts(TownSpatialView view, CampaignWorld world, Color tint)
    {
        if (_way < 0 || _wildArt is null)
        {
            return;
        }

        WildDef kind = world.WildOf(world.Ways[_way]);
        foreach (WayBeast beast in _beasts)
        {
            if (!TrySpatialBeastPiece(_wildArt, kind, beast, out TownPiece piece))
            {
                continue;
            }

            view.AddSprite(_wildArt.Sheet, piece.Source, beast.Pos, BeastSpriteOffset(beast, piece),
                tint * BeastTint(beast), beast.FaceLeft != _wildArt.FacesLeft);
        }
    }

    private void StageFieldActors(TownSpatialView view, CampaignWorld world, Color tint, float delta)
    {
        _stagedFieldActors.Clear();
        if (_run?.Hero is not { } hero)
        {
            return;
        }
        if (_sea)
        {
            Vector3 deck = view.MoveTravellerBoat(_hero, _time, delta, _boatWakeStrength * (world.IsNight ? 0.55f : 1f));
            var (sheet, source) = FieldPersonArt(world, hero.Culture, hero, walked: 0f, moving: false);
            if (sheet is not null)
            {
                view.AddBoatPassenger(sheet, source, deck, tint, ProjectFacing(hero.Id, 0, _fieldHeading).Left);
            }
            return;
        }

        if (_sprites is null)
        {
            return;
        }

        int follower = 0;
        foreach (Character person in VisualFollowers(world, hero))
        {
            int index = Math.Min(_trail.Count - 1, ++follower * 4);
            if (index < 0)
            {
                break;
            }

            Vector2 feet = _trail[index];
            Vector2 heading = _way >= 0 || index + 1 >= _trail.Count ? _fieldHeading
                : _trail[Math.Max(0, index - 1)] - feet;
            AddActor(person, follower, feet, heading, _walked + follower * 3);
        }
        AddActor(hero, 0, _hero, _fieldHeading, _walked);

        void AddActor(Character person, int slot, Vector2 feet, Vector2 heading, float walked)
        {
            (bool left, bool rear) = ProjectFacing(person.Id, slot, heading);
            var (sheet, source) = FieldPersonArt(world, person.Culture, person, walked, _moving, rear);
            if (sheet is null)
            {
                return;
            }
            view.AddContact(feet, field: true, scale: PersonScale);
            view.AddSprite(sheet, source, feet, PersonSpriteOffset, tint, left,
                markOcclusion: person.Id == hero.Id, pixelSize: PersonScale);
            _stagedFieldActors.Add(person.Id);
        }

        (bool Left, bool Rear) ProjectFacing(int person, int slot, Vector2 heading)
        {
            Vector2 direction = view.FieldDirection(heading.Normalized());
            var remembered = _fieldSpriteFacings[slot];
            (bool left, bool rear) = (remembered.Person == person ? remembered.Facing : null) ?? (_faceLeft, false);
            var facing = ProjectedSpriteFacing.Resolve(direction.X, direction.Y, left, rear);
            _fieldSpriteFacings[slot] = (person, facing);
            return facing;
        }
    }

    private Vector2 FieldScreenDirection(Vector2 direction) =>
        SpatialActive ? _spatial!.FieldDirection(direction) : direction;

    private Vector2 FieldPoint(Vector2 world, Vector2 offset) =>
        SpatialActive ? _spatial!.GroundToView(world) : world + offset;

    private float FieldDepth(Vector2 world) =>
        SpatialActive ? _spatial!.GroundToView(world).Y : world.Y;

    private Vector2 FieldWorld(Vector2 screen) =>
        SpatialActive ? _spatial!.FieldPointer(screen) : screen + _camera;
}
