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
        uniform vec4 lane_bounds;
        uniform vec4 lane_arms; // (reach, closed) on the left, then on the right
        uniform vec2 paver_size;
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
            float distance_out = footprint(at);
            float shade = 1.0 - smoothstep(0.0, 34.0, footprint(at - vec2(7.0, 12.0)));
            float contact = 1.0 - smoothstep(0.0, 10.0, distance_out);
            vec3 lamplight = mix(night.rgb, afternoon.rgb, daylight);
            // Stagger the flags, with a light bevel on the two exposed edges.
            // Both kerbs land on a full course even when the street is short.
            vec2 street = vec2(at.x, at.y - room_half.y);
            vec2 tile = (street - vec2(0.0, lane_bounds.z)) / paver_size;
            tile.x += 0.5 * mod(floor(tile.y), 2.0);
            vec2 face = fract(tile) * paver_size;
            vec2 seam = min(face, paver_size - face);
            float joint = smoothstep(0.0, 1.25, min(seam.x, seam.y));
            float bevel = 1.0 - smoothstep(1.0, 2.2, min(face.x, face.y));
            float variation = fract(dot(floor(tile), vec2(0.354, 0.719)));
            // Use the same two rectangles as the ray test. The shadows of the
            // wall and the kerb both turn away from the central through lane.
            vec2 arm = street.x < 0.0 ? lane_arms.xy : lane_arms.zw;
            float x = abs(street.x);
            float edge = x - lane_bounds.x;
            float side = smoothstep(-1.0, 2.0, edge);
            float across = min(street.y - lane_bounds.z, lane_bounds.w - street.y);
            float approach = (1.0 - side) * smoothstep(0.0, 20.0, street.y)
                * (1.0 - smoothstep(lane_bounds.w, lane_bounds.y, street.y));
            float crossing = smoothstep(-2.0, 2.0, across) * step(x, arm.x);
            float road = max(approach, crossing);
            float wall = side * (1.0 - smoothstep(3.0, 21.0, abs(street.y - lane_bounds.z + 6.0)));
            float kerb = side * (1.0 - smoothstep(0.0, 7.0, abs(street.y - lane_bounds.w)));
            float corner = (1.0 - smoothstep(0.0, 6.0, abs(edge))) *
                (1.0 - smoothstep(lane_bounds.z - 4.0, lane_bounds.z + 5.0, street.y));
            float relief = joint * (0.27 + 0.14 * bevel) + variation * 0.18;
            vec3 stone = lamplight * (0.62 + relief + road * 0.32);
            float door = 1.0 - smoothstep(8.0, 55.0, length(street - vec2(0.0, 12.0)));
            stone += vec3(0.18, 0.075, 0.019) * door * (1.0 - daylight * 0.7);
            stone *= 1.0 - 0.51 * wall - 0.36 * kerb - 0.23 * corner;
            // Break the paving pattern entirely behind a return wall.
            if (arm.y > 0.5 && x > arm.x - 12.0 && across > -9.0) {
                float stop = smoothstep(-9.0, 0.0, across);
                vec2 clod = fract(floor(street * 0.46) * vec2(0.317, 0.423));
                float gravel = fract((clod.x + 14.45) * (clod.y + 18.21));
                float grass = smoothstep(15.0, 29.0, x - arm.x + 10.0 * gravel);
                vec3 earth = mix(vec3(1.24, 0.70, 0.44), vec3(0.65, 0.94, 0.46), grass)
                    * lamplight * (0.74 + 0.31 * gravel);
                stone = mix(stone, earth, stop * step(arm.x, x));
                stone *= 1.0 - stop * 0.57 * (1.0 - smoothstep(3.5, 15.5, abs(x - arm.x - 3.5)));
            }
            float apron = 1.0 - smoothstep(29.0, 101.0, distance_out);
            float ends = 1.0 - smoothstep(room_half.x * 0.85, room_half.x + lane_bounds.x + 28.0, x);
            float front = max(approach, smoothstep(-11.0, 8.0, across) * ends);
            vec3 surface = mix(background.rgb, stone, max(max(apron, pool) * boundary, front));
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
        var warm = new Color("#78756c").Lerp(MaterialColor(style?.Colors.Trim ?? "#795a48"), 0.20f);
        _roomStage = new ShaderMaterial { Shader = _roomStageShader ??= new Shader { Code = RoomStageShader } };
        _roomStage.SetShaderParameter("background", background);
        _roomStage.SetShaderParameter("afternoon", warm);
        _roomStage.SetShaderParameter("night", new Color("#34476b"));
        _roomStage.SetShaderParameter("plane_size", scene);
        _roomStage.SetShaderParameter("room_half", room * 0.5f);
        _roomStage.SetShaderParameter("lane_bounds", new Vector4(LaneHalfWidth, LaneEnd, StreetStart, StreetEnd));
        _roomStage.SetShaderParameter("lane_arms", new Vector4(LaneReach(-1), LaneSteps(-1) < LaneLimit ? 1f : 0f,
            LaneReach(1), LaneSteps(1) < LaneLimit ? 1f : 0f));
        _roomStage.SetShaderParameter("paver_size", new Vector2(LaneStride * .5f, PavingDepth));
        _fortifications.AddChild(new MeshInstance3D
        {
            Name = "RoomStage",
            Mesh = new PlaneMesh { Size = scene },
            Position = Spatial(bounds.GetCenter(), CourtLevel),
            MaterialOverride = _roomStage,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        AddRoomVeranda(bounds, style);
    }
}
