using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string WillowLeavesShader = """
        shader_type spatial;
        render_mode cull_disabled, diffuse_toon, specular_disabled;
        uniform sampler2D spray : source_color, filter_nearest_mipmap, repeat_disable;
        uniform float leaf_snow;

        void vertex() {
            vec2 base = MODEL_MATRIX[3].xz;
            float tip = clamp(-VERTEX.y, 0.0, 1.0);
            float breeze = sin(TIME * 1.12 + dot(base, vec2(0.067, 0.14)));
            VERTEX.x += breeze * tip * tip * 0.075;
            VERTEX.z += sin(TIME * 0.8 + base.y * 0.062) * tip * 0.042;
        }

        void fragment() {
            vec4 leaves = texture(spray, UV);
            ALBEDO = leaves.rgb * mix(vec3(0.80, 0.88, 0.77), vec3(0.98, 0.97, 0.85), UV.y);
            ALBEDO = mix(ALBEDO, vec3(0.58, 0.68, 0.68), leaf_snow * (1.0 - UV.y) * 0.56);
            ALPHA = leaves.a;
            ALPHA_SCISSOR_THRESHOLD = 0.40;
            ROUGHNESS = 1.0;
        }
        """;

    private Shader? _willowShader;
    private Texture2D[]? _willowTextures;

    private void AddWillows(IReadOnlyList<(Vector2 Feet, float Height, uint Seed)> willows, bool onField)
    {
        if (willows.Count == 0)
        {
            return;
        }

        string[] colours = { "#5a6d41", "#738653", "#546a43", "#7a7c42" };
        Texture2D[] textures = WillowTextures();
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
                var oval = new Basis(Vector3.Up, -angle).ScaledLocal(new Vector3(height * 0.35f, height * 0.155f, height * 0.27f));
                crowns.Add(new Transform3D(oval, cap));
                for (int j = 0; j < 4; j++)
                {
                    int variant = (int)((seed + (uint)(i * 5 + j)) % (uint)colours.Length);
                    float drape = height * (0.42f + variant * 0.075f + j % 2 * 0.055f);
                    float wide = height * (0.21f + (3 - j) * 0.026f);
                    Vector3 top = arch.Lerp(end, (j + 1) * 0.19f) + tangent * ((j - 1.5f) * height * 0.069f);
                    top += Vector3.Up * (height * (0.045f - j * 0.016f));
                    float yaw = -angle + j * 0.65f;
                    foliage[variant].Add(new Transform3D(new Basis(Vector3.Up, yaw).ScaledLocal(
                        new Vector3(wide, drape, wide)), top));
                }
            }
        }

        var branchMesh = new CylinderMesh { Height = 1f, TopRadius = 0.29f, BottomRadius = 0.5f, RadialSegments = 6,
            Material = FieldMaterial(new Color("#63523e")) };
        AddFieldInstances(branchMesh, wood);
        var crownMesh = new SphereMesh { Height = 1f, Radius = 0.5f, RadialSegments = 7, Rings = 4,
            Material = FoliageMaterial(new Color("#617347"), seasonal: !onField) };
        AddFieldInstances(crownMesh, crowns);
        for (int i = 0; i < foliage.Length; i++)
        {
            if (foliage[i].Count == 0)
            {
                continue;
            }
            if (textures.Length != foliage.Length)
            {
                var fallback = new SphereMesh { Height = 1f, Radius = 0.5f, RadialSegments = 6, Rings = 4,
                    Material = FoliageMaterial(new Color(colours[i]), seasonal: !onField) };
                var droop = foliage[i].Select(spray => spray.TranslatedLocal(Vector3.Down * 0.46f)).ToArray();
                AddFieldInstances(fallback, droop, castShadows: false);
                continue;
            }

            _willowShader ??= new Shader { Code = WillowLeavesShader };
            var material = new ShaderMaterial { Shader = _willowShader };
            material.SetShaderParameter("spray", textures[i]);
            if (!onField)
            {
                _seasonCanopy.Add(material);
            }
            AddFieldInstances(WillowSprayMesh(material), foliage[i], castShadows: false);
        }

        void AddBranch(Vector3 from, Vector3 to, float width)
        {
            Vector3 direction = (to - from).Normalized();
            Vector3 across = direction.Cross(Vector3.Forward).Normalized();
            var axis = new Basis(across, direction, across.Cross(direction));
            wood.Add(new Transform3D(axis.ScaledLocal(new Vector3(width, from.DistanceTo(to) + 0.18f, width)), (from + to) * 0.5f));
        }
    }

    private static ArrayMesh WillowSprayMesh(Material material)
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

    private Texture2D[] WillowTextures()
    {
        if (_willowTextures is not null)
        {
            return _willowTextures;
        }
        const string path = "res://assets/travel-vistas/willow-sprays-2x2.png";
        using var sheet = new Image();
        byte[] bytes = Godot.FileAccess.GetFileAsBytes(path);
        if (bytes.Length == 0 || sheet.LoadPngFromBuffer(bytes) != Error.Ok
            || sheet.GetWidth() != 512 || sheet.GetHeight() != 512)
        {
            return _willowTextures = Array.Empty<Texture2D>();
        }
        var tiles = new Texture2D[4];
        for (int i = 0; i < tiles.Length; i++)
        {
            using Image tile = sheet.GetRegion(new Rect2I(i % 2 * 256, i / 2 * 256, 256, 256));
            tile.GenerateMipmaps();
            tiles[i] = ImageTexture.CreateFromImage(tile);
        }
        return _willowTextures = tiles;
    }
}
