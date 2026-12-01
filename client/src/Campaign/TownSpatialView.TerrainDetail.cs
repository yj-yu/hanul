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
        uniform vec4 tint : source_color = vec4(1.0);

        void fragment() {
            vec2 p = UV * 64.0;
            float coverage = sin(p.x * 0.041 + sin(p.y * 0.047))
                * sin(p.y * 0.031 - sin(p.x * 0.022));
            float mix_amount = mix(0.22, 0.53, smoothstep(-0.6, 0.6, coverage));
            vec2 mirrored = abs(fract((p + vec2(52.0, 37.0)) / 178.0) * 2.0 - 1.0);
            vec3 base = texture(ground_tile, UV).rgb;
            vec3 detail = texture(detail_tile, mirrored).rgb;
            ALBEDO = mix(base, detail, COLOR.r * mix_amount) * tint.rgb;
            ROUGHNESS = 1.0;
        }
        """;

    private Shader? _outskirtsShader;
    private ShaderMaterial? _outskirtsDetail;
    private Color _outskirtsTint;

    private Material OutskirtsMaterial(Texture2D? original, Terrain terrain)
    {
        _outskirtsMaterial.AlbedoTexture = original;
        if (original is null || TerrainMaterialAtlas.GroundDetail(terrain) is not { } detail
            || MaterialTile(detail) is not { } detailTile)
        {
            _outskirtsDetail = null;
            return _outskirtsMaterial;
        }

        _outskirtsShader ??= new Shader { Code = OutskirtsShader };
        _outskirtsDetail = new ShaderMaterial { Shader = _outskirtsShader };
        _outskirtsDetail.SetShaderParameter("ground_tile", original);
        _outskirtsDetail.SetShaderParameter("detail_tile", detailTile);
        _outskirtsTint = default;
        return _outskirtsDetail;
    }

    private void SetOutskirtsTint(Color tint)
    {
        _outskirtsMaterial.AlbedoColor = tint;
        if (_outskirtsDetail is { } detail && _outskirtsTint != tint)
        {
            _outskirtsTint = tint;
            detail.SetShaderParameter("tint", tint);
        }
    }
}
