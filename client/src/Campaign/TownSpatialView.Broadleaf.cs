using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const int FoliageCutAlpha = 141; // First RGBA8 value accepted by the shader's 0.55 alpha cutoff.
    private const int FoliageMinRepairAlpha = 96; // Keep weak fringe samples from becoming solid.
    private const int FoliageLastRepairMip = 5; // Keep the uncorrected fade once each cell is smaller than 8×8.

    private const string FoliageSprayShader = """
        shader_type spatial;
        render_mode cull_disabled, diffuse_toon, specular_disabled;
        uniform sampler2D leaves : source_color, filter_linear_mipmap, repeat_disable;
        uniform float leaf_snow;
        uniform float leaf_autumn;
        uniform float wind_motion;
        uniform bool conifer = false;
        varying vec2 leaf_uv;
        varying vec2 leaf_variant;
        """ + "\n" + StreetSightShader + """

        void vertex() {
            float cell = floor(INSTANCE_CUSTOM.r * 4.0);
            vec2 quadrant = vec2(mod(cell, 2.0), floor(cell / 2.0));
            leaf_uv = (quadrant + mix(vec2(0.003), vec2(0.997), UV)) * 0.5;
            leaf_variant = INSTANCE_CUSTOM.gb;
            vec2 root = MODEL_MATRIX[3].xz;
            float wind = sin(TIME * 0.94 - dot(root, vec2(0.021, 0.026)));
            float lift = 1.0 - UV.y;
            float bend = wind * lift * lift * wind_motion;
            VERTEX.x += bend * 0.057;
            VERTEX.z += bend * 0.034;
        }

        void fragment() {
            vec4 art = texture(leaves, leaf_uv);
            float leaf = smoothstep(0.005, 0.15, art.g - art.r * 0.84);
            float shade = dot(art.rgb, vec3(0.27, 0.60, 0.13));
            vec3 pigment = art.rgb * mix(vec3(0.78, 0.87, 0.72), vec3(1.04, 1.03, 0.92), leaf_variant.y);
            pigment = mix(pigment, vec3(1.25, 0.76, 0.32) * shade, leaf * leaf_variant.x * 0.82);
            if (conifer) {
                pigment *= mix(vec3(0.65, 0.75, 0.72), vec3(0.91, 0.99, 0.97), leaf);
            }
            if (leaf_autumn > 0.0) {
                float turnover = leaf_autumn * (0.19 + leaf_variant.y * 0.62);
                vec3 seasonal_hue = mix(vec3(1.35, 1.03, 0.29), vec3(1.41, 0.58, 0.21), leaf_variant.y);
                pigment = mix(pigment, shade * seasonal_hue, leaf * turnover);
            }
            float dust = smoothstep(0.34, 0.86, 1.0 - UV.y) * leaf * leaf_snow;
            ALBEDO = mix(pigment, vec3(0.48, 0.56, 0.63), dust * 0.68);
            ALPHA = art.a;
            ALPHA_SCISSOR_THRESHOLD = 0.55;
            ROUGHNESS = 1.0;
        """ + "\n" + StreetTreeCut + "\n" + """
        }
        """;

    private static readonly Lazy<Texture2D?> SharedBroadleafAtlas =
        new(() => LoadFoliageAtlas("res://assets/travel-vistas/broadleaf-sprays-2x2.png"));
    private Shader? _foliageSprayShader;

    private static Texture2D? BroadleafAtlas() => SharedBroadleafAtlas.Value;

    private static Texture2D? LoadFoliageAtlas(string path)
    {
        using var image = new Image();
        byte[] png = Godot.FileAccess.GetFileAsBytes(path);
        if (png.Length > 0 && image.LoadPngFromBuffer(png) == Error.Ok
            && image.GetWidth() == 512 && image.GetHeight() == 512)
        {
            image.GenerateMipmaps();
            if (image.GetFormat() == Image.Format.Rgba8)
            {
                PreserveFoliageMipCoverage(image);
            }
            return ImageTexture.CreateFromImage(image);
        }
        return null;
    }

    private static void PreserveFoliageMipCoverage(Image image)
    {
        int atlasWidth = image.GetWidth();
        int sourceCellWidth = atlasWidth / 2;
        byte[] data = image.GetData();
        Span<int> sourceCoverage = stackalloc int[4];
        sourceCoverage.Clear();
        for (int y = 0; y < atlasWidth; y++)
        {
            int row = (y / sourceCellWidth) * 2;
            for (int x = 0; x < atlasWidth; x++)
            {
                if (data[(y * atlasWidth + x) * 4 + 3] >= FoliageCutAlpha)
                {
                    sourceCoverage[row + x / sourceCellWidth]++;
                }
            }
        }

        Span<int> eligible = stackalloc int[FoliageCutAlpha - FoliageMinRepairAlpha];
        bool changed = false;
        int lastMip = Math.Min(FoliageLastRepairMip, image.GetMipmapCount());
        for (int level = 1; level <= lastMip; level++)
        {
            int width = atlasWidth >> level;
            int cellWidth = width / 2;
            int start = (int)image.GetMipmapOffset(level);
            for (int cell = 0; cell < sourceCoverage.Length; cell++)
            {
                int target = sourceCoverage[cell] >> (level * 2);
                int cellStart = start + (cell / 2 * cellWidth * width + cell % 2 * cellWidth) * 4 + 3;
                changed |= RestoreFoliageMipCell(data, cellStart, width * 4, cellWidth, target, eligible);
            }
        }
        if (changed)
        {
            image.SetData(atlasWidth, atlasWidth, true, Image.Format.Rgba8, data);
        }
    }

    private static bool RestoreFoliageMipCell(byte[] data, int start, int stride, int width, int target, Span<int> eligible)
    {
        eligible.Clear();
        int covered = 0;
        for (int y = 0; y < width; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int alpha = data[start + y * stride + x * 4];
                if (alpha >= FoliageCutAlpha)
                {
                    covered++;
                }
                else if (alpha >= FoliageMinRepairAlpha && x > 0 && x < width - 1 && y > 0 && y < width - 1)
                {
                    eligible[alpha - FoliageMinRepairAlpha]++;
                }
            }
        }
        if (covered >= target)
        {
            return false;
        }

        int cutoff = FoliageCutAlpha;
        for (int bin = eligible.Length - 1; bin >= 0; bin--)
        {
            covered += eligible[bin];
            if (covered > target)
            {
                break;
            }
            if (eligible[bin] > 0)
            {
                cutoff = FoliageMinRepairAlpha + bin;
            }
        }
        if (cutoff == FoliageCutAlpha)
        {
            return false;
        }

        // A one-texel border keeps filter samples at the shared quadrant edges unchanged.
        for (int y = 1; y < width - 1; y++)
        {
            for (int x = 1; x < width - 1; x++)
            {
                int index = start + y * stride + x * 4;
                int alpha = data[index];
                data[index] = (byte)(alpha < cutoff
                    ? alpha * FoliageCutAlpha / cutoff
                    : FoliageCutAlpha + (alpha - cutoff) * (255 - FoliageCutAlpha) / (255 - cutoff));
            }
        }
        return true;
    }

    private void AddFoliageSprays(Texture2D atlas, IReadOnlyList<(Transform3D Placement, Color Variants)> sprays,
        bool seasonal, Func<Material, ArrayMesh> buildMesh, bool autumn = false, bool conifer = false)
    {
        var material = TreeMaterial(ref _foliageSprayShader, FoliageSprayShader);
        material.SetShaderParameter("leaves", atlas);
        material.SetShaderParameter("conifer", conifer);
        TrackFoliageWind(material);
        if (autumn)
        {
            TrackAutumnLeaves(material);
        }
        if (seasonal)
        {
            _seasonCanopy.Add(material);
        }

        Mesh mesh = buildMesh(material);
        if (sprays.Count >= 12 && (CullFieldGroves || (seasonal && _townGround != null && _builtStreet == null)))
        {
            AddStreetSprays(mesh, sprays);
            return;
        }

        var instances = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseCustomData = true,
            Mesh = mesh,
            InstanceCount = sprays.Count,
        };
        if (sprays.Count < 64)
        {
            for (int i = 0; i < sprays.Count; i++)
            {
                instances.SetInstanceTransform(i, sprays[i].Placement);
                instances.SetInstanceCustomData(i, sprays[i].Variants);
            }
        }
        else instances.Buffer = FoliageBuffer(sprays);
        _fortifications.AddChild(new MultiMeshInstance3D
        {
            Multimesh = instances,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ExtraCullMargin = 5f,
        });
    }

    // The atlas cell and leaf colour must move with the same three transform rows.
    private const int FoliageStride = 16;
    private static float[] FoliageBuffer(IReadOnlyList<(Transform3D Placement, Color Variants)> sprays)
    {
        var buffer = new float[sprays.Count * FoliageStride];
        for (int i = 0; i < sprays.Count; i++)
        {
            (Transform3D placement, Color variants) = sprays[i];
            int offset = i * FoliageStride;
            WriteFieldTransform(buffer, offset, placement);
            buffer[offset + 12] = variants.R;
            buffer[offset + 13] = variants.G;
            buffer[offset + 14] = variants.B;
            buffer[offset + 15] = variants.A;
        }
        return buffer;
    }

    private void AddStreetSprays(Mesh mesh, IReadOnlyList<(Transform3D Placement, Color Variants)> sprays)
    {
        // Each tree already writes adjacent sprays. Keep their exact draw order
        // (including overlapping cutouts) and skip entire off-screen runs.
        Aabb shape = mesh.GetAabb();
        Aabb all = sprays[0].Placement * shape;
        var groups = new List<StreetCell>();
        for (int start = 0; start < sprays.Count;)
        {
            Transform3D first = sprays[start].Placement;
            Aabb bounds = first * shape;
            int end = start + 1;
            while (end < sprays.Count)
            {
                Transform3D next = sprays[end].Placement;
                Vector3 gap = next.Origin - first.Origin;
                if (Mathf.Abs(gap.X) > 56f || Mathf.Abs(gap.Z) > 56f) break;
                bounds = bounds.Merge(next * shape);
                end++;
            }
            // The shader moves leaf tips. Include the same margin in the
            // per-run test and in Godot's bound on the entire MultiMesh.
            bounds = bounds.Grow(5f);
            all = all.Merge(bounds);
            groups.Add(new StreetCell(bounds.GetCenter(), bounds.Size * .5f, start, end - start));
            start = end;
        }
        CommitStreetBatch(mesh, false, groups, all, FoliageBuffer(sprays), null, custom: true);
    }

    private static ArrayMesh BroadleafSprayMesh(Material material)
    {
        var surface = FieldSurface();
        surface.SetMaterial(material);
        const int rows = 4;
        const int columns = 4;
        for (int row = 0; row < rows; row++)
        {
            float v = row / (float)rows;
            float nextV = (row + 1) / (float)rows;
            for (int column = 0; column < columns; column++)
            {
                float u = column / (float)columns;
                float nextU = (column + 1) / (float)columns;
                Vertex(u, v);
                Vertex(nextU, v);
                Vertex(u, nextV);
                Vertex(u, nextV);
                Vertex(nextU, v);
                Vertex(nextU, nextV);
            }
        }
        surface.GenerateNormals();
        return surface.Commit();

        void Vertex(float u, float v)
        {
            float rise = 1f - v;
            float spread = u - 0.5f;
            float arch = Mathf.Sin(rise * 2.44f) * 0.21f + spread * spread * 0.21f;
            surface.SetUV(new Vector2(u, v));
            surface.AddVertex(new Vector3(spread + rise * 0.085f, rise, arch + rise * 0.12f));
        }
    }
}
