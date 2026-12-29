using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // Mirror the painted grass instead of exposing the edge of its atlas cell.
    // Snap only the sample position. Derivatives follow the unsnapped ground.
    private const string GroundBrushSampling = """
        vec3 ground_brush(sampler2D art, vec2 at, vec2 dx, vec2 dy, float span_px) {
            vec2 fold = fract((at + vec2(77.0, 34.0)) * (0.5 / span_px)) * 2.0 - 1.0;
            vec2 scale_uv = sign(fold) / span_px;
            return textureGrad(art, abs(fold), dx * scale_uv, dy * scale_uv).rgb;
        }
        """;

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

        vec3 town_turf(vec3 colour, vec2 at, vec3 grain) {
            float grass = smoothstep(-0.085, 0.065, colour.g - colour.r)
                * smoothstep(0.045, 0.18, colour.g - colour.b);
            // Dry coastal turf has more red than green. Its blade highlights
            // still have greener midtones than the warm stone beside them.
            float straw = smoothstep(0.002, 0.046, colour.g - 0.5 * (colour.r + colour.b))
                * smoothstep(0.070, 0.125, colour.g - colour.b)
                * smoothstep(0.035, 0.056, colour.r - colour.g) * (1.0 - smoothstep(0.47, 0.58, colour.r));
            grass = max(grass, straw);
            float tufts = smoothstep(0.13, 0.60, dot(grain, vec3(0.24, 0.62, 0.14)));
            float patch = 0.5 + 0.5 * sin(at.x * 0.071 + sin(at.y * 0.062) * 1.18)
                * sin(at.y * 0.057 - at.x * 0.024);
            vec3 moss = colour * vec3(0.60, 0.93, 0.83);
            vec3 dry = colour * vec3(1.04, 1.02, 0.86);
            vec3 turf = mix(moss, dry, patch) * (0.83 + 0.39 * tufts);
            return mix(colour, turf, grass * 0.87);
        }
        """;

    private const string TownGroundShader = """
        shader_type spatial;
        render_mode specular_disabled;

        uniform sampler2D lamp_map : filter_linear, repeat_disable;
        uniform bool street_lit;
        uniform vec4 sill_axes = vec4(0.0);
        uniform vec4 sill_light = vec4(0.0);
        uniform sampler2D paving : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
        uniform sampler2D detail_tile : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
        uniform bool has_detail;
        uniform vec4 ground_tint : source_color = vec4(1.0);
        """ + "\n" + GroundBrushSampling + "\n" + TownGroundTone + "\n" + PaintedPixelSampling + """

        void fragment() {
            vec3 stone_light = mix(vec3(1.0), vec3(1.16, 1.125, 1.07), UV2.x);
            vec2 paving_size = vec2(textureSize(paving, 0));
            vec2 p = UV * paving_size;
            vec2 dx = dFdx(UV);
            vec2 dy = dFdy(UV);
            vec2 texel = painted_texels(p, dx * paving_size, dy * paving_size);
            vec3 colour = town_ground_tone(textureGrad(paving, texel / paving_size, dx, dy).rgb);
            if (has_detail) {
                vec3 grain = ground_brush(detail_tile, texel, dx * paving_size, dy * paving_size, 96.0);
                colour = town_turf(colour, p, grain);
            }
            vec2 illumination = texture(lamp_map, UV).rg;
            vec3 contact = vec3(1.0) - vec3(0.38, 0.32, 0.24) * illumination.g;
            ALBEDO = colour * stone_light * ground_tint.rgb * contact;
            if (street_lit) {
                float pool = illumination.r;
                if (sill_light.w > 0.0) {
                    vec2 gap = p - sill_light.xy;
                    float reach = dot(gap, sill_axes.xy);
                    if (reach > -2.0 && reach < 30.0) {
                        float side = abs(dot(gap, sill_axes.zw));
                        float span = sill_light.z + .18 * reach;
                        float edge = 1.0 - smoothstep(span - 1.0, span + 4.0 + .24 * reach, side);
                        float fade = smoothstep(-2.0, 0.0, reach) * (1.0 - smoothstep(2.0, 30.0, reach));
                        pool += (1.0 - pool) * (.88 * sill_light.w * edge * fade * contact.g);
                    }
                }
                EMISSION = vec3(0.32, 0.149, 0.038) * pool * (0.37 + colour * stone_light);
            }
            ROUGHNESS = 1.0;
        }
        """;

    private ShaderMaterial? _townGround;
    private Color _townGroundTint = Colors.White;

    private ShaderMaterial TownGroundMaterial(Texture2D texture, Terrain terrain)
    {
        // The material and the viewport's sill can both outlive the lot.
        ShowSill(null);
        _townGround ??= new ShaderMaterial { Shader = new Shader { Code = GroundArt.GroundSampling(TownGroundShader) } };
        _townGround.SetShaderParameter("paving", texture);
        Texture2D? detail = TerrainMaterialAtlas.GroundDetail(terrain) is { } tile ? MaterialTile(tile) : null;
        _townGround.SetShaderParameter("has_detail", detail is not null);
        if (detail is not null)
        {
            _townGround.SetShaderParameter("detail_tile", detail);
        }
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
