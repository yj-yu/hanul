using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private static Shader? _floorLightShader;
    private ShaderMaterial? _floorLight;
    private float _supperGlow;
    private Vector3 _supperLight;

    // The preview may reuse the floor after diners have already left.
    private void ClearSharedTableLight()
    {
        if (_supperGlow == 0f) return;
        _supperGlow = 0f;
        _supperLight = Vector3.Zero;
        _floorLight?.SetShaderParameter("supper", Vector3.Zero);
    }

    // Only change the uniform while two diners sit down or leave. The scale
    // and centre are in floor UVs, so the light stays put as the room turns.
    internal void LightSharedTable(bool together, Vector2 seats, float delta)
    {
        float goal = together ? 1f : 0f;
        if (_floorLight is null || _supperGlow == goal) return;
        _supperGlow = SteadyCamera ? goal : Mathf.MoveToward(_supperGlow, goal, delta * 2.8f);
        Vector2 centre = together ? (seats - _roomBounds.Position) / _roomBounds.Size
            : new Vector2(_supperLight.X, _supperLight.Y);
        _supperLight = new Vector3(centre.X, centre.Y, .32f * Mathf.SmoothStep(0f, 1f, _supperGlow));
        _floorLight.SetShaderParameter("supper", _supperLight);
    }

    // Keep the window and lamps in local floor space even under a camera orbit.
    // One small, static light map serves every hour, including on the low preset.
    private ShaderMaterial LitRoomFloor(Image floor, Rect2 bounds, IReadOnlyList<RoomProp> fixtures, Vector2 keeper)
    {
        _supperGlow = 0f;
        _supperLight = Vector3.Zero;
        // Only this room owns the plane. Reuse the same pooled contact mesh for
        // walking, conversation and sitting without changing street or field feet.
        _contactMesh.Size = new Vector2(22f, 8.5f * DepthScale);
        _contactMesh.CenterOffset = Vector3.Left;
        if (_contactMesh.Material is StandardMaterial3D ink)
            ink.AlbedoColor = new Color(.046f, .023f, .047f, .87f);

        // Red holds contact shade, green the lamp spill, blue the window bounce.
        // Resolve narrow feet at the board texture's density on larger displays.
        int width = GameOptions.LowGraphics ? 160 : 320, height = width * 9 / 20;
        var map = new byte[width * height * 3];
        foreach (var prop in fixtures)
        {
            var model = RoomModelFor(prop.Name);
            if (prop.Feet.Y < bounds.Position.Y || model is RoomModel.Banner or RoomModel.Hanging) continue;
            Vector2 at = FixtureCentre(prop);
            float span = FixtureWidth(prop);
            if (model == RoomModel.Table && prop.Name is "f_stool" or "f_table" or "f_maptable" or "f_desk" or "f_dice")
            {
                bool stool = prop.Name == "f_stool";
                // The underside is airy between the feet. Resolve the four points
                // of contact in exactly the same local frame as the table legs.
                float depth = TableDepth(prop.Name);
                // The lip cuts off the oil dish's light. Keep a soft penumbra
                // beyond the feet even on machines without directional shadows.
                Pool(at + Vector2.Down * (stool ? .6f : 1.6f), 0,
                    span * .67f + 1f, depth * .73f, stool ? .56f : .62f, span * .21f);
                for (int side = -1; side <= 1; side += 2)
                for (int edge = -1; edge <= 1; edge += 2)
                    Pool(TableFoot(at, span, depth, side, edge), 0, 2.7f, 2.3f, 1f);
                if (prop.Name == "f_table")
                {
                    // Match OilDish in AddRoomFixtures. Its spill reaches the stools on
                    // either side without turning the whole aisle amber.
                    var wick = at + Vector2.Up * (3.9f / DepthScale);
                    Pool(wick, 1, span * .5f + 26f, 25f, .76f, span * .39f);
                }
                else if (!stool) Pool(at, 1, span + 16f, 24f, .40f);
            }
            else
            {
                float depth = model switch
                {
                    RoomModel.Light => 3f,
                    RoomModel.Screen or RoomModel.Shelf => 4f,
                    RoomModel.Hearth or RoomModel.Storage or RoomModel.Barrel => 8f,
                    _ => 5.8f,
                };
                Pool(at, 0, span * .61f + 1.5f, depth, .82f, span * .26f);
            }
        }
        foreach ((OmniLight3D lamp, float strength) in _roomLamps)
        {
            var foot = new Vector2(lamp.Position.X, lamp.Position.Z / DepthScale);
            float range = lamp.OmniRange;
            // The veranda's lamps hang outside. Their practical light is
            // already combined in a single omni just inside the threshold.
            if (foot.Y >= bounds.End.Y - 5f)
            {
                Pool(foot, 1, range * .68f, range * .42f, .40f);
                continue;
            }
            Pool(foot, 1, range * 1.22f, range * .89f, .28f + .24f * strength);
            Pool(foot, 1, range * .64f, range * .50f, .92f);
        }
        // Pool both sides of the counter so the keeper and visitor share the light.
        _roomWorkplace = keeper + Vector2.Down * 12f;
        Pool(_roomWorkplace, 1, 62f, 41f, .69f, 10f);
        foreach (float at in RoomWindowFractions)
        {
            var (near, right, far, _) = RoomWindowProjection(bounds, at);
            Vector2 reach = far - near;
            var sill = (near + right) * .5f;
            Pool(sill + reach * .85f, 2, 26f, 48f, .90f, shear: reach.X / reach.Y);
        }
        Pool(new Vector2(bounds.GetCenter().X, bounds.End.Y + 4f), 2, 35f, 38f, .62f);

        ShadeRoomPosts(bounds, Pool);
        using var lightMap = Image.CreateFromData(width, height, false, Image.Format.Rgb8, map);
        floor.GenerateMipmaps();
        _floorLightShader ??= new Shader
        {
            Code = """
                shader_type spatial;
                render_mode specular_disabled;
                uniform sampler2D boards : source_color, filter_linear_mipmap, repeat_disable;
                uniform sampler2D pools : filter_linear, repeat_disable;
                uniform float day;
                uniform float daylight;
                uniform vec4 window_color : source_color = vec4(1.0, 0.84, 0.59, 1.0);
                uniform vec3 pane_centres;
                uniform vec4 pane_span;
                uniform vec3 supper = vec3(0.0);
                varying vec4 pane;
                varying vec2 seat_offset;

                void vertex() {
                    float along = (UV.y - pane_span.x) * pane_span.y;
                    vec3 across = vec3(UV.x - along * pane_span.z) - pane_centres;
                    pane = vec4(across * pane_span.w, along - 0.5);
                    seat_offset = (UV - supper.xy) * vec2(8.0, 6.0);
                }

                void fragment() {
                    vec3 tex = texture(boards, UV).rgb;
                    vec3 light = texture(pools, UV).rgb;
                    float table = max(0.0, 1.0 - dot(seat_offset, seat_offset));
                    light.g += supper.z * table * table;
                    float rim = min(min(UV.x, 1.0 - UV.x)*2.2, min(UV.y, 1.0 - UV.y));
                    float edge = smoothstep(0., 0.13, rim);
                    float shade = (0.67 + edge * 0.33) * (1.0 - 0.55 * light.r);
                    vec3 body = mix(vec3(0.61, 0.66, 0.82), vec3(0.86, 0.84, 0.78), day);
                    vec3 sun = mix(vec3(0.08, 0.40, 0.90), vec3(0.47, 0.36, 0.20), day);
                    vec3 heat = vec3(0.83, 0.63, 0.24) * (1.0 - day * 0.78);
                    // Keep the floor opaque. The warm light replaces a fraction
                    // of the lit boards, including their bounce, below the feet.
                    float board_weight = 1.0;
                    vec3 beam = vec3(0.0);
                    if (daylight > 0.0) {
                        vec4 gap = abs(pane);
                        float x = min(gap.x, min(gap.y, gap.z));
                        float pixel = max(0.0001, fwidth(pane.w) * 0.5);
                        if (max(x, gap.w) < 0.5) {
                            float edges = smoothstep(0.0, 0.2, 0.5 - x);
                            float ends = smoothstep(0.0, 0.2, 0.5 - gap.w);
                            float mullion = smoothstep(0.014, 0.078, x);
                            float rail = smoothstep(0.034 - pixel, 0.034 + pixel, gap.w);
                            float spill = daylight * edges * ends * mix(0.28, 1.0, mullion) * rail * 0.25;
                            spill *= 1.0 - light.r;
                            board_weight = 1.0 - spill;
                            beam = window_color.rgb * spill;
                            if (OUTPUT_IS_SRGB) {
                                // Compatibility linearises emission after fragment().
                                // Approximate energy weights in its input space.
                                board_weight = sqrt(board_weight);
                                beam = window_color.rgb * vec3(0.96, 0.85, 0.80) * sqrt(spill);
                            }
                        }
                    }
                    vec3 boards_lit = tex * (shade * board_weight);
                    ALBEDO = boards_lit * (body + heat * light.g + sun * light.b);
                    EMISSION = boards_lit * (light.g * heat * 0.40 + light.b * sun * 0.28) + beam;
                    ROUGHNESS = 0.95;
                }
                """,
        };
        var material = new ShaderMaterial { Shader = _floorLightShader };
        ProjectRoomWindows(material, bounds);
        material.SetShaderParameter("boards", ImageTexture.CreateFromImage(floor));
        material.SetShaderParameter("pools", ImageTexture.CreateFromImage(lightMap));
        _actorLightGrid = new(map, width, height, 3, bounds);
        return material;

        // A long beam and a soft round lamp use the same falloff. Clip the
        // scanlines to the footprint, including the slant of the window rays.
        void Pool(Vector2 at, int channel, float span, float depth, float gain, float bar = 0f, float shear = 0f)
        {
            float sx = width / bounds.Size.X, sy = height / bounds.Size.Y;
            Vector2 centre = (at - bounds.Position) * new Vector2(sx, sy);
            float rx = span * sx, ry = depth * sy, flat = bar * sx;
            for (int y = Math.Max(0, (int)(centre.Y - ry)); y < Math.Min(height, centre.Y + ry); ++y)
            {
                float row = y + .5f - centre.Y, dy = row / ry;
                float axis = centre.X + row * shear * sx / sy;
                for (int x = Math.Max(0, (int)(axis - rx)); x < Math.Min(width, axis + rx); ++x)
                {
                    float dx = Math.Max(0f, Math.Abs(x + .5f - axis) - flat) / (rx - flat);
                    float weight = Math.Max(0f, 1f - dx * dx - dy * dy);
                    int i = (y * width + x) * 3 + channel;
                    map[i] = Math.Max(map[i], (byte)(weight * weight * gain * 255f));
                }
            }
        }
    }
}
