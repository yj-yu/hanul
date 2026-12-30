using Godot;

namespace Hanul.Client.Campaign;

// The river in both departure views. Project the same roofs and windows
// onto the water along the orthographic eye. Banks, piers and the convoy
// still cover their reflections using the normal depth buffer.
internal sealed class JourneyRiver
{
    private static readonly Lazy<Shader> Current = new(() => new Shader { Code = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, shadows_disabled, fog_disabled;
        uniform float tide;
        uniform float dusk = 0.;
        uniform float sun_x;
        uniform vec3 shallows;
        uniform vec3 channel;
        varying vec2 at;

        void vertex() {
            at = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
        }
        void fragment() {
            float row = floor(at.y * .4);
            float flow = at.x + 4.0 * sin(row * 3.5 + tide * .23);
            float ripples = sin(row * 76.0 + flow * .15 + tide * .63) * .6
                          + sin(row * 47.0 + flow * .29 - tide * .37) * .4;
            float gleam = 1.0 - smoothstep(0., 37., abs(flow - sun_x));
            float bank = smoothstep(12., 43., abs(at.y - 55.0));
            float bands = floor((ripples + 1.) * 2.5) * .045;
            vec3 dye = mix(channel, shallows, bank * .52 + bands);
            vec3 gold = vec3(1.0, .74, .37);
            // A broad apron of warm reflected sky around the disc's narrow broken path.
            float apron = 1. - smoothstep(18., 164., abs(flow - sun_x));
            float glass = clamp(.25 + bands + .11 * ripples, 0., .66) * (1. - bank * .78);
            vec3 reflected = mix(vec3(.74, .45, .56), vec3(1., .67, .44), gleam);
            dye = mix(dye, reflected, glass * apron);
            dye += gleam * vec3(.14, .047, .03);
            dye = mix(dye, gold, step(.38, ripples + gleam * .31) * gleam * .91);
            if (ripples > .94) dye = mix(dye, vec3(.95, 1., .87), .38);
            if (dusk > 0.) {
                // sun_x is the sky disc's intercept at the channel centre.
                // Follow its screen column at both banks as the eye turns.
                float across = dot(at - vec2(sun_x, 55.), INV_VIEW_MATRIX[0].xz);
                float spread = smoothstep(21., 88., at.y);
                float drift = abs(across + (flow - at.x) * .72);
                float pool = 1. - smoothstep(1., 19. + 14. * spread, drift);
                float crest = smoothstep(.12, .64, ripples + .17 * pool);
                vec3 night = mix(channel * vec3(.36, .39, .61), shallows * vec3(.24, .34, .5),
                                 bank * .46 + .065 * (1. + ripples));
                night += vec3(.036, .072, .105) * pool;
                night = mix(night, vec3(.76, .91, 1.), pool * pool * crest * .86);
                dye = mix(dye, night, dusk);
            }
            ALBEDO = OUTPUT_IS_SRGB ? dye : pow(dye, vec3(2.2));
        }
        """ });
    private static readonly Lazy<Shader> Reflection = new(() => new Shader { Code = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, shadows_disabled, fog_disabled;
        uniform vec3 channel;
        uniform float tide;
        uniform float dusk = 0.;
        varying vec2 at;

        void vertex() {
            // Reflected height to the water plane, with a small depth bias
            // so the nearest façades cover the ones across the square.
            vec3 eye = INV_VIEW_MATRIX[2].xyz;
            float drop = max(0., VERTEX.y + 3.);
            float height = -.03 + clamp((VERTEX.z + 118.) / 145., 0., 1.) * .112;
            VERTEX.xz += eye.xz * drop / max(.18, eye.y);
            VERTEX.y = -2.895 + height;
            at = VERTEX.xz;
        }
        void fragment() {
            float row = floor(at.y * .57);
            float wind = sin(row * 63.5 + at.x * .153 + tide * .73);
            float distance_fade = smoothstep(36., 103., at.y);
            // The village tags only lit panes and paper lamps with half alpha.
            // Keep their dim troughs even in the single still frame.
            float lamp = 1. - step(.75, COLOR.a);
            if (at.y < 23. || at.y > 110. || wind < -.9 + distance_fade * .56 - dusk * lamp * .72) discard;
            vec3 pigment = COLOR.rgb;
            vec3 mirror = pigment * vec3(.8,.72,.8) + vec3(.016, .077, .16);
            float intensity = (.71 + wind * .14) * (1. - distance_fade * .73);
            vec3 dye = mix(channel, mirror, intensity);
            if (dusk > 0.) {
                vec3 roof = pigment * vec3(.17, .24, .33) + vec3(.008, .018, .05);
                vec3 night = mix(channel * vec3(.36, .39, .61), roof, intensity);
                if (lamp > 0.) {
                    float wave = .4 * wind + .6 * sin(row * 2.03 + at.x * .53 + tide * .39);
                    float light = (.30 + .55 * smoothstep(-.60, .62, wave)) * (1. - .57 * distance_fade);
                    night = mix(night, mix(vec3(1., .59, .2), pigment, .24), light);
                }
                dye = mix(dye, night, dusk);
            }
            ALBEDO = OUTPUT_IS_SRGB ? dye : pow(dye, vec3(2.2));
        }
        """ });

    private readonly ShaderMaterial _ripple = new() { Shader = Current.Value };
    private readonly ShaderMaterial _glint = new() { Shader = Reflection.Value };
    private readonly MeshInstance3D _mirror = new();
    private float _dusk;

    internal JourneyRiver(SubViewport view)
    {
        view.AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new(1020, 120), CenterOffset = new(90, -3, 55), Material = _ripple },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        _mirror.MaterialOverride = _glint;
        _mirror.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        _mirror.ExtraCullMargin = 130;
        view.AddChild(_mirror);
    }

    internal void Visit(Mesh village, bool port, bool cold)
    {
        _mirror.Mesh = village;
        var deep = cold ? new Color("#4c739c") : port ? new Color("#185075") : new Color("#246477");
        var shore = cold ? new Color("#acd8e0") : new Color("#78d6c7");
        var channel = new Vector3(deep.R, deep.G, deep.B);
        _ripple.SetShaderParameter("channel", channel);
        _glint.SetShaderParameter("channel", channel);
        _ripple.SetShaderParameter("shallows", new Vector3(shore.R, shore.G, shore.B));
    }

    internal void Frame(float time, float sunX, float dusk = 0f)
    {
        _glint.SetShaderParameter("tide", time);
        _ripple.SetShaderParameter("tide", time);
        _ripple.SetShaderParameter("sun_x", sunX);
        dusk = Mathf.Clamp(dusk, 0f, 1f);
        if (_dusk == dusk) return;
        _dusk = dusk;
        _ripple.SetShaderParameter("dusk", dusk);
        _glint.SetShaderParameter("dusk", dusk);
    }
}
