using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string ReedWindShader = """
        shader_type spatial;
        render_mode diffuse_burley, specular_disabled;
        uniform vec4 reed_tint : source_color;
        uniform bool seed_head;
        uniform float motion;
        varying float height;

        void vertex() {
            height = clamp(VERTEX.y + 0.5, 0.0, 1.0);
            float bank = MODEL_MATRIX[3].x;
            float phase = TIME * 1.309;
            float wind = 2.4 * sin(phase - bank * 0.019) + 0.62 * sin(phase * 2.0 - bank * 0.061);
            float bend = seed_head ? 0.92 : height * height;
            float local_x = max(length(MODEL_MATRIX[0].xyz), 0.1);
            VERTEX.x += wind * bend * motion / local_x;
        }

        void fragment() {
            ALBEDO = reed_tint.rgb * mix(0.78, 1.09, height);
            ROUGHNESS = 1.0;
        }
        """;

    private (ShaderMaterial Stems, ShaderMaterial Heads)? _wetlandReedMaterials;
    private bool? _wetlandReedsStill;

    private (ShaderMaterial Stems, ShaderMaterial Heads) WetlandReedMaterials()
    {
        if (_wetlandReedMaterials is not { } materials)
        {
            var shader = new Shader { Code = ReedWindShader };
            var stems = new ShaderMaterial { Shader = shader };
            stems.SetShaderParameter("reed_tint", new Color("#68764f"));
            var heads = new ShaderMaterial { Shader = shader };
            heads.SetShaderParameter("reed_tint", new Color("#a18350"));
            heads.SetShaderParameter("seed_head", true);
            materials = (stems, heads);
            _wetlandReedMaterials = materials;
            UpdateWetlandReedWind();
        }
        return materials;
    }

    private void UpdateWetlandReedWind()
    {
        bool still = UiFx.Still || GameOptions.LowGraphics;
        if (_wetlandReedMaterials is { } materials && _wetlandReedsStill != still)
        {
            _wetlandReedsStill = still;
            materials.Stems.SetShaderParameter("motion", still ? 0f : 1f);
            materials.Heads.SetShaderParameter("motion", still ? 0f : 1f);
        }
    }
}
