using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string OutdoorRainStreak = """
        shader_type spatial;
        render_mode skip_vertex_transform, unshaded, cull_disabled, depth_draw_never;
        uniform vec4 rain_ink : source_color = vec4(0.67, 0.79, 0.86, 0.52);
        varying float camera_fade;

        void vertex() {
            vec3 centre = MODELVIEW_MATRIX[3].xyz;
            vec3 up = normalize(MODELVIEW_MATRIX[1].xyz);
            vec3 across = normalize(cross(up, vec3(0.0, 0.0, 1.0)));
            vec2 instance_scale = vec2(length(MODELVIEW_MATRIX[0].xyz), length(MODELVIEW_MATRIX[1].xyz));
            VERTEX = centre + across * VERTEX.x * instance_scale.x + up * VERTEX.y * instance_scale.y;
            float distance_to_camera = length(centre);
            camera_fade = smoothstep(22.0, 105.0, distance_to_camera)
                * (1.0 - smoothstep(205.0, 380.0, distance_to_camera));
        }

        void fragment() {
            // A short pale core and broken edges keep each stroke legible over painted scenery.
            float y = UV.y;
            float taper = smoothstep(0.03, 0.23, y) * (1.0 - smoothstep(0.63, 0.98, y));
            float profile = 1.0 - smoothstep(0.30, 0.50, abs(UV.x - 0.5));
            ALBEDO = rain_ink.rgb;
            ALPHA = rain_ink.a * COLOR.a * camera_fade * taper * profile;
        }
        """;

    private GpuParticles3D? _outdoorRain;

    private void UpdateOutdoorRain(float wetness)
    {
        if (wetness <= 0.5f || UiFx.Still || GameOptions.LowGraphics)
        {
            HideOutdoorRain();
            return;
        }

        _outdoorRain ??= CreateOutdoorRain();
        // Keep new drops near the following camera. Existing drops stay in world space.
        float altitude = Mathf.Round(_followFocus.Y / 16f) * 16f + 129f;
        Vector3 origin = new(Mathf.Round(_followFocus.X / 32f) * 32f, altitude,
            Mathf.Round(_followFocus.Z / 32f) * 32f);
        if (_outdoorRain.Position != origin)
        {
            _outdoorRain.Position = origin;
        }

        if (!_outdoorRain.Visible)
        {
            _outdoorRain.Show();
            _outdoorRain.Emitting = true;
        }
    }

    private void HideOutdoorRain()
    {
        if (_outdoorRain is { Visible: true } rain)
        {
            rain.Emitting = false;
            rain.Hide();
        }
    }

    private GpuParticles3D CreateOutdoorRain()
    {
        var streak = new ShaderMaterial { Shader = new Shader { Code = OutdoorRainStreak } };
        var fade = new GradientTexture1D
        {
            Gradient = new Gradient
            {
                Offsets = new[] { 0f, 0.20f, 0.78f, 1f },
                Colors = new[] { Colors.Transparent, Colors.White, Colors.White, Colors.Transparent },
            },
        };
        var drops = new GpuParticles3D
        {
            Name = "OutdoorSummerRain",
            Amount = 460,
            Lifetime = 0.88,
            Preprocess = 0.88,
            FixedFps = 30,
            LocalCoords = false,
            UseFixedSeed = true,
            Seed = 43129,
            VisibilityAabb = new Aabb(new Vector3(-242f, -167f, -304f), new Vector3(484f, 196f, 608f)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            DrawPass1 = new QuadMesh { Size = new Vector2(0.34f, 7.2f), Material = streak },
            ProcessMaterial = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
                EmissionBoxExtents = new Vector3(205f, 12f, 248f),
                Direction = new Vector3(-0.13f, -1f, 0.08f).Normalized(),
                Spread = 3f,
                InitialVelocityMin = 151f,
                InitialVelocityMax = 178f,
                Gravity = Vector3.Zero,
                ScaleMin = 0.69f,
                ScaleMax = 1.19f,
                UseRotation3D = true,
                Rotation3DMin = new Vector3(-2f, 0f, -9f),
                Rotation3DMax = new Vector3(1f, 0f, -6f),
                ColorRamp = fade,
            },
            Emitting = false,
            Visible = false,
        };
        _viewport.AddChild(drops);
        return drops;
    }
}
