using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private ShaderMaterial? _wayRoadPaint;
    private int _wayPaving;
    private Texture2D? _regionalRoadVerge;

    private readonly record struct RoadCrossSection(float Across, float Cover, float Earth, float Rut, float Elevation);

    // A low crown drains toward the verge. On travelled roads the wheel tracks sit below the packed centre.
    private static readonly RoadCrossSection[] RoadProfile =
    {
        new(-1f, 0f, 0f, 0f, 0f), new(-0.80f, 0.24f, 0.23f, 0f, 0.01f), new(-0.64f, 0.67f, 0.64f, 0f, 0.06f),
        new(-0.41f, 0.96f, 0.91f, 0.59f, 0.16f), new(-0.22f, 1f, 0.96f, 0.20f, 0.32f), new(0f, 0.89f, 0.72f, 0f, 0.43f),
        new(0.22f, 1f, 0.96f, 0.20f, 0.32f), new(0.41f, 0.96f, 0.91f, 0.59f, 0.16f),
        new(0.64f, 0.67f, 0.64f, 0f, 0.06f), new(0.80f, 0.24f, 0.23f, 0f, 0.01f), new(1f, 0f, 0f, 0f, 0f),
    };

    private static readonly RoadCrossSection[] LightRoadProfile =
    {
        RoadProfile[0], RoadProfile[2], RoadProfile[3], RoadProfile[5],
        RoadProfile[7], RoadProfile[8], RoadProfile[10],
    };

    internal void AddFieldRoad(IReadOnlyList<Vector2> points, float width, bool highway, bool way, bool extend = true, float span = 0f)
    {
        FieldRelief? relief = _fieldRelief is { MountainPass: true } pass ? pass : null;
        bool shoreTrail = way && relief is null && _fieldBiome == Terrain.Coast;
        bool ferryTrail = way && _fieldRelief?.TravelBank is not null;
        float rutStrength = highway ? 1f : shoreTrail ? 0.48f : 0f;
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
        float distance = 0f;
        float widthVariation = woodedTrail ? 2.7f : 1.8f;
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
            if (way)
            {
                if (i > 0)
                {
                    distance += at.DistanceTo(samples[i - 1]);
                }
                float fade = Mathf.SmoothStep(30f, 205f, Mathf.Min(at.X, span - at.X));
                half = Mathf.Lerp(highway ? 11f : 6f, width, fade);
            }
            float wander = 0.6f * Mathf.Sin(at.X * 0.16f + at.Y * 0.11f);
            float left = widthVariation * Mathf.Sin(at.X * 0.12f + at.Y * 0.19f);
            float right = widthVariation * Mathf.Sin(at.X * 0.16f - at.Y * 0.12f + 1.4f);
            for (int col = 0; col < columns; col++)
            {
                RoadCrossSection sample = profile[col];
                float side = sample.Across;
                float feather = Mathf.Abs(side);
                float fringe = side < 0f ? left : right;
                Vector2 point = at + across * (side * (half + 3.5f + fringe * feather) + wander);
                float crown = sample.Elevation - sample.Rut * rutStrength * 0.29f;
                row[col] = Spatial(point, 0.43f + clearance + crown + (relief?.Height(point) ?? 0f));
            }

            for (int col = 0; col < columns; col++)
            {
                RoadCrossSection sample = profile[col];
                float side = sample.Across;
                float weathering = 0.035f * (side < 0f ? left : right) * Mathf.Abs(side);
                surface.SetColor(new Color(Mathf.Clamp(sample.Cover - weathering, 0f, 1f) * cover, sample.Earth, sample.Rut * rutStrength));
                if (way)
                {
                    surface.SetUV2(new Vector2(distance, side));
                }

                Vector3 cross = row[Math.Min(col + 1, columns - 1)] - row[Math.Max(0, col - 1)];
                Vector3 normal = tangent.Cross(cross);
                surface.SetNormal(Mathf.IsZeroApprox(normal.Y) ? Vector3.Up : (normal * MathF.Sign(normal.Y)).Normalized());
                surface.SetUV(new Vector2(row[col].X, row[col].Z / DepthScale));
                surface.AddVertex(row[col]);
            }
        }
        for (int i = 0; i < samples.Count - 1; i++)
        {
            for (int col = 0; col < columns - 1; col++)
            {
                int index = i * columns + col;
                surface.AddIndex(index);
                surface.AddIndex(index + 1);
                surface.AddIndex(index + columns);
                surface.AddIndex(index + 1);
                surface.AddIndex(index + columns + 1);
                surface.AddIndex(index + columns);
            }
        }

        var (verge, earthTone, track) = FieldRoadPalette(relief is not null);
        if (relief is not null)
        {
            // Weathered slate should read with the ledge, even when the ground atlas is warm.
            (verge, earthTone, track) = ("#68646b", "#817b78", "#716966");
        }
        else if (woodedTrail)
        {
            (verge, earthTone, track) = ("#555943", "#82755a", "#72604b");
        }
        if (shoreTrail)
        {
            // Windblown sand softens the shoulders. The packed track holds darker shingle underfoot.
            (verge, earthTone, track) = ("#9a8d74", "#877c66", "#6f6958");
        }
        TerrainMaterial tile = shoreTrail ? TerrainMaterial.CoastalShingle : TerrainMaterialAtlas.Palette(_fieldBiome).Road;
        float tileWeight = shoreTrail ? 0.27f : woodedTrail ? 0.33f : relief is null ? 0.39f
            : _fieldBiome == Terrain.Coast ? 0.34f : 0.18f;
        var paint = RoadMaterial(earthTone, tile, tileWeight, softShore: shoreTrail);
        if (woodedTrail)
        {
            paint.SetShaderParameter("edge_roughness", 1.40f);
        }
        paint.SetShaderParameter("graded_road", true);
        paint.SetShaderParameter("verge_pigment", new Color(verge));
        paint.SetShaderParameter("rut_pigment", new Color(track));
        if (!way)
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

    private void BindRegionalRoadVerge(ShaderMaterial paint)
    {
        if (_regionalRoadVerge is not { } verge)
        {
            return;
        }

        paint.SetShaderParameter("verge_tile", verge);
        paint.SetShaderParameter("verge_size", verge.GetSize());
        paint.SetShaderParameter("verge_grade", FieldGroundGrade(_fieldBiome));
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
