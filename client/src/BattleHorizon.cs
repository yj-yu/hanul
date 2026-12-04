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
        uniform vec2 frustum;
        uniform vec2 inclination;
        uniform float bearing;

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
            float sectors = (bearing + atan(ray.x, forward)) / (TAU * 0.25);
            float index = floor(sectors + 0.5);
            float offset = sectors - index;
            float height = clamp(0.53 - elevation * 1.38, 0.035, 0.965);

            vec3 art = sample_sector(index, offset, height);
            float blend = 0.5 * smoothstep(0.31, 0.50, abs(offset));
            if (blend > 0.0) {
                float neighbor = sign(offset);
                art = mix(art, sample_sector(index + neighbor, offset - neighbor, height), blend);
            }

            float haze = 1.0 - smoothstep(-0.31, -0.045, elevation);
            COLOR = vec4(mix(art, mist_tint.rgb, haze) * sky_tint.rgb, 1.0);
        }
        """;

    private readonly ShaderMaterial _sky = new() { Shader = new Shader { Code = ShaderCode } };
    private Texture2D? _panorama;
    private Terrain _terrain;
    private float _pitch = BattleRelief.DefaultPitch;
    private float _halfFovTangent;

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
            _panorama = AssemblePanorama(_terrain);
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
        _sky.SetShaderParameter("mist_tint", BattleRelief.DistanceHaze(_terrain));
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

    private static Texture2D? AssemblePanorama(Terrain terrain)
    {
        string[] sectors = terrain switch
        {
            Terrain.Coast => ["coastal-headland-panorama.jpg", "shore-isles.jpg", "estuary.jpg", Foothills],
            Terrain.Forest => [Wood, Foothills, Wood, Grassland],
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
            if (sector == 2 && sectors[0] == sectors[2])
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

