using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string FoliageShader = """
        shader_type spatial;
        render_mode diffuse_toon, specular_disabled;
        uniform vec4 foliage_color : source_color;
        uniform float leaf_snow;
        varying vec3 canopy_position;
        varying float local_height;

        float grain(vec3 p) {
            return fract(sin(dot(p, vec3(23.47, 91.71, 159.39))) * 19672.82);
        }

        void vertex() {
            canopy_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
            local_height = VERTEX.y;
            float wind = sin(TIME * 1.27 + canopy_position.x * 0.12 + canopy_position.z * 0.093);
            VERTEX.x += wind * (0.013 + max(0.0, local_height) * 0.026);
        }

        void fragment() {
            vec3 speck = floor(canopy_position * 0.65);
            float fleck = grain(speck);
            float mass = grain(floor(canopy_position * 0.21));
            float rim = 1.0 - abs(dot(normalize(NORMAL), VIEW));
            if (rim > 0.54 && fleck < smoothstep(0.54, 0.95, rim) * 0.46) {
                discard;
            }
            ALBEDO = foliage_color.rgb * (0.80 + mass * 0.24 + fleck * 0.13);
            ALBEDO *= mix(vec3(0.78, 0.86, 0.82), vec3(1.12, 1.08, 0.96), smoothstep(-0.44, 0.4, local_height));
            float dust = smoothstep(0.21, 0.50, local_height + mass * 0.11) * leaf_snow;
            ALBEDO = mix(ALBEDO, vec3(0.46, 0.55, 0.65), dust * 0.72);
            ROUGHNESS = 1.0;
        }
        """;

    private Shader? _canopyShader;
    private readonly List<ShaderMaterial> _seasonCanopy = new();

    private ShaderMaterial FoliageMaterial(Color color, bool seasonal)
    {
        _canopyShader ??= new Shader { Code = FoliageShader };
        var material = new ShaderMaterial { Shader = _canopyShader };
        material.SetShaderParameter("foliage_color", color);
        if (seasonal)
        {
            _seasonCanopy.Add(material);
        }
        return material;
    }
}
