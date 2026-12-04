using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client;

/// <summary>Opaque regional scenery behind the 3D field and its depth fog.</summary>
internal sealed partial class BattleHorizon : ColorRect
{
    private const float SkyStartsAt = 25f;
    private const string RegionalArt = "res://assets/travel-vistas/regional/";
    private const string ShaderCode = """
        shader_type canvas_item;
        render_mode unshaded;
        uniform sampler2D panorama : source_color, filter_linear, repeat_disable;
        uniform vec4 sky_tint : source_color;
        uniform float vertical_span;
        uniform float bearing;
        void fragment() {
            float height = min(UV.y / vertical_span, 1.0);
            vec2 at = vec2(0.5 + (UV.x - 0.5) * 0.76 + bearing * 0.105, 0.20 + height * 0.46);
            vec3 art = texture(panorama, at).rgb;
            vec3 mist = vec3(0.57, 0.65, 0.69);
            COLOR = vec4(mix(art, mist, smoothstep(0.78, 1.0, height)) * sky_tint.rgb, 1.0);
        }
        """;

    private readonly ShaderMaterial _sky = new() { Shader = new Shader { Code = ShaderCode } };
    private Texture2D? _panorama;
    private string _landscape = "field-basin.jpg";
    private float _pitch = BattleRelief.DefaultPitch;
    private float _yaw;
    private Color _tint;

    public override void _Ready()
    {
        Visible = false;
        MouseFilter = MouseFilterEnum.Ignore;
        Material = _sky;
        GetViewport().SizeChanged += UpdateBand;
    }

    public override void _ExitTree()
    {
        GetViewport().SizeChanged -= UpdateBand;
    }

    internal void SetLandscape(Terrain terrain)
    {
        string landscape = terrain switch
        {
            Terrain.Coast => "coastal-headland-panorama.jpg",
            Terrain.Forest => "woodland.jpg",
            Terrain.Jungle => "jungle.jpg",
            Terrain.River => "river-valley.jpg",
            Terrain.Hills or Terrain.Mountain => "highland.jpg",
            Terrain.Steppe or Terrain.Desert => "steppe.jpg",
            _ => "field-basin.jpg",
        };
        if (_landscape != landscape)
        {
            _landscape = landscape;
            _panorama = null;
        }
    }

    internal void Present(float pitch, float yaw, Color tint)
    {
        _pitch = pitch;
        _yaw = yaw;
        _tint = tint;
        UpdateBand();
    }

    private void UpdateBand()
    {
        Visible = _pitch < SkyStartsAt;
        if (!Visible)
        {
            return;
        }

        if (_panorama is null)
        {
            using var image = new Image();
            if (image.LoadJpgFromBuffer(Godot.FileAccess.GetFileAsBytes(RegionalArt + _landscape)) != Error.Ok)
            {
                Visible = false;
                return;
            }
            _panorama = ImageTexture.CreateFromImage(image);
            _sky.SetShaderParameter("panorama", _panorama);
        }

        Size = GetViewportRect().Size;
        float reveal = 1f - Mathf.SmoothStep(BattleRelief.MinPitch, SkyStartsAt, _pitch);
        _sky.SetShaderParameter("vertical_span", Mathf.Lerp(0.16f, 0.26f, reveal));
        _sky.SetShaderParameter("bearing", Mathf.Sin(_yaw));
        _sky.SetShaderParameter("sky_tint", _tint);
    }
}

