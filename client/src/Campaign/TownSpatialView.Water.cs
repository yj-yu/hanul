using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string WaterShaderHeader = "shader_type spatial;\n";
    private const string WaterShader = """
        #ifdef HARBOUR_HORIZON
        render_mode cull_disabled, blend_mix, depth_draw_never;
        #else
        render_mode cull_disabled;
        #endif
        uniform vec4 deep_color : source_color;
        uniform bool has_shore;
        uniform bool has_bed;
        uniform bool quiet_pool;
        uniform bool low_detail;
        uniform bool side_channel;
        uniform bool freshwater_channel;
        uniform bool coastal_optics;
        uniform vec3 coastal_sun = vec3(0.0, 1.0, 0.0);
        uniform float coastal_day;
        uniform vec3 coastal_moon = vec3(0.0, -1.0, 0.0);
        uniform float coastal_moonlight;
        uniform float market_moon = 0.0;
        uniform float water_motion = 1.0;
        uniform sampler2D bed_albedo : source_color, filter_linear_mipmap, repeat_enable;
        uniform float flow_speed;
        uniform vec2 flow_direction = vec2(0.0, 1.0);
        uniform bool has_local_lamp = false;
        uniform vec3 local_lamp;
        uniform vec4 bank_lamps[6];
        uniform int bank_count = 0;
        uniform int bank_papers = 0;
        uniform vec4 bank_glow : source_color = vec4(0.0);
        uniform vec4 bank_road_glow : source_color = vec4(0.0);
        varying vec3 water_position;
        varying float shore_distance;
        #ifdef HARBOUR_HORIZON
        varying float distant_edge;
        #endif
        """ + "\n" + PaintedPixelSampling + """

        float hash2(vec2 p) {
            return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
        }

        float noise2(vec2 p) {
            vec2 i = floor(p), f = fract(p);
            f = f * f * (3.0 - 2.0 * f);
            return mix(mix(hash2(i), hash2(i + vec2(1, 0)), f.x),
                mix(hash2(i + vec2(0, 1)), hash2(i + vec2(1, 1)), f.x), f.y);
        }

        void vertex() {
            water_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
            shore_distance = COLOR.r;
            #ifdef HARBOUR_HORIZON
            distant_edge = COLOR.g;
            #endif
        }

        void fragment() {
            #ifdef HARBOUR_HORIZON
            ALPHA = 1.0 - smoothstep(0.02, 0.98, distant_edge);
            #endif
            vec2 p = water_position.xz;
            float clock = TIME * water_motion;
            float t = clock * (quiet_pool ? 0.30 : 0.54);
            vec2 moving = p - flow_direction * (clock * flow_speed);
            float basin = noise2(p * 0.043);
            float warp = noise2(moving * 0.061 + vec2(t * 0.26, -t * 0.18));
            float long_wave = sin(moving.y * 0.23 + moving.x * 0.061 - t * 2.4 + warp * 5.9);
            float cross_wave = sin(moving.y * 0.32 - moving.x * 0.104 + t * 1.45 + basin * 6.9);
            float crest = long_wave * 0.67 + cross_wave * 0.33;
            bool salt_water = coastal_optics && !side_channel && !freshwater_channel && !quiet_pool;
            // Ocean ripples use the two existing noise fields to break up the crests.
            float breaks = salt_water ? warp * (0.81 - basin * 0.23) + basin * 0.36
                : low_detail ? warp : noise2(moving * vec2(0.097, 0.15));
            float broken = smoothstep(0.29, 0.74, breaks);
            float reach = length(fwidth(p));
            float ripple_detail = (1.0 - smoothstep(1.7, 5.0, reach)) * (quiet_pool ? 0.59 : 1.0);
            if (side_channel) {
                ripple_detail *= 0.72;
            }
            float softness = clamp(fwidth(crest), 0.023, 0.32);
            float lines = smoothstep(0.64 - softness, 0.92 + softness, crest) * mix(0.25, 1.0, broken) * ripple_detail;
            float pool = basin * 0.71 + warp * 0.29;
            float shallow = smoothstep(0.08, 0.90, pool + crest * 0.042 * ripple_detail);
            vec3 base = mix(deep_color.rgb * 0.80, deep_color.rgb * 1.02 + vec3(0.014, 0.027, 0.022), shallow);

            float face = 1.0 - max(dot(normalize(NORMAL), VIEW), 0.0);
            float sheen = face * face;
            float cloud = smoothstep(0.17, 0.85, basin + 0.10 * sin(moving.y * 0.092 + warp * 3.4));
            vec3 reflection = mix(vec3(0.23, 0.36, 0.38), vec3(0.45, 0.57, 0.61), cloud);
            float upper_ripple = 0.0;
            if (!low_detail) {
                float chatter = sin(dot(moving, vec2(-0.27, 0.68)) - t * 3.7 + warp * 4.5);
                float glint_width = clamp(fwidth(chatter), 0.04, 0.48);
                upper_ripple = smoothstep(0.60 - glint_width, 0.92 + glint_width, chatter)
                    * smoothstep(0.34, 0.86, broken + crest * 0.17) * ripple_detail;
            }
            float glimmer = sheen * (0.18 + cloud * 0.10) + lines * 0.27;
            ALBEDO = mix(base, reflection, glimmer * (quiet_pool ? 0.43 : 1.0));
            ALBEDO += vec3(0.066, 0.087, 0.077) * lines * (0.52 + sheen * 0.48);
            ALBEDO += vec3(0.037, 0.054, 0.050) * upper_ripple * (0.42 + sheen * 0.58);
            if (freshwater_channel || side_channel) {
                // Reading the shoals against a deeper channel keeps the bright water from flattening the banks.
                float shoal = side_channel ? (basin - 0.5) * 0.15 : 0.0;
                float channel_depth = smoothstep(0.18, 0.95, shore_distance + shoal);
                ALBEDO *= mix(vec3(1.04, 1.06, 0.98), vec3(0.68, 0.83, 0.84), channel_depth);
                if (side_channel) {
                    // Slow shadow bands within the current and bright sky in the gaps.
                    // Stretch the pattern downstream and muffle the fine streaks in the distance.
                    vec2 across = vec2(-flow_direction.y, flow_direction.x);
                    vec2 current = vec2(dot(moving, flow_direction), dot(p, across));
                    float channel = sin(current.y * 0.038 + sin(current.x * 0.018) * 1.59);
                    float bend = smoothstep(-0.48, 0.77, channel + (basin - 0.5) * 1.27);
                    vec3 moving_shadow = ALBEDO * vec3(0.48, 0.70, 0.66);
                    ALBEDO = mix(ALBEDO, moving_shadow, channel_depth * bend * (0.48 + sheen * 0.38));
                    float broken_light = (0.34 + lines * 0.45 + upper_ripple * 0.21) * (1.0 - bend);
                    ALBEDO = mix(ALBEDO, reflection, channel_depth * broken_light * (0.26 + sheen * 0.24));
                }
            }
            if (has_shore) {
                float shelf = 1.0 - smoothstep(0.05, 0.76, shore_distance);
                float edge = 1.0 - smoothstep(0.02, 0.24, shore_distance);
                float lapping = smoothstep(0.52, 0.91, crest + warp * 0.35);
                float runup = 0.5 + 0.5 * sin(shore_distance * 22.0 - t * 2.8 + warp * 3.0);
                float foam = edge * smoothstep(0.67, 0.96, runup) * (0.45 + lapping * 0.55) * ripple_detail;
                vec3 bank_tint = quiet_pool ? vec3(0.23, 0.26, 0.18) : vec3(0.19, 0.30, 0.23);
                if (salt_water) {
                    // Deeper pockets around the shoals take on the cool pigment of the outer bay.
                    float depth = smoothstep(0.14, 0.91, shore_distance + (basin - 0.5) * 0.27);
                    float darker = smoothstep(0.24, 0.77, pool + crest * 0.062);
                    ALBEDO *= mix(vec3(1.0), vec3(0.64, 0.82, 0.93), depth * (0.36 + darker * 0.64));
                }
                ALBEDO = mix(ALBEDO, bank_tint, shelf * 0.46);
                if (has_bed) {
                    vec2 bed_dx = dFdx(p * 0.021);
                    vec2 bed_dy = dFdy(p * 0.021);
                    float distance = shore_distance + (basin - 0.5) * 0.30;
                    if (distance < 0.94) {
                        vec2 refract_at = p + vec2(crest, long_wave - cross_wave) * (0.68 + warp * 0.61);
                        vec3 bed = textureGrad(bed_albedo, refract_at * 0.021, bed_dx, bed_dy).rgb;
                        float shallows = 1.0 - smoothstep(0.10, 0.94, distance);
                        vec3 sediment = mix(vec3(0.16, 0.30, 0.22), bed * vec3(0.77, 0.97, 0.86), 0.76);
                        if (quiet_pool) {
                            sediment = mix(vec3(0.20, 0.24, 0.14), bed * vec3(0.82, 0.82, 0.60), 0.60);
                            shallows *= 0.89 + 0.11 * basin;
                        }
                        if (!low_detail && coastal_optics && coastal_day > 0.02) {
                            // Wave crossings focus light onto the bed only where the camera can still resolve it.
                            vec2 rays = refract_at * vec2(0.26, 0.22) + vec2(t * 0.46, -t * 0.35);
                            float lattice = abs(sin(rays.x + warp * 2.6) + sin(rays.y + cross_wave * 0.75));
                            float blur = clamp(fwidth(lattice), 0.012, 0.26);
                            float focus = (1.0 - smoothstep(0.045, 0.21 + blur, lattice))
                                * (1.0 - smoothstep(1.12, 3.5, reach)) * coastal_day;
                            sediment += vec3(0.18, 0.27, 0.18) * focus * (0.48 + basin * 0.52);
                        }
                        ALBEDO = mix(ALBEDO, sediment, shallows * (0.94 - sheen * 0.34) * (1.0 - lines * 0.24));
                    }
                    ALBEDO += vec3(0.052, 0.073, 0.062) * (lines * 0.42 + upper_ripple * 0.40);
                }
                ALBEDO = mix(ALBEDO, vec3(0.52, 0.64, 0.56), foam * (quiet_pool ? 0.26 : freshwater_channel ? 0.37 : 0.64));
            }
            if (has_shore && !quiet_pool) {
                // These broken colour shapes move across the water like painted strokes.
                // Sample in the water's world coordinates so the pattern stays attached during camera orbit.
                vec2 tile = moving * vec2(0.49, 0.58);
                vec2 brush = painted_texels(tile, dFdx(tile), dFdy(tile));
                vec2 along = normalize(flow_direction + vec2(0.0001));
                vec2 across = vec2(-along.y, along.x);
                float sideways = dot(brush, across);
                float downstream = dot(brush, along);
                float stroke = sin(downstream * 0.62 + sin(sideways * 0.35 + warp * 3.2) * 0.75
                    + warp * 2.84 - t * 1.55);
                float seam = clamp(fwidth(stroke) * 0.49, 0.028, 0.28);
                float taper = smoothstep(0.36, 0.83, broken + basin * 0.29);
                float slender = smoothstep(0.63 - seam, 0.84 + seam, stroke);
                float broad = smoothstep(-0.23 - seam, 0.51 + seam, stroke);
                float proximity = (1.0 - smoothstep(1.0, 4.2, reach)) * taper;
                float bank = 1.0 - smoothstep(0.10, 0.85, shore_distance);
                vec3 glaze = mix(vec3(0.23, 0.46, 0.49), vec3(0.29, 0.52, 0.44), bank);
                float brush_strength = salt_water ? mix(0.57, 0.91, bank) : 1.0;
                ALBEDO = mix(ALBEDO, glaze, proximity * broad * (0.12 + 0.17 * sheen) * brush_strength);
                ALBEDO += vec3(0.13, 0.17, 0.139) * slender * proximity * (0.38 + 0.26 * sheen) * brush_strength;
            }
            // Place the shine on the wave surface so the sun and lamps follow the scene light as the camera turns.
            vec3 wave_normal = vec3(cross_wave * 0.071, 0.0, long_wave * 0.097) * ripple_detail;
            if (side_channel) {
                wave_normal *= 0.40;
            }
            NORMAL = normalize(NORMAL + mat3(VIEW_MATRIX) * wave_normal);
            EMISSION = ALBEDO * 0.033;
            if (coastal_optics) {
                float lunar = coastal_moonlight * (1.0 - smoothstep(0.02, 0.27, coastal_day));
                if (coastal_day > 0.02 || lunar > 0.02) {
                    vec3 reflected = reflect(-(mat3(INV_VIEW_MATRIX) * VIEW), normalize(vec3(wave_normal.x, 1.0, wave_normal.z)));
                    if (coastal_day > 0.02) {
                        float sunward = max(dot(reflected, coastal_sun), 0.0);
                        float path = pow(sunward, 13.0) * (0.15 + upper_ripple * 0.62 + lines * 0.23);
                        float glint = low_detail ? 0.0 : pow(sunward, 43.0) * upper_ripple;
                        EMISSION += vec3(0.28, 0.22, 0.13) * (path * 0.62 + glint) * coastal_day;
                    }
                    if (lunar > 0.02) {
                        float moonward = max(dot(reflected, coastal_moon), 0.0);
                        // Wind spreads the reflected disc along the water; ripples break it into silver marks.
                        vec2 lateral = vec2(coastal_moon.z, -coastal_moon.x);
                        float width = abs(dot(reflected.xz, lateral));
                        float ribbon = (1.0 - smoothstep(0.06, 0.38, width)) * smoothstep(0.24, 0.89, moonward);
                        float spill = ribbon * (0.10 + lines * 0.58 + upper_ripple * 0.52);
                        float flecks = low_detail ? 0.0 : (1.0 - smoothstep(0.025, 0.14, width))
                            * smoothstep(0.64, 0.97, moonward) * upper_ripple;
                        EMISSION += vec3(0.36, 0.57, 0.73) * (spill * 0.76 + flecks * 1.08) * lunar;
                    }
                }
            }
            if (market_moon > 0.0 && !low_detail && has_shore && !quiet_pool) {
                // Reuse the current's filtered crests. Near masonry the broken crests catch warm light.
                float edge = 1.0 - smoothstep(0.04, 0.68, shore_distance);
                vec3 light = mix(vec3(0.10, 0.51, 0.74), vec3(0.94, 0.49, 0.14), edge * broken);
                EMISSION += light * (0.42 * upper_ripple + 0.17 * lines) * market_moon;
            }
            // View-dependent reflection on the existing opaque water only.
            // Fade the whole response once the bank is too small to resolve.
            if (bank_glow.a > 0.0 && reach < 4.8) {
                vec3 ray = mat3(INV_VIEW_MATRIX) * reflect(-VIEW, NORMAL);
                // Small ripples spread an upright reflection along the viewing
                // direction. Keep its width narrow across the current.
                vec2 across_ray = vec2(ray.z, -ray.x);
                across_ray *= inversesqrt(max(0.10, dot(across_ray, across_ray)));
                vec2 papers = vec2(0.0);
                vec2 posts = vec2(0.0);
                for (int i = 0; i < 6; i++) {
                    if (i >= bank_count) break;
                    vec4 lamp = bank_lamps[i];
                    vec3 delta = lamp.xyz - water_position;
                    float d2 = dot(delta, delta);
                    float falloff = 1.0 - d2 * lamp.w;
                    if (falloff <= 0.0) continue;
                    // Distance from the paper to the reflected eye ray.
                    // Reuse the river's normal and filtered crests, including in still mode.
                    float along = max(dot(ray, delta), 0.0);
                    float miss2 = max(0.0, d2 - along * along);
                    float lateral = dot(across_ray, delta.xz);
                    float streak = max(0.0, 1.0 - miss2 * 0.0036 - lateral * lateral * 0.014);
                    // Both the pool and the glint reach zero with zero slope.
                    float gleam = falloff * streak * streak * smoothstep(0.0, 0.24, falloff);
                    vec2 response = vec2(falloff * falloff, gleam);
                    if (i < bank_papers) papers = max(papers, response);
                    else posts = max(posts, response);
                }
                float visible = 1.0 - smoothstep(2.25, 4.8, reach);
                float flicker = smoothstep(0.1 - softness, 0.55 + softness, cross_wave) * ripple_detail;
                vec2 gain = vec2(0.46 + 0.15 * broken + 0.46 * lines,
                    0.57 + 0.87 * flicker + 0.96 * lines + 0.48 * upper_ripple);
                vec3 bank_light = max(bank_glow.rgb * dot(papers, gain), bank_road_glow.rgb * dot(posts, gain));
                EMISSION += bank_light * (bank_glow.a * visible);
            }
            if (has_local_lamp) {
                vec3 light_dir = mat3(VIEW_MATRIX) * normalize(local_lamp - water_position);
                float reflected = max(dot(reflect(-VIEW, NORMAL), light_dir), 0.0);
                float light_pool = pow(reflected, 15.0) * (0.12 + lines * 0.42 + upper_ripple * 0.16);
                EMISSION += vec3(0.69, 0.30, 0.076) * light_pool;
            }
            ROUGHNESS = quiet_pool ? mix(0.58, 0.79, shallow) : mix(0.37, 0.64, shallow);
            SPECULAR = has_local_lamp ? 0.0 : side_channel ? 0.15 : 0.24;
        }
        """;

    private static readonly Lazy<Shader> SharedWater = new(() => new Shader { Code = WaterShaderHeader + WaterShader });
    private Shader? _harbourWaterShader;
    private readonly List<ShaderMaterial> _fieldCoastalOptics = new();
    private readonly List<ShaderMaterial> _animatedWater = new();
    private float _fieldCoastalDay;
    private Vector3? _fieldCoastalSun;
    private Vector3 _coastalMoonDirection = Vector3.Down;
    private float _coastalMoonPhase;
    private float CoastalMoonlight => _coastalMoonPhase * Mathf.SmoothStep(0.003f, 0.065f, _coastalMoonDirection.Y)
        * (1f - 0.72f * _seaMist);
    private float _fieldCoastalMoonlight;
    private bool _waterStill;
    private bool _waterLowDetail;

    private void ClearWaterMaterials()
    {
        _fieldCoastalOptics.Clear();
        _fieldCoastalSun = null;
        _animatedWater.Clear();
        _bankWater = null;
    }

    private void TrackWaterMotion(ShaderMaterial material)
    {
        _animatedWater.Add(material);
        material.SetShaderParameter("market_moon", MarketMoon);
        bool lowDetail = GameOptions.LowGraphics;
        material.SetShaderParameter("low_detail", lowDetail);
        material.SetShaderParameter("water_motion", UiFx.Still || lowDetail ? 0f : 1f);
    }

    private void UpdateWaterMotion()
    {
        bool lowDetail = GameOptions.LowGraphics;
        bool still = UiFx.Still || lowDetail;
        if (still != _waterStill || lowDetail != _waterLowDetail)
        {
            _waterStill = still;
            _waterLowDetail = lowDetail;
            _coastalMistMaterial?.SetShaderParameter("drift", still ? 0f : 1f);
            foreach (ShaderMaterial water in _animatedWater)
            {
                water.SetShaderParameter("low_detail", lowDetail);
                water.SetShaderParameter("water_motion", still ? 0f : 1f);
            }
        }
    }

    private void SetCoastalMoon(Vector3 direction, float litPhase)
    {
        _coastalMoonDirection = direction;
        _coastalMoonPhase = litPhase;
        _fieldCoastalMoonlight = CoastalMoonlight;
        foreach (ShaderMaterial water in _fieldCoastalOptics)
        {
            water.SetShaderParameter("coastal_moon", direction);
            water.SetShaderParameter("coastal_moonlight", _fieldCoastalMoonlight);
        }
    }

    private void UpdateCoastalWaterLight(float day, Vector3? towardSun)
    {
        float coastalDay = day * (1f - 0.58f * _seaMist);
        float moonlight = CoastalMoonlight;
        bool dayChanged = _fieldCoastalDay != coastalDay;
        bool moonlightChanged = _fieldCoastalMoonlight != moonlight;
        Vector3 direction = towardSun.GetValueOrDefault();
        bool sunChanged = towardSun.HasValue && _fieldCoastalSun != direction;
        if (!dayChanged && !sunChanged && !moonlightChanged)
        {
            return;
        }
        _fieldCoastalDay = coastalDay;
        _fieldCoastalMoonlight = moonlight;
        if (sunChanged)
        {
            _fieldCoastalSun = direction;
        }
        foreach (ShaderMaterial water in _fieldCoastalOptics)
        {
            if (sunChanged)
            {
                water.SetShaderParameter("coastal_sun", direction);
            }
            if (dayChanged)
            {
                water.SetShaderParameter("coastal_day", coastalDay);
            }
            if (moonlightChanged)
            {
                water.SetShaderParameter("coastal_moonlight", moonlight);
            }
        }
    }

    private void TrackCoastalLight(ShaderMaterial material)
    {
        _fieldCoastalOptics.Add(material);
        // The live sun can differ from the last light passed to the existing water.
        _fieldCoastalSun = null;
        material.SetShaderParameter("coastal_day", _fieldCoastalDay);
        material.SetShaderParameter("coastal_sun", _sun.Basis.Z.Normalized());
        material.SetShaderParameter("coastal_moon", _coastalMoonDirection);
        material.SetShaderParameter("coastal_moonlight", CoastalMoonlight);
    }

    private ShaderMaterial WaterMaterial(Color deep, bool hasShore = false, float flow = 0f, Vector2? direction = null,
        TerrainMaterial? bed = null, bool quietPool = false, bool sideChannel = false, bool coastalOptics = false,
        bool freshwaterChannel = false, bool harbourHorizon = false, bool reflectLamps = false)
    {
        Shader shader = harbourHorizon
            ? _harbourWaterShader ??= new Shader
            {
                Code = WaterShaderHeader + "#define HARBOUR_HORIZON\n" + WaterShader,
            }
            : SharedWater.Value;
        var material = new ShaderMaterial { Shader = shader };
        if (harbourHorizon)
        {
            material.RenderPriority = HorizonRenderPriority + 1;
        }
        if (reflectLamps) _bankWater = new BankReflections(material);
        TrackWaterMotion(material);
        material.SetShaderParameter("deep_color", quietPool ? deep : new Color("#286a70").Lerp(deep, 0.46f));
        material.SetShaderParameter("has_shore", hasShore);
        if (sideChannel)
        {
            material.SetShaderParameter("side_channel", true);
        }
        if (quietPool)
        {
            material.SetShaderParameter("quiet_pool", true);
        }
        if (freshwaterChannel)
        {
            material.SetShaderParameter("freshwater_channel", true);
        }
        if (bed is { } tile && MaterialTile(tile) is { } substrate)
        {
            material.SetShaderParameter("bed_albedo", substrate);
            material.SetShaderParameter("has_bed", true);
        }
        material.SetShaderParameter("flow_speed", flow);
        material.SetShaderParameter("flow_direction", direction ?? Vector2.Down);
        if (coastalOptics)
        {
            material.SetShaderParameter("coastal_optics", true);
            TrackCoastalLight(material);
        }
        return material;
    }
}
