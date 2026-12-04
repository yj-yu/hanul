using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string SpringSteamShader = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, depth_draw_never, blend_mix;

        uniform float water_motion = 1.0;

        void vertex() {
            MODELVIEW_MATRIX = mat4(vec4(1.0, 0.0, 0.0, 0.0), vec4(0.0, 1.0, 0.0, 0.0),
                vec4(0.0, 0.0, 1.0, 0.0), VIEW_MATRIX * MODEL_MATRIX[3]);
        }

        void fragment() {
            float height = 1.0 - UV.y;
            float t = TIME * water_motion;
            float drift = sin(height * 7.4 - t * 0.52) * (0.10 + height * 0.13);
            float column = abs(UV.x - 0.5 - drift);
            float soft = 1.0 - smoothstep(0.08, 0.44, column);
            float fade = smoothstep(0.0, 0.20, height) * (1.0 - smoothstep(0.31, 1.0, height));
            float breath = 0.74 + 0.26 * sin(height * 10.0 - t * 0.85);
            ALBEDO = vec3(0.73, 0.85, 0.83);
            ALPHA = soft * fade * breath * 0.35;
        }
        """;

    private Shader? _springSteamShader;

    private void AddHotSpring(Node3D site, uint seed)
    {
        const int sides = 24;
        const float waterLevel = 1.14f;
        Vector2 centre = new(0f, -8.4f);
        float phase = seed % 83 * 0.076f;
        var rim = new Vector2[sides];
        for (int i = 0; i < sides; i++)
        {
            float angle = i * Mathf.Tau / sides;
            float rock = 1f + 0.091f * Mathf.Sin(angle * 3f + phase)
                + 0.074f * Mathf.Sin(angle * 5f - phase * 1.7f);
            rim[i] = centre + new Vector2(Mathf.Cos(angle) * 15.3f, Mathf.Sin(angle) * 9.25f) * rock;
        }

        Mesh pale = CliffRock("#a09b7d", damp: true);
        Mesh dark = CliffRock("#67746b", damp: true);
        var rims = new List<Transform3D>(sides);
        var springhead = new List<Transform3D>(7);
        using var water = FieldSurface();

        for (int i = 0; i < sides; i++)
        {
            Vector2 outer = rim[i];
            Vector2 next = rim[(i + 1) % sides];
            Vector2 inner = centre.Lerp(outer, 0.62f);
            Vector2 innerNext = centre.Lerp(next, 0.62f);
            Vertex(centre, waterLevel, 1f);
            Vertex(inner, waterLevel, 0.84f);
            Vertex(innerNext, waterLevel, 0.84f);
            Vertex(inner, waterLevel, 0.84f);
            Vertex(outer, waterLevel, 0.03f);
            Vertex(next, waterLevel, 0.03f);
            Vertex(inner, waterLevel, 0.84f);
            Vertex(next, waterLevel, 0.03f);
            Vertex(innerNext, waterLevel, 0.84f);

            float size = (TownGround.Hash(i, 13, seed) % 17) / 16f;
            Vector2 angleAt = (outer + next) * 0.5f;
            float yaw = Mathf.Atan2(next.X - outer.X, next.Y - outer.Y);
            Rock(rims, angleAt, 1.07f + size * 0.32f, new Vector3(3.15f + size * 2.5f, 2.5f + size * 2.5f,
                3.2f + size * 2.85f), yaw + phase * 0.07f);
        }

        Rock(springhead, new Vector2(-4.9f, -17.6f), 3.3f, new Vector3(10.1f, 7f, 9.2f), -0.22f);
        Rock(springhead, new Vector2(2.3f, -19.8f), 3.8f, new Vector3(8.2f, 7.7f, 8.7f), 0.37f);
        Rock(springhead, new Vector2(6.8f, -16.0f), 2.65f, new Vector3(7.4f, 5.6f, 8.3f), 0.21f);
        Rock(springhead, new Vector2(-8.4f, -13.2f), 2.0f, new Vector3(5.6f, 4.0f, 6.5f), -0.64f);
        Rock(rims, new Vector2(0.2f, -16.8f), 4.9f, new Vector3(5.4f, 2.3f, 4.8f), 0.34f);
        Rock(rims, new Vector2(5.3f, -14.6f), 2.55f, new Vector3(5.8f, 3.7f, 4.6f), -0.12f);

        // A narrow overfall joins the shallow edge of the pool.
        Vertex(new Vector2(-1.4f, -16.5f), 5.6f, 0.35f);
        Vertex(new Vector2(1.1f, -16.7f), 5.6f, 0.39f);
        Vertex(new Vector2(-2.3f, -13.7f), waterLevel + 0.04f, 0.16f);
        Vertex(new Vector2(1.1f, -16.7f), 5.6f, 0.39f);
        Vertex(new Vector2(2.2f, -13.1f), waterLevel + 0.04f, 0.16f);
        Vertex(new Vector2(-2.3f, -13.7f), waterLevel + 0.04f, 0.16f);

        AddFieldSurface(water, WaterMaterial(new Color("#357a71"), hasShore: true, flow: 1.16f,
            bed: TerrainMaterial.RiverPebbles, freshwaterChannel: true), site);
        AddFieldInstances(pale, rims, site);
        AddFieldInstances(dark, springhead, site);

        _springSteamShader ??= new Shader { Code = SpringSteamShader };
        var steam = new ShaderMaterial { Shader = _springSteamShader };
        TrackWaterMotion(steam);
        site.AddChild(new MeshInstance3D
        {
            Name = "HotSpringSteam",
            Mesh = new QuadMesh { Size = new Vector2(16f, 14f), Material = steam },
            Position = new Vector3(-0.9f, 7f, -13.6f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        void Vertex(Vector2 point, float height, float depth)
        {
            water.SetColor(new Color(depth, 0f, 0f));
            water.SetNormal(Vector3.Up);
            water.SetUV(point);
            water.AddVertex(new Vector3(point.X, height, point.Y));
        }

        static void Rock(List<Transform3D> cluster, Vector2 at, float height, Vector3 size, float yaw)
        {
            var basis = new Basis(Vector3.Up, yaw);
            cluster.Add(new Transform3D(basis.ScaledLocal(size), new Vector3(at.X, height, at.Y)));
        }
    }
}
