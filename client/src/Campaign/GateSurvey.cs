using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

// Field and town use the same units in space, but the depth axis is
// stretched in both grids. Turn the two axes after applying that stretch.
// The tile centre of a walker is four pixels below the centre of the lintel.
internal sealed partial record GateSurvey(TownPlan Plan, ulong Stamp, Vector2I Arch, Vector2I Inward,
    Vector2 Landing, Vector2 Centre, float Span, Vector2 FieldFoot)
{
    public Vector2 Front => ToField(Centre);
    public bool South => Inward == Vector2I.Up;
    public float WallPitch => TownGround.Tile * (South ? 1f : TownSpatialView.DepthScale);
    public int[] Occupancy { get; init; } = [];
    public List<TownSpatialView.Prop> Crops { get; init; } = new();
    internal Dictionary<TownSpatialView.Prop, TownSpatialView.Prop?>? RoadsideBeds { get; init; }
    public TownSpatialView.GateFork Fork { get; } = new();
    // Shared by the walking grid, ground, scenery, wall and roof meshes.
    internal Rect2 GateWard { get; init; }
    // The first straight run of masonry can fit beside an obstacle that
    // would cut off a whole block behind it. Keep the opening in the middle.
    internal Rect2 GateFrontage { get; init; }
    internal bool InGateWard(Vector2 townPoint, float margin = 0f) =>
        GateWard.Grow(-margin).HasPoint(ToField(townPoint));
    internal IReadOnlyList<TownSpatialView.Building> Buildings { get; set; } = [];
    internal List<(TownLot? Lot, string? Venue)> Lots { get; } = [];
    internal (TownLot Lot, Rect2 Bounds)? TrainingYard { get; set; }
    internal Vector2? RackFoot { get; init; }

    internal bool ApproachesGate(Vector2 townPoint)
    {
        var point = ToField(townPoint);
        return point.Y >= Front.Y + 6f && point.Y <= FieldFoot.Y + 100f
            && Mathf.Abs(point.X - FieldFoot.X) <= 200f;
    }

    // Keep the first fields beyond both bends of the junction. The town
    // and the regional road use the same clipped beds inside this span.
    internal const float ForkHalfWidth = 384f;
    internal const float ForkDepth = 220f;

    internal bool BesideApproach(Rect2 bed)
    {
        Vector2 centre = ToField(bed.GetCenter());
        Vector2 half = (ToField(bed.Position) - centre).Abs();
        return centre.Y + half.Y > Front.Y + 6f && centre.Y - half.Y <= FieldFoot.Y + ForkDepth
            && Mathf.Abs(centre.X - FieldFoot.X) - half.X <= ForkHalfWidth;
    }

    public static bool IsSideOpening(TownPlan plan, int x, int y)
    {
        return plan.InBounds(x, y) && plan[x, y] == TownTile.Gate && !Edge(x - 1) && !Edge(x + 1);

        bool Edge(int col) => plan.InBounds(col, y)
            && plan[col, y] is TownTile.Wall or TownTile.Tower or TownTile.Gate;
    }

    public Vector2 ToField(Vector2 townPoint) => FieldFoot + Turn(townPoint - Landing, Inward.X);
    public Vector2 ToTown(Vector2 fieldPoint) => Landing + Turn(fieldPoint - FieldFoot, -Inward.X);

    private static Vector2 Turn(Vector2 difference, int side) => side == 0 ? difference
        : new(difference.Y * (side * TownSpatialView.DepthScale), -difference.X * (side / TownSpatialView.DepthScale));
}

public partial class TownView
{
    internal Func<CampaignRun, int, GateSurvey?>? StreetApproach { private get; set; }
    private GateSurvey? _streetSurvey;

    // Do not bring scenery from a previous journey, construction layout or
    // a different landing into the street (including a saved indoor visit).
    private void ResolveStreetSurvey()
    {
        _streetSurvey = _roadGate is { } gate && StreetApproach?.Invoke(_run!, _region) is { } survey
            && gate == (survey.Arch, survey.Inward) && ReferenceEquals(survey.Plan, _plan)
            && survey.Stamp == _signature ? survey : null;
    }

    internal static (TownPlan, ulong, string?) GateStamp(CampaignWorld world, int region)
    {
        var plan = world.TownPlanOf(region);
        return (plan, Signature(plan), SeasonOverride ?? world.CurrentSeason?.Id);
    }

    internal Texture2D? GateFloor(GateSurvey survey, CampaignWorld world)
    {
        TownPlan plan = survey.Plan;
        if (_groundStamp is not { } stamp || !ReferenceEquals(stamp.Plan, plan)
            || stamp.Season != (SeasonOverride ?? world.CurrentSeason?.Id)
            || stamp.Signature != Signature(plan) || !GroundCurrent(stamp, survey.Occupancy)
            || _ground!.GetWidth() != plan.Width * Tile || _ground.GetHeight() != plan.Height * Tile) return null;
        return _ground;
    }

    // Use the same walkability rules as the arriving player. No venue entry,
    // conversations, roster, ambient rolls or first-visit flags during survey.
    internal static GateSurvey? SurveyGate(CampaignRun run, int region, Vector2 foot, Rect2 ward,
        Func<GateSurvey, GateSurvey> fitWard)
    {
        var world = run.World;
        TownPlan plan = world.TownPlanOf(region);
        var style = world.Content.TownStyleOf(world.RegionData(region).Culture);
        if (!plan.Walled || style?.Roof != "curved_tile") return null;
        bool south = false;

        var layout = new TownView { _plan = plan, _defs = world.StructureList, _run = run, _region = region };
        try
        {
            layout.LayoutStreetTiles(plan);
            if (layout.LandGate() is not { } gate) return null;
            // A south gate is the street's low lintel. It spans a horizontal
            // run of tiles and has no quarter turn or stretch along the wall.
            south = gate.Inward == Vector2I.Up;
            if (south && style.Wall is "hedge" or "thorn" or "reed" or "wagon" or "wreck" or "palisade") return null;
            if (!IsGate(gate.Arch)) return null;
            Vector2I across = south ? Vector2I.Right : Vector2I.Down;
            Vector2I first = gate.Arch, last = gate.Arch;
            while (IsGate(first - across)) first -= across;
            while (IsGate(last + across)) last += across;
            if (!IsWall(first - across) || !IsWall(last + across)) return null;
            int tiles = (last - first).X + (last - first).Y + 1;
            if (tiles > (south ? 5 : 3)) return null;

            if (IsGate(first - across * 2) || IsGate(last + across * 2)) return null;
            Vector2 centre = ((Vector2)(first + last) + Vector2.One) * (Tile * .5f);
            var survey = new GateSurvey(plan, Signature(plan), gate.Arch, gate.Inward, TileCentre(gate.Arch - gate.Inward),
                centre, tiles * Tile * (south ? 1f : TownSpatialView.DepthScale), foot) { Occupancy = layout._occupancy, GateWard = ward };
            // Dress the same public plots with the same local seed as the
            // street. Keep native lot coordinates right through crop batching.
            layout.LoadAmbience();
            layout._sheets = TownSheets.For(world.RegionData(region).Culture.Name) ?? TownSheets.For("cheonwon");
            layout._roadGate = gate;
            if (layout._sheets == null)
                layout.Dress(plan, world.Seed * 977 + (ulong)region);
            else
                layout.LayOut(rosterOnly: true);
            Vector2 landing = layout.RoadLanding(2);
            survey.Buildings = layout.SpatialBuildings("curved_tile", landing, survey.Lots);
            // This open lot is furniture in town. It must keep its ground
            // before the field looks for space to compress a distant row.
            if (layout._placed.Find(static p => p.SpatialProp == "sq_yard")?.Lot is { } yard)
                survey.TrainingYard = (yard, layout.SpatialLotBounds(yard));
            survey.RequestedDepth = survey.MeasureFirstStreet();
            survey = fitWard(survey);
            layout.SurveyHostStep(survey);
            var furniture = layout.SpatialProps(landing).ToArray();
            survey.CollectGateFurniture(furniture);
            foreach (var prop in furniture)
                if (prop.Lot == null && prop.IsCrop && survey.BesideApproach(prop.Bed))
                    survey.Crops.Add(prop);
            return survey;
        }
        finally { layout.Free(); }

        bool IsGate(Vector2I p) => south
            ? plan.InBounds(p.X, p.Y) && plan[p.X, p.Y] == TownTile.Gate && !GateSurvey.IsSideOpening(plan, p.X, p.Y)
            : GateSurvey.IsSideOpening(plan, p.X, p.Y);
        bool IsWall(Vector2I p) => plan.InBounds(p.X, p.Y) && plan[p.X, p.Y] is TownTile.Wall or TownTile.Tower;
    }
}

public partial class FieldView
{
    internal Func<GateSurvey, CampaignWorld, Texture2D?>? ReadGateFloor { get; set; }

    private Rect2 TownFootprint => new(_townAt.X - 124, _townAt.Y - 70, 248, 92);
    private int _pierStart = -1;
    private GateSurvey? _landingSurvey;

    internal GateSurvey? LandingFor(CampaignRun run, int region) =>
        (_run == run || _run == null && HasOpeningLandscape(run, region))
            && _region == region && UseSpatial && !_spatialDirty && !OnWay && !Peek
            && _hasTown && !_sea ? _spatial?.SurveyedGate : null;

    // Stand on the same stone whether the hero started here, walked in
    // from a road, or stepped back outside. Water and terrain still take
    // priority in RegionalArrival. Leave the flat view at its own entrance.
    private GateSurvey? ReadLanding(bool rebuild = false)
    {
        if (OnWay || !_hasTown || _sea || _pierStart <= 0) return null;
        var survey = UseSpatial && !Peek
            ? TownView.SurveyGate(_run!, _region, GateApproachFoot, TownFootprint, s => FitGateWard(s, rebuild)) : null;
        // Roads and sites are final, but OpenField has not restored a saved
        // walk or escort yet. Validate them against the actual passage, not
        // the temporary 48-unit notch that was used to generate the roads.
        _solid[_pierStart - 1] = survey?.GateWard ?? TownFootprint;
        float centre = survey?.Front.X ?? _gate.X;
        float span = survey?.Span ?? 48f;
        float face = survey?.GateFrontage.End.Y ?? _gate.Y + 2f;
        float back = _gate.Y - 12f;
        float left = survey?.GateFrontage.Position.X ?? TownFootprint.Position.X;
        float right = survey?.GateFrontage.End.X ?? TownFootprint.End.X;
        float east = centre + span * .5f;
        _solid[_pierStart] = new(left, back, centre - span * .5f - left, face - back);
        _solid[_pierStart + 1] = new(east, back, right - east, face - back);
        return survey;
    }

    // Only crop clipping requires the terrain installed by PresentField.
    private GateSurvey? MeasureGate()
    {
        if (OnWay || !_hasTown || _sea || Peek || _pierStart < 0) return null;
        var survey = _landingSurvey;
        if (survey != null)
        {
            // Keep the original beds for a rebuild after a new road or
            // waterline. Clipping a second time would shrink the same lot.
            var beds = new List<TownSpatialView.Prop>(survey.Crops.Count);
            var clipped = new Dictionary<TownSpatialView.Prop, TownSpatialView.Prop?>(survey.Crops.Count);
            foreach (var bed in survey.Crops)
            {
                clipped[bed] = RoadsidePlot(survey, bed);
                if (clipped[bed] is { } plot) beds.Add(plot);
            }
            survey = survey with { Crops = beds, RoadsideBeds = clipped, RackFoot = SharedRackFoot(survey) };
        }
        return survey;
    }

    private TownSpatialView.Prop? RoadsidePlot(GateSurvey survey, TownSpatialView.Prop plot)
    {
        Rect2 bed = plot.Bed;
        Vector2 centre = survey.ToField(bed.GetCenter());
        Vector2 half = (survey.ToField(bed.Position) - centre).Abs();
        // Outside the town the routes fan out sooner. Keep the largest
        // contiguous rectangle of furrows beside a fork. Use the terrain's
        // segment index, not a search along every road for each crop row.
        const int cells = 5;
        Vector2 step = bed.Size / cells;
        Vector2 radius = half / cells;
        float clearance = 14f + radius.Length();
        int best = 0;
        Rect2 kept = default;
        Span<int> heights = stackalloc int[cells];
        heights.Clear();
        for (int y = 0; y < cells; y++)
        for (int x = 0; x < cells; x++)
        {
            Vector2 at = survey.ToField(bed.Position + step * new Vector2(x + .5f, y + .5f));
            if (at.Y - radius.Y < survey.Front.Y + 6f || IsWater(at)
                || TerrainRoadDistanceSquared(at) < clearance * clearance
                || !FlatPlotCell(new Rect2(at - radius, radius * 2f).Grow(1f)))
            {
                heights[x] = 0;
                continue;
            }
            int rows = ++heights[x];
            for (int first = x; first >= 0 && (rows = Math.Min(rows, heights[first])) >= 2; first--)
            {
                int width = x - first + 1;
                if (width < 2 || width * rows <= best) continue;
                best = width * rows;
                kept = new Rect2(bed.Position + new Vector2(first, y - rows + 1) * step,
                    new Vector2(width, rows) * step);
            }
        }
        if (best < 6) return null;
        return best == cells * cells ? plot : plot with { Lot = kept.Grow(2.9f) };
    }

    private bool FlatPlotCell(Rect2 cell)
    {
        foreach (var rect in _solid) if (rect.Intersects(cell)) return false;
        foreach (var post in _townLights) if (cell.HasPoint(post.Feet)) return false;
        for (int i = 0; i < 4; ++i)
        {
            Vector2 corner = cell.Position + new Vector2(i % 2, i / 2) * cell.Size;
            if (IsWater(corner) || !_spatial!.OnLevelSoil(corner)) return false;
        }
        return true;
    }

    internal void RefreshGate()
    {
        if (OnWay || !_hasTown || Peek) return;
        _landingSurvey = ReadLanding(rebuild: true);
        _spatialDirty = true;
    }

    internal void ShareGateFloor(TownView town, CampaignWorld world) =>
        _spatial?.ApproachGround(town, world);
}

internal sealed partial class TownSpatialView
{
    internal bool OnLevelSoil(Vector2 point) => Mathf.Abs(FieldSurfaceLevel(point)) < .03f;

    internal bool HasScaledGate => _fieldSurvey != null;
    internal GateSurvey? SurveyedGate => _fieldSurvey;
    private GateSurvey? _fieldSurvey;
    private Texture2D? _approachPaint;
    private string? _approachSeason;
    private int _approachTick = -1;

    internal void SurveyField(GateSurvey? survey, CampaignWorld world, int region, Texture2D? ready)
    {
        // PresentField has just installed a fresh terrain material. Its samplers
        // already belong to the new region (or to both ends of a journey).
        CancelFirstPaving();
        _fieldSurvey = survey;
        survey?.Fork.Clear();
        _displayedGateFeet = null;
        _approachPaint = null;
        _approachSeason = TownView.SeasonOverride ?? world.CurrentSeason?.Id;
        _approachTick = -1;
        if (survey == null || _gateTerrain == null) return;
        if (ready != null)
        {
            SetGateGround(survey, ready);
            _approachPaint = ready;
            _approachTick = world.Tick;
        }
        else PaintFirstStreet(survey, world, region, _approachSeason);
    }

    // A column or a captive can wait at the gates without ever warming
    // the street. Keep their visible ground in season too.
    internal void UpdateGateSeason(CampaignWorld world, int region, string? season)
    {
        if (_gateTerrain == null || _fieldSurvey is not { } survey) return;
        if (_approachSeason == season)
        {
            BindFirstPaving(survey);
            return;
        }
        CancelFirstPaving();
        _approachSeason = season;
        _approachPaint = null;
        _approachTick = -1;
        PaintFirstStreet(survey, world, region, season);
    }

    internal void ApproachGround(TownView town, CampaignWorld world)
    {
        if (_fieldSurvey is not { } survey || _gateTerrain == null
            || (_approachPaint != null && _approachTick == world.Tick
                && _approachSeason == (TownView.SeasonOverride ?? world.CurrentSeason?.Id))) return;
        _approachTick = world.Tick;
        Texture2D? floor = town.GateFloor(survey, world);
        if (floor == null || ReferenceEquals(floor, _approachPaint)) return;
        _approachSeason = TownView.SeasonOverride ?? world.CurrentSeason?.Id;
        CancelFirstPaving();
        SetGateGround(survey, floor);
        _approachPaint = floor;
    }
}
