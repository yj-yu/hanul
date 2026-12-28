using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client;

/// <summary>Opaque regional scenery projected from the same viewing angles as the 3D battlefield.</summary>
internal sealed partial class BattleHorizon : ColorRect
{
    private const float SkyStartsAt = 25f;
    private const string RegionalArt = "res://assets/travel-vistas/regional/";
    private const int SectorWidth = 512;
    private const int SectorHeight = 288;
    private const int SectorCount = 4;
    private const int PanoramaCacheLimit = 2;
    private static readonly LinkedList<(Terrain Terrain, Texture2D Texture)> RecentPanoramas = new();
    private const string Meadow = "field-basin.jpg";
    private const string Grassland = "grassland.jpg";
    private const string Foothills = "karst-foothills.jpg";
    private const string Wood = "woodland.jpg";
    private const string ShaderCode = """
        shader_type canvas_item;
        render_mode unshaded;
        uniform sampler2D panorama : source_color, filter_linear, repeat_disable;
        uniform vec4 sky_tint : source_color;
        uniform vec4 mist_tint : source_color;
        uniform vec4 sun_tint : source_color;
        uniform float sun_bearing;
        uniform float sun_strength;
        uniform float moonlight;
        uniform vec2 frustum;
        uniform vec2 inclination;
        uniform float bearing;

        """ + "\n" + AlpineCode + """

        vec3 sample_sector(float index, float offset, float height) {
            float panel = mod(index, 4.0);
            float u = (panel + 0.5 + 0.60 * offset) * 0.25;
            return texture(panorama, vec2(u, height)).rgb;
        }

        void fragment() {
            vec2 ray = vec2(2.0 * UV.x - 1.0, 1.0 - 2.0 * UV.y) * frustum;
            float forward = inclination.x + ray.y * inclination.y;
            float up = ray.y * inclination.x - inclination.y;
            float elevation = atan(up, length(vec2(ray.x, forward)));
            float azimuth = bearing + atan(ray.x, forward);
            float sectors = azimuth / (TAU * 0.25);
            float index = floor(sectors + 0.5);
            float offset = sectors - index;
            float height = clamp(0.53 - elevation * 1.38, 0.035, 0.965);

            vec3 art = sample_sector(index, offset, height);
            float blend = 0.5 * smoothstep(0.21, 0.50, abs(offset));
            if (blend > 0.0) {
                float neighbor = sign(offset);
                art = mix(art, sample_sector(index + neighbor, offset - neighbor, height), blend);
            }

            // The light belongs to the field. Turning the camera reveals the sunlit side of the haze.
            float toward_sun = smoothstep(0.38, 0.98, cos(azimuth - sun_bearing));
            float horizon_light = (1.0 - smoothstep(0.005, 0.24, abs(elevation))) * toward_sun;
            // Meet the outer 3D ground at the same air colour around the geometric horizon.
            float base_haze = 1.0 - smoothstep(0.005, 0.089, elevation);
            float air = mist_tint.a * (1.0 - smoothstep(0.01, 0.27, abs(elevation)));
            vec3 far_color = mix(art * sky_tint.rgb, mist_tint.rgb, base_haze + (1.0 - base_haze) * air);
            vec3 sky = mix(far_color, sun_tint.rgb, horizon_light * sun_strength * 0.24 * (1.0 - base_haze));
            // Work in angular coordinates so the moon and ridgelines stay on the horizon through yaw and zoom.
            if (moonlight > 0.0 && elevation > 0.0) {
                float aa = max(0.0006, frustum.y * SCREEN_PIXEL_SIZE.y * 2.0);
                vec2 delta = vec2(2.0 * sin(0.5 * (azimuth + 0.016)), elevation - 0.069);
                float r = length(delta);
                vec3 night = mix(mist_tint.rgb, vec3(0.034, 0.071, 0.20), smoothstep(0.0, 0.16, elevation));
                night += 0.22 * far_color;
                night += vec3(0.14, 0.51, 0.63) * exp(-r * 21.0);
                float disc = 1.0 - smoothstep(0.024 - aa, 0.024 + aa, r);
                // Angular cells anchor pinprick stars to the panorama, not to the HUD.
                vec2 grid = vec2(fract(azimuth / TAU) * 320.0, elevation * 51.0);
                float star = fract(sin(dot(floor(grid), vec2(19.41, 41.89))) * 7423.8);
                float point = 1.0 - smoothstep(0.015, 0.082, length(fract(grid) - 0.5));
                night += vec3(0.59, 0.78, 0.86) * step(0.77, star) * point;
                float seas = 0.5 + 0.5 * sin(231.0 * delta.x) * cos(440.0 * delta.y + sin(552.0 * delta.x));
                night = mix(night, vec3(0.98, 0.92, 0.79) - vec3(0.06, 0.12, 0.12) * seas, disc);
                float halo = 1.0 - smoothstep(0.0, 1.6 * aa, abs(r - 0.031));
                night += vec3(0.73, 0.49, 0.18) * halo;
                float crags = sin(azimuth * 324.0) * 0.0024 + cos(azimuth * 713.0) * 0.0013;
                float far_ridge = 0.026 + crags + 0.014 * sin(azimuth * 43.0) + 0.007 * cos(azimuth * 94.0)
                    + 0.003 * sin(azimuth * 277.0);
                float near_ridge = 0.012 - crags + 0.007 * sin(azimuth * 65.0) + 0.004 * cos(azimuth * 157.0);
                night = mix(night, vec3(0.10, 0.25, 0.39) + 0.27 * far_color,
                    1.0 - smoothstep(far_ridge - aa, far_ridge + aa, elevation));
                night = mix(night, vec3(0.055, 0.135, 0.26) + 0.14 * far_color,
                    1.0 - smoothstep(near_ridge - aa, near_ridge + aa, elevation));
                sky = mix(sky, night, moonlight * smoothstep(0.0, 0.012, elevation));
            }
            if (alpine) {
                if (elevation > 0.0) {
                    float pixel_angle = max(0.0006, frustum.y * SCREEN_PIXEL_SIZE.y * 2.0);
                    sky = alpine_sky(azimuth, elevation, pixel_angle, sky, TIME);
                }
                // Ground fog retains some of the dark rock beneath the air at the last
                // row of the terrain mesh. Fade the sky into that same blue-grey.
                sky *= mix(vec3(0.85, 0.88, 0.83), vec3(1.0), smoothstep(0.0, 0.019, elevation));
            }
            COLOR = vec4(sky, 1.0);
        }
        """;

    private readonly ShaderMaterial _sky = new() { Shader = new Shader { Code = ShaderCode } };
    private Texture2D? _panorama;
    private Terrain _terrain;
    private float _pitch = BattleRelief.DefaultPitch;
    private float _halfFovTangent;

    internal void SetLighting(BattleLighting lighting)
    {
        _sky.SetShaderParameter("mist_tint", lighting.DistanceAir(_terrain));
        _sky.SetShaderParameter("sun_bearing", Mathf.Atan2(lighting.Direction.X, -lighting.Direction.Z));
        _sky.SetShaderParameter("sun_tint", lighting.Sun);
        _sky.SetShaderParameter("sun_strength", lighting.Strength);
        _sky.SetShaderParameter("moonlight", lighting.Moonlight);
    }

    public override void _Ready()
    {
        Visible = false;
        MouseFilter = MouseFilterEnum.Ignore;
        Material = _sky;
        GetViewport().SizeChanged += ResizePanorama;
    }

    public override void _ExitTree() => GetViewport().SizeChanged -= ResizePanorama;

    internal void SetLandscape(Terrain terrain)
    {
        SetAlpineLandscape(terrain);
        if (_terrain != terrain)
        {
            _terrain = terrain;
            _panorama = null;
        }
    }

    internal void Present(float pitch, float yaw, float opticalPitch, float halfFovTangent, Color tint)
    {
        _pitch = pitch;
        _halfFovTangent = halfFovTangent;
        if (pitch >= SkyStartsAt)
        {
            Visible = false;
            return;
        }

        if (_panorama is null)
        {
            _panorama = PanoramaFor(_terrain);
            if (_panorama is null)
            {
                Visible = false;
                return;
            }
            _sky.SetShaderParameter("panorama", _panorama);
        }

        Visible = true;
        _sky.SetShaderParameter("bearing", yaw);
        _sky.SetShaderParameter("inclination", new Vector2(Mathf.Cos(opticalPitch), Mathf.Sin(opticalPitch)));
        _sky.SetShaderParameter("sky_tint", tint);
        ResizePanorama();
    }

    private void ResizePanorama()
    {
        if (_pitch >= SkyStartsAt)
        {
            return;
        }
        Size = GetViewportRect().Size;
        _sky.SetShaderParameter("frustum", new Vector2(_halfFovTangent * Size.X / Mathf.Max(1f, Size.Y), _halfFovTangent));
    }

    private static Texture2D? PanoramaFor(Terrain terrain)
    {
        // Hills and mountains use identical source sectors.
        Terrain key = terrain == Terrain.Hills ? Terrain.Mountain : terrain;
        for (var entry = RecentPanoramas.First; entry is not null; entry = entry.Next)
        {
            if (entry.Value.Terrain == key)
            {
                RecentPanoramas.Remove(entry);
                RecentPanoramas.AddFirst(entry);
                return entry.Value.Texture;
            }
        }

        Texture2D? texture = AssemblePanorama(key);
        if (texture is not null)
        {
            RecentPanoramas.AddFirst((key, texture));
            if (RecentPanoramas.Count > PanoramaCacheLimit)
            {
                RecentPanoramas.RemoveLast();
            }
        }
        return texture;
    }

    private static Texture2D? AssemblePanorama(Terrain terrain)
    {
        string[] sectors = terrain switch
        {
            Terrain.Coast => ["coastal-headland-panorama.jpg", "shore-isles.jpg", "estuary.jpg", "shore-isles.jpg"],
            Terrain.Forest => [Wood, "river-valley.jpg", Wood, Meadow],
            Terrain.Jungle => ["jungle.jpg", Foothills, "jungle.jpg", Wood],
            Terrain.River => ["river-valley.jpg", Foothills, Wood, Meadow],
            Terrain.Hills or Terrain.Mountain => ["highland.jpg", "windpass-ridges.jpg", "alpine.jpg", Foothills],
            Terrain.Steppe => ["steppe.jpg", Grassland, "steppe.jpg", Meadow],
            Terrain.Desert => ["desert.jpg", "steppe.jpg", "desert.jpg", "steppe.jpg"],
            _ => [Meadow, Grassland, Wood, Foothills],
        };

        var panels = new byte[SectorCount][];
        Span<Vector3> skyColors = stackalloc Vector3[SectorCount];
        Vector3 averageSky = Vector3.Zero;
        for (int sector = 0; sector < sectors.Length; sector++)
        {
            using var image = new Image();
            if (image.LoadJpgFromBuffer(Godot.FileAccess.GetFileAsBytes(RegionalArt + sectors[sector])) != Error.Ok
                && image.LoadJpgFromBuffer(Godot.FileAccess.GetFileAsBytes(RegionalArt + Meadow)) != Error.Ok)
            {
                return null;
            }
            image.Convert(Image.Format.Rgb8);
            image.Resize(SectorWidth, SectorHeight, Image.Interpolation.Lanczos);
            if (sector >= 2 && sectors[sector - 2] == sectors[sector])
            {
                image.FlipX();
            }
            panels[sector] = image.GetData();
            skyColors[sector] = SampleSky(panels[sector]);
            averageSky += skyColors[sector];
        }

        Vector3 commonSky = (averageSky / SectorCount).Lerp(skyColors[0], 0.35f);
        using var atlas = Image.CreateEmpty(SectorWidth * SectorCount, SectorHeight, false, Image.Format.Rgb8);
        for (int sector = 0; sector < SectorCount; sector++)
        {
            MatchSky(panels[sector], (commonSky - skyColors[sector]).Clamp(Vector3.One * -39f, Vector3.One * 39f));
            using Image panel = Image.CreateFromData(SectorWidth, SectorHeight, false, Image.Format.Rgb8, panels[sector]);
            atlas.BlitRect(panel, new Rect2I(0, 0, SectorWidth, SectorHeight), new Vector2I(sector * SectorWidth, 0));
        }
        return ImageTexture.CreateFromImage(atlas);
    }

    private static Vector3 SampleSky(byte[] pixels)
    {
        Vector3 sum = Vector3.Zero;
        int count = 0;
        for (int y = SectorHeight / 12; y < SectorHeight / 4; y += 6)
        {
            for (int x = SectorWidth / 4; x < SectorWidth * 3 / 4; x += 12)
            {
                int i = 3 * (y * SectorWidth + x);
                sum += new Vector3(pixels[i], pixels[i + 1], pixels[i + 2]);
                count++;
            }
        }
        return sum / count;
    }

    private static void MatchSky(byte[] pixels, Vector3 shift)
    {
        for (int y = 0; y < SectorHeight; y++)
        {
            // Keep the rock and vegetation palette in the lower portion of each painted direction.
            float weight = 1f - 0.72f * Mathf.SmoothStep(0.27f, 0.83f, (float)y / SectorHeight);
            int red = Mathf.RoundToInt(shift.X * weight);
            int green = Mathf.RoundToInt(shift.Y * weight);
            int blue = Mathf.RoundToInt(shift.Z * weight);
            int end = (y + 1) * SectorWidth * 3;
            for (int i = y * SectorWidth * 3; i < end; i += 3)
            {
                pixels[i] = (byte)Math.Clamp(pixels[i] + red, 0, 255);
                pixels[i + 1] = (byte)Math.Clamp(pixels[i + 1] + green, 0, 255);
                pixels[i + 2] = (byte)Math.Clamp(pixels[i + 2] + blue, 0, 255);
            }
        }
    }
}

