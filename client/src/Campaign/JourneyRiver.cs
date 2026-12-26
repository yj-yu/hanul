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
            dye += gleam * vec3(.14, .047, .03);
            dye = mix(dye, gold, step(.42, ripples + gleam * .23) * gleam * .79);
            if (ripples > .94) dye = mix(dye, vec3(.95, 1., .87), .38);
            ALBEDO = OUTPUT_IS_SRGB ? dye : pow(dye, vec3(2.2));
        }
        """ });
    private static readonly Lazy<Shader> Reflection = new(() => new Shader { Code = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, shadows_disabled, fog_disabled;
        uniform vec3 channel;
        uniform float tide;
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
            if (at.y < 23. || at.y > 110. || wind < -.9 + distance_fade * .56) discard;
            vec3 pigment = COLOR.rgb;
            vec3 mirror = pigment * vec3(.8,.72,.8) + vec3(.016, .077, .16);
            float intensity = (.71 + wind * .14) * (1. - distance_fade * .73);
            vec3 dye = mix(channel, mirror, intensity);
            ALBEDO = OUTPUT_IS_SRGB ? dye : pow(dye, vec3(2.2));
        }
        """ });

    private readonly ShaderMaterial _ripple = new() { Shader = Current.Value };
    private readonly ShaderMaterial _glint = new() { Shader = Reflection.Value };
    private readonly MeshInstance3D _mirror = new();

    internal JourneyRiver(SubViewport view)
    {
        view.AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new(840, 120), CenterOffset = new(0, -3, 55), Material = _ripple },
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

    internal void Frame(float time, float sunX)
    {
        _glint.SetShaderParameter("tide", time);
        _ripple.SetShaderParameter("tide", time);
        _ripple.SetShaderParameter("sun_x", sunX);
    }
}
