using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private static Shader? _floorLightShader;
    private ShaderMaterial? _floorLight;

    // Keep the window and lamps in local floor space even under a camera orbit.
    // One small, static light map serves every hour, including on the low preset.
    private ShaderMaterial LitRoomFloor(Image floor, Rect2 bounds, IReadOnlyList<RoomProp> fixtures, Vector2 keeper)
    {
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
                Pool(at, 0, span * .57f + 1f, stool ? 3.9f : 7.5f, .49f);
                for (int side = -1; side <= 1; side += 2)
                for (int edge = -1; edge <= 1; edge += 2)
                    Pool(TableFoot(at, span, TableDepth(prop.Name), side, edge), 0, 2.4f, 1.95f, .98f);
                if (!stool) Pool(at, 1, span + 19f, 30f, .57f);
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
            Pool(foot, 1, range * 1.6f, range * 1.23f, .42f + .26f * strength);
            Pool(foot, 1, range * .76f, range * .66f, 1f);
        }
        // Pool both sides of the counter so the keeper and visitor share the light.
        _roomWorkplace = keeper + Vector2.Down * 12f;
        Pool(_roomWorkplace, 1, 76f, 50f, .88f, 12f);
        foreach (float at in RoomWindowFractions)
        {
            var (near, right, far, _) = RoomWindowProjection(bounds, at);
            Vector2 reach = far - near;
            var sill = (near + right) * .5f;
            Pool(sill + reach * .85f, 2, 25f, 54f, .8f, shear: reach.X / reach.Y);
        }
        Pool(new Vector2(bounds.GetCenter().X, bounds.End.Y + 4f), 2, 48f, 65f, .82f);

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
                void fragment() {
                    vec3 tex = texture(boards, UV).rgb;
                    vec3 light = texture(pools, UV).rgb;
                    float rim = min(min(UV.x, 1.0 - UV.x)*2.2, min(UV.y, 1.0 - UV.y));
                    float edge = smoothstep(0., 0.13, rim);
                    float shade = (0.72 + edge * 0.28) * (1.0 - 0.54 * light.r);
                    vec3 body = mix(vec3(0.70, 0.67, 0.72), vec3(0.86, 0.84, 0.78), day);
                    vec3 sun = mix(vec3(0.14, 0.40, 0.82), vec3(0.47, 0.36, 0.20), day);
                    vec3 heat = vec3(0.82, 0.55, 0.23) * (1.0 - day * 0.78);
                    ALBEDO = tex * shade * (body + heat * light.g + sun * light.b);
                    EMISSION = shade * tex * (light.g * heat * 0.40 + light.b * sun * 0.28);
                    ROUGHNESS = 0.95;
                }
                """,
        };
        var material = new ShaderMaterial { Shader = _floorLightShader };
        material.SetShaderParameter("boards", ImageTexture.CreateFromImage(floor));
        material.SetShaderParameter("pools", ImageTexture.CreateFromImage(lightMap));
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
