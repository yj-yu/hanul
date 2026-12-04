using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string RiffleShader = """
        shader_type spatial;
        render_mode cull_disabled, blend_mix, depth_draw_never, specular_disabled;
        uniform float water_motion = 1.0;
        uniform bool gorge_breakup;

        void fragment() {
            float along = UV.y;
            float cross = abs(UV.x * 2.0 - 1.0);
            float phase = gorge_breakup ? COLOR.r * 6.283 : 0.0;
            float clock = TIME * water_motion;
            float surface = sin(along * 28.0 - clock * 5.6 + cross * cross * 4.0 + phase);
            float spread = mix(0.54, 1.0, smoothstep(0.0, 0.56, along));
            float band = smoothstep(0.22, 0.87, surface);
            float edge = 1.0 - smoothstep(spread * 0.66, spread, cross);
            float fade = smoothstep(0.03, 0.17, along) * (1.0 - smoothstep(0.57, 1.0, along));
            float detail = 1.0 - smoothstep(0.18, 0.48, fwidth(along));
            ALBEDO = vec3(0.60, 0.76, 0.69);
            float foam = (band * detail * 0.44 + 0.10) * edge * fade;
            if (gorge_breakup) {
                // The small tongues of foam split and trail away at each rock.
                float streak = sin(UV.x * 11.5 + along * 21.0 - clock * 4.3 + phase);
                foam *= mix(0.74, 1.0, smoothstep(-0.55, 0.66, streak) * detail + (1.0 - detail) * 0.55);
            }
            ALPHA = foam;
        }
        """;

    private Shader? _riffleShader;

    internal void AddTravelChannelRiffle(Vector2 centre, Vector2 toward, float halfWidth) =>
        AddRiverRiffle(centre, toward, halfWidth, TravelChannelLevel);

    internal void AddRiverRiffle(Vector2 centre, Vector2 toward, float halfWidth, float? surfaceLevel = null)
    {
        Vector2 across = toward.Orthogonal();
        float water = surfaceLevel ?? (FieldRiverChannel.WaterLevel + 0.15f);
        var shelves = new List<Transform3D>();
        var foam = FieldSurface();
        for (int i = -3; i <= 3; i++)
        {
            if (i == -1)
            {
                continue;
            }
            float shift = Mathf.Sin(5.9f + i * 2.47f);
            Vector2 boulder = centre + across * (i * halfWidth * 0.24f) + toward * (3.8f * shift);
            float width = (i % 2 == 0 ? 0.48f : 0.32f) * halfWidth + 3.3f;
            float height = 4.4f + (1f + shift) * 1.68f;
            var body = new Basis(Vector3.Up, TravelYaw(toward) + i * 0.26f)
                .ScaledLocal(new Vector3(width * 0.82f, height, width));
            shelves.Add(new Transform3D(body, Spatial(boulder, water - height * 0.38f)));
            FoamStrip(boulder, width);
        }

        AddFieldInstances(CliffRock("#687063"), shelves);
        _riffleShader ??= new Shader { Code = RiffleShader };
        var material = new ShaderMaterial { Shader = _riffleShader };
        TrackWaterMotion(material);
        AddFieldSurface(foam, material);

        void FoamStrip(Vector2 stone, float width)
        {
            Vector2 start = stone - toward * (width * 0.42f);
            Vector2 end = stone + toward * 18f;
            Vector2 left = across * (width * 0.51f);
            Vector2 spread = left * 1.38f;
            Vertex(start - left, 0f, 0f);
            Vertex(start + left, 1f, 0f);
            Vertex(end - spread, 0f, 1f);
            Vertex(end - spread, 0f, 1f);
            Vertex(start + left, 1f, 0f);
            Vertex(end + spread, 1f, 1f);
        }

        void Vertex(Vector2 at, float u, float v)
        {
            foam.SetUV(new Vector2(u, v));
            foam.SetNormal(Vector3.Up);
            foam.AddVertex(Spatial(at, water + 0.09f));
        }
    }
}
