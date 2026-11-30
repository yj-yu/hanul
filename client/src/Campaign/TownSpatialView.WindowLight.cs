using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string WindowLightShader = """
        shader_type spatial;
        render_mode specular_disabled;
        uniform vec4 paper : source_color;
        uniform float lit_share;
        varying float schedule;

        void vertex() {
            vec2 address = floor(MODEL_MATRIX[3].xz * 0.53);
            vec2 hash = fract(address * vec2(0.1031, 0.1137));
            hash += dot(hash, hash.yx + 33.33);
            schedule = fract(hash.x * hash.y);
        }

        void fragment() {
            float lit = step(0.01, lit_share) * step(schedule, lit_share);
            float streak = sin(floor(UV.x * 15.0) * 2.21 + floor(UV.y * 9.0) * 1.94);
            float grain = 0.96 + streak * 0.045;
            vec3 outside = paper.rgb * (0.51 + grain * 0.14);
            ALBEDO = mix(outside, paper.rgb * grain, lit);
            EMISSION = paper.rgb * (0.14 + grain * 0.26) * lit;
            ROUGHNESS = 0.90;
        }
        """;

    private static readonly Color TownNightFloorTint = new("#5c6b83");
    private ShaderMaterial? _windowPaper;
    private Color _windowTone = new("#d4a171");
    private int _windowShare;

    private ShaderMaterial TownWindowPaper()
    {
        if (_windowPaper is null)
        {
            _windowPaper = new ShaderMaterial { Shader = new Shader { Code = WindowLightShader } };
            _windowPaper.SetShaderParameter("paper", _windowTone);
            _windowPaper.SetShaderParameter("lit_share", _windowShare * 0.01f);
        }
        return _windowPaper;
    }

    private void SetWindowTone(Color lantern)
    {
        _windowTone = lantern.Lerp(new Color("#e5b781"), 0.48f);
        _windowPaper?.SetShaderParameter("paper", _windowTone);
    }

    private void SetWindowHour(float hour)
    {
        int share = TownView.LitShare(hour);
        if (_windowShare == share)
        {
            return;
        }
        _windowShare = share;
        _windowPaper?.SetShaderParameter("lit_share", share * 0.01f);
    }
}
