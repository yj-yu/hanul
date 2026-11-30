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
            float t = TIME * 0.54;
            float basin = noise2(p * 0.044);
            float warp = noise2(p * 0.064 + vec2(t * 0.26, -t * 0.18));
            float long_wave = sin(p.y * 0.23 + p.x * 0.061 - t * 2.4 + warp * 5.9);
            float cross_wave = sin(p.y * 0.32 - p.x * 0.104 + t * 1.45 + basin * 6.9);
            float crest = long_wave * 0.67 + cross_wave * 0.33;
            float broken = smoothstep(0.29, 0.74, noise2(p * vec2(0.097, 0.15)));
            float lines = smoothstep(0.74, 0.97, crest) * broken;
            float shallow = smoothstep(0.19, 0.87, basin + crest * 0.067);
            vec3 base = mix(deep_color.rgb * 0.68, deep_color.rgb * 1.05 + vec3(0.018, 0.046, 0.023), shallow);

            // Distant shallow viewing angles pick up the sky softly, while the foreground shows the water colour.
            float glancing = 1.0 - max(dot(normalize(NORMAL), VIEW), 0.0);
            float sheen = glancing * glancing;
            vec3 sky_colour = mix(vec3(0.28, 0.43, 0.46), vec3(0.49, 0.62, 0.62), lines);
            float glimmer = sheen * (0.07 + lines * 0.38) + lines * 0.17;
            ALBEDO = mix(base, sky_colour, glimmer);
            if (has_shore) {
                float shelf = 1.0 - smoothstep(0.05, 0.76, shore_distance);
                float edge = 1.0 - smoothstep(0.02, 0.24, shore_distance);
                float lapping = smoothstep(0.52, 0.91, crest + warp * 0.35);
                float runup = 0.5 + 0.5 * sin(shore_distance * 22.0 - t * 2.8 + warp * 3.0);
                float foam = edge * smoothstep(0.72, 0.96, runup) * (0.46 + lapping * 0.54);
                ALBEDO = mix(ALBEDO, vec3(0.19, 0.30, 0.23), shelf * 0.46);
                ALBEDO = mix(ALBEDO, vec3(0.52, 0.64, 0.56), foam * 0.64);
            }
            EMISSION = ALBEDO * 0.033;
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
