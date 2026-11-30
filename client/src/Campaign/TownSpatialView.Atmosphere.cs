using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string SkyShader = """
        shader_type sky;
        uniform sampler2D clouds : source_color, repeat_enable, filter_linear;
        uniform float darkness;
        void sky() {
            vec3 overcast = texture(clouds, SKY_COORDS).rgb;
            float zenith = clamp(EYEDIR.y * 1.45, 0.0, 1.0);
            vec3 mist = mix(vec3(0.64, 0.68, 0.67), vec3(0.37, 0.52, 0.64), zenith);
            vec3 day = mix(mist, overcast, 0.43);
            COLOR = mix(day, day * vec3(0.20, 0.29, 0.45), darkness);
        }
        """;

    private const string RidgeShader = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, depth_draw_never, blend_mix;
        uniform sampler2D painting : source_color, repeat_disable, filter_linear;
        uniform float offset;
        uniform float darkness;
        void fragment() {
            vec3 pigment = texture(painting, vec2(clamp(UV.x * 0.69 + offset, 0.0, 1.0), UV.y)).rgb;
            ALBEDO = mix(pigment, pigment * vec3(0.24, 0.33, 0.52), darkness);
            ALPHA = (1.0 - smoothstep(0.63, 1.0, UV.y)) * 0.91;
        }
        """;

    private ShaderMaterial? _skyArt;
    private ShaderMaterial? _ridgeArt;
    private MeshInstance3D? _ridge;
    private bool? _atmosphereNight;

    private void SetAtmosphereDarkness(bool night)
    {
        if (_atmosphereNight == night)
        {
            return;
        }
        _atmosphereNight = night;
        _skyArt?.SetShaderParameter("darkness", night ? 1f : 0f);
        _ridgeArt?.SetShaderParameter("darkness", night ? 1f : 0f);
    }

    private void ConfigureAtmosphere(Godot.Environment environment)
    {
        if (AtmosphereImage("kloppenheim-sky.jpg") is { } clouds)
        {
            _skyArt = new ShaderMaterial { Shader = new Shader { Code = SkyShader } };
            _skyArt.SetShaderParameter("clouds", clouds);
            environment.Sky = new Sky { SkyMaterial = _skyArt };
            environment.BackgroundMode = Godot.Environment.BGMode.Sky;
        }
        if (AtmosphereImage("haze-ridges.jpg") is { } painting)
        {
            _ridgeArt = new ShaderMaterial { Shader = new Shader { Code = RidgeShader }, RenderPriority = -20 };
            _ridgeArt.SetShaderParameter("painting", painting);
            _ridge = new MeshInstance3D
            {
                Mesh = new QuadMesh { Material = _ridgeArt, Size = Vector2.One },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Visible = false,
            };
            _camera.AddChild(_ridge);
        }
    }

    private void FrameAtmosphere(float distance, float halfSlope)
    {
        if (_ridge is null)
        {
            return;
        }
        _ridge.Visible = _fieldRelief?.MountainPass == true;
        if (!_ridge.Visible)
        {
            return;
        }
        float depth = distance + 235f;
        float height = depth * halfSlope * 2f;
        _ridge.Position = new Vector3(0f, height * 0.21f, -depth);
        _ridge.Scale = new Vector3(height * TownView.Width / TownView.Height, height * 0.58f, 1f);
        float parallax = Mathf.Sin(_followFocus.X * 0.0015f) * 0.075f + _orbitYaw * 0.00125f;
        _ridgeArt!.SetShaderParameter("offset", 0.155f + parallax);
    }

    private static Texture2D? AtmosphereImage(string name)
    {
        string path = "res://assets/travel-vistas/" + name;
        if (ResourceLoader.Exists(path))
        {
            return ResourceLoader.Load<Texture2D>(path);
        }
        if (!Godot.FileAccess.FileExists(path))
        {
            return null;
        }
        using var image = new Image();
        return image.LoadJpgFromBuffer(Godot.FileAccess.GetFileAsBytes(path)) == Error.Ok
            ? ImageTexture.CreateFromImage(image) : null;
    }
}
