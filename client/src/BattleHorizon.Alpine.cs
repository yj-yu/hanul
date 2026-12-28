using Godot;
using Hanul.Client.Campaign;
using Hanul.Client.Ui;
using Hanul.Sim.Content;

namespace Hanul.Client;

internal sealed partial class BattleHorizon
{
    // One 32 KiB circular strip shared by the mountain views. Its first three channels
    // carry the ridge profiles. The fourth gives the broken edges of shadow and mist.
    private static Texture2D? _peaks;
    private const int RidgeSamples = 8192;

    private void SetAlpineLandscape(Terrain terrain)
    {
        bool alpine = terrain == Terrain.Mountain && !GameOptions.LowGraphics;
        _sky.SetShaderParameter("alpine", alpine);
        if (!alpine) return;

        bool pool = CampaignHandoff.Battle is { } battle && CampaignHandoff.Run is { } run
            && (uint)battle.Region < (uint)run.World.Regions.Count
            && run.World.RegionData(battle.Region).Id.Value == "core:region/huinmoe";
        _sky.SetShaderParameter("sky_pool", pool);
        _sky.SetShaderParameter("peaks", _peaks ??= MakeRidges());
        _sky.SetShaderParameter("moving_mist", !UiFx.Still);
    }

    private static ImageTexture MakeRidges()
    {
        // Wrapped mid-point displacement. No campaign RNG is consumed, even at first sight.
        var pixels = new byte[RidgeSamples * 4];
        var height = new float[RidgeSamples];
        uint state = 0x236F12;
        for (int layer = 0; layer < 4; layer++)
        {
            Array.Clear(height);
            float strength = 0.37f;
            for (int width = layer == 3 ? 64 : 512; width > 1; width /= 2)
            {
                for (int left = 0; left < RidgeSamples; left += width)
                {
                    state = unchecked(state * 1664525u + 1013904223u);
                    int right = (left + width) % RidgeSamples;
                    height[left + width / 2] = (height[left] + height[right]) * 0.5f
                        + strength * ((state >> 8) / 8388608f - 1f);
                }
                strength *= 0.67f;
            }
            for (int i = 0; i < RidgeSamples; i++)
                pixels[4 * i + layer] = (byte)Mathf.Clamp(Mathf.RoundToInt(255f * (0.5f + height[i])), 0, 255);
        }
        using var image = Image.CreateFromData(RidgeSamples, 1, false, Image.Format.Rgba8, pixels);
        return ImageTexture.CreateFromImage(image);
    }

    private const string AlpineCode = """
        uniform sampler2D peaks : filter_linear, repeat_enable;
        uniform bool alpine;
        uniform bool sky_pool;
        uniform bool moving_mist;

        // Geographical bearings and elevations are in radians. The blue light belongs to
        // the shard beneath Huinmoe's crater lake, visible between its two snowy rims.
        vec3 alpine_sky(float az, float el, float aa, vec3 base, float time) {
            float u = az / TAU;
            vec4 ridge = texture(peaks, vec2(u, 0.5));
            float dawn = smoothstep(0.35, 0.84, abs(sin(sun_bearing)));
            float day = 1.0 - step(0.001, moonlight);
            float clear_air = day * smoothstep(0.24, 0.85, sun_strength) + moonlight;
            float sun_dx = 2.0 * sin(0.5 * (az - sun_bearing));
            float sunny = exp(-abs(sun_dx) * 2.1);
            vec3 ice = mix(vec3(0.47, 0.72, 0.91), vec3(0.33, 0.55, 0.81), dawn);
            vec3 blush = mix(vec3(0.89, 0.89, 0.91), vec3(1.0, 0.64, 0.49), dawn);
            vec3 sky = mix(blush, ice, smoothstep(0.037, 0.158, el));
            float distance_sun = length(vec2(sun_dx, el - mix(0.33, 0.086, dawn)));
            sky = mix(sky, vec3(1.0, 0.80, 0.49), 0.68 * exp(-distance_sun * 11.0));
            sky += vec3(0.88, 0.66, 0.45) * (1.0 - smoothstep(0.017 - aa, 0.017 + aa, distance_sun));

            // A few long, torn filaments catch the sun above the crest.
            float wind = moving_mist ? time / 1800.0 : 0.0;
            vec4 trail = texture(peaks, vec2(u + wind + 0.26, 0.5));
            float cloud = el - 0.087 - 0.015 * trail.x - 0.009 * sin(TAU * 3.0 * (u + wind));
            float streak = 1.0 - smoothstep(0.0, 0.010, abs(cloud));
            streak += 0.63 * (1.0 - smoothstep(0.0, 0.003, abs(cloud - 0.010 + 0.005 * trail.z)));
            sky = mix(sky, vec3(1.0, 0.89, 0.75), streak * smoothstep(0.40, 0.75, trail.y) * 0.62);
            sky = mix(base, sky, day * 0.95);

            // Crossing the lake by day. One angular cell per bird, so the flock
            // costs a single silhouette and stays distant at every camera zoom.
            if (sky_pool && day > 0.0 && el > 0.055 && el < 0.112) {
                float flight = moving_mist ? time : 0.0;
                float dx = mod(az - 0.123 - TAU * flight / 600.0 + PI, TAU) - PI;
                if (abs(dx) < 0.070) {
                    float bird = round(dx * 50.0);
                    float height = 0.082 + 0.005 * sin(TAU * flight / 18.0) - 0.004 * abs(bird);
                    height += 0.002 * sin(bird * 2.5 + TAU * flight / 8.0);
                    float wing = abs(dx - bird * 0.02 - 0.002 * sin(2.0 * bird)) / 0.0048;
                    float beat = sin(2.7 * bird + TAU * flight / 1.25);
                    float stroke = 0.0026 * (0.50 + beat) * wing - 0.0010 * wing * wing;
                    float feather = 1.0 - smoothstep(0.00022, 0.00039 + aa, abs(el - height - stroke));
                    sky = mix(sky, vec3(0.14, 0.20, 0.32), feather * (1.0 - smoothstep(0.60, 1.0, wing)));
                }
            }

            float lake = az - 0.442;
            float x = 2.0 * sin(0.5 * lake);
            float crest = 0.025 + ridge.x * 0.080;
            float snowline = 0.014 + ridge.y * 0.070;
            if (sky_pool) {
                float rim = max(0.100 - 0.68 * abs(x + 0.038), 0.090 - 0.58 * abs(x - 0.028));
                snowline = max(snowline, rim + (ridge.a - 0.5) * 0.018);
                float glow = exp(-abs(x) * 35.0 - abs(el - 0.075) * 27.0);
                float beacon = exp(-abs(x) * 270.0 - abs(el - 0.075) * 42.0);
                sky = mix(sky, vec3(0.10, 0.87, 1.0), glow);
                sky += vec3(0.28, 0.94, 1.0) * beacon;
            }

            vec3 distant = mix(vec3(0.10,0.21,0.36), vec3(0.43,0.57,0.74), day);
            distant = mix(distant, blush, day * (0.22 + 0.32 * sunny));
            float cap = smoothstep(0.052, 0.074, el) * (1.0 - smoothstep(0.0, 0.015, crest - el));
            distant = mix(distant, vec3(1.0, 0.88, 0.82), cap * (0.30 + 0.39 * day));
            sky = mix(sky, distant, 1.0 - smoothstep(crest - aa, crest + aa, el));

            // Ridges cast long diagonal faces. Re-sample the slope below the summit to
            // break up the snow rather than drawing a uniform white outline.
            float drop = max(0.0, snowline - el);
            vec4 ravine = texture(peaks, vec2(2.0 * u - el * 0.48, 0.5));
            vec4 scree = texture(peaks, vec2(3.0 * u + el * 0.31, 0.5));
            float flank = u + drop * (0.03 + 0.083 * sin(az * 18.0 + 0.8)
                + 0.055 * (ravine.z - 0.5) + 0.048 * (scree.x - 0.5));
            vec4 rock = texture(peaks, vec2(flank, 0.5));
            float slope = texture(peaks, vec2(flank + 0.0013, 0.5)).y - rock.y;
            float shoulder = sky_pool ? (1.0 - smoothstep(0.04, 0.16, abs(x))) * sign(sin(lake)) : 0.0;
            float side = clamp(6.0 * sin(az - sun_bearing), -1.0, 1.0);
            float rockiness = 0.061 * (rock.a - 0.5) + 0.050 * (ravine.a + scree.a - 1.0);
            float light = smoothstep(-0.050, 0.059, (slope + rockiness - 0.026 * shoulder) * side);
            float snow = smoothstep(0.040, 0.060, el + rockiness * 0.24 - drop * 0.32);
            vec3 face = mix(vec3(0.18, 0.34, 0.52), vec3(0.44, 0.53, 0.67), light);
            vec3 snow_color = mix(vec3(0.64,0.79,0.91), mix(vec3(1.0), vec3(1.0,0.82,0.64), dawn), light);
            face = mix(face, snow_color, snow);
            float fog = 1.0 - smoothstep(0.016, 0.052, el - 0.017 * (trail.z - 0.5));
            face = mix(face, vec3(0.68, 0.78, 0.87), 0.77 * fog);
            face *= mix(vec3(0.29, 0.44, 0.64), vec3(1.0), day);
            sky = mix(sky, face, 1.0 - smoothstep(snowline - aa, snowline + aa, el));

            float hill = 0.002 + ridge.z * 0.043 + 0.003 * ridge.a;
            vec3 pine = mix(vec3(0.06, 0.14, 0.23), vec3(0.13, 0.29, 0.41), day);
            pine = mix(mist_tint.rgb, pine, smoothstep(0.002, 0.030, el));
            sky = mix(sky, pine, 1.0 - smoothstep(hill - aa, hill + aa, el));
            return mix(base, sky, (0.36 + 0.64 * clear_air) * smoothstep(0.0, 0.011, el));
        }
        """;
}
