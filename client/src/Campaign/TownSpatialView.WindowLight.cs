using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string WindowLightShader = """
        shader_type spatial;
        render_mode specular_disabled;
        uniform vec4 paper : source_color;
        uniform float lit_share;
        uniform bool horizontal_lattice;
        varying float schedule;
        varying float pane_height;
        """ + "\n" + StreetSightShader + "\n" + """

        void vertex() {
            vec2 address = floor(MODEL_MATRIX[3].xz * 0.53);
            vec2 hash = fract(address * vec2(0.1031, 0.1137));
            hash += dot(hash, hash.yx + 33.33);
            schedule = fract(hash.x * hash.y);
            pane_height = VERTEX.y;
        }

        void fragment() {
            #ifdef STREET_VIEW
            if (!IN_SHADOW_PASS && street_cut(VERTEX, VIEW_MATRIX, FRAGCOORD.xy, vec2(1.0, 1.14))) discard;
            #endif
            float lit = step(0.01, lit_share) * step(schedule, lit_share);
            float streak = sin(floor(UV.x * 15.0) * 2.21 + floor(UV.y * 9.0) * 1.94);
            float grain = 0.96 + streak * 0.045;
            vec3 outside = paper.rgb * (0.51 + grain * 0.14);
            float warmth = 1.0 - smoothstep(.05, .5, abs(pane_height));
            vec3 lamp = mix(paper.rgb, vec3(1.,.61,.21), .53 + .19 * warmth);
            ALBEDO = mix(outside, lamp * grain * .84, lit);
            EMISSION = lamp * (.32 + grain * .23 + .23 * warmth) * lit;
            if (horizontal_lattice) {
                // Paint the two narrow rails into the paper. The upright mullions are solid wood.
                float rail = abs(abs(pane_height) - 0.195);
                float antialias = clamp(fwidth(pane_height) * 0.52, 0.011, 0.065);
                float open = smoothstep(0.052 - antialias, 0.052 + antialias, rail);
                ALBEDO *= mix(vec3(0.36, 0.23, 0.17), vec3(1.0), open);
                EMISSION *= open;
            }
            ROUGHNESS = 0.90;
        }
        """;

    private static readonly Color TownNightFloorTint = new("#5c6b83");
    private readonly Dictionary<(bool Lattice, bool Street), ShaderMaterial> _windowPapers = new();
    private Color _windowTone = new("#d4a171");
    private int _windowShare;

    private static readonly Lazy<Shader> SharedWindowShader = new(() => new Shader { Code = WindowLightShader });
    private static readonly Lazy<Shader> SharedStreetWindow = new(() => new Shader { Code = "#define STREET_VIEW\n" + WindowLightShader });

    private ShaderMaterial TownWindowPaper(bool lattice, bool street)
    {
        // A window across the valley must not inherit the cutout at a nearby doorway.
        var key = (lattice, street);
        if (!_windowPapers.TryGetValue(key, out ShaderMaterial? material))
        {
            material = new ShaderMaterial { Shader = street ? SharedStreetWindow.Value : SharedWindowShader.Value };
            material.SetShaderParameter("paper", _windowTone);
            material.SetShaderParameter("lit_share", _windowShare * 0.01f);
            material.SetShaderParameter("horizontal_lattice", lattice);
            _windowPapers.Add(key, material);
        }
        // Rebuilding the street clears its surfaces but keeps the papers and their schedules.
        if (street && !_streetSurfaces.Contains(material)) _streetSurfaces.Add(material);
        return material;
    }

    private void SetWindowTone(Color lantern)
    {
        _windowTone = lantern.Lerp(new Color("#e5b781"), 0.48f);
        foreach (ShaderMaterial material in _windowPapers.Values)
        {
            material.SetShaderParameter("paper", _windowTone);
        }
    }

    private void SetWindowHour(float hour)
    {
        int share = TownView.LitShare(hour);
        if (_windowShare == share)
        {
            return;
        }
        _windowShare = share;
        foreach (ShaderMaterial material in _windowPapers.Values)
        {
            material.SetShaderParameter("lit_share", share * 0.01f);
        }
    }
}
