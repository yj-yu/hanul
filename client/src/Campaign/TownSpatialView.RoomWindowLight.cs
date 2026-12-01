using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string RoomWindowFloorShader = """
        shader_type spatial;
        render_mode unshaded, blend_mix, cull_disabled, depth_draw_never;

        uniform float daylight;
        uniform vec4 window_color : source_color = vec4(1.0, 0.84, 0.59, 1.0);

        void fragment() {
            float side = smoothstep(0.02, 0.23, min(UV.x, 1.0 - UV.x));
            float ends = smoothstep(0.02, 0.24, UV.y) * (1.0 - smoothstep(0.63, 1.0, UV.y));
            float mullion = smoothstep(0.02, 0.064, abs(UV.x - 0.5));
            float rails = mix(0.79, 1.0, smoothstep(0.015, 0.048, abs(UV.y - 0.45)));
            ALBEDO = window_color.rgb;
            ALPHA = daylight * side * ends * mix(0.26, 1.0, mullion) * rails * 0.24;
        }
        """;

    private Shader? _roomWindowFloorShader;
    private ShaderMaterial? _roomWindowFloorMaterial;
    private MeshInstance3D? _roomWindowFloor;

    private void AddRoomWindowFloor(Rect2 bounds)
    {
        var pools = FieldSurface();
        foreach (OmniLight3D window in _roomWindows)
        {
            float x = window.Position.X;
            float first = bounds.Position.Y + 5f;
            float last = first + Mathf.Min(bounds.Size.Y * 0.52f, 74f);
            float slant = (last - first) * 0.34f;
            Vector2 a = new(x - 8.7f, first);
            Vector2 b = new(x + 8.7f, first);
            Vector2 c = new(x - 12.4f + slant, last);
            Vector2 d = new(x + 12.4f + slant, last);

            Vertex(a, 0f, 0f);
            Vertex(b, 1f, 0f);
            Vertex(c, 0f, 1f);
            Vertex(c, 0f, 1f);
            Vertex(b, 1f, 0f);
            Vertex(d, 1f, 1f);
        }

        _roomWindowFloorShader ??= new Shader { Code = RoomWindowFloorShader };
        _roomWindowFloorMaterial ??= new ShaderMaterial { Shader = _roomWindowFloorShader };
        _roomWindowFloor = new MeshInstance3D
        {
            Mesh = FinishFieldSurface(pools, _roomWindowFloorMaterial),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        };
        _fortifications.AddChild(_roomWindowFloor);

        void Vertex(Vector2 at, float u, float v)
        {
            pools.SetUV(new Vector2(u, v));
            pools.AddVertex(Spatial(at, 0.035f));
        }
    }

    private void GradeRoomWindowFloor(float daylight)
    {
        if (_roomWindowFloor is { } floor)
        {
            floor.Visible = daylight > 0f;
            if (floor.Visible)
            {
                _roomWindowFloorMaterial!.SetShaderParameter("daylight", daylight);
            }
        }
    }
}
