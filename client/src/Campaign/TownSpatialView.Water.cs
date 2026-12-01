using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string WaterShader = """
        shader_type spatial;
        render_mode cull_disabled, specular_disabled;
        uniform vec4 deep_color : source_color;
        uniform bool has_shore;
        uniform float flow_speed;
        uniform vec2 flow_direction = vec2(0.0, 1.0);
        varying vec3 water_position;
        varying float shore_distance;

        float hash2(vec2 p) {
            return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
        }

        float noise2(vec2 p) {
            vec2 i = floor(p), f = fract(p);
            f = f * f * (3.0 - 2.0 * f);
            return mix(mix(hash2(i), hash2(i + vec2(1, 0)), f.x),
                mix(hash2(i + vec2(0, 1)), hash2(i + vec2(1, 1)), f.x), f.y);
        }

        void vertex() {
            water_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
            shore_distance = COLOR.r;
        }

        void fragment() {
            vec2 p = water_position.xz;
            float t = TIME * 0.54;
            vec2 moving = p - flow_direction * (TIME * flow_speed);
            float basin = noise2(p * 0.043);
            float warp = noise2(moving * 0.061 + vec2(t * 0.26, -t * 0.18));
            float long_wave = sin(moving.y * 0.23 + moving.x * 0.061 - t * 2.4 + warp * 5.9);
            float cross_wave = sin(moving.y * 0.32 - moving.x * 0.104 + t * 1.45 + basin * 6.9);
            float crest = long_wave * 0.67 + cross_wave * 0.33;
            float broken = smoothstep(0.29, 0.74, noise2(moving * vec2(0.097, 0.15)));
            float reach = length(fwidth(p));
            float ripple_detail = 1.0 - smoothstep(1.7, 5.0, reach);
            float softness = clamp(fwidth(crest), 0.023, 0.32);
            float lines = smoothstep(0.74 - softness, 0.94 + softness, crest) * broken * ripple_detail;
            float shallow = smoothstep(0.16, 0.85, basin + crest * 0.045 * ripple_detail);
            vec3 base = mix(deep_color.rgb * 0.59, deep_color.rgb * 1.12 + vec3(0.022, 0.054, 0.028), shallow);

            float face = 1.0 - max(dot(normalize(NORMAL), VIEW), 0.0);
            float sheen = face * face;
            float cloud = smoothstep(0.21, 0.77, basin + 0.12 * sin(moving.y * 0.092 + warp * 3.4));
            vec3 reflection = mix(vec3(0.20, 0.36, 0.39), vec3(0.41, 0.58, 0.62), cloud);
            float glimmer = sheen * (0.10 + cloud * 0.22) + lines * 0.18;
            ALBEDO = mix(base, reflection, glimmer);
            ALBEDO += vec3(0.044, 0.067, 0.061) * lines * (0.42 + sheen * 0.58);
            if (has_shore) {
                float shelf = 1.0 - smoothstep(0.05, 0.76, shore_distance);
                float edge = 1.0 - smoothstep(0.02, 0.24, shore_distance);
                float lapping = smoothstep(0.52, 0.91, crest + warp * 0.35);
                float runup = 0.5 + 0.5 * sin(shore_distance * 22.0 - t * 2.8 + warp * 3.0);
                float foam = edge * smoothstep(0.67, 0.96, runup) * (0.45 + lapping * 0.55) * ripple_detail;
                ALBEDO = mix(ALBEDO, vec3(0.19, 0.30, 0.23), shelf * 0.46);
                ALBEDO = mix(ALBEDO, vec3(0.52, 0.64, 0.56), foam * 0.64);
            }
            EMISSION = ALBEDO * 0.033;
            ROUGHNESS = mix(0.30, 0.64, shallow);
            SPECULAR = 0.0;
        }
        """;

    private Shader? _waterShader;

    private ShaderMaterial WaterMaterial(Color deep, bool hasShore = false, float flow = 0f, Vector2? direction = null)
    {
        _waterShader ??= new Shader { Code = WaterShader };
        var material = new ShaderMaterial { Shader = _waterShader };
        material.SetShaderParameter("deep_color", new Color("#286a70").Lerp(deep, 0.46f));
        material.SetShaderParameter("has_shore", hasShore);
        material.SetShaderParameter("flow_speed", flow);
        material.SetShaderParameter("flow_direction", direction ?? Vector2.Down);
        return material;
    }
}
