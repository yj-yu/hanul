using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private ShaderMaterial? _wayRoadPaint;
    private int _wayPaving;
    private Texture2D? _regionalRoadVerge;
    private readonly record struct RoadEnd(Terrain Biome, Texture2D Ground, Texture2D Track);
    private (RoadEnd Left, RoadEnd Right, float Span)? _roadEnds;

    // The two materials stay in ground order even when the column turns back.
    private void SetRoadEnds(Terrain? from, Terrain? to, Texture2D? left, Texture2D? right, float span)
    {
        _roadEnds = null;
        if (_fieldRelief is not { MountainPass: false, ForestBank: null }
            || from is not { } a || to is not { } b || left is null || right is null
            || MaterialTile(TerrainMaterialAtlas.Palette(a).Road) is not { } first
            || MaterialTile(TerrainMaterialAtlas.Palette(b).Road) is not { } last) return;
        _roadEnds = (new RoadEnd(a, left, first), new RoadEnd(b, right, last), span);
    }

    private readonly record struct RoadCrossSection(float Across, float Cover, float Earth, float Rut, float Elevation);

    // Keep the packed lips on either side of each rut. The two outer strips let
    // the ground material come through well before the road mesh cuts off.
    private static readonly RoadCrossSection[] RoadProfile =
    {
        new(-1f, 0f, 0f, 0f, 0f), new(-0.71f, 0.54f, 0.32f, 0f, 0.04f), new(-0.51f, 0.91f, 0.95f, 0f, 0.14f),
        new(-0.38f, 1f, 1f, 1f, 0.19f), new(-0.25f, 1f, 1f, 0f, 0.30f), new(0f, 0.95f, 0.88f, 0f, 0.43f),
        new(0.25f, 1f, 1f, 0f, 0.30f), new(0.38f, 1f, 1f, 1f, 0.19f),
        new(0.51f, 0.91f, 0.95f, 0f, 0.14f), new(0.71f, 0.54f, 0.32f, 0f, 0.04f), new(1f, 0f, 0f, 0f, 0f),
    };

    private static readonly RoadCrossSection[] LightRoadProfile =
    {
        RoadProfile[0], new(-0.64f, 0.68f, 0.56f, 0f, 0.06f), RoadProfile[3], RoadProfile[5],
        RoadProfile[7], new(0.64f, 0.68f, 0.56f, 0f, 0.06f), RoadProfile[10],
    };

    internal void AddFieldRoad(IReadOnlyList<Vector2> points, float width, bool highway, bool way, bool extend = true,
        float span = 0f, (Vector2 Gate, float Reach)? gatePaving = null, Func<Vector2, bool>? gateWater = null)
    {
        FieldRelief? relief = _fieldRelief is { MountainPass: true } pass ? pass : null;
        bool shoreTrail = way && relief is null && _fieldBiome == Terrain.Coast;
        bool ferryTrail = way && _fieldRelief?.TravelBank is not null;
        float rutStrength = highway ? 1f : shoreTrail ? 0.48f : 0.24f;
        bool woodedTrail = !highway && relief is null && _fieldBiome is (Terrain.Forest or Terrain.Jungle);
        Vector2 first = points[0];
        Vector2 last = points[^1];
        const float mountainReach = 860f;
        var route = new List<Vector2>(points.Count + 2);
        if (way)
        {
            route.Add(relief is not null ? first + Vector2.Left * mountainReach : FieldRelief.ContinueRoad(first, points[1]));
        }
        route.AddRange(points);
        if (extend)
        {
            route.Add(relief is not null ? last + Vector2.Right * mountainReach : FieldRelief.ContinueRoad(last, points[^2]));
        }

        var samples = new List<Vector2> { route[0] };
        for (int i = 1; i < route.Count; i++)
        {
            Vector2 a = route[i - 1];
            Vector2 b = route[i];
            int steps = Mathf.CeilToInt(a.DistanceTo(b) / 13f);
            for (int step = 1; step <= steps; step++)
            {
                samples.Add(a.Lerp(b, step / (float)steps));
            }
        }

        SurfaceTool surface = FieldSurface();
        // Keep the full transverse profile on steep passes, where it follows the terrain ledge.
        RoadCrossSection[] profile = GameOptions.LowGraphics && relief is null ? LightRoadProfile : RoadProfile;
        int columns = profile.Length;
        var row = new Vector3[columns];
        // The regional path already includes the common approach on just one branch.
        // Keep its near end while the profile and both texture coordinates are in hand.
        var survey = !way && relief == null && gateWater != null ? _fieldSurvey : null;
        var branch = survey == null ? null : new GateFork.Branch(highway, columns);
        float distance = 0f;
        float wildVariation = woodedTrail ? 2.7f : 1.8f;
        for (int i = 0; i < samples.Count; i++)
        {
            Vector2 at = samples[i];
            Vector2 forward = (samples[Math.Min(i + 1, samples.Count - 1)] - samples[Math.Max(0, i - 1)]).Normalized();
            Vector2 across = forward.Orthogonal();
            Vector3 tangent = Spatial(forward);
            float half = width;
            float outside = relief is null ? 0f : Mathf.Max(first.X - at.X, at.X - last.X);
            float cover = 1f - Mathf.SmoothStep(mountainReach * 0.67f, mountainReach, outside);
            if (ferryTrail && (at.X < first.X || at.X > last.X))
            {
                // The painted tail dissolves into the distant bank after leaving the navigable road.
                bool before = at.X < first.X;
                Vector2 endpoint = before ? first : last;
                float reach = endpoint.DistanceTo(before ? route[0] : route[^1]);
                cover *= 1f - Mathf.SmoothStep(reach * 0.65f, reach, at.DistanceTo(endpoint));
            }
            float clearance = relief is null ? 0f : 0.8f * Mathf.SmoothStep(170f, 500f, outside);
            if (i > 0) distance += at.DistanceTo(samples[i - 1]);
            // Let the soil blend, track width and irregular shoulders follow
            // the same section of ground, including the forks at either end.
            float town = 0f;
            float widthVariation = wildVariation;
            if (_roadEnds is { } ends)
            {
                town = 1f - Mathf.SmoothStep(FieldRelief.TownReach, FieldRelief.WildReach,
                    Mathf.Min(at.X, ends.Span - at.X));
                Terrain biome = at.X < ends.Span * .5f ? ends.Left.Biome : ends.Right.Biome;
                bool wooded = !highway && biome is (Terrain.Forest or Terrain.Jungle);
                widthVariation = Mathf.Lerp(wildVariation, wooded ? 2.7f : 1.8f, town);
                if (way) half = Mathf.Lerp(width, highway ? 11f : 6f, town);
            }
            else if (way)
            {
                float fade = Mathf.SmoothStep(30f, 205f, Mathf.Min(at.X, span - at.X));
                half = Mathf.Lerp(highway ? 11f : 6f, width, fade);
            }
            // Traffic fans out on the apron and converges outside the gate.
            // Let the verge creep back between the tracks in uneven patches.
            float trail = way ? 1f : Mathf.SmoothStep(8f, 36f, distance);
            float wear = 0.5f + 0.32f * Mathf.Sin(distance * 0.073f) + 0.18f * Mathf.Sin(distance * 0.154f);
            float wheel = trail * Mathf.Lerp(rutStrength, highway ? 1f : 0.24f, town) * (0.48f + 0.52f * wear);
            float growth = wheel * 0.32f * Mathf.SmoothStep(-0.56f, 0.74f, Mathf.Sin(at.X * 0.052f - at.Y * 0.084f));
            float wander = 0.6f * Mathf.Sin(at.X * 0.16f + at.Y * 0.11f);
            float left = widthVariation * Mathf.Sin(at.X * 0.12f + at.Y * 0.19f);
            float right = widthVariation * Mathf.Sin(at.X * 0.16f - at.Y * 0.12f + 1.4f);
            // Set the packed earth below the paving, even where two branches meet.
            float bed = gatePaving is { } apron ? Mathf.Lerp(0.20f, 1f,
                Mathf.SmoothStep(apron.Reach, apron.Reach + 15f, at.DistanceTo(apron.Gate))) : 1f;
            for (int col = 0; col < columns; col++)
            {
                RoadCrossSection sample = profile[col];
                float side = sample.Across;
                float feather = Mathf.Abs(side);
                float fringe = side < 0f ? left : right;
                Vector2 point = at + across * (side * (half + 3.5f + fringe * feather) + wander);
                float crown = sample.Elevation - sample.Rut * wheel * 0.20f;
                // Keep the pressed track just above its stone footing and
                // below even the first edge of the arched bridge.
                float level = RiverRoadLevel(point) >= 0f ? RiverRoadTop + .09f + crown * .25f
                    : (0.43f + clearance + crown) * bed + (relief?.Height(point) ?? 0f);
                row[col] = Spatial(point, level);
            }

            if (branch != null && !KeepForkRow(survey!, branch, row, gateWater!)) branch = null;
            for (int col = 0; col < columns; col++)
            {
                RoadCrossSection sample = profile[col];
                float side = sample.Across;
                float weathering = 0.06f * (side < 0f ? left : right) * Mathf.Abs(side);
                float earth = sample.Earth - (side == 0f ? growth : weathering);
                // The reduced mesh spreads wear over a wider strip at the same wheel spacing.
                float rut = sample.Rut * wheel * (profile == LightRoadProfile ? 0.62f : 1f);
                var grade = new Color(Mathf.Clamp(sample.Cover - weathering, 0f, 1f) * cover,
                    Mathf.Clamp(earth, 0f, 1f), rut, town);
                var path = new Vector2(distance, side);
                var uv = new Vector2(row[col].X, row[col].Z / DepthScale);
                Vector3 cross = row[Math.Min(col + 1, columns - 1)] - row[Math.Max(0, col - 1)];
                Vector3 normal = tangent.Cross(cross);
                normal = Mathf.IsZeroApprox(normal.Y) ? Vector3.Up : (normal * MathF.Sign(normal.Y)).Normalized();
                surface.SetColor(grade);
                surface.SetUV2(path);
                surface.SetNormal(normal);
                surface.SetUV(uv);
                surface.AddVertex(row[col]);
                branch?.Vertices.Add(new(survey!.ToTown(uv), row[col].Y, normal, uv, path, grade));
            }
        }
        RoadIndices(surface, 0, columns, samples.Count);

        var paint = GradedRoad(_fieldBiome, highway, relief != null, shoreTrail);
        if (_roadEnds is { } banks)
        {
            BindRoadEnd(paint, banks.Left, highway, "");
            BindRoadEnd(paint, banks.Right, highway, "far_");
            paint.SetShaderParameter("road_span", banks.Span);
            paint.SetShaderParameter("local_verge", true);
            _fieldTiledMaterials.Add(paint);
        }
        else if (!way)
        {
            BindRegionalRoadVerge(paint);
        }
        AddFieldSurface(surface, paint);
        if (way)
        {
            _wayRoadPaint = paint;
            _wayPaving = 0;
        }
    }

    private static void RoadIndices(SurfaceTool surface, int first, int columns, int rows)
    {
        for (int i = 0; i < rows - 1; i++)
        {
            for (int col = 0; col < columns - 1; col++)
            {
                int index = first + i * columns + col;
                surface.AddIndex(index);
                surface.AddIndex(index + 1);
                surface.AddIndex(index + columns);
                surface.AddIndex(index + 1);
                surface.AddIndex(index + columns + 1);
                surface.AddIndex(index + columns);
            }
        }
    }

    private ShaderMaterial GradedRoad(Terrain biome, bool highway, bool pass = false, bool shoreTrail = false)
    {
        bool woodedTrail = !highway && !pass && biome is (Terrain.Forest or Terrain.Jungle);
        var (verge, earthTone, track) = RegionalRoadPalette(biome, highway);
        if (pass)
        {
            // Weathered slate should read with the ledge, even when the ground atlas is warm.
            (verge, earthTone, track) = ("#68646b", "#817b78", "#716966");
        }
        if (shoreTrail)
        {
            // Windblown sand softens the shoulders. The packed track holds darker shingle underfoot.
            (verge, earthTone, track) = ("#9a8d74", "#877c66", "#6f6958");
        }
        TerrainMaterial tile = shoreTrail ? TerrainMaterial.CoastalShingle : TerrainMaterialAtlas.Palette(biome).Road;
        float tileWeight = shoreTrail ? 0.27f : woodedTrail ? 0.33f : !pass ? 0.32f
            : biome == Terrain.Coast ? 0.34f : 0.18f;
        var paint = RoadMaterial(earthTone, tile, tileWeight, softShore: shoreTrail);
        if (!pass && !shoreTrail)
        {
            paint.SetShaderParameter("edge_roughness", woodedTrail ? 1.45f : 1.24f);
        }
        paint.SetShaderParameter("graded_road", true);
        paint.SetShaderParameter("verge_pigment", new Color(verge));
        paint.SetShaderParameter("rut_pigment", new Color(track));
        return paint;
    }

    private static void BindRoadEnd(ShaderMaterial paint, RoadEnd end, bool highway, string prefix)
    {
        var (verge, earth, rut) = RegionalRoadPalette(end.Biome, highway);
        paint.SetShaderParameter(prefix + "verge_tile", end.Ground);
        paint.SetShaderParameter(prefix + "verge_size", end.Ground.GetSize());
        paint.SetShaderParameter(prefix + "verge_grade", FieldGroundGrade(end.Biome));
        paint.SetShaderParameter(prefix + "town_tile", end.Track);
        paint.SetShaderParameter(prefix + "town_earth", new Color(earth));
        paint.SetShaderParameter(prefix + "town_verge", new Color(verge));
        paint.SetShaderParameter(prefix + "town_rut", new Color(rut));
    }

    private void BindRegionalRoadVerge(ShaderMaterial paint) =>
        BindRegionalRoadVerge(paint, _regionalRoadVerge, _fieldBiome);

    private void BindRegionalRoadVerge(ShaderMaterial paint, Texture2D? verge, Terrain biome)
    {
        if (verge == null)
        {
            return;
        }

        paint.SetShaderParameter("verge_tile", verge);
        paint.SetShaderParameter("verge_size", verge.GetSize());
        paint.SetShaderParameter("verge_grade", FieldGroundGrade(biome));
        paint.SetShaderParameter("local_verge", true);
        _fieldTiledMaterials.Add(paint);
    }

    internal void SetWayPaving(bool paved, bool oldRoad)
    {
        // Keep the terrain mesh and camera intact when a completed road changes under a traveler.
        int condition = oldRoad ? 2 : paved ? 1 : 0;
        if (_wayRoadPaint is null || _wayPaving == condition)
        {
            return;
        }

        _wayPaving = condition;
        if (condition != 0)
        {
            if (MaterialTile(TerrainMaterial.Paving) is not { } slabs)
            {
                return;
            }
            _wayRoadPaint.SetShaderParameter("paving_tile", slabs);
        }
        _wayRoadPaint.SetShaderParameter("paving_condition", condition);
    }
}
