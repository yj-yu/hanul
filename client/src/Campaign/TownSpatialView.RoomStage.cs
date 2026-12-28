using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string RoomStageShader = """
        shader_type spatial;
        render_mode unshaded, shadows_disabled, fog_disabled;
        uniform sampler2D ground_map : filter_linear, repeat_disable;
        uniform bool has_ground_map = false;
        uniform vec2 survey_scale; // blocks per unit, then UV per block
        uniform vec4 opposite_grid; // cells per unit XZ, kerb, first cell edge
        uniform vec4 stone_tint : source_color; // alpha is the lantern spill
        uniform vec4 soil_tint : source_color;
        uniform vec4 grass_tint : source_color;
        uniform vec2 plane_size;
        uniform vec2 room_half;
        uniform float court_fence;
        uniform vec4 lane_bounds;
        uniform vec4 lane_arms; // (reach, closed) on the left, then on the right
        uniform sampler2D paving : filter_nearest_mipmap, repeat_enable;
        uniform vec2 paving_period;

        float footprint(vec2 point) {
            vec2 margin = max(abs(point) - room_half, vec2(0.0));
            return length(margin);
        }

        // The four neighbouring town samples are read together by the linear
        // sampler. Ease the address, not the channels, so every cell's centre
        // stays on the actual lot while bends through the grass soften.
        vec4 survey(vec2 street) {
            if (!has_ground_map) return vec4(0.0);
            vec2 cell = (street - vec2(0.0, (lane_bounds.z + lane_bounds.w) * 0.5)) * survey_scale.x;
            vec2 facing = vec2(street.x, street.y - opposite_grid.z) * opposite_grid.xy;
            facing.y += opposite_grid.w;
            cell = mix(cell, facing, smoothstep(lane_bounds.z, opposite_grid.z, street.y));
            vec2 along = smoothstep(vec2(0.04), vec2(0.96), fract(cell));
            vec2 offset = (floor(cell) + along) * survey_scale.y;
            float rim = smoothstep(0.5 - survey_scale.y * 0.5, 0.5 + survey_scale.y * 0.5,
                max(abs(offset.x), abs(offset.y)));
            return texture(ground_map, offset + vec2(0.5)) * (1.0 - rim);
        }

        void fragment() {
            vec2 at = (UV - 0.5) * plane_size;
            float distance_out = footprint(at);
            float shade = 1.0 - smoothstep(0.0, 34.0, footprint(at - vec2(7.0, 12.0)));
            float contact = 1.0 - smoothstep(0.0, 10.0, distance_out);
            vec3 slate = stone_tint.rgb;
            vec2 street = vec2(at.x, at.y - room_half.y);
            // Low and high settings share the same marks in world space.
            // Let mipmaps smooth the short strokes on a receding road.
            vec4 ink = texture(paving, (street - vec2(0.0, lane_bounds.z)) / paving_period);
            float wear = ink.r - 0.5;
            float fleck = ink.g - 0.5;
            float grit = ink.a - 0.5;
            vec4 ground = survey(street);
            float track = smoothstep(0.28, 0.88, ground.r - wear);
            float bank = smoothstep(0.31, 0.73, ground.g - wear * 0.42);
            float garden = smoothstep(0.32, 0.79, ground.b + wear);
            float yard = smoothstep(0.16, 0.84, ground.a + wear * 0.45);
            vec3 soil = soil_tint.rgb;
            float glints = smoothstep(0.78, 0.95, ink.g);
            vec3 grass = grass_tint.rgb * (0.95 + wear + fleck * 0.38 + glints * 0.22);
            float earth = smoothstep(0.10, 0.65, yard + ground.r * 0.90 - wear * 2.3);
            vec3 meadow = mix(grass, soil * 0.86, earth);
            float furrow = step(0.49, fract((street.x + wear * 5.0) * 0.125));
            vec3 bed = mix(soil * 0.78, grass, 0.32 + furrow * 0.40);
            meadow = mix(meadow, bed, garden) * (1.0 + 0.17 * grit - 0.18 * yard);
            vec3 water = slate * vec3(0.49, 0.92, 1.14) * (0.80 + wear * 0.54 + glints * 0.28);
            meadow = mix(meadow, water, bank);
            meadow += slate * (bank * (1.0 - bank) * (0.44 + grit * 0.33));
            // Use the same two rectangles as the ray test. The shadows of the
            // wall and the kerb both turn away from the central through lane.
            vec2 arm = street.x < 0.0 ? lane_arms.xy : lane_arms.zw;
            float x = abs(street.x);
            float edge = x - lane_bounds.x;
            float side = smoothstep(-1.0, 2.0, edge);
            float across = min(street.y - lane_bounds.z, lane_bounds.w - street.y);
            float approach = (1.0 - side) * smoothstep(0.0, 20.0, street.y)
                * (1.0 - smoothstep(lane_bounds.y - 5.0, lane_bounds.y + 1.0, street.y));
            float on_lane = 1.0 - smoothstep(arm.x - 0.5, arm.x + 1.0, x);
            float crossing = smoothstep(-2.0, 2.0, across) * on_lane;
            float road = max(approach, crossing);
            // The fixed walls in AddRoomVeranda stand 30 past the flanks
            // and just ahead of the gutter. They outlast even a very short lane.
            vec2 cast_at = at - vec2(2.5, 4.0);
            float flank = (1.0 - smoothstep(2.0, 13.0, abs(abs(cast_at.x) - room_half.x - 30.0)))
                * (1.0 - smoothstep(19.0, 31.0, abs(cast_at.y) - room_half.y));
            float span = abs(cast_at.x) - 26.0;
            float front = (1.0 - smoothstep(0.0, 7.0, max(-span, span - room_half.x)))
                * (1.0 - smoothstep(3.0, 16.0, abs(cast_at.y - room_half.y - court_fence)));
            float wall = max(front, 0.82 * flank);
            float kerb = side * on_lane * (1.0 - smoothstep(0.0, 7.0, abs(street.y - lane_bounds.w)));
            float corner = smoothstep(19.0, 28.5, street.y) * (1.0 - smoothstep(0.0, 6.0, abs(edge))) *
                (1.0 - smoothstep(lane_bounds.z - 4.0, lane_bounds.z + 5.0, street.y));
            vec3 stone = slate * (ink.b * 1.15 + road * 0.31 + wear * 0.23);
            float door = 1.0 - smoothstep(8.0, 55.0, length(street - vec2(0.0, 12.0)));
            stone += vec3(0.18, 0.075, 0.019) * (door * stone_tint.a);
            // The other streets are visible, but only this court and its
            // clickable crossing have full bevels. A closed rail cuts both.
            float stop = arm.y * smoothstep(-10.0, 0.0, across);
            float rail = stop * (1.0 - smoothstep(3.5, 15.5, abs(x - arm.x - 3.5)));
            float beyond = stop * (1.0 - on_lane) * (1.0 - smoothstep(12.0, 38.0, x - arm.x));
            // Scatter loose chips where worn paving gives way to turf. Keep
            // this soft fringe outside the two playable rectangles.
            float fringe = min(max(edge, max(-street.y, street.y - lane_bounds.y)), max(-across, x - arm.x));
            track = max(track, 1.0 - smoothstep(-3.0, 19.0, fringe + wear * 32.0));
            float rubble = smoothstep(0.76, 0.90, ink.a) * track * (1.0 - track);
            float weather = smoothstep(0.07, 0.87, track + ink.a * 0.25 - wear);
            vec3 worn = mix(soil * 0.83, stone, weather * 0.86);
            vec3 surface = mix(meadow, worn + slate * rubble * (1.5 + grit), track * (1.0 - beyond));
            float apron = 1.0 - smoothstep(8.0, 38.0, distance_out + wear * 16.0);
            surface = mix(surface, stone, max(apron, road));
            float shadow = (1.0 - 0.51 * wall - 0.36 * kerb - 0.23 * corner) * (1.0 - rail * 0.52);
            surface *= shadow * (1.0 - 0.18 * shade - 0.21 * contact);
            // Distant grass cools into the same air as the town roofs.
            float air = smoothstep(140.0, 690.0, distance_out);
            surface = mix(surface, slate * vec3(0.72, 0.89, 1.08), air * 0.42);
            ALBEDO = surface;
        }
        """;

    private static Shader? _roomStageShader;
    private static readonly Color MoonlitCourt = new("#34476b");
    private Color _courtStone;
    private (float Day, Color Outside)? _courtGrade;
    private ShaderMaterial? _roomStage;

    // The yard is outside even while the room still needs its lamps. Use
    // the street's actual sky colour and keep the moonlit crossing legible.
    private void GradeRoomStage(float day, Color outside)
    {
        if (_roomStage is not { } stage) return;
        // The clock can run for hours under a steady sky.
        if (_courtGrade is { } last && last.Day == day && last.Outside == outside) return;
        _courtGrade = (day, outside);

        // Only lift deep blue shadows. The street tint already carries the
        // low sun's red, so ease off the slate's cool cast without reddening
        // the stones twice. Keep their pale edge next to the timber sill.
        float moon = Mathf.SmoothStep(.02f, .265f, outside.B - outside.R);
        float amber = Mathf.SmoothStep(.01f, .10f, outside.R - outside.B) * (4f * day * (1f - day));
        Color light = (_courtStone * outside).Lerp(MoonlitCourt, moon);
        Color slate = light * new Color(.94f, 1.01f, 1.09f)
            .Lerp(new Color(1f, 1.01f, 1.06f), amber).Lerp(Colors.White, moon);
        slate.A = 1f - .7f * day;
        stage.SetShaderParameter("stone_tint", slate);
        stage.SetShaderParameter("soil_tint", light * new Color(1.03f, .86f, .69f).Lerp(new Color(.88f, .80f, .78f), moon));
        stage.SetShaderParameter("grass_tint", light * new Color(.68f, .78f, .46f).Lerp(new Color(.59f, .79f, .76f), moon));
    }

    private void AddRoomStage(Rect2 bounds, TownStyleDef? style)
    {
        Vector2 room = new(bounds.Size.X, bounds.Size.Y * DepthScale);
        Vector2 scene = new(2400f, 2400f);
        _courtGrade = null;
        _courtStone = new Color("#847f78").Lerp(MaterialColor(style?.Colors.Trim ?? "#795a48"), 0.07f);
        _roomStage = new ShaderMaterial { Shader = _roomStageShader ??= new Shader { Code = RoomStageShader } };
        if (_roomGroundMap is { } map)
        {
            _roomStage.SetShaderParameter("ground_map", map);
            _roomStage.SetShaderParameter("survey_scale", new Vector2(1f / BlockStride, 1f / StreetMapSize));
            _roomStage.SetShaderParameter("opposite_grid", new Vector4(1f / _oppositeStride.X,
                1f / _oppositeStride.Y, FarPavement, FarKerb + .5f));
            _roomStage.SetShaderParameter("has_ground_map", true);
        }
        _roomStage.SetShaderParameter("plane_size", scene);
        _roomStage.SetShaderParameter("room_half", room * 0.5f);
        _roomStage.SetShaderParameter("court_fence", CourtFence);
        _roomStage.SetShaderParameter("lane_bounds", new Vector4(LaneHalfWidth, _courtReach, StreetStart, StreetEnd));
        _roomStage.SetShaderParameter("lane_arms", new Vector4(LaneReach(-1), LaneSteps(-1) < LaneLimit ? 1f : 0f,
            LaneReach(1), LaneSteps(1) < LaneLimit ? 1f : 0f));
        _roomStage.SetShaderParameter("paving", RoomPavingTexture());
        _roomStage.SetShaderParameter("paving_period", PavingPeriod);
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
