using Godot;

namespace Hanul.Client;

/// <summary>
/// The full-screen finish every scene shares: a light colour grade (a touch more contrast and saturation, a warm
/// cast), a soft vignette and, where a scene asks for it, a cheap bloom on the brightest pixels and a tilt-shift
/// blur at the top and bottom, drawn by one shader over the world. Presentation only; nothing in the simulation sees it.
/// </summary>
public static class PostFx
{
    private const string ShaderCode = """
        shader_type canvas_item;
        uniform sampler2D screen_tex : hint_screen_texture, filter_nearest;
        uniform float vignette : hint_range(0.0, 1.0) = 0.40;
        uniform float saturation = 1.08;
        uniform float contrast = 1.05;
        uniform vec3 warm = vec3(1.02, 1.0, 0.97);
        uniform vec4 flash : source_color = vec4(0.0, 0.0, 0.0, 0.0);
        uniform float bloom : hint_range(0.0, 2.0) = 0.0;
        uniform float tilt : hint_range(0.0, 1.0) = 0.0;
        uniform bool battle_depth = false;
        uniform vec4 battle_air : source_color = vec4(0.0);

        void fragment() {
            vec3 c = texture(screen_tex, SCREEN_UV).rgb;
            if (tilt > 0.0) {
                // Tilt-shift, the miniature look of HD-2D: the top and bottom of the screen go softly out of focus
                // while the middle band stays sharp, which makes the field read like a diorama.
                float away = smoothstep(0.22, 0.5, abs(SCREEN_UV.y - 0.5)) * tilt;
                if (battle_depth) {
                    float far_softness = 1.0 - smoothstep(0.0, 0.30, SCREEN_UV.y);
                    float near_softness = smoothstep(0.79, 1.0, SCREEN_UV.y) * 0.37;
                    away = (far_softness + near_softness) * tilt;
                }
                if (away > 0.01) {
                    vec3 soft = vec3(0.0);
                    float r = 1.0 + (battle_depth ? 4.3 : 2.5) * away;
                    soft += texture(screen_tex, SCREEN_UV + vec2(r, 0.0) * SCREEN_PIXEL_SIZE).rgb;
                    soft += texture(screen_tex, SCREEN_UV - vec2(r, 0.0) * SCREEN_PIXEL_SIZE).rgb;
                    soft += texture(screen_tex, SCREEN_UV + vec2(0.0, r) * SCREEN_PIXEL_SIZE).rgb;
                    soft += texture(screen_tex, SCREEN_UV - vec2(0.0, r) * SCREEN_PIXEL_SIZE).rgb;
                    soft += texture(screen_tex, SCREEN_UV + vec2(r, r) * 0.7 * SCREEN_PIXEL_SIZE).rgb;
                    soft += texture(screen_tex, SCREEN_UV - vec2(r, r) * 0.7 * SCREEN_PIXEL_SIZE).rgb;
                    c = mix(c, (soft + c * 2.0) / 8.0, away);
                }
            }
            if (bloom > 0.0) {
                // A cheap bloom: what is brighter than the threshold in a ring of 16 taps bleeds a soft glow around
                // flames, spells and flashes.
                vec3 glow = vec3(0.0);
                for (int i = 0; i < 8; i++) {
                    float a = float(i) * 0.785398;
                    vec2 dir = vec2(cos(a), sin(a)) * SCREEN_PIXEL_SIZE;
                    if (battle_depth) {
                        float spread = i % 2 == 0 ? 3.0 : 6.0;
                        glow += max(texture(screen_tex, SCREEN_UV + dir * spread).rgb - 0.70, 0.0);
                    } else {
                        glow += max(texture(screen_tex, SCREEN_UV + dir * 2.5).rgb - 0.7, 0.0);
                        glow += max(texture(screen_tex, SCREEN_UV + dir * 6.0).rgb - 0.7, 0.0) * 0.6;
                    }
                }
                c += glow * bloom * 0.35;
            }
            float l = dot(c, vec3(0.299, 0.587, 0.114));
            c = mix(vec3(l), c, saturation);
            c = (c - 0.5) * contrast + 0.5;
            c *= warm;
            vec2 d = SCREEN_UV - vec2(0.5);
            float v = smoothstep(0.30, 0.95, length(d) * 1.25);
            c *= 1.0 - vignette * v;
            if (battle_depth) {
                // Atmospheric perspective frames the field while the central band holds the tactical detail.
                float slope = (SCREEN_UV.x - 0.5) * 0.10;
                float air = 1.0 - smoothstep(0.03, 0.55, SCREEN_UV.y + slope);
                c = mix(c, battle_air.rgb, air * battle_air.a);
            }
            c = mix(c, flash.rgb, flash.a);
            COLOR = vec4(clamp(c, 0.0, 1.0), 1.0);
        }
        """;

    private static Shader? _shader;

    /// <summary>Adds the grade and vignette over a scene's world canvas; returns the rect so a scene can flash it.</summary>
    public static ColorRect Attach(Node scene, int width = 640, int height = 360, float vignette = 0.40f, float bloom = 0f,
        float tilt = 0f, bool battleDepth = false)
    {
        ArgumentNullException.ThrowIfNull(scene);
        _shader ??= new Shader { Code = ShaderCode };
        var material = new ShaderMaterial { Shader = _shader };
        material.SetShaderParameter("vignette", vignette);
        void ApplyQuality()
        {
            // Low graphics keep the grade and vignette with one texture read per pixel.
            material.SetShaderParameter("bloom", GameOptions.LowGraphics ? 0f : bloom);
            material.SetShaderParameter("tilt", GameOptions.LowGraphics ? 0f : tilt);
            material.SetShaderParameter("battle_depth", battleDepth && !GameOptions.LowGraphics);
        }
        ApplyQuality();
        var layer = new CanvasLayer { Layer = 1, Name = "PostFx" };
        scene.AddChild(layer);
        var rect = new ColorRect
        {
            Color = Colors.White,
            Position = Vector2.Zero,
            Size = new Vector2(width, height),
            Material = material,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        layer.AddChild(rect);
        GameOptions.GraphicsQualityChanged += ApplyQuality;
        rect.TreeExiting += () => GameOptions.GraphicsQualityChanged -= ApplyQuality;
        return rect;
    }

    internal static void SetBattleAir(ColorRect? rect, Color tint)
    {
        if (rect?.Material is ShaderMaterial material)
        {
            material.SetShaderParameter("battle_air", tint);
        }
    }

    /// <summary>A brief full-screen tint (a red sting when the general is hit, white for a thunderclap).</summary>
    public static void Flash(ColorRect? rect, Color color, float seconds)
    {
        if (rect?.Material is not ShaderMaterial material || !rect.IsInsideTree())
        {
            return;
        }

        material.SetShaderParameter("flash", color);
        Tween tween = rect.CreateTween();
        tween.TweenMethod(Callable.From((Color c) => material.SetShaderParameter("flash", c)), color, new Color(color, 0f), seconds);
    }
}
