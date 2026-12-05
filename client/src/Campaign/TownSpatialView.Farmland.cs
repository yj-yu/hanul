using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string PaddyWaterShader = """
        shader_type spatial;
        render_mode specular_disabled;
        varying vec2 pool_at;
        uniform float water_motion = 1.0;
        varying vec2 water_detail;
        """ + "\n" + PaintedPixelSampling + """

        void vertex() {
            pool_at = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
            water_detail = COLOR.rg;
        }

        void fragment() {
            vec2 texel_scale = vec2(0.73, 0.85);
            vec2 tile = pool_at * texel_scale;
            vec2 at = painted_texels(tile, dFdx(tile), dFdy(tile)) / texel_scale;
            float time = TIME * 0.49 * water_motion;
            float soil = 0.5 + 0.5 * sin(at.x * 0.27 + cos(at.y * 0.19)) * cos(at.y * 0.30 - at.x * 0.14);
            float ripple = sin(at.x * 0.20 + at.y * 0.63 + sin(at.x * 0.52 - time) * 0.59 + time * 2.2);
            float warp = sin(at.x * 0.34 - at.y * 0.41 + time * 1.52);
            float soft = clamp(fwidth(ripple), 0.04, 0.29);
            float glint = smoothstep(0.72 - soft, 0.96, ripple) * smoothstep(-0.35, 0.91, warp);
            float grazing = 1.0 - max(dot(normalize(NORMAL), VIEW), 0.0);
            float sediment = smoothstep(0.32, 0.65, soil + warp * 0.09);
            float distant = smoothstep(1.1, 3.6, length(fwidth(pool_at)));
            float stroke = glint * (1.0 - distant);
            vec3 silt = mix(vec3(0.16, 0.21, 0.14), vec3(0.31, 0.31, 0.20), sediment);
            vec3 sky = mix(vec3(0.24, 0.36, 0.35), vec3(0.37, 0.53, 0.47), 0.42 + grazing * 0.28);
            sky += stroke * vec3(0.16, 0.22, 0.19);
            float reflection = 0.39 + grazing * grazing * 0.23 + glint * 0.19;
            if (water_detail.y > 0.5) {
                float depth = smoothstep(0.0, 0.85, water_detail.x);
                float flow = sin(at.y * 0.31 + sin(at.x * 0.26) * 1.2 + time * 2.7);
                float current = smoothstep(0.52, 0.98, flow) * (0.36 + glint * 0.64);
                silt = mix(vec3(0.19, 0.21, 0.13), silt * vec3(0.78, 0.94, 0.84), depth);
                sky += depth * vec3(0.015, 0.062, 0.051) + current * vec3(0.033, 0.061, 0.056);
                reflection = mix(reflection * 0.60, reflection + 0.16, depth) + current * 0.11;
            }
            ALBEDO = mix(silt, sky, reflection);
            ROUGHNESS = 0.53;
        }
        """;

    private ShaderMaterial? _paddyWater;

    private void AddFarmland(IReadOnlyList<Prop> plots, Material stone, Material wood, bool irrigatedPaddies)
    {
        if (plots.Count == 0)
        {
            return;
        }

        var ground = FieldSurface();
        var banks = FieldSurface();
        var water = FieldSurface();
        SurfaceTool? earth = null;
        SurfaceTool? wet = null;
        var planted = new List<Transform3D>();
        var grain = new List<Transform3D>();
        var greens = new List<Transform3D>();
        var hatches = new List<Transform3D>();
        var channels = new List<Transform3D>();
        var trees = new List<(Vector2 Feet, float Height, uint Seed)>();
        bool hasBed = false;
        bool hasRice = false;
        bool hasLowBanks = false;

        foreach (Prop plot in plots)
        {
            Rect2 bed = plot.Lot is { } lot ? lot.Grow(-2.9f) : new Rect2(plot.Feet + new Vector2(-13f, -24f), new Vector2(26f, 21f));
            if (bed.Size.X < 8f || bed.Size.Y < 8f)
            {
                continue;
            }
            hasBed = true;
            string kind = plot.Name;
            bool flooded = kind == "ok_rice";
            bool grainCrop = kind is "ok_wheat" or "ok_millet";
            bool orchard = kind is "ok_apples" or "ok_mulberry";
            bool irrigated = irrigatedPaddies && flooded && bed.Size.X >= 18f && bed.Size.Y >= 14f;
            uint seed = TownGround.Hash((int)bed.Position.X, (int)bed.Position.Y, 609);
            Polygon(ground, BedCorners(bed, seed), bed.GetCenter(), Deck + 0.12f);
            hasRice |= flooded;
            if (irrigated)
            {
                earth ??= FieldSurface();
                wet ??= FieldSurface();
                AddIrrigatedPaddy(bed, seed, earth, wet, water, channels, hatches);
            }
            else
            {
                if (flooded)
                {
                    Rect2 shallow = bed.Grow(-1.4f);
                    water.SetColor(Colors.Black);
                    Polygon(water, BedCorners(shallow, seed), shallow.GetCenter(), Deck + 0.54f);
                }
                hasLowBanks = true;
                float lip = flooded ? 1.46f : 0.85f;
                Vector2[] rim = BedCorners(bed, seed);
                Vector2[] inside = BedCorners(bed.Grow(-2.1f), seed);
                for (int edge = 0; edge < rim.Length; edge++)
                {
                    int next = (edge + 1) % rim.Length;
                    Ridge(rim[edge], rim[next], inside[edge], inside[next], lip);
                }
            }

            if (orchard)
            {
                for (float y = bed.Position.Y + 6.2f; y < bed.End.Y - 3f; y += 12.5f)
                {
                    for (float x = bed.Position.X + 6.2f; x < bed.End.X - 3f; x += 12.5f)
                    {
                        uint branch = TownGround.Hash((int)x, (int)y, seed);
                        trees.Add((new Vector2(x, y), 11f + branch % 8, branch));
                    }
                }
                continue;
            }

            if (flooded && !irrigated)
            {
                Vector2 inlet = new(bed.Position.X + bed.Size.X * (0.25f + seed % 5 * 0.10f), bed.Position.Y + 1.4f);
                channels.Add(PlotTransform(inlet, Deck + 0.50f, new Vector3(4.8f, 1.1f, 4.2f * DepthScale)));
                hatches.Add(PlotTransform(inlet + new Vector2(-1.3f, 0.7f), Deck + 1.06f, new Vector3(0.65f, 1.1f, 2.8f)));
                hatches.Add(PlotTransform(inlet + new Vector2(1.3f, 0.7f), Deck + 1.06f, new Vector3(0.65f, 1.1f, 2.8f)));
                hatches.Add(PlotTransform(inlet, Deck + 1.56f, new Vector3(3.8f, 0.5f, 1.8f)));
            }

            bool across = bed.Size.Y >= bed.Size.X - 5f;
            float xSpan = across ? bed.Size.X : bed.Size.Y;
            float ySpan = across ? bed.Size.Y : bed.Size.X;
            Vector2 RowPoint(float x, float y) => bed.Position + (across ? new Vector2(x, y) : new Vector2(y, x));
            float rowGap = flooded ? 4.8f : 5.2f;
            float gap = flooded ? 4.5f : grainCrop ? 3.7f : 4.6f;
            for (float x = 4f; x < xSpan - 2.5f; x += rowGap)
            {
                float lean = (TownGround.Hash((int)x, (int)ySpan, seed) % 6 - 2.5f) * 0.11f;
                if (!flooded)
                {
                    Ridge(RowPoint(x - 1.8f, 3f), RowPoint(x - 1.8f + lean, ySpan - 2.5f),
                        RowPoint(x + 1.8f, 3f), RowPoint(x + 1.8f + lean, ySpan - 2.5f), 0.79f);
                }
                for (float y = 4.0f; y < ySpan - 2.8f; y += gap)
                {
                    uint detail = TownGround.Hash((int)(x * 9f), (int)(y * 7f), seed);
                    float shift = (detail % 7 - 3f) * 0.16f;
                    Vector2 at = RowPoint(x + shift + lean * y / ySpan, y + shift * 0.29f);
                    float height = (grainCrop ? 3.86f : flooded ? 3.64f : 2.28f) + detail % 9 * 0.17f;
                    float spread = flooded ? 2.02f : grainCrop ? 1.96f : 2.43f;
                    var transform = PlotTransform(at, Deck + (flooded ? 0.51f : 0.78f),
                        new Vector3(spread, height, spread), detail % 14 * 0.448f);
                    (flooded ? planted : grainCrop ? grain : greens).Add(transform);
                }
            }
        }

        if (!hasBed)
        {
            return;
        }
        AddFieldSurface(ground, RoadMaterial("#665543", TerrainMaterial.HeadlandSoil, 0.33f));
        if (hasLowBanks)
        {
            banks.GenerateNormals();
            AddFieldSurface(banks, RoadMaterial("#806b47", TerrainMaterial.Silt, 0.30f));
        }
        if (earth is not null && wet is not null)
        {
            earth.GenerateNormals();
            wet.GenerateNormals();
            AddFieldSurface(earth, RoadMaterial("#95764e", TerrainMaterial.Silt, 0.32f));
            AddFieldSurface(wet, RoadMaterial("#574b37", TerrainMaterial.RiverPebbles, 0.22f));
        }
        if (hasRice)
        {
            _paddyWater ??= new ShaderMaterial { Shader = new Shader { Code = PaddyWaterShader } };
            TrackWaterMotion(_paddyWater);
            AddFieldSurface(water, _paddyWater);
        }
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = stone }, channels);
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = wood }, hatches);
        if (planted.Count > 0)
        {
            AddCropBatches(CropCluster(FoliageMaterial(new Color("#759449"), seasonal: true)), planted);
        }
        if (grain.Count > 0)
        {
            AddCropBatches(CropCluster(FoliageMaterial(new Color("#bbaa63"), seasonal: true), ripe: true), grain);
        }
        if (greens.Count > 0)
        {
            AddCropBatches(CropCluster(FoliageMaterial(new Color("#557a39"), seasonal: true), wide: true), greens);
        }
        AddBroadleafTrees(trees, wood, onField: false);

        void Ridge(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float height)
        {
            // The top is narrow and the sides meet the soil without a hard vertical box edge.
            Vector2 insideA = a.Lerp(c, 0.28f);
            Vector2 insideB = b.Lerp(d, 0.28f);
            Vector2 insideC = a.Lerp(c, 0.67f);
            Vector2 insideD = b.Lerp(d, 0.67f);
            Strip(a, b, insideA, insideB, 0.16f, height);
            Strip(insideA, insideB, insideC, insideD, height, height);
            Strip(insideC, insideD, c, d, height, 0.16f);
        }

        void Strip(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float low, float high)
        {
            if ((b - a).Cross(c - a) >= 0)
            {
                BankVertex(a, low);
                BankVertex(b, low);
                BankVertex(c, high);
                BankVertex(b, low);
                BankVertex(d, high);
                BankVertex(c, high);
            }
            else
            {
                BankVertex(a, low);
                BankVertex(c, high);
                BankVertex(b, low);
                BankVertex(b, low);
                BankVertex(c, high);
                BankVertex(d, high);
            }
        }

        void BankVertex(Vector2 at, float lift)
        {
            banks.SetUV(at);
            banks.AddVertex(Spatial(at, Deck + lift));
        }
    }

    private static Vector2[] BedCorners(Rect2 bounds, uint seed)
    {
        Vector2 a = bounds.Position;
        Vector2 b = bounds.End;
        float cut = Mathf.Min(2.15f + seed % 7 * 0.24f, Mathf.Min(bounds.Size.X, bounds.Size.Y) * 0.25f);
        return new[]
        {
            a + new Vector2(cut, 0f), new Vector2(b.X - cut * 0.63f, a.Y),
            new Vector2(b.X, a.Y + cut * 0.84f), b - new Vector2(0f, cut),
            b - new Vector2(cut * 0.86f, 0f), new Vector2(a.X + cut * 0.56f, b.Y),
            new Vector2(a.X, b.Y - cut * 0.75f), a + new Vector2(0f, cut * 0.72f),
        };
    }

    private static void Polygon(SurfaceTool surface, Vector2[] corners, Vector2 centre, float height)
    {
        for (int i = 0; i < corners.Length; i++)
        {
            FieldVertex(surface, centre, height);
            FieldVertex(surface, corners[i], height);
            FieldVertex(surface, corners[(i + 1) % corners.Length], height);
        }
    }

    private static Transform3D PlotTransform(Vector2 at, float height, Vector3 scale, float yaw = 0f) =>
        new(new Basis(Vector3.Up, yaw).ScaledLocal(scale), Spatial(at, height));

    private void AddCropBatches(Mesh mesh, List<Transform3D> crops)
    {
        if (crops.Count < 256)
        {
            AddFieldInstances(mesh, crops, castShadows: false);
            return;
        }

        // Keep distant plots out of the same culling bound as the crops beside the camera.
        const float sectionSize = 384f;
        var sections = new Dictionary<Vector2I, List<Transform3D>>();
        foreach (Transform3D crop in crops)
        {
            Vector3 at = crop.Origin;
            var cell = new Vector2I(Mathf.FloorToInt(at.X / sectionSize), Mathf.FloorToInt(at.Z / sectionSize));
            if (!sections.TryGetValue(cell, out List<Transform3D>? section))
            {
                sections.Add(cell, section = new List<Transform3D>());
            }
            section.Add(crop);
        }

        foreach (List<Transform3D> section in sections.Values)
        {
            MultiMesh batch = AddFieldInstances(mesh, section, castShadows: false)!.Multimesh!;
            // Leave room for the foliage shader's wind bend at the edge of the camera.
            batch.CustomAabb = batch.GetAabb().Grow(1f);
        }
    }

    private static ArrayMesh CropCluster(Material material, bool wide = false, bool ripe = false)
    {
        var surface = FieldSurface();
        surface.SetMaterial(material);
        int stems = ripe ? 3 : 5;
        for (int i = 0; i < stems; i++)
        {
            float yaw = i * 2.39f;
            Vector3 forward = new(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw));
            Vector3 cross = new(-forward.Z, 0f, forward.X);
            float spread = wide ? 0.76f : ripe ? 0.27f : 0.57f;
            float end = (wide ? 0.59f : ripe ? 0.83f : 0.77f) + (i % 3) * 0.086f;
            Vector3 top = forward * spread + Vector3.Up * end;
            Vector3 shoulder = forward * spread * 0.58f + Vector3.Up * (wide ? 0.60f : end * 0.68f);
            float width = wide ? 0.235f : ripe ? 0.067f : 0.13f;
            Vector3 left = shoulder + cross * width + Vector3.Up * 0.035f;
            Vector3 right = shoulder - cross * width;
            // A thin, closed leaf catches light on both sides with four faces.
            Vector3 inside = (left + right + top) * 0.25f;
            LeafFace(Vector3.Zero, left, right, inside);
            LeafFace(Vector3.Zero, top, left, inside);
            LeafFace(Vector3.Zero, right, top, inside);
            LeafFace(left, top, right, inside);
            if (ripe)
            {
                Vector3 foot = top - Vector3.Up * 0.115f;
                Vector3 tip = top + Vector3.Up * 0.145f;
                for (int corner = 0; corner < 4; corner++)
                {
                    Vector3 a = top + (corner % 2 == 0 ? forward : cross) * (corner < 2 ? 0.128f : -0.128f);
                    int next = (corner + 1) % 4;
                    Vector3 b = top + (next % 2 == 0 ? forward : cross) * (next < 2 ? 0.128f : -0.128f);
                    AddQuad(surface, foot, a, b, tip, flip: true);
                }
            }
        }
        surface.GenerateNormals();
        return surface.Commit();

        void LeafFace(Vector3 a, Vector3 b, Vector3 c, Vector3 interior)
        {
            bool reverse = (c - a).Cross(b - a).Dot(interior - a) > 0f;
            surface.AddVertex(a);
            surface.AddVertex(reverse ? c : b);
            surface.AddVertex(reverse ? b : c);
        }
    }
}
