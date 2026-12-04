using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string SkyShader = """
        shader_type sky;
        uniform sampler2D clouds : source_color, repeat_enable, filter_linear;
        uniform float darkness;
        uniform float warmth;
        uniform float rain_cover;
        uniform vec3 sunlight;
        uniform vec3 moon_direction = vec3(0.0, -1.0, 0.0);
        uniform vec2 moon_terminator = vec2(0.0, -1.0);
        uniform vec3 mist_tint : source_color;

        vec3 star_hash(vec2 cell) {
            vec3 seed = fract(vec3(cell.xyx) * vec3(0.1031, 0.1030, 0.0973));
            seed += dot(seed, seed.yxz + 33.33);
            return fract((seed.xxy + seed.yzz) * seed.zyx);
        }

        void sky() {
            vec3 overcast = texture(clouds, SKY_COORDS).rgb;
            float zenith = clamp(EYEDIR.y * 1.45, 0.0, 1.0);
            vec3 mist = mix(mist_tint, vec3(0.37, 0.52, 0.64), zenith);
            float horizon_haze = 1.0 - smoothstep(0.014, 0.30, abs(EYEDIR.y));
            vec3 day = mix(mist, overcast, 0.43);
            // Let cloud colour dominate overhead and meet the landscape's air colour at the skyline.
            day = mix(day, mist_tint, horizon_haze * 0.63);
            float cloud_grey = dot(overcast, vec3(0.22, 0.69, 0.09));
            day = mix(day, vec3(0.30, 0.34, 0.38) * (0.78 + cloud_grey * 0.38), rain_cover * 0.76);
            vec3 horizon = normalize(vec3(EYEDIR.x, 0.003, EYEDIR.z));
            float glow = warmth * exp(-abs(EYEDIR.y) * 4.2)
                * pow(max(dot(horizon, sunlight), 0.0), 2.0);
            vec3 night = mix(vec3(0.066, 0.107, 0.184), vec3(0.018, 0.028, 0.074), zenith);
            night += overcast * vec3(0.042, 0.061, 0.094);
            night = mix(night, mist_tint * vec3(0.29, 0.37, 0.48), horizon_haze * 0.41);
            COLOR = mix(day, night, darkness) + glow * vec3(0.29, 0.105, 0.015);
            if (!AT_CUBEMAP_PASS && darkness > 0.21 && moon_direction.y > 0.0) {
                float cloud_veil = 1.0 - rain_cover * 0.93;
                float moon_visibility = smoothstep(0.21, 0.78, darkness) * cloud_veil;
                float aligned = dot(EYEDIR, moon_direction);
                if (aligned > 0.996) {
                    vec3 east = normalize(cross(vec3(0.0, 1.0, 0.0), moon_direction));
                    vec3 north = cross(moon_direction, east);
                    vec2 disc = vec2(dot(EYEDIR, east), dot(EYEDIR, north)) / 0.0105;
                    float radius = length(disc);
                    float edge = 1.0 - smoothstep(0.79, 1.17, radius);
                    float z = sqrt(max(0.0, 1.0 - dot(disc, disc)));
                    float lit = smoothstep(-0.04, 0.17, dot(vec2(disc.x, z), moon_terminator));
                    float seas = sin(disc.x * 5.2 + disc.y * 3.0) * sin(disc.y * 6.5 - disc.x * 1.4);
                    float halo = (1.0 - smoothstep(0.75, 5.25, radius)) * (0.5 + 0.5 * moon_terminator.y);
                    COLOR += vec3(0.68, 0.78, 0.90) * moon_visibility
                        * (edge * lit * (0.79 + seas * 0.08) + halo * 0.06);
                }
            }
            if (!AT_CUBEMAP_PASS && darkness > 0.68 && EYEDIR.y > 0.008) {
                vec2 grid = SKY_COORDS * vec2(320.0, 160.0);
                vec3 star = star_hash(floor(grid));
                float distance_to_star = length(fract(grid) - (0.28 + 0.44 * star.xy));
                float point = 1.0 - smoothstep(0.023, 0.126, distance_to_star);
                float visibility = smoothstep(0.68, 1.0, darkness) * smoothstep(0.008, 0.17, EYEDIR.y);
                COLOR += vec3(0.41, 0.49, 0.62) * point * visibility * step(0.86, star.z);
            }
        }
        """;

    private const string RidgeShader = """
        shader_type spatial;
        render_mode unshaded, fog_disabled, cull_disabled, depth_test_disabled, depth_draw_never, blend_mix;
        uniform sampler2D painting : source_color, repeat_disable, filter_linear;
        uniform sampler2D rain_painting : source_color, repeat_disable, filter_linear;
        uniform float rain_painting_mix;
        uniform sampler2D world_depth : hint_depth_texture, repeat_disable, filter_nearest;
        uniform float offset;
        uniform float darkness;
        uniform float warmth;
        uniform float opacity;
        uniform float art_span;
        uniform bool painted_horizon;
        uniform float land_protection;
        uniform vec2 ground_extent;
        uniform bool protect_river_water;
        uniform float harbour_water_extent;
        uniform bool coastal_field;
        uniform vec3 mist_tint : source_color;
        void fragment() {
            float depth = textureLod(world_depth, SCREEN_UV, 0.0).r;
            #if CURRENT_RENDERER == RENDERER_COMPATIBILITY
            vec3 ndc = vec3(SCREEN_UV, depth) * 2.0 - 1.0;
            #else
            vec3 ndc = vec3(SCREEN_UV * 2.0 - 1.0, depth);
            #endif
            vec4 scene = INV_PROJECTION_MATRIX * vec4(ndc, 1.0);
            float separation = VERTEX.z - scene.z / scene.w;
            float lower_fade = 1.0 - smoothstep(painted_horizon ? 0.49 : 0.42, 1.0, UV.y);
            float local_ground = 0.0;
            if (painted_horizon && land_protection > 0.0 && depth > 0.00001 && separation > 16.0) {
                vec4 view_point = vec4(scene.xyz / scene.w, 1.0);
                vec3 world_point = (INV_VIEW_MATRIX * view_point).xyz;
                float land = smoothstep(-6.7, -2.5, world_point.y);
                // Keep the panorama behind solid ground and trees when the camera turns along the coast.
                separation -= land_protection * land;
                if (ground_extent.x > 0.0) {
                    vec2 outside = max(-world_point.xz, world_point.xz - ground_extent);
                    float coverage = 1.0 - smoothstep(0.0, coastal_field ? 90.0 : 48.0, max(outside.x, outside.y));
                    local_ground = coverage * ((protect_river_water || coastal_field) ? 1.0 : land);
                    if (harbour_water_extent > 0.0) {
                        // Keep the water around the actual reef meshes underneath them in the panorama pass.
                        outside.y = max(-world_point.z, world_point.z - harbour_water_extent);
                        float harbour = 1.0 - smoothstep(0.0, 72.0, max(outside.x, outside.y));
                        float below_sky = smoothstep(0.035, 0.22, SCREEN_UV.y);
                        local_ground = max(local_ground, harbour * (1.0 - land) * below_sky);
                    }
                }
            }
            float distance_fade = smoothstep(painted_horizon ? 16.0 : 0.0, painted_horizon ? 61.0 : 76.0, separation);
            float sky_blend = smoothstep(0.0, 0.20, UV.y);
            float visibility = sky_blend * lower_fade * distance_fade * opacity * (1.0 - local_ground);
            if (visibility <= 0.0) {
                discard;
            }
            // Lift the distant islands into the visible band at the low shore camera angle.
            float art_y = coastal_field ? mix(0.21, 1.0, UV.y) : UV.y;
            vec2 artwork_uv = vec2(clamp(UV.x * art_span + offset, 0.0, 1.0), art_y);
            vec3 pigment = textureLod(painting, artwork_uv, 0.0).rgb;
            if (rain_painting_mix > 0.0) {
                pigment = mix(pigment, textureLod(rain_painting, artwork_uv, 0.0).rgb, rain_painting_mix);
            }
            pigment *= mix(vec3(1.0), vec3(1.06, 0.90, 0.78), warmth);
            pigment = mix(pigment, pigment * vec3(0.24, 0.33, 0.52), darkness);
            float distant_pigment = smoothstep(61.0, 182.0, separation);
            float foot_haze = smoothstep(0.27, 1.0, UV.y) * mix(0.38, 0.68, distant_pigment);
            ALBEDO = mix(pigment, mist_tint, foot_haze);
            ALPHA = visibility;
        }
        """;

    private const int HorizonRenderPriority = -20;

    private ShaderMaterial? _skyArt;
    private ShaderMaterial? _ridgeArt;
    private MeshInstance3D? _ridge;
    private Godot.Environment? _outdoorEnvironment;
    private float _fogAnchor = -1f;
    private (float Anchor, float SeaMist, float Rain, bool Mountain)? _fogRange;
    private (float Darkness, float Warmth) _atmosphereLight = (-1f, -1f);
    private float _lastLightHour = -1f;
    private float _lastRainCover = -1f;
    private float _lastDaylight;
    private float _lastDawnMist;
    private bool _seaMistDirty;
    private static readonly Dictionary<(string Name, bool Mipmaps), Texture2D?> AtmosphereTextures = new();
    private const string WinterHorizon = "regional/winter-woodland.jpg";
    private const string RainyRiverHorizon = "regional/rain-painted-river.jpg";
    private const string ClearRiverHorizon = "regional/river-painted-clear.jpg";
    private const string CoastIslandHorizon = "regional/shore-isles.jpg";
    private const string CoastHeadlandHorizon = "regional/coastal-headland-panorama.jpg";
    private string? _regionalBackdrop;
    private (string File, string? Fallback, bool Painted, bool HasWinter)? _regionalBackdropStyle;
    private bool _winterBackdrop;
    private bool _hasRainyRiverHorizon;
    private bool _rainPaintingBound;
    private bool _mountainBackdrop;
    private bool _paintedHorizon;
    private bool _wetAir;
    private Terrain? _horizonTerrain;
    private float _seaMist;
    private float _outdoorFogDensity;
    private (float Distance, float HalfSlope, float Pitch, float Focus, float Yaw)? _ridgeFrame;
    private float _ridgeYawParallax;
    private float? _ridgeOpacity;
    private float? _ridgeOffset;
    private Vector2 _coastBackdropBearing;

    private (int Day, int QuarterHour)? _skyMoon;

    internal void SetSkyMoon(int day, float hour)
    {
        var moon = (Day: day, QuarterHour: Mathf.RoundToInt(hour * 4f));
        if (hour is >= 8f and <= 16f || _skyMoon == moon || _skyArt is null)
        {
            return;
        }
        _skyMoon = moon;

        float phase = day * (Mathf.Pi / CampaignWorld.SpringTideDays);
        float sinceRise = Mathf.PosMod(moon.QuarterHour * 0.25f - 6f
            - day * (12f / CampaignWorld.SpringTideDays), 24f);
        float altitude = Mathf.DegToRad(Mathf.Sin(sinceRise * Mathf.Pi / 12f) * 15f);
        float bearing = Mathf.DegToRad(-88f + sinceRise * 15f);
        var direction = new Vector3(-Mathf.Sin(bearing) * Mathf.Cos(altitude),
            Mathf.Sin(altitude), -Mathf.Cos(bearing) * Mathf.Cos(altitude));

        _skyArt.SetShaderParameter("moon_direction", direction);
        float terminator = -Mathf.Cos(phase);
        _skyArt.SetShaderParameter("moon_terminator", new Vector2(Mathf.Sin(phase), terminator));
        SetCoastalMoon(direction, (1f + terminator) * 0.5f);
    }

    private void SetOutdoorLight(float hour, float wetness = 0f)
    {
        SetValleyMotion();
        UpdateWetlandReedWind();
        UpdateWaterMotion();
        UpdateFoliageWind();
        UpdateCascadeMist();
        float rainCover = Mathf.Round(Mathf.SmoothStep(0.40f, 1f, wetness) * 12f) / 12f;
        FrameOutdoorFog(rainCover);
        bool rainChanged = _lastRainCover != rainCover;
        if (hour == _lastLightHour && !rainChanged)
        {
            if (_seaMistDirty)
            {
                UpdateOutdoorMist();
            }

            return;
        }
        _lastLightHour = hour;
        if (rainChanged)
        {
            _lastRainCover = rainCover;
            _skyArt?.SetShaderParameter("rain_cover", rainCover);
            UpdateRainyHorizon(rainCover);
        }
        SetWindowHour(hour);
        float day = Mathf.SmoothStep(4.75f, 8f, hour) * (1f - Mathf.SmoothStep(16.75f, 20.5f, hour));
        float sunrise = Mathf.SmoothStep(4.5f, 6f, hour) * (1f - Mathf.SmoothStep(6f, 8.4f, hour));
        float sunset = Mathf.SmoothStep(15.75f, 18f, hour) * (1f - Mathf.SmoothStep(18f, 20.5f, hour));
        float warmth = Mathf.Max(sunrise, sunset) * (1f - rainCover * 0.57f);
        _sun.LightColor = new Color("#8198c4").Lerp(new Color("#fff0d6"), day)
            .Lerp(new Color("#efac77"), warmth * 0.62f)
            .Lerp(new Color("#b2c7df"), rainCover * 0.27f);
        _sun.LightEnergy = (Mathf.Lerp(0.28f, 0.54f, day) + warmth * 0.045f) * (1f - rainCover * 0.29f);
        _sun.ShadowEnabled = day > 0.16f || warmth > 0.22f;
        float solarArc = Mathf.Clamp((hour - 5f) / 14f, 0f, 1f);
        float azimuth = Mathf.Lerp(-111f, 49f, solarArc);
        // Keep morning and evening light low even after the town has become bright enough to cast shadows.
        float solarAltitude = Mathf.Lerp(8f, 54f, Mathf.Sin(solarArc * Mathf.Pi));
        float altitude = Mathf.Lerp(20f, solarAltitude, Mathf.SmoothStep(0f, 0.60f, day));
        _sun.RotationDegrees = new Vector3(-altitude, azimuth, 0f);
        _lastDaylight = day;
        _lastDawnMist = Mathf.SmoothStep(3.8f, 5.8f, hour) * (1f - Mathf.SmoothStep(6.8f, 10f, hour));
        Vector3 towardSun = _sun.Basis.Z;
        UpdateOutdoorMist(towardSun.Normalized());

        // Quantize art changes to avoid updating the sky radiance cache on every simulation tick.
        var light = (Darkness: Mathf.Round((1f - day) * 24f) / 24f, Warmth: Mathf.Round(warmth * 24f) / 24f);
        if (_atmosphereLight != light)
        {
            _atmosphereLight = light;
            Color mist = HorizonMist(light.Darkness, light.Warmth);
            towardSun.Y = 0f;
            _skyArt?.SetShaderParameter("darkness", light.Darkness);
            _skyArt?.SetShaderParameter("warmth", light.Warmth);
            _skyArt?.SetShaderParameter("sunlight", towardSun.Normalized());
            _skyArt?.SetShaderParameter("mist_tint", mist);
            _ridgeArt?.SetShaderParameter("darkness", light.Darkness);
            _ridgeArt?.SetShaderParameter("warmth", light.Warmth);
            _ridgeArt?.SetShaderParameter("mist_tint", mist);
            SetValleyLight(light.Darkness, light.Warmth, mist);
            if (_outdoorEnvironment is { } environment)
            {
                // Match the horizon's hue while keeping the fog itself softer than the lit sky.
                environment.FogLightColor = mist.Lerp(new Color("#a9afad").Lerp(new Color("#34404e"), light.Darkness), 0.45f);
            }
        }
    }

    private Color HorizonMist(float darkness, float warmth)
    {
        var (day, dusk) = _horizonTerrain switch
        {
            Terrain.Coast => ("#a7c6cf", "#e1b499"),
            Terrain.River => ("#a7c3bd", "#ddbc95"),
            Terrain.Forest => ("#aebaac", "#dfae82"),
            Terrain.Jungle => ("#a4bdb0", "#d4b47f"),
            Terrain.Desert => ("#d4bc97", "#eeaa76"),
            Terrain.Mountain => ("#a9bfcb", "#d4ab9d"),
            Terrain.Hills => ("#b5c3c2", "#dfb899"),
            Terrain.Steppe => ("#bfc3ad", "#e6bc8c"),
            _ => ("#a9bdc3", "#d6af91"),
        };
        return new Color(day).Lerp(new Color("#394962"), darkness)
            .Lerp(new Color(dusk), warmth * 0.72f);
    }

    private void UpdateOutdoorMist(Vector3? towardSun = null)
    {
        _seaMistDirty = false;
        UpdateCoastalWaterLight(_lastDaylight, towardSun);
        if (_outdoorEnvironment is { } outdoor)
        {
            SetCoastalMistLight(_lastDaylight, _lastDawnMist);
            float baseDensity = _mountainBackdrop ? 0.40f : _wetAir ? 0.29f : 0.23f;
            float density = baseDensity * (0.82f + 0.18f * _lastDaylight)
                + _lastDawnMist * (_wetAir ? 0.15f : 0.09f) + _seaMist * 0.32f + _lastRainCover * 0.17f;
            if (_outdoorFogDensity != density)
            {
                _outdoorFogDensity = density;
                outdoor.FogDensity = density;
            }
        }
    }

    private void ConfigureAtmosphere(Godot.Environment environment)
    {
        _outdoorEnvironment = environment;
        _regionalBackdrop = null;
        _hasRainyRiverHorizon = false;
        _rainPaintingBound = false;
        _mountainBackdrop = false;
        _paintedHorizon = false;
        _wetAir = false;
        _horizonTerrain = null;
        _seaMist = 0f;
        _fogAnchor = -1f;
        _fogRange = null;
        _lastLightHour = -1f;
        _lastRainCover = -1f;
        _atmosphereLight = (-1f, -1f);
        ResetRidgeFrame();
        environment.FogEnabled = true;
        environment.FogMode = Godot.Environment.FogModeEnum.Depth;
        environment.FogDensity = _outdoorFogDensity = 0.23f;
        environment.FogDepthCurve = 1.25f;
        environment.FogLightEnergy = 1f;
        environment.FogSkyAffect = 0f;
        if (AtmosphereImage("kloppenheim-sky.jpg") is { } clouds)
        {
            _skyArt = new ShaderMaterial { Shader = new Shader { Code = SkyShader } };
            _skyArt.SetShaderParameter("clouds", clouds);
            environment.Sky = new Sky { SkyMaterial = _skyArt };
            environment.BackgroundMode = Godot.Environment.BGMode.Sky;
        }
        _ridgeArt = new ShaderMaterial { Shader = new Shader { Code = RidgeShader }, RenderPriority = HorizonRenderPriority };
        _ridge = new MeshInstance3D
        {
            Mesh = new QuadMesh { Material = _ridgeArt, Size = Vector2.One },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        };
        _camera.AddChild(_ridge);
    }

    private void SetRegionalBackdrop(Terrain terrain, bool mountainPass, float landProtection = 0f,
        Vector2 groundExtent = default, bool ferryApproach = false, bool protectRiverWater = false,
        float harbourWaterExtent = 0f, bool coastalField = false, Vector2 coastBearing = default)
    {
        _ridgeArt!.SetShaderParameter("land_protection", landProtection);
        _ridgeArt.SetShaderParameter("ground_extent", groundExtent);
        _ridgeArt.SetShaderParameter("protect_river_water", protectRiverWater);
        _ridgeArt.SetShaderParameter("harbour_water_extent", harbourWaterExtent);
        _ridgeArt.SetShaderParameter("coastal_field", coastalField);
        if (_coastBackdropBearing != coastBearing)
        {
            _coastBackdropBearing = coastBearing;
            ResetRidgeFrame();
        }
        if (_horizonTerrain != terrain)
        {
            _horizonTerrain = terrain;
            _lastLightHour = -1f;
            _atmosphereLight = (-1f, -1f);
        }
        bool wetAir = terrain is Terrain.Coast or Terrain.River;
        if (_mountainBackdrop != mountainPass || _wetAir != wetAir)
        {
            _mountainBackdrop = mountainPass;
            _wetAir = wetAir;
            _lastLightHour = -1f;
            if (_outdoorEnvironment is { } environment)
            {
                // The playable mountain path sits around Y=0. Keep the low layer down in the ravine.
                environment.FogHeight = -68f;
                environment.FogHeightDensity = mountainPass ? 0.0022f : 0f;
            }
        }
        bool windpassRidges = mountainPass || (terrain == Terrain.Mountain && groundExtent == Vector2.Zero);
        string file = ferryApproach ? "regional/ferry-far-bank.jpg" : windpassRidges ? "regional/windpass-ridges.jpg" : terrain switch
        {
            Terrain.Forest => "regional/woodland.jpg",
            Terrain.Jungle => "regional/jungle.jpg",
            Terrain.Desert => "regional/desert.jpg",
            Terrain.Coast => _coastBackdropBearing == Vector2.Zero ? CoastIslandHorizon : CoastHeadlandHorizon,
            Terrain.River => ClearRiverHorizon,
            Terrain.Mountain => "regional/alpine.jpg",
            Terrain.Hills => "regional/karst-foothills.jpg",
            Terrain.Steppe => "regional/steppe.jpg",
            _ => "regional/field-basin.jpg",
        };
        bool painted = !mountainPass && terrain != Terrain.Forest;
        bool hasWinter = !mountainPass && terrain is Terrain.Forest or Terrain.Hills or Terrain.Mountain;
        string? fallback = windpassRidges ? mountainPass ? "haze-ridges.jpg" : "regional/alpine.jpg"
            : ferryApproach || terrain == Terrain.River ? "regional/river-valley.jpg"
            : file == CoastHeadlandHorizon ? CoastIslandHorizon : null;
        _regionalBackdropStyle = (file, fallback, painted, hasWinter);
        _hasRainyRiverHorizon = terrain == Terrain.River && !ferryApproach;
        UpdateRainyHorizon(_lastRainCover);
        PresentRegionalBackdrop();
    }

    private void UpdateRainyHorizon(float rainCover)
    {
        if (_ridgeArt is not { } art)
        {
            return;
        }

        float blend = _hasRainyRiverHorizon ? Mathf.SmoothStep(0.15f, 0.88f, rainCover) : 0f;
        if (blend > 0f && !_rainPaintingBound && AtmosphereImage(RainyRiverHorizon) is { } painting)
        {
            art.SetShaderParameter("rain_painting", painting);
            _rainPaintingBound = true;
        }
        art.SetShaderParameter("rain_painting_mix", _rainPaintingBound ? blend : 0f);
    }

    internal void SetRegionalBackdropSeason(string? season)
    {
        bool winter = season?.EndsWith("winter", StringComparison.Ordinal) == true;
        if (_winterBackdrop != winter)
        {
            _winterBackdrop = winter;
            PresentRegionalBackdrop();
        }
    }

    private void PresentRegionalBackdrop()
    {
        if (_regionalBackdropStyle is not { } style)
        {
            return;
        }

        bool winter = _winterBackdrop && style.HasWinter;
        string file = winter ? WinterHorizon : style.File;
        if (_regionalBackdrop == file && _paintedHorizon == style.Painted)
        {
            return;
        }
        _regionalBackdrop = file;
        _paintedHorizon = style.Painted;
        ResetRidgeFrame();
        Texture2D? texture = AtmosphereImage(file);
        if (texture is null && winter)
        {
            texture = AtmosphereImage(style.File);
        }
        if (texture is null && style.Fallback is { } fallback)
        {
            texture = AtmosphereImage(fallback);
        }
        if (texture is not null)
        {
            _ridgeArt!.SetShaderParameter("painting", texture);
        }
        _ridge!.Visible = texture is not null;
    }

    private void FrameAtmosphere(float distance, float halfSlope)
    {
        _fogAnchor = distance;
        // TrackCamera validates the live rotation before framing the horizon. Radians make a stable change key,
        // while the opacity curve still uses Godot's original degree value.
        float pitch = _appliedCameraOrbit?.Radians.X ?? _camera.Rotation.X;
        float focus = _followFocus.X + _followFocus.Z * 0.4f;
        var frame = (Distance: distance, HalfSlope: halfSlope, Pitch: pitch, Focus: focus, Yaw: _orbitYaw);
        var previous = _ridgeFrame;
        if (previous == frame || _ridge is not { Visible: true } ridge)
        {
            return;
        }
        _ridgeFrame = frame;

        ShaderMaterial art = _ridgeArt!;
        // The painted horizon can blend into distant terrain while the depth texture protects nearby geometry.
        if (previous?.Distance != distance || previous?.HalfSlope != halfSlope)
        {
            float depth = distance + (_mountainBackdrop ? 235f : _paintedHorizon ? 98f : 142f);
            float height = depth * halfSlope * 2f;
            ridge.Position = new Vector3(0f, height * (_paintedHorizon ? 0.23f : 0.27f), -depth);
            ridge.Scale = new Vector3(height * TownView.Width / TownView.Height, height * (_paintedHorizon ? 0.56f : 0.49f), 1f);
            if (_paintedHorizon && _fieldBiome == Terrain.Coast)
            {
                _wayRoadPaint?.SetShaderParameter("horizon_depth", depth);
            }
        }

        bool coastalPanorama = _coastBackdropBearing != Vector2.Zero;
        float span = coastalPanorama ? 0.59f : _mountainBackdrop ? 0.69f : _paintedHorizon ? 0.86f : 0.77f;
        if (previous is null)
        {
            art.SetShaderParameter("art_span", span);
            art.SetShaderParameter("painted_horizon", _paintedHorizon);
        }
        if (previous?.Pitch != pitch)
        {
            float perspective = Mathf.Abs(_camera.RotationDegrees.X);
            float opacity = _mountainBackdrop
                ? 0.86f * (1f - Mathf.SmoothStep(31f, 49f, perspective))
                : (_paintedHorizon ? 0.98f : 0.80f) * (1f - Mathf.SmoothStep(_paintedHorizon ? 36f : 31f, 51f, perspective));
            if (_ridgeOpacity != opacity)
            {
                _ridgeOpacity = opacity;
                art.SetShaderParameter("opacity", opacity);
            }
        }
        if (previous?.Yaw != _orbitYaw)
        {
            _ridgeYawParallax = Mathf.Sin(Mathf.DegToRad(_orbitYaw)) * 0.058f;
        }
        if (previous?.Focus != focus || previous?.Yaw != _orbitYaw)
        {
            float parallax = Mathf.Sin(focus * 0.0021f) * 0.045f + _ridgeYawParallax;
            float spare = 1f - span;
            float offset = spare / 2f + parallax;
            if (coastalPanorama)
            {
                // One continuous strip pans from inland ridges to offshore islands as the camera turns.
                Vector3 back = _camera.Basis.Z;
                var gaze = new Vector2(-back.X, -back.Z).Normalized();
                float openSea = Mathf.SmoothStep(-0.88f, 0.84f, gaze.Dot(_coastBackdropBearing));
                offset = Mathf.Clamp(spare * Mathf.Lerp(0.06f, 0.94f, openSea) + parallax * 0.28f, 0f, spare);
            }
            if (_ridgeOffset != offset)
            {
                _ridgeOffset = offset;
                art.SetShaderParameter("offset", offset);
            }
        }
    }

    private void FrameOutdoorFog(float rainCover)
    {
        var range = (Anchor: _fogAnchor, SeaMist: _seaMist, Rain: rainCover, Mountain: _mountainBackdrop);
        if (_outdoorEnvironment is not { } environment || _fogRange == range)
        {
            return;
        }

        _fogRange = range;
        // Rain softens the far slopes while the start of the fog remains beyond the adventurer.
        environment.FogDepthBegin = Mathf.Max(0f, _fogAnchor + Mathf.Lerp(_mountainBackdrop ? 120f : 145f, 32f, _seaMist));
        environment.FogDepthEnd = _fogAnchor + Mathf.Lerp(_mountainBackdrop ? 450f : 520f, 350f, _seaMist) - rainCover * 100f;
    }

    internal void SetSeaMist(float strength)
    {
        // Quantize transitions so the camera and lighting caches update only when visible.
        strength = Mathf.Round(strength * 24f) / 24f;
        if (strength != _seaMist)
        {
            _seaMist = strength;
            _seaMistDirty = true;
        }
    }

    private void ResetRidgeFrame()
    {
        _ridgeFrame = null;
        _ridgeOpacity = null;
        _ridgeOffset = null;
    }

    private static Texture2D? AtmosphereImage(string name, bool mipmaps = false)
    {
        var key = (name, mipmaps);
        if (!AtmosphereTextures.TryGetValue(key, out Texture2D? texture))
        {
            texture = LoadAtmosphereImage(name, mipmaps);
            AtmosphereTextures.Add(key, texture);
        }
        return texture;
    }

    private static Texture2D? LoadAtmosphereImage(string name, bool mipmaps)
    {
        string path = "res://assets/travel-vistas/" + name;
        if (Godot.FileAccess.FileExists(path))
        {
            using var image = new Image();
            if (image.LoadJpgFromBuffer(Godot.FileAccess.GetFileAsBytes(path)) == Error.Ok)
            {
                if (mipmaps)
                {
                    image.GenerateMipmaps();
                }
                return ImageTexture.CreateFromImage(image);
            }
        }
        return ResourceLoader.Exists(path) ? ResourceLoader.Load<Texture2D>(path) : null;
    }
}
