using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // This pass draws the opaque landscape viewport into the panel. The
    // sprites, glass and shadows have already blended inside the viewport.
    // HUD text and the prologue's separate crossfade still blend normally.
    private const string WorldGradeBody = """
        uniform float amount;
        uniform bool exploration_grade = false;
        varying vec4 scene_modulate;
        """ + "\n" + PostFx.MoonlitPalette + "\n" + PostFx.DisplayGrade + "\n" + PaintedPixelSampling + """

        void vertex() {
            scene_modulate = COLOR;
        }

        void fragment() {
            // A fractional window scale can place the pixel edge between output pixels.
            // Filter in the narrow footprint of that edge and keep the pixel interiors crisp.
            vec2 at = UV / TEXTURE_PIXEL_SIZE;
            vec2 dx = dFdx(at);
            vec2 dy = dFdy(at);
            vec2 footprint = abs(dx) + abs(dy);
            vec2 sample_at = UV;
            if (max(footprint.x, footprint.y) < 0.99) {
                sample_at = painted_texels(at, dx, dy) * TEXTURE_PIXEL_SIZE;
            }
            vec4 scene = texture(TEXTURE, sample_at) * scene_modulate;
            vec3 ink = scene.rgb;
            float value = dot(ink, vec3(0.2126, 0.7152, 0.0722));
            float peak = max(ink.r, max(ink.g, ink.b));
            float chroma = peak - min(ink.r, min(ink.g, ink.b));
            float shoulder = smoothstep(0.57, 0.98, peak);
            float pigment_saturation = 1.0 - 0.14 * smoothstep(0.25, 0.78, chroma) - 0.065 * shoulder;
            vec3 grade = mix(vec3(value), ink, pigment_saturation);
            // The neutral shadow floor stays readable. Cool pigment is strongest just above black.
            float cool = smoothstep(0.035, 0.13, value) * (1.0 - smoothstep(0.19, 0.53, value));
            grade += vec3(-0.005, 0.004, 0.010) * cool;
            // Roll off the strongest lit highlights while keeping paper and mist distinct.
            grade *= 1.0 - shoulder * smoothstep(0.38, 0.83, value) * 0.10;
            if (moonlight > 0.0) {
                grade = moonlit(grade);
            }
            vec3 result = mix(ink, grade, amount);
            if (exploration_grade) {
                // Match the campaign vignette in window coordinates even when
                // the player changes the size of the exploration panel.
                result = display_colour(clamp(result, 0.0, 1.0)) * edge_light(SCREEN_UV, 0.30);
            }
            COLOR = vec4(result, scene.a);
        }
        """;

    private static readonly Lazy<Shader> SharedWorldGrade = new(() => new Shader
    {
        Code = "shader_type canvas_item;\nrender_mode unshaded, blend_disabled;\n\n" + WorldGradeBody,
    });
    // A borrowed road view fades over an illustration or a battlefield.
    // Only these transitions need blending. Keep regular exploration opaque.
    private static readonly Lazy<Shader> SharedTransitionGrade = new(() => new Shader
    {
        Code = "shader_type canvas_item;\nrender_mode unshaded, blend_mix;\n" + WorldGradeBody,
    });
    private bool _explorationGrade;

    internal ShaderMaterial TransitionGrade(ShaderMaterial? overlay = null)
    {
        overlay ??= new ShaderMaterial { Shader = SharedTransitionGrade.Value };
        overlay.SetShaderParameter("amount", 1f);
        overlay.SetShaderParameter("moonlight", _nightStrength);
        overlay.SetShaderParameter("exploration_grade", _explorationGrade);
        return overlay;
    }

    internal void SetExplorationGrade(bool spatial)
    {
        bool enabled = spatial && GameOptions.LowGraphics && !EstateView && PreviewSize == Vector2I.Zero;
        if (enabled == _explorationGrade || Material is not ShaderMaterial grade) return;
        _explorationGrade = enabled;
        grade.SetShaderParameter("exploration_grade", enabled);
    }

    internal float MarketMoon { get; private set; }

    internal void SetMarketMoon(float strength)
    {
        float light = GameOptions.LowGraphics ? 0f : strength;
        if (light == MarketMoon)
        {
            return;
        }
        MarketMoon = light;
        foreach (ShaderMaterial water in _animatedWater)
        {
            water.SetShaderParameter("market_moon", light);
        }
    }

    private void ApplyWorldColourGrade()
    {
        var grade = new ShaderMaterial { Shader = SharedWorldGrade.Value };
        grade.SetShaderParameter("amount", RoomView ? 0.66f : PreviewSize != Vector2I.Zero ? 0.48f : 1f);
        Material = grade;
    }
}
