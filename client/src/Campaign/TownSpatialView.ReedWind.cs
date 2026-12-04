using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string ReedWindShader = """
        shader_type spatial;
        render_mode cull_disabled, diffuse_burley, specular_disabled;
        uniform vec4 stem_tint : source_color;
        uniform vec4 leaf_tint : source_color;
        uniform vec4 seed_tint : source_color;
        uniform float motion;
        varying float height;
        varying vec2 parts;

        void vertex() {
            height = clamp(VERTEX.y, 0.0, 1.0);
            parts = COLOR.rg;
            vec2 bank = MODEL_MATRIX[3].xz;
            float position = dot(bank, vec2(0.017, 0.024));
            float phase = TIME * 1.24;
            float wind = 1.38 * sin(phase - position) + 0.44 * sin(phase * 2.2 - position * 2.3);
            float bend = height * height;
            vec2 stretch = vec2(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[2].xyz));
            VERTEX.xz += vec2(wind, wind * 0.31) * bend * motion / max(stretch, vec2(0.1));
        }

        void fragment() {
            vec3 pigment = mix(stem_tint.rgb, leaf_tint.rgb, parts.y);
            pigment = mix(pigment, seed_tint.rgb, parts.x);
            ALBEDO = pigment * mix(0.68, 1.12, height);
            ROUGHNESS = 1.0;
        }
        """;

    private ShaderMaterial? _wetlandReedMaterial;
    private bool? _wetlandReedsStill;

    private void AddReedPatches(List<Vector2> banks, Func<Vector2, bool> canPlace)
    {
        if (banks.Count == 0)
        {
            return;
        }

        var cattails = new List<Transform3D>();
        var blades = new List<Transform3D>();
        foreach (Vector2 bank in banks)
        {
            uint group = TownGround.Hash((int)bank.X, (int)bank.Y, 1713);
            int sprouts = 4 + (int)(group % 5);
            for (int i = 0; i < sprouts; i++)
            {
                uint key = TownGround.Hash(i, (int)(bank.X + bank.Y), group);
                float angle = (key >> 16) * (Mathf.Tau / 65536f);
                Vector2 foot = bank + Vector2.FromAngle(angle) * (1.2f + key % 16 * 0.52f);
                if (!canPlace(foot))
                {
                    continue;
                }

                bool seed = (key >> 5) % 5 < 2;
                float height = (seed ? 10.6f : 6.4f) + ((key >> 9) % 12) * 0.61f;
                float width = 2.8f + (key >> 20) % 9 * 0.28f;
                Basis yaw = new Basis(Vector3.Up, angle);
                var stem = new Transform3D(yaw.ScaledLocal(new Vector3(width, height, width)),
                    GroundSpatial(foot, -0.22f));
                (seed ? cattails : blades).Add(stem);
            }
        }

        if (_wetlandReedMaterial is null)
        {
            _wetlandReedMaterial = new ShaderMaterial { Shader = new Shader { Code = ReedWindShader } };
            _wetlandReedMaterial.SetShaderParameter("stem_tint", new Color("#73794e"));
            _wetlandReedMaterial.SetShaderParameter("leaf_tint", new Color("#6a864b"));
            _wetlandReedMaterial.SetShaderParameter("seed_tint", new Color("#a97d46"));
            UpdateWetlandReedWind();
        }

        AddReedBatch(cattails, withSeed: true);
        AddReedBatch(blades, withSeed: false);
    }

    private void AddReedBatch(List<Transform3D> plants, bool withSeed)
    {
        if (plants.Count > 0 && AddFieldInstances(BuildReedMesh(withSeed), plants, castShadows: false) is { } batch)
        {
            batch.ExtraCullMargin = 2f;
            batch.Name = withSeed ? "RiverCattails" : "RiverReedLeaves";
        }
    }

    private ArrayMesh BuildReedMesh(bool withSeed)
    {
        var surface = FieldSurface();
        surface.SetMaterial(_wetlandReedMaterial!);
        Color stem = Colors.Black;
        Color leaf = Colors.Lime;
        Color seed = Colors.Red;
        Vector3 middle = new(0.075f, 0.51f, 0.018f);
        Vector3 tip = new(0.21f, withSeed ? 0.88f : 0.98f, 0.08f);
        for (int cross = 0; cross < 2; cross++)
        {
            Vector3 side = cross == 0 ? Vector3.Right : Vector3.Back;
            Ribbon(Vector3.Zero, middle, tip, side * 0.057f, side * 0.042f, stem);
        }
        Ribbon(new Vector3(0.016f, 0.27f, 0f), new Vector3(-0.34f, 0.53f, 0.06f),
            new Vector3(-0.72f, 0.64f, 0.14f), Vector3.Back * 0.065f, Vector3.Back * 0.12f, leaf);
        Ribbon(new Vector3(0.042f, 0.45f, 0f), new Vector3(0.36f, 0.64f, -0.16f),
            new Vector3(0.63f, 0.73f, -0.33f), Vector3.Right * 0.052f, Vector3.Right * 0.10f, leaf);

        if (withSeed)
        {
            // The tapered brown head shares its top and bottom positions with the bending stem.
            const int sides = 5;
            for (int side = 0; side < sides; side++)
            {
                float a = side * (Mathf.Tau / sides);
                float b = (side + 1) * (Mathf.Tau / sides);
                Vector3 baseA = SeedRing(a, 0.80f, 0.054f);
                Vector3 baseB = SeedRing(b, 0.80f, 0.054f);
                Vector3 bodyA = SeedRing(a, 0.86f, 0.12f);
                Vector3 bodyB = SeedRing(b, 0.86f, 0.12f);
                Vector3 neckA = SeedRing(a, 0.97f, 0.08f);
                Vector3 neckB = SeedRing(b, 0.97f, 0.08f);
                Triangle(SeedRing(a, 0.78f, 0f), baseB, baseA, seed);
                Quad(baseA, baseB, bodyA, bodyB, seed);
                Quad(bodyA, bodyB, neckA, neckB, seed);
                Triangle(neckA, neckB, SeedRing(a, 1f, 0f), seed);
            }
        }
        surface.GenerateNormals();
        return surface.Commit();

        Vector3 SeedRing(float angle, float height, float radius) =>
            new(tip.X + (height - 0.88f) * 0.24f + Mathf.Cos(angle) * radius,
                height, tip.Z + Mathf.Sin(angle) * radius);

        void Ribbon(Vector3 root, Vector3 hinge, Vector3 end, Vector3 rootWidth, Vector3 hingeWidth, Color colour)
        {
            Quad(root - rootWidth, root + rootWidth, hinge - hingeWidth, hinge + hingeWidth, colour);
            Triangle(hinge - hingeWidth, hinge + hingeWidth, end, colour);
        }

        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color colour)
        {
            Triangle(a, b, c, colour);
            Triangle(c, b, d, colour);
        }

        void Triangle(Vector3 a, Vector3 b, Vector3 c, Color colour)
        {
            surface.SetColor(colour);
            surface.AddVertex(a);
            surface.AddVertex(b);
            surface.AddVertex(c);
        }
    }

    private void UpdateWetlandReedWind()
    {
        bool still = UiFx.Still || GameOptions.LowGraphics;
        if (_wetlandReedMaterial is { } material && _wetlandReedsStill != still)
        {
            _wetlandReedsStill = still;
            material.SetShaderParameter("motion", still ? 0f : 1f);
        }
    }
}
