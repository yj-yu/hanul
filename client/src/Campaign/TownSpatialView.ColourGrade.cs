using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string WorldColourGrade = """
        shader_type canvas_item;
        render_mode unshaded;

        uniform float amount;

        void fragment() {
            vec4 scene = COLOR;
            vec3 ink = scene.rgb;
            float value = dot(ink, vec3(0.2126, 0.7152, 0.0722));
            float peak = max(ink.r, max(ink.g, ink.b));
            float chroma = peak - min(ink.r, min(ink.g, ink.b));
            float shoulder = smoothstep(0.57, 0.98, peak);
            float saturation = 1.0 - 0.14 * smoothstep(0.25, 0.78, chroma) - 0.065 * shoulder;
            vec3 grade = mix(vec3(value), ink, saturation);
            // The neutral shadow floor stays readable. Cool pigment is strongest just above black.
            float cool = smoothstep(0.035, 0.13, value) * (1.0 - smoothstep(0.19, 0.53, value));
            grade += vec3(-0.005, 0.004, 0.010) * cool;
            // Roll off the strongest lit highlights while keeping paper and mist distinct.
            grade *= 1.0 - shoulder * smoothstep(0.38, 0.83, value) * 0.10;
            COLOR = vec4(mix(ink, grade, amount), scene.a);
        }
        """;

    private void ApplyWorldColourGrade()
    {
        var grade = new ShaderMaterial { Shader = new Shader { Code = WorldColourGrade } };
        grade.SetShaderParameter("amount", RoomView ? 0.66f : PreviewSize != Vector2I.Zero ? 0.48f : 1f);
        Material = grade;
    }
}
