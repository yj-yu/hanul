using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string OutskirtsShader = """
        shader_type spatial;
        render_mode specular_disabled;
        uniform sampler2D ground_tile : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D detail_tile : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
        uniform sampler2D town_paving : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
        uniform vec2 town_size;
        uniform vec2 harbour_land;
        uniform bool has_detail;
        uniform vec4 outskirts_tint : source_color = vec4(1.0);
        uniform vec4 town_tint : source_color = vec4(1.0);
        """ + "\n" + GroundBrushSampling + "\n" + TownGroundTone + "\n" + PaintedPixelSampling + """

        void fragment() {
            vec2 p = UV * 64.0;
            vec2 dx = dFdx(UV);
            vec2 dy = dFdy(UV);
            vec2 ground_size = vec2(textureSize(ground_tile, 0));
            vec2 ground_uv = painted_texels(UV * ground_size, dx * ground_size, dy * ground_size) / ground_size;
            vec3 land = textureGrad(ground_tile, ground_uv, dx, dy).rgb;
            vec3 detail = vec3(0.0);
            if (has_detail) {
                float coverage = sin(p.x * 0.041 + sin(p.y * 0.047))
                    * sin(p.y * 0.031 - sin(p.x * 0.022));
                float mix_amount = mix(0.26, 0.49, smoothstep(-0.6, 0.6, coverage));
                // Continue the same clumps across the seam, including the reflected strip.
                vec2 texel = painted_texels(p, dx * 64.0, dy * 64.0);
                detail = ground_brush(detail_tile, texel, dx * 64.0, dy * 64.0, 96.0);
                land = mix(land, detail, COLOR.r * mix_amount);
            }

            land *= outskirts_tint.rgb;
            vec2 edge = clamp(p, vec2(0.0), town_size);
            vec2 outside = p - edge;
            float reach = length(outside);
            if (reach < 63.0) {
                // Match the exact edge pixel, then continue the nearby grass and lanes a short distance.
                vec2 source = clamp(edge - clamp(outside, vec2(-17.0), vec2(17.0)),
                    vec2(0.5), town_size - 0.5);
                // Open water already has geometry. Keep its baked town paint off the dry land.
                float dry_edge = outside.x < 0.0 ? harbour_land.x : harbour_land.y;
                if (outside.x != 0.0 && dry_edge > 0.0) {
                    source.y = min(source.y, dry_edge);
                }
                vec2 paint = painted_texels(source, dx * 64.0, dy * 64.0);
                vec3 border = town_ground_tone(textureGrad(town_paving, paint / town_size,
                    dx * 64.0 / town_size, dy * 64.0 / town_size).rgb);
                if (has_detail) {
                    border = town_turf(border, p, detail);
                }
                border *= town_tint.rgb;
                float drift = 7.0 * sin(p.x * 0.064 + p.y * 0.052);
                land = mix(border, land, smoothstep(1.0, 55.0 + drift, reach));
            }
            ALBEDO = land;
            ROUGHNESS = 1.0;
        }
        """;

    private Shader? _outskirtsShader;
    private ShaderMaterial? _outskirtsDetail;
    private Color _outskirtsTint;

    private Material OutskirtsMaterial(Texture2D? original, Texture2D paving, Terrain terrain, Vector2 harbourLand)
    {
        _outskirtsMaterial.AlbedoTexture = original;
        if (original is null)
        {
            _outskirtsDetail = null;
            return _outskirtsMaterial;
        }

        _outskirtsShader ??= new Shader { Code = GroundArt.GroundSampling(OutskirtsShader) };
        _outskirtsDetail = new ShaderMaterial { Shader = _outskirtsShader };
        _outskirtsDetail.SetShaderParameter("ground_tile", original);
        _outskirtsDetail.SetShaderParameter("town_paving", paving);
        _outskirtsDetail.SetShaderParameter("town_size", paving.GetSize());
        _outskirtsDetail.SetShaderParameter("harbour_land", harbourLand);
        if (TerrainMaterialAtlas.GroundDetail(terrain) is { } detail && MaterialTile(detail) is { } texture)
        {
            _outskirtsDetail.SetShaderParameter("detail_tile", texture);
            _outskirtsDetail.SetShaderParameter("has_detail", true);
        }
        _outskirtsTint = default;
        return _outskirtsDetail;
    }

    private void SetOutskirtsTint(Color tint)
    {
        Color outskirtsTint = tint.Darkened(0.14f);
        _outskirtsMaterial.AlbedoColor = outskirtsTint;
        if (_outskirtsDetail is { } detail && _outskirtsTint != tint)
        {
            _outskirtsTint = tint;
            detail.SetShaderParameter("town_tint", tint);
            detail.SetShaderParameter("outskirts_tint", outskirtsTint);
        }
    }
}
