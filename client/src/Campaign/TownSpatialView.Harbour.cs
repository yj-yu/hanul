using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const float DistantReefDistance = 128f;

    private const string HarbourMooringRippleShader = """
        shader_type spatial;
        render_mode cull_disabled, blend_mix, depth_draw_never, specular_disabled;
        uniform float water_motion = 1.0;

        void fragment() {
            float along = UV.x;
            float across = UV.y;
            float edge = smoothstep(0.0, 0.15, along) * (1.0 - smoothstep(0.85, 1.0, along));
            float phase = across * 1.54 - TIME * water_motion * 0.83 + COLOR.r * 0.27;
            float wave = sin(phase * 6.283185 + sin(along * 13.0 + COLOR.r * 4.0) * 0.52);
            float crest = smoothstep(0.25, 0.86, wave);
            float reach = smoothstep(0.13, 0.35, across) * (1.0 - smoothstep(0.68, 1.0, across));
            float glint = crest * reach * 0.33 * COLOR.g;
            float contact = (1.0 - smoothstep(0.03, 0.50, across)) * 0.58;
            float opacity = contact + glint * (1.0 - contact);
            ALBEDO = mix(vec3(0.095, 0.18, 0.17), vec3(0.66, 0.85, 0.78), glint / max(0.001, contact + glint));
            ALPHA = edge * opacity;
        }
        """;

    private Shader? _harbourMooringRippleShader;

    private void AddHarbourMooringRipples(IReadOnlyList<(Transform3D Boat, Vector3 Bank)> moorings, int first)
    {
        if (first >= moorings.Count)
        {
            return;
        }

        using var surface = FieldSurface();
        int segments = SampanOutline.Length - 1;
        int vertices = 0;
        for (int berth = first; berth < moorings.Count; berth++)
        {
            (Transform3D boat, Vector3 bank) = moorings[berth];
            float seaward = (bank - boat.Origin).Dot(boat.Basis.Z) > 0f ? -1f : 1f;
            float phase = (TownGround.Hash((int)boat.Origin.X, (int)boat.Origin.Z, 5843) % 101) / 100f;
            AddStrip(boat, seaward, phase, 1f);
            AddStrip(boat, -seaward, (phase + 0.38f) % 1f, 0.62f);
        }

        void AddStrip(Transform3D boat, float side, float phase, float exposure)
        {
            int firstVertex = vertices;
            vertices += (segments + 1) * 2;
            float start = SampanOutline[0].X;
            float length = SampanOutline[^1].X - start;
            foreach (Vector2 point in SampanOutline)
            {
                float along = (point.X - start) / length;
                float waterline = point.Y * SampanWaterlineScale;
                Vertex(point.X, along, 0f, waterline);
                Vertex(point.X, along, 1f, waterline + 6.3f);
            }

            for (int i = 0; i < segments; i++)
            {
                int at = firstVertex + i * 2;
                surface.AddIndex(at);
                surface.AddIndex(at + 1);
                surface.AddIndex(at + 2);
                surface.AddIndex(at + 2);
                surface.AddIndex(at + 1);
                surface.AddIndex(at + 3);
            }

            void Vertex(float x, float along, float across, float offset)
            {
                surface.SetUV(new Vector2(along, across));
                surface.SetNormal(Vector3.Up);
                surface.SetColor(new Color(phase, exposure, 0f));
                surface.AddVertex(boat * new Vector3(x, 0.09f, offset * side));
            }
        }

        _harbourMooringRippleShader ??= new Shader { Code = HarbourMooringRippleShader };
        var material = new ShaderMaterial { Shader = _harbourMooringRippleShader };
        TrackWaterMotion(material);
        _fortifications.AddChild(new MeshInstance3D
        {
            Name = "HarbourMooringRipples",
            Mesh = FinishFieldSurface(surface, material),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }


    private void AddHarbourReefs(Vector2 size, int region)
    {
        var tidalRocks = new List<Transform3D>();
        var shelves = new List<Transform3D>();
        var pebbles = new List<Transform3D>();
        foreach ((float along, float distance, float scale) in new[] { (0.33f, 57f, 1f), (0.52f, DistantReefDistance, 1.7f), (0.74f, 77f, 0.72f) })
        {
            uint hash = TownGround.Hash((int)(size.X * along), (int)distance, (ulong)region);
            Vector2 focus = new(size.X * along + (int)(hash % 43) - 21f, size.Y + distance);
            float bearing = hash % 96 * 0.065f;
            Vector2 axis = Vector2.FromAngle(bearing);
            Vector2 across = axis.Orthogonal();
            for (int i = 0; i < 6; i++)
            {
                float angle = bearing + i * 2.4f;
                Vector2 foot = focus + axis * (i - 2.4f) * (5.2f * scale)
                    + across * (Mathf.Sin(angle) * 4.3f * scale);
                float height = Mathf.Max(2f, 7.9f - Mathf.Abs(i - 2f) * 1.67f) * scale;
                var turn = new Basis(Vector3.Up, -bearing + i * 0.29f);
                tidalRocks.Add(new Transform3D(turn.ScaledLocal(new Vector3(15f * scale, height, (11f + i) * scale)),
                    Spatial(foot, Canal + height * 0.17f)));
                if (height > 4.3f * scale)
                {
                    shelves.Add(new Transform3D(turn.ScaledLocal(new Vector3(9.4f * scale, height * 0.28f, 7f * scale)),
                        Spatial(foot + across * (1.6f * scale), Canal + height * 0.50f)));
                }

                Vector2 apron = foot + Vector2.FromAngle(angle) * (7.2f * scale);
                pebbles.Add(new Transform3D(turn.ScaledLocal(new Vector3(5.7f, 1.7f, 3.8f) * scale),
                    Spatial(apron, Canal + 0.2f * scale)));
            }
            AddFieldSurf(focus + Vector2.Down * (1.5f * scale), new Vector2(22f, 19f) * scale, Canal + 0.23f);
        }
        AddFieldInstances(CliffRock("#48524f"), tidalRocks);
        AddFieldInstances(CliffRock("#64745d"), shelves);
        AddFieldInstances(CliffRock("#4e6260"), pebbles, castShadows: false);
    }

    private static bool HasOpenHarbour(TownPlan plan)
    {
        for (int x = 0; x < plan.Width; x++)
        {
            if (plan[x, plan.Height - 1] != TownTile.Water)
            {
                return false;
            }
        }
        return true;
    }

    private static float HarbourShore(TownPlan plan, int x, int tile)
    {
        int row = plan.Height - 1;
        while (row > 1 && plan[x, row - 1] == TownTile.Water)
        {
            row--;
        }
        return row * tile;
    }

    private static float HarbourShoreAt(float x, float border, float shore, int region)
    {
        float distance = Mathf.Abs(x - border);
        float shape = 16f * Mathf.Sin(distance * 0.014f + region * 0.21f) + 8f * Mathf.Sin(distance * 0.045f);
        return shore + shape * Mathf.SmoothStep(0f, 95f, distance);
    }

    private static void AddHarbourOutskirts(Node3D shores, Vector2 size, float margin, Material material,
        Material horizonMaterial, float west, float east, Terrain biome, int region)
    {
        using var water = FieldSurface();
        water.SetMaterial(material);
        // A distant band once spanned both ends of the coast. Its bounding
        // box included the entire inshore apron, even from the gate. Cull
        // the two outer wings and the far horizon independently.
        using var westWater = FieldSurface();
        using var eastWater = FieldSurface();
        using var horizonWater = FieldSurface();
        westWater.SetMaterial(horizonMaterial);
        eastWater.SetMaterial(horizonMaterial);
        horizonWater.SetMaterial(horizonMaterial);
        using var beach = FieldSurface();
        beach.SetMaterial(new StandardMaterial3D
        {
            AlbedoTexture = TerrainMaterialAtlas.Tile(TerrainMaterial.PaintedCoastalSand),
            VertexColorUseAsAlbedo = true,
            VertexColorIsSrgb = true,
            Uv1Triplanar = true,
            Uv1Scale = new Vector3(0.052f, 0.061f, 0.052f),
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
            Roughness = 0.94f,
            SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
        });
        // The low scenic camera can see beyond the land apron. Keep the open sea out to the view limit.
        float horizon = size.Y + CameraFar / DepthScale;
        float hazeStart = horizon - 300f;
        SeaBand(0f, size.X, _ => size.Y, naturalShore: false);
        SeaBand(-margin, 0f, x => HarbourShoreAt(x, 0f, west, region), naturalShore: true);
        SeaBand(size.X, size.X + margin, x => HarbourShoreAt(x, size.X, east, region), naturalShore: true);
        OpenWater(water);
        OpenWater(horizonWater);
        OpenWater(westWater);
        OpenWater(eastWater);
        beach.GenerateNormals();
        shores.AddChild(new MeshInstance3D { Mesh = beach.Commit() });

        void OpenWater(SurfaceTool band)
        {
            shores.AddChild(new MeshInstance3D
            {
                Mesh = band.Commit(),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }

        void SeaBand(float left, float right, Func<float, float> shoreline, bool naturalShore)
        {
            int columns = Mathf.CeilToInt((right - left) / 40f);
            for (int col = 0; col < columns; col++)
            {
                float x0 = Mathf.Lerp(left, right, (float)col / columns);
                float x1 = Mathf.Lerp(left, right, (float)(col + 1) / columns);
                Vector2 a = new(x0, shoreline(x0));
                Vector2 b = new(x1, shoreline(x1));
                float outside = Mathf.Max(-x0, x1 - size.X);
                // Only the apron itself blends. Navigable water still writes opaque depth.
                SurfaceTool band = outside <= margin - 280f ? water : x0 < 0f ? westWater : eastWater;
                if (naturalShore)
                {
                    Vector2 edge = Vector2.Down * 7f;
                    Vector2 shallows = Vector2.Down * 17f;
                    Quad(band, a, b, a + edge, b + edge, 0f, 0.12f);
                    Quad(band, a + edge, b + edge, a + shallows, b + shallows, 0.12f, 1f);
                    Slope(a, b, a + edge, b + edge);
                    a += shallows;
                    b += shallows;
                }
                Vector2 fadeA = new(x0, hazeStart);
                Vector2 fadeB = new(x1, hazeStart);
                Quad(band, a, b, fadeA, fadeB, 1f, 1f);
                Quad(horizonWater, fadeA, fadeB, new Vector2(x0, horizon), new Vector2(x1, horizon), 1f, 1f);
            }
        }

        void Slope(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            Vector3 topA = Spatial(a, OutskirtsHeight(a, size, biome, region));
            Vector3 topB = Spatial(b, OutskirtsHeight(b, size, biome, region));
            Vector3 baseC = Spatial(c, Canal + 0.06f);
            Vector3 baseD = Spatial(d, Canal + 0.06f);
            Color dry = new("#e2d2b5");
            Color wet = new("#a7a08a");
            BeachVertex(topA, dry);
            BeachVertex(topB, dry);
            BeachVertex(baseC, wet);
            BeachVertex(baseC, wet);
            BeachVertex(topB, dry);
            BeachVertex(baseD, wet);

            void BeachVertex(Vector3 point, Color tint)
            {
                beach.SetColor(tint);
                beach.AddVertex(point);
            }
        }

        void Quad(SurfaceTool surface, Vector2 a, Vector2 b, Vector2 c, Vector2 d, float near, float far)
        {
            Vertex(a, near);
            Vertex(b, near);
            Vertex(c, far);
            Vertex(b, near);
            Vertex(d, far);
            Vertex(c, far);

            void Vertex(Vector2 point, float distance)
            {
                float outside = Mathf.Max(-point.X, point.X - size.X);
                float haze = Mathf.Max(Mathf.Clamp((outside - (margin - 280f)) / 280f, 0f, 1f),
                    Mathf.Clamp((point.Y - hazeStart) / (horizon - hazeStart), 0f, 1f));
                surface.SetColor(new Color(distance, haze, 0f, 1f));
                FieldVertex(surface, point, Canal);
            }
        }
    }
}
