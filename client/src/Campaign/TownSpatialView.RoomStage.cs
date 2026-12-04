using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string RoomStageShader = """
        shader_type spatial;
        render_mode unshaded, shadows_disabled, fog_disabled;
        uniform vec4 background : source_color;
        uniform vec4 afternoon : source_color;
        uniform vec4 night : source_color;
        uniform vec2 plane_size;
        uniform vec2 room_half;
        uniform float daylight;

        float footprint(vec2 point) {
            vec2 margin = max(abs(point) - room_half, vec2(0.0));
            return length(margin);
        }

        void fragment() {
            vec2 at = (UV - 0.5) * plane_size;
            vec2 spread = at / (room_half + vec2(137.0, 108.0));
            float pool = exp(-dot(spread, spread) * 1.9);
            float boundary = 1.0 - smoothstep(0.25, 0.5, max(abs(UV.x - 0.5), abs(UV.y - 0.5)));
            float shade = exp(-footprint(at - vec2(7.0, 12.0)) * 0.061);
            float contact = exp(-footprint(at) * 0.21);
            vec3 lamplight = mix(night.rgb, afternoon.rgb, daylight);
            vec3 surface = mix(background.rgb, lamplight, pool * boundary * 0.79);
            surface *= 1.0 - 0.18 * shade - 0.21 * contact;
            ALBEDO = surface;
        }
        """;

    private static Shader? _roomStageShader;
    private ShaderMaterial? _roomStage;

    private void AddRoomStage(Rect2 bounds, TownStyleDef? style)
    {
        Vector2 room = new(bounds.Size.X, bounds.Size.Y * DepthScale);
        Vector2 scene = room + new Vector2(430f, 410f);
        var background = new Color("#12101c");
        var warm = new Color("#43352f").Lerp(MaterialColor(style?.Colors.Trim ?? "#795a48"), 0.20f);
        _roomStage = new ShaderMaterial { Shader = _roomStageShader ??= new Shader { Code = RoomStageShader } };
        _roomStage.SetShaderParameter("background", background);
        _roomStage.SetShaderParameter("afternoon", warm);
        _roomStage.SetShaderParameter("night", new Color("#252840"));
        _roomStage.SetShaderParameter("plane_size", scene);
        _roomStage.SetShaderParameter("room_half", room * 0.5f);
        _fortifications.AddChild(new MeshInstance3D
        {
            Name = "RoomStage",
            Mesh = new PlaneMesh { Size = scene },
            Position = Spatial(bounds.GetCenter(), -12f),
            MaterialOverride = _roomStage,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }
}
