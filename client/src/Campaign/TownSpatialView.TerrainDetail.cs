using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // Measured entrances share a continuous ground plane. Inside the plan
    // use its baked texels, beyond the retaining wall mirror the last few
    // feet, then expose the underlying regional floor in field coordinates.
    private const string VergeSampling = """
        vec2 town_edge_source(vec2 edge, vec2 beyond, vec2 size) {
            return clamp(edge - clamp(beyond, vec2(-17.0), vec2(17.0)), vec2(0.5), size - 0.5);
        }

        float town_edge_weight(vec2 p, vec2 beyond) {
            float drift = 7.0 * sin(p.x * 0.064 + p.y * 0.052);
            return 1.0 - smoothstep(1.0, 55.0 + drift, length(beyond));
        }

        float field_patches(vec2 at) {
            return sin(at.x * 0.039 + sin(at.y * 0.054)) * sin(at.y * 0.029 - cos(at.x * 0.032));
        }

        float field_coverage(float patches) {
            return mix(0.14, 0.45, smoothstep(-0.65, 0.60, patches));
        }

        vec3 coastal_mat(vec3 color, vec3 detail, vec3 sand_mid, float patches, float shelter,
                float elevation, float country) {
            float joints = dot(detail, vec3(0.10, 0.81, 0.09));
            float growth = smoothstep(-0.30, 0.71, patches + shelter * 0.56 + joints * 0.66);
            vec3 scrub = detail * vec3(1.34, 1.29, 1.16);
            float scrub_weight = (0.10 + 0.14 * shelter + growth * (0.27 + 0.28 * shelter))
                * smoothstep(-3.0, 1.0, elevation) * country;
            vec3 sand = mix(color, sand_mid, country * 0.31);
            return mix(sand, scrub, scrub_weight);
        }
        """;

    private const string OutskirtsShader = """
        shader_type spatial;
        render_mode specular_disabled;
        uniform sampler2D ground_tile : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
        uniform sampler2D detail_tile : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
        uniform sampler2D town_paving : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
        uniform vec2 town_size;
        uniform vec2 harbour_land;
        uniform vec4 arch_centres;
        uniform vec4 arch_axes;
        uniform vec4 terrain_grade : source_color = vec4(1.0);
        uniform vec4 coastal_sand_mid : source_color;
        uniform bool regional_ground;
        uniform bool coastal_scrub;
        uniform bool has_detail;
        uniform vec4 outskirts_tint : source_color = vec4(1.0);
        uniform vec4 town_tint : source_color = vec4(1.0);
        """ + "\n" + GroundBrushSampling + "\n" + TownGroundTone + "\n" + PaintedPixelSampling + "\n" + VergeSampling + """

        void fragment() {
            vec2 p = UV * 64.0;
            vec2 dx = dFdx(UV);
            vec2 dy = dFdy(UV);
            vec2 ground_size = vec2(textureSize(ground_tile, 0));
            vec3 land;
            vec3 detail = vec3(0.0);
            if (regional_ground) {
                mat2 axes = mat2(arch_axes.xy, arch_axes.zw);
                vec2 at = arch_centres.xy + axes * (p - arch_centres.zw);
                vec2 sx = axes * (dx * 64.0);
                vec2 sy = axes * (dy * 64.0);
                vec2 texel = painted_texels(at, sx, sy);
                land = textureGrad(ground_tile, texel / ground_size, sx / ground_size, sy / ground_size).rgb * terrain_grade.rgb;
                if (has_detail) {
                    float patches = field_patches(floor(at));
                    vec3 grain = ground_brush(detail_tile, texel, sx, sy, coastal_scrub ? 71.0 : 96.0) * terrain_grade.rgb;
                    land = coastal_scrub ? coastal_mat(land, grain, coastal_sand_mid.rgb, patches, 0.0, 0.0, 1.0)
                        : mix(land, grain, field_coverage(patches));
                }
                land *= town_tint.rgb;
            } else {
                vec2 ground_uv = painted_texels(UV * ground_size, dx * ground_size, dy * ground_size) / ground_size;
                land = textureGrad(ground_tile, ground_uv, dx, dy).rgb;
            }
            vec2 edge = clamp(p, vec2(0.0), town_size);
            vec2 outside = p - edge;
            float reach = length(outside);
            if (has_detail && (!regional_ground || reach < 63.0)) {
                vec2 texel = painted_texels(p, dx * 64.0, dy * 64.0);
                detail = ground_brush(detail_tile, texel, dx * 64.0, dy * 64.0, 96.0);
            }
            if (!regional_ground && has_detail) {
                float coverage = sin(p.x * 0.041 + sin(p.y * 0.047))
                    * sin(p.y * 0.031 - sin(p.x * 0.022));
                float mix_amount = mix(0.26, 0.49, smoothstep(-0.6, 0.6, coverage));
                land = mix(land, detail, COLOR.r * mix_amount);
            }
            if (!regional_ground) land *= outskirts_tint.rgb;
            if (reach < 63.0) {
                vec2 source = town_edge_source(edge, outside, town_size);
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
                land = mix(land, border, town_edge_weight(p, outside));
            }
            ALBEDO = land;
            ROUGHNESS = 1.0;
        }
        """;

    private Shader? _outskirtsShader;
    private ShaderMaterial? _outskirtsDetail;
    private Color _outskirtsTint;

    private Material OutskirtsMaterial(Texture2D? original, Texture2D paving, Terrain terrain, Vector2 harbourLand,
        GateSurvey? approach)
    {
        if (approach != null) original = MaterialTile(TerrainMaterialAtlas.Palette(terrain).Ground) ?? original;
        _outskirtsMaterial.AlbedoTexture = original;
        if (original is null)
        {
            _outskirtsDetail = null;
            return _outskirtsMaterial;
        }

        _outskirtsShader ??= new Shader { Code = GroundArt.GroundSampling(OutskirtsShader) };
        _outskirtsDetail = new ShaderMaterial { Shader = _outskirtsShader };
        _outskirtsDetail.SetShaderParameter("ground_tile", original);
        if (approach != null)
        {
            const int tile = TownGround.Tile;
            var centre = approach.Centre;
            var front = approach.Front;
            var across = (approach.ToField(centre + Vector2.Right * tile) - front) / tile;
            var along = (approach.ToField(centre + Vector2.Down * tile) - front) / tile;
            _outskirtsDetail.SetShaderParameter("arch_centres", new Vector4(front.X, front.Y, centre.X, centre.Y));
            _outskirtsDetail.SetShaderParameter("arch_axes", new Vector4(across.X, across.Y, along.X, along.Y));
            _outskirtsDetail.SetShaderParameter("terrain_grade", FieldGroundGrade(terrain));
            _outskirtsDetail.SetShaderParameter("regional_ground", true);
            _outskirtsDetail.SetShaderParameter("coastal_scrub", terrain == Terrain.Coast);
            _outskirtsDetail.SetShaderParameter("coastal_sand_mid", new Color("#847658"));
        }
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
