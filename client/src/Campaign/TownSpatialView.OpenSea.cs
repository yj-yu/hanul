using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // Only the full water plane uses this program. The hull, its shadow and
    // the wake keep their original height above the undisturbed surface.
    private const string OpenSeaShader = """
        shader_type spatial;
        render_mode cull_disabled, specular_disabled;
        uniform sampler2D sea_pattern : filter_linear, repeat_enable;
        uniform vec4 deep_water : source_color;
        uniform vec4 clear_water : source_color;
        uniform vec3 coastal_sun;
        uniform float coastal_day;
        uniform vec3 coastal_moon;
        uniform float coastal_moonlight;
        uniform float water_motion;
        uniform bool low_detail;
        varying vec2 sea_position;
        """ + "\n" + PaintedPixelSampling + """

        void vertex() {
            sea_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
        }

        void fragment() {
            // Keep the brush grid in world space. Release the pixel edges
            // where the tilted camera sees several cells through one pixel.
            vec2 grid = sea_position * vec2(0.82, 0.62);
            vec2 p = painted_texels(grid, dFdx(grid), dFdy(grid)) / vec2(0.82, 0.62);
            float reach = length(fwidth(sea_position));
            float detail = 1.0 - smoothstep(1.35, 3.8, reach);
            float t = TIME * water_motion;

            // The seabed stays put while two trains of waves cross above it.
            // The four unrelated channels break the contours at different scales.
            vec2 wind = vec2(p.x - p.y * 0.17, p.y + p.x * 0.17);
            vec4 bed = texture(sea_pattern, wind * vec2(0.009, 0.014) / 128.0);
            vec4 ridges = texture(sea_pattern, (wind * vec2(0.051, 0.089)
                + bed.gb * 1.7 - vec2(0.024, 0.13) * t) / 128.0);
            float shelf = smoothstep(0.24, 0.90, bed.r * 0.76 + bed.a * 0.24);
            vec3 water = mix(deep_water.rgb, clear_water.rgb, shelf);

            float swell = sin(wind.y * 0.285 + bed.g * 10.0 + ridges.r * 2.25 - t * 0.86);
            float chop = sin(dot(wind, vec2(-0.14, 0.67)) + bed.b * 12.0 + ridges.g * 3.1 - t * 1.19);
            float face = swell * 0.72 + chop * 0.28;
            float light = smoothstep(-0.07, 0.15, face) + smoothstep(0.52, 0.68, face);
            water *= 1.0 + (0.10 * light - 0.09) * detail;

            // Short, tapered strokes with a darker underside. Keep the inner
            // line even in Light mode and attenuate it before it can shimmer.
            float taper = smoothstep(0.33, 0.81, ridges.b + chop * 0.13);
            float crest = smoothstep(0.88, 0.99, swell) * taper;
            float ripple = smoothstep(0.79, 0.98, chop) * smoothstep(0.42, 0.83, ridges.a + swell * 0.13);
            float cut = smoothstep(0.64, 0.88, -swell) * smoothstep(0.25, 0.79, ridges.g);
            water *= 1.0 - cut * detail * 0.14;
            water += vec3(0.14, 0.21, 0.18) * (crest + ripple * 0.46) * detail;

            // Reflect directional light only on broken tips. Keep the warm
            // sun and the cool moon tied to their actual positions in the sky.
            vec3 slope = normalize(vec3(chop * 0.062 * detail, 1.0, swell * 0.11 * detail));
            vec3 reflected = reflect(-(mat3(INV_VIEW_MATRIX) * VIEW), slope);
            float sun = coastal_day * smoothstep(0.46, 0.99, dot(reflected, coastal_sun));
            float moon = coastal_moonlight * (1.0 - smoothstep(0.02, 0.30, coastal_day))
                * smoothstep(0.28, 0.94, dot(reflected, coastal_moon));
            float tips = smoothstep(0.49, 0.86, ridges.r + chop * 0.21) * (crest * 0.58 + ripple * 0.42);
            if (!low_detail) {
                float flash = sin(dot(wind, vec2(0.34, 0.87)) + ridges.b * 6.2 - t * 1.69);
                tips += ripple * smoothstep(0.73, 0.98, flash) * 0.55;
            }
            ALBEDO = water;
            NORMAL = mat3(VIEW_MATRIX) * slope;
            EMISSION = water * 0.032 + (vec3(0.59, 0.42, 0.21) * sun
                + vec3(0.28, 0.52, 0.78) * moon) * tips * detail;
            ROUGHNESS = 0.72;
        }
        """;

    private static readonly Lazy<Shader> SharedOpenSea = new(() => new Shader { Code = OpenSeaShader });
    private static readonly Lazy<Texture2D> SeaPattern = new(() =>
    {
        // Two filtered samples replace the per-fragment noise hashes.
        // The smallest repeat spans more than the entire field.
        const int size = 128;
        byte[] values = new byte[size * size * 4];
        new Random(1729).NextBytes(values);
        using Image image = Image.CreateFromData(size, size, false, Image.Format.Rgba8, values);
        return ImageTexture.CreateFromImage(image);
    });

    private ShaderMaterial OpenSeaMaterial()
    {
        var material = new ShaderMaterial { Shader = SharedOpenSea.Value };
        material.SetShaderParameter("sea_pattern", SeaPattern.Value);
        material.SetShaderParameter("deep_water", new Color("#164870"));
        material.SetShaderParameter("clear_water", new Color("#288c8b"));
        TrackWaterMotion(material);
        TrackCoastalLight(material);
        return material;
    }
}
