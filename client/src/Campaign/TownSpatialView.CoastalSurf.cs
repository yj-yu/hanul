using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string CoastalSurfShader = """
        shader_type spatial;
        render_mode cull_disabled, specular_disabled, shadows_disabled, depth_draw_never;

        varying vec2 point;
        varying float shore;

        void vertex() {
            point = VERTEX.xz;
            shore = UV.y;
        }

        void fragment() {
            float grain = sin(point.x * 0.21 + point.y * 0.28)
                * cos(point.x * 0.16 - point.y * 0.31);
            float pockets = sin(point.x * 0.072 + point.y * 0.095 + sin(point.y * 0.172))
                + cos(point.x * 0.128 - point.y * 0.068 + TIME * 0.24) * 0.63;
            float meander = sin(point.x * 0.065 + point.y * 0.078 + TIME * 1.09) * 0.18
                + grain * 0.045;
            float lip = 0.59 + meander;
            float crest = 1.0 - smoothstep(0.035, 0.145, abs(shore - lip));
            float breaks = smoothstep(0.23, 1.14, pockets + grain * 0.26);
            float fade = smoothstep(0.02, 0.26, shore) * (1.0 - smoothstep(0.81, 0.995, shore));
            float sand = smoothstep(0.02, 0.44, shore) * (1.0 - smoothstep(0.58, 0.99, shore))
                * (0.13 + grain * 0.035);
            float foam = crest * breaks * fade * 0.39;

            vec3 submerged = mix(vec3(0.32, 0.37, 0.32), vec3(0.49, 0.48, 0.37), 0.48 + grain * 0.34);
            ALBEDO = mix(submerged, vec3(0.72, 0.76, 0.70), foam / max(0.001, foam + sand));
            ALPHA = sand + foam * (1.0 - sand);
        }
        """;

    private Shader? _coastalSurfShader;

    private ShaderMaterial CoastalSurfMaterial()
    {
        _coastalSurfShader ??= new Shader { Code = CoastalSurfShader };
        return new ShaderMaterial { Shader = _coastalSurfShader };
    }
}
