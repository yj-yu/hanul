using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string WaterShader = """
        shader_type spatial;
        render_mode cull_disabled, specular_disabled;
        uniform vec4 deep_color : source_color;
        uniform bool has_shore;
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
            vec2 p = floor(water_position.xz * 1.25) / 1.25;
            float t = TIME * 0.46;
            vec2 flow = vec2(p.x * 0.145 + t, p.y * 0.10 - t * 0.72);
            float basin = noise2(p * 0.056);
            float ripples = sin(flow.x * 3.2 + noise2(flow * 0.47) * 8.3)
                * sin(flow.y * 4.4 - noise2(flow * 0.69) * 11.0);
            float lines = smoothstep(0.62, 0.89, ripples);
            float fleck = smoothstep(0.74, 0.93, noise2(p * 0.37));
            float shallow = smoothstep(0.26, 0.80, basin + ripples * 0.10);
            vec3 base = mix(deep_color.rgb * 0.85, deep_color.rgb * 1.08 + vec3(0.03, 0.06, 0.036), shallow);
            ALBEDO = mix(base, vec3(0.28, 0.49, 0.44), (lines * 0.54 + fleck * 0.13) * (0.35 + shallow * 0.65));
            if (has_shore) {
                float shelf = 1.0 - smoothstep(0.05, 0.94, shore_distance);
                float edge = 1.0 - smoothstep(0.02, 0.24, shore_distance);
                float lapping = smoothstep(0.60, 0.90, ripples + noise2(flow * 0.8) * 0.25);
                ALBEDO = mix(ALBEDO, vec3(0.16, 0.29, 0.22), shelf * 0.52);
                ALBEDO = mix(ALBEDO, vec3(0.46, 0.59, 0.49), edge * lapping * 0.5);
            }
            EMISSION = ALBEDO * 0.077;
            ROUGHNESS = mix(0.30, 0.64, shallow);
            SPECULAR = 0.0;
        }
        """;

    private Shader? _waterShader;

    private ShaderMaterial WaterMaterial(Color deep, bool hasShore = false)
    {
        _waterShader ??= new Shader { Code = WaterShader };
        var material = new ShaderMaterial { Shader = _waterShader };
        material.SetShaderParameter("deep_color", new Color("#286a70").Lerp(deep, 0.46f));
        material.SetShaderParameter("has_shore", hasShore);
        return material;
    }
}
