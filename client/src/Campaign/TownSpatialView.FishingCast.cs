using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string FishingRippleShader = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, depth_draw_never, blend_mix;
        uniform float progress;
        uniform bool still;

        void fragment() {
            vec2 offset = (UV - 0.5) * 2.0;
            float radius = length(offset);
            float reach = still ? 0.39 : mix(0.12, 0.86, 1.0 - pow(1.0 - progress, 1.6));
            float antialias = clamp(fwidth(radius), 0.014, 0.09);
            float crest = 1.0 - smoothstep(0.02, 0.036 + antialias, abs(radius - reach));
            float wake = 1.0 - smoothstep(0.012, 0.024 + antialias, abs(radius - reach * 0.68));
            float light = 0.78 + 0.22 * abs(offset.x) / max(radius, 0.001);
            ALBEDO = vec3(0.57, 0.86, 0.78);
            ALPHA = (crest * 0.65 + wake * 0.32) * light * (1.0 - smoothstep(0.14, 1.0, progress));
        }
        """;

    private Shader? _fishingRippleShader;
    private PlaneMesh? _fishingRipplePlane;

    internal void ShowFishingCast(Vector2 at, bool mainChannel)
    {
        float level = _fieldRelief?.TravelBank?.IsFordWater(at) == true ? FordWaterLevel
            : mainChannel ? TravelChannelLevel : 0.23f;
        var material = new ShaderMaterial { Shader = _fishingRippleShader ??= new Shader { Code = FishingRippleShader } };
        material.SetShaderParameter("still", UiFx.Still);
        var ripple = new MeshInstance3D
        {
            Name = "FishingCastRipples",
            Mesh = _fishingRipplePlane ??= new PlaneMesh { Size = new Vector2(23f, 23f) },
            Position = Spatial(at, level + 0.09f),
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        _fortifications.AddChild(ripple);
        Tween animation = ripple.CreateTween();
        animation.TweenMethod(Callable.From<float>(progress => material.SetShaderParameter("progress", progress)),
            0f, 1f, 0.95);
        animation.TweenCallback(Callable.From(ripple.QueueFree));
    }
}
