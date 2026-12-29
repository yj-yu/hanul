using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    internal const string WillowLeavesShader = """
        shader_type spatial;
        render_mode cull_disabled, diffuse_toon, specular_disabled;
        uniform sampler2D spray : source_color, filter_linear_mipmap, repeat_disable;
        uniform float leaf_snow;
        uniform float wind_motion = 1.0;
        """ + "\n" + StreetSightShader + "\n" + PaintedPixelSampling + """

        void vertex() {
            vec2 base = MODEL_MATRIX[3].xz;
            float tip = clamp(-VERTEX.y, 0.0, 1.0);
            float breeze = sin(TIME * 1.12 + dot(base, vec2(0.067, 0.14)));
            VERTEX.x += breeze * tip * tip * 0.075 * wind_motion;
            VERTEX.z += sin(TIME * 0.8 + base.y * 0.062) * tip * 0.042 * wind_motion;
        }

        void fragment() {
            vec2 tile_size = vec2(textureSize(spray, 0));
            vec2 dx = dFdx(UV);
            vec2 dy = dFdy(UV);
            vec2 leaf_uv = painted_texels(UV * tile_size, dx * tile_size, dy * tile_size) / tile_size;
            vec4 leaves = textureGrad(spray, leaf_uv, dx, dy);
            ALBEDO = leaves.rgb * mix(vec3(0.76, 0.86, 0.72), vec3(0.92, 0.98, 0.81), UV.y);
            ALBEDO = mix(ALBEDO, vec3(0.58, 0.68, 0.68), leaf_snow * (1.0 - UV.y) * 0.56);
            ALPHA = leaves.a;
            ALPHA_SCISSOR_THRESHOLD = 0.40;
            ROUGHNESS = 1.0;
        """ + "\n" + StreetTreeCut + "\n" + """
        }
        """;

    private Shader? _willowShader;
    private static readonly Lazy<Texture2D[]> SharedWillowTextures =
        new(() => LoadFoliageTiles("res://assets/travel-vistas/willow-sprays-2x2.png"));

    private void AddWillows(IReadOnlyList<(Vector2 Feet, float Height, uint Seed)> willows, bool onField)
    {
        if (willows.Count == 0)
        {
            return;
        }

        string[] colours = { "#5a6d41", "#738653", "#546a43", "#7a7c42" };
        Texture2D[] textures = WillowTextures();
        bool hasPaintedLeaves = textures.Length == colours.Length;
        var wood = new List<Transform3D>();
        var crowns = new List<Transform3D>();
        var foliage = new List<Transform3D>[colours.Length];
        for (int i = 0; i < foliage.Length; i++)
        {
            foliage[i] = new List<Transform3D>();
        }

        foreach ((Vector2 feet, float height, uint seed) in willows)
        {
            Vector3 root = onField ? GroundSpatial(feet) : Spatial(feet, Deck);
            float phase = seed % 77 * 0.081f;
            Vector2 tilt = Vector2.FromAngle(phase) * height * 0.10f;
            Vector3 knee = root + new Vector3(tilt.X * 0.36f, height * 0.28f, tilt.Y * 0.36f);
            Vector3 fork = root + new Vector3(tilt.X, height * 0.63f, tilt.Y);
            AddBranch(root - Vector3.Up * 0.5f, knee, height * 0.095f);
            AddBranch(knee, fork, height * 0.078f);

            for (int i = 0; i < 5; i++)
            {
                float angle = phase + i * 2.40f;
                Vector3 radial = new(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 tangent = new(-radial.Z, 0f, radial.X);
                float reach = height * (0.32f + (seed + (uint)i * 7) % 8 * 0.021f);
                Vector3 arch = fork + radial * (reach * 0.54f) + Vector3.Up * height * (0.27f + i % 2 * 0.05f);
                Vector3 end = arch + radial * (reach * 0.44f) - Vector3.Up * height * 0.06f;
                AddBranch(fork - Vector3.Up * (i % 3) * height * 0.03f, arch, height * 0.047f);
                AddBranch(arch, end, height * 0.025f);
                Vector3 cap = arch.Lerp(end, 0.40f) + Vector3.Up * height * 0.03f;
                var oval = new Basis(Vector3.Up, -angle).ScaledLocal(new Vector3(height * 0.31f, height * 0.125f, height * 0.25f));
                crowns.Add(new Transform3D(oval, cap));
                for (int j = 0; j < 5; j++)
                {
                    int variant = (int)((seed + (uint)(i * 5 + j)) % (uint)colours.Length);
                    float drape = height * (0.40f + variant * 0.060f + j % 2 * 0.075f);
                    float wide = height * (0.23f + (4 - j) * 0.022f);
                    Vector3 top = arch.Lerp(end, (j + 1) * 0.16f) + tangent * ((j - 2f) * height * 0.075f);
                    top += Vector3.Up * (height * (0.060f - j * 0.018f));
                    float yaw = -angle + j * 0.73f;
                    var spray = new Basis(Vector3.Up, yaw) * new Basis(Vector3.Right, (j - 2) * 0.12f);
                    foliage[variant].Add(new Transform3D(spray.ScaledLocal(new Vector3(wide, drape, wide)), top));
                }

                if (hasPaintedLeaves)
                {
                    // Three overlapping painted fronds form the top of each branch.
                    Vector3 upper = arch + Vector3.Up * (height * 0.17f);
                    for (int j = 0; j < 3; j++)
                    {
                        int variant = (int)((seed + (uint)(i + j * 3)) % (uint)foliage.Length);
                        float offset = j - 1f;
                        Basis lean = new Basis(Vector3.Up, -angle + 0.52f + offset * 0.93f)
                            * new Basis(Vector3.Right, -1.10f + offset * 0.19f);
                        Vector3 scale = new(height * 0.37f, height * 0.35f, height * 0.28f);
                        Vector3 origin = upper + tangent * (height * 0.085f * offset) + radial * (height * 0.07f);
                        foliage[variant].Add(new Transform3D(lean.ScaledLocal(scale), origin));
                    }
                }
            }
        }

        var branchMesh = new CylinderMesh { Height = 1f, TopRadius = 0.29f, BottomRadius = 0.5f, RadialSegments = 6, Rings = StraightRings,
            Material = BranchMaterial(TreeBark.Willow) ?? FieldMaterial(new Color("#63523e")) };
        AddGroveInstances(branchMesh, wood);
        ArrayMesh crownMesh = CanopyVolume(FoliageMaterial(new Color("#4e6138"), seasonal: !onField));
        if (AddFieldInstances(crownMesh, crowns) is { } crownBatch && hasPaintedLeaves)
        {
            // The compact crown mesh keeps the existing shadow budget. Only the painted fronds are visible.
            crownBatch.CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly;
            crownBatch.Name = "WillowShadowCrown";
        }
        for (int i = 0; i < foliage.Length; i++)
        {
            if (foliage[i].Count == 0)
            {
                continue;
            }
            if (!hasPaintedLeaves)
            {
                var fallback = new SphereMesh { Height = 1f, Radius = 0.5f, RadialSegments = 6, Rings = 4,
                    Material = FoliageMaterial(new Color(colours[i]), seasonal: !onField) };
                var droop = foliage[i].Select(spray => spray.TranslatedLocal(Vector3.Down * 0.46f)).ToArray();
                AddGroveInstances(fallback, droop, castShadows: false, wind: 4f);
                continue;
            }

            var material = TreeMaterial(ref _willowShader, WillowLeavesShader);
            material.SetShaderParameter("spray", textures[i]);
            TrackFoliageWind(material);
            if (!onField)
            {
                _seasonCanopy.Add(material);
            }
            AddGroveInstances(WillowSprayMesh(material), foliage[i], castShadows: false, wind: 4f);
        }

        void AddBranch(Vector3 from, Vector3 to, float width)
        {
            Vector3 direction = (to - from).Normalized();
            Vector3 across = direction.Cross(Vector3.Forward).Normalized();
            var axis = new Basis(across, direction, across.Cross(direction));
            wood.Add(new Transform3D(axis.ScaledLocal(new Vector3(width, from.DistanceTo(to) + 0.18f, width)), (from + to) * 0.5f));
        }
    }

    internal static ArrayMesh WillowSprayMesh(Material material)
    {
        var surface = FieldSurface();
        surface.SetMaterial(material);
        const int segments = 5;
        for (int row = 0; row < segments; row++)
        {
            float y = (float)row / segments;
            float next = (float)(row + 1) / segments;
            Vertex(0f, y);
            Vertex(1f, y);
            Vertex(0f, next);
            Vertex(1f, y);
            Vertex(1f, next);
            Vertex(0f, next);
        }
        surface.GenerateNormals();
        return surface.Commit();

        void Vertex(float x, float y)
        {
            float side = x - 0.5f;
            float taper = 1.01f - y * 0.34f;
            float curl = Mathf.Sin(y * 2.12f) * 0.22f;
            surface.SetUV(new Vector2(x, y));
            surface.AddVertex(new Vector3(side * taper + y * y * 0.18f, -y, curl + side * y * 0.18f));
        }
    }

    private static bool NearTownWater(TownPlan plan, int tile, Vector2 feet)
    {
        int column = Mathf.FloorToInt(feet.X / tile);
        int row = Mathf.FloorToInt(feet.Y / tile);
        for (int y = row - 3; y <= row + 3; y++)
        {
            for (int x = column - 3; x <= column + 3; x++)
            {
                if (Math.Abs(x - column) + Math.Abs(y - row) <= 3 && plan.InBounds(x, y)
                    && plan[x, y] == TownTile.Water)
                {
                    return true;
                }
            }
        }
        return false;
    }

    internal static Texture2D[] WillowTextures() => SharedWillowTextures.Value;

    internal static Texture2D[] LoadFoliageTiles(string path)
    {
        using var sheet = new Image();
        byte[] bytes = Godot.FileAccess.GetFileAsBytes(path);
        if (bytes.Length == 0 || sheet.LoadPngFromBuffer(bytes) != Error.Ok
            || sheet.GetWidth() != 512 || sheet.GetHeight() != 512)
        {
            return Array.Empty<Texture2D>();
        }
        var tiles = new Texture2D[4];
        for (int i = 0; i < tiles.Length; i++)
        {
            using Image tile = sheet.GetRegion(new Rect2I(i % 2 * 256, i / 2 * 256, 256, 256));
            tile.GenerateMipmaps();
            tiles[i] = ImageTexture.CreateFromImage(tile);
        }
        return tiles;
    }
}
