using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client;

/// <summary>Painted distance above the tactical ground plane as the camera approaches eye level.</summary>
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
        uniform float strength;
        void fragment() {
            vec2 at = vec2(0.5 + (UV.x - 0.5) * 0.76 + bearing * 0.105,
                0.45 + (UV.y - 0.60) * vertical_span);
            vec3 art = texture(panorama, at).rgb * sky_tint.rgb;
            float edge = (1.0 - smoothstep(0.64, 1.0, UV.y)) * strength;
            COLOR = vec4(art, edge);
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

    internal bool Covers(Vector2 at) => Visible && _pitch <= SkyStartsAt - 3f && at.Y < Size.Y * 0.64f;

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

        Vector2 view = GetViewportRect().Size;
        float reveal = 1f - Mathf.SmoothStep(BattleRelief.MinPitch, SkyStartsAt, _pitch);
        Size = new Vector2(view.X, view.Y * Mathf.Lerp(0.10f, 0.30f, reveal));
        Vector2 imageSize = _panorama.GetSize();
        float span = Mathf.Clamp(Size.Y / Mathf.Max(1f, view.X) * imageSize.X / imageSize.Y, 0.16f, 0.56f);
        _sky.SetShaderParameter("vertical_span", span);
        _sky.SetShaderParameter("bearing", Mathf.Sin(_yaw));
        _sky.SetShaderParameter("strength", Mathf.SmoothStep(0f, 0.42f, reveal));
        _sky.SetShaderParameter("sky_tint", _tint);
    }
}

