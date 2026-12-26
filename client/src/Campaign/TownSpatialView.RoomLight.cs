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
        const int width = 160, height = 72;
        var map = new byte[width * height * 3];
        foreach (var prop in fixtures)
        {
            if (prop.Feet.Y < bounds.Position.Y) continue;
            Pool(prop.Feet - Vector2.Down * 3f, 0, prop.SpriteSize.X * 0.67f + 3f, 10f);
        }
        foreach ((OmniLight3D lamp, _) in _roomLamps)
            Pool(new Vector2(lamp.Position.X, lamp.Position.Z / DepthScale), 1, 58f, 43f);
        Pool(keeper + Vector2.Down * 11f, 1, 64f, 42f);
        foreach (float at in RoomWindowFractions)
            Pool(bounds.Position + new Vector2(at * bounds.Size.X, 10f), 2, 32f, 58f);
        Pool(new Vector2(bounds.GetCenter().X, bounds.End.Y + 4f), 2, 48f, 65f);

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
                    float shade = (0.65 + edge * 0.35) * (1.0 - 0.54 * light.r);
                    vec3 body = mix(vec3(0.47, 0.57, 0.80), vec3(0.81, 0.81, 0.76), day);
                    vec3 sun = mix(vec3(0.08, 0.25, 0.50), vec3(0.33, 0.24, 0.13), day);
                    vec3 heat = vec3(0.60, 0.39, 0.15) * (1.0 - day * 0.75);
                    ALBEDO = tex * shade * (body + heat * light.g + sun * light.b);
                    EMISSION = shade * tex * (light.g * heat * 0.25 + light.b * sun * 0.17);
                    ROUGHNESS = 0.95;
                }
                """,
        };
        var material = new ShaderMaterial { Shader = _floorLightShader };
        material.SetShaderParameter("boards", ImageTexture.CreateFromImage(floor));
        material.SetShaderParameter("pools", ImageTexture.CreateFromImage(lightMap));
        return material;

        void Pool(Vector2 at, int channel, float span, float depth)
        {
            Vector2 centre = (at - bounds.Position) / bounds.Size * new Vector2(width, height);
            float rx = span * width / bounds.Size.X, ry = depth * height / bounds.Size.Y;
            for (int y = Math.Max(0, (int)(centre.Y - ry)); y < Math.Min(height, centre.Y + ry); ++y)
            for (int x = Math.Max(0, (int)(centre.X - rx)); x < Math.Min(width, centre.X + rx); ++x)
            {
                float dx = (x + 0.5f - centre.X) / rx, dy = (y + 0.5f - centre.Y) / ry;
                float weight = Math.Max(0f, 1f - dx * dx - dy * dy);
                int i = (y * width + x) * 3 + channel;
                map[i] = Math.Max(map[i], (byte)(weight * weight * 255f));
            }
        }
    }
}
