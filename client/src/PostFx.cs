using Godot;

namespace Hanul.Client;

/// <summary>
/// The full-screen finish every scene shares: a light colour grade (a touch more contrast and saturation, a warm
/// cast) and a soft vignette, drawn by one shader over the world. Presentation only; nothing in the simulation sees it.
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

        void fragment() {
            vec3 c = texture(screen_tex, SCREEN_UV).rgb;
            float l = dot(c, vec3(0.299, 0.587, 0.114));
            c = mix(vec3(l), c, saturation);
            c = (c - 0.5) * contrast + 0.5;
            c *= warm;
            vec2 d = SCREEN_UV - vec2(0.5);
            float v = smoothstep(0.30, 0.95, length(d) * 1.25);
            c *= 1.0 - vignette * v;
            c = mix(c, flash.rgb, flash.a);
            COLOR = vec4(clamp(c, 0.0, 1.0), 1.0);
        }
        """;

    private static Shader? _shader;

    /// <summary>Adds the grade and vignette over a scene's world canvas; returns the rect so a scene can flash it.</summary>
    public static ColorRect Attach(Node scene, int width = 640, int height = 360, float vignette = 0.40f)
    {
        ArgumentNullException.ThrowIfNull(scene);
        _shader ??= new Shader { Code = ShaderCode };
        var material = new ShaderMaterial { Shader = _shader };
        material.SetShaderParameter("vignette", vignette);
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
        return rect;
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
