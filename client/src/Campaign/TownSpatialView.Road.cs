using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private ShaderMaterial? _wayRoadPaint;
    private int _wayPaving;

    private static readonly (float Across, float Cover, float Earth, float Rut)[] RoadProfile =
    {
        (-1f, 0f, 0f, 0f), (-0.80f, 0.24f, 0.23f, 0f), (-0.64f, 0.67f, 0.64f, 0f),
        (-0.41f, 0.96f, 0.91f, 0.59f), (-0.22f, 1f, 0.96f, 0.20f), (0f, 0.89f, 0.72f, 0f),
        (0.22f, 1f, 0.96f, 0.20f), (0.41f, 0.96f, 0.91f, 0.59f),
        (0.64f, 0.67f, 0.64f, 0f), (0.80f, 0.24f, 0.23f, 0f), (1f, 0f, 0f, 0f),
    };

    internal void AddFieldRoad(IReadOnlyList<Vector2> points, float width, bool highway, bool way, bool extend = true, float span = 0f)
    {
        FieldRelief? relief = _fieldRelief is { MountainPass: true } pass ? pass : null;
        bool shoreTrail = way && relief is null && _fieldBiome == Terrain.Coast;
        float rutStrength = highway ? 1f : shoreTrail ? 0.48f : 0f;
        Vector2 first = points[0];
        Vector2 last = points[^1];
        var route = new List<Vector2>(points.Count + 2);
        if (way)
        {
            route.Add(relief is not null ? first + Vector2.Left * 350f : FieldRelief.ContinueRoad(first, points[1]));
        }
        route.AddRange(points);
        if (extend)
        {
            route.Add(relief is not null ? last + Vector2.Right * 350f : FieldRelief.ContinueRoad(last, points[^2]));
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
        int columns = RoadProfile.Length;
        float distance = 0f;
        for (int i = 0; i < samples.Count; i++)
        {
            Vector2 at = samples[i];
            Vector2 across = (samples[Math.Min(i + 1, samples.Count - 1)] - samples[Math.Max(0, i - 1)]).Normalized().Orthogonal();
            float half = width;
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
            float left = 1.8f * Mathf.Sin(at.X * 0.12f + at.Y * 0.19f);
            float right = 1.8f * Mathf.Sin(at.X * 0.16f - at.Y * 0.12f + 1.4f);
            foreach ((float side, float cover, float earth, float rut) in RoadProfile)
            {
                float fringe = side < 0f ? left : right;
                float feather = Mathf.Abs(side);
                float lateral = side * (half + 3.5f + fringe * feather) + wander;
                float weathering = 0.035f * fringe * feather;
                surface.SetColor(new Color(Mathf.Clamp(cover - weathering, 0f, 1f), earth, rut * rutStrength));
                if (way)
                {
                    surface.SetUV2(new Vector2(distance, side));
                }
                FieldVertex(surface, at + across * lateral, 0.43f, relief);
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
        if (shoreTrail)
        {
            // Windblown sand softens the shoulders. The packed track holds darker shingle underfoot.
            (verge, earthTone, track) = ("#9a8d74", "#877c66", "#6f6958");
        }
        TerrainMaterial tile = shoreTrail ? TerrainMaterial.CoastalShingle : TerrainMaterialAtlas.Palette(_fieldBiome).Road;
        float tileWeight = shoreTrail ? 0.27f : relief is null ? 0.39f : 0.18f;
        var paint = RoadMaterial(earthTone, tile, tileWeight, softShore: shoreTrail);
        paint.SetShaderParameter("graded_road", true);
        paint.SetShaderParameter("verge_pigment", new Color(verge));
        paint.SetShaderParameter("rut_pigment", new Color(track));
        AddFieldSurface(surface, paint);
        if (way)
        {
            _wayRoadPaint = paint;
            _wayPaving = 0;
        }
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
