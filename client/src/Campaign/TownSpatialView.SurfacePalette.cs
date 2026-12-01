using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string TownGroundTone = """
        vec3 town_ground_tone(vec3 colour) {
            float luma = dot(colour, vec3(0.2126, 0.7152, 0.0722));
            float warmth = smoothstep(0.015, 0.26, colour.r - colour.g);
            float chroma = max(colour.r, max(colour.g, colour.b)) - min(colour.r, min(colour.g, colour.b));
            float clay = warmth * smoothstep(0.08, 0.40, chroma);

            // Keep the stone and earth palettes distinct while leaving room for warm sunlight.
            vec3 ochre = luma * vec3(1.28, 0.98, 0.72);
            colour = mix(colour, ochre, clay * 0.60);
            float pale = smoothstep(0.43, 0.93, luma);
            return colour * (0.96 - 0.12 * pale);
        }
        """;

    private const string TownGroundShader = """
        shader_type spatial;
        render_mode specular_disabled;

        uniform sampler2D paving : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
        uniform vec4 ground_tint : source_color = vec4(1.0);
        """ + "\n" + TownGroundTone + """

        void fragment() {
            vec3 stone_light = mix(vec3(1.0), vec3(1.16, 1.125, 1.07), UV2.x);
            ALBEDO = town_ground_tone(texture(paving, UV).rgb) * stone_light * ground_tint.rgb;
            ROUGHNESS = 1.0;
        }
        """;

    private ShaderMaterial? _townGround;
    private Color _townGroundTint = Colors.White;

    private ShaderMaterial TownGroundMaterial(Texture2D texture)
    {
        _townGround ??= new ShaderMaterial { Shader = new Shader { Code = TownGroundShader } };
        _townGround.SetShaderParameter("paving", texture);
        _townGround.SetShaderParameter("ground_tint", _townGroundTint);
        return _townGround;
    }

    private void SetTownGroundTint(Color tint)
    {
        SetOutskirtsTint(tint);
        if (_townGroundTint == tint)
        {
            return;
        }

        _townGroundTint = tint;
        _townGround?.SetShaderParameter("ground_tint", tint);
        _streetMaterial.AlbedoColor = tint;
    }
}
