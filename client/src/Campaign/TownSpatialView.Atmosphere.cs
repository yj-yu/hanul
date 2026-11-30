using Godot;
using Hanul.Sim.Content;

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
        render_mode unshaded, cull_disabled, depth_test_disabled, depth_draw_never, blend_mix;
        uniform sampler2D painting : source_color, repeat_disable, filter_linear;
        uniform sampler2D world_depth : hint_depth_texture, repeat_disable, filter_nearest;
        uniform float offset;
        uniform float darkness;
        uniform float opacity;
        uniform float art_span;
        void fragment() {
            vec3 pigment = texture(painting, vec2(clamp(UV.x * art_span + offset, 0.0, 1.0), UV.y)).rgb;
            ALBEDO = mix(pigment, pigment * vec3(0.24, 0.33, 0.52), darkness);
            float depth = textureLod(world_depth, SCREEN_UV, 0.0).r;
            #if CURRENT_RENDERER == RENDERER_COMPATIBILITY
            vec3 ndc = vec3(SCREEN_UV, depth) * 2.0 - 1.0;
            #else
            vec3 ndc = vec3(SCREEN_UV * 2.0 - 1.0, depth);
            #endif
            vec4 scene = INV_PROJECTION_MATRIX * vec4(ndc, 1.0);
            float separation = VERTEX.z - scene.z / scene.w;
            ALPHA = (1.0 - smoothstep(0.42, 1.0, UV.y)) * smoothstep(0.0, 76.0, separation) * opacity;
        }
        """;

    private ShaderMaterial? _skyArt;
    private ShaderMaterial? _ridgeArt;
    private MeshInstance3D? _ridge;
    private bool? _atmosphereNight;
    private readonly Dictionary<string, Texture2D?> _regionalArt = new();
    private string? _regionalBackdrop;
    private bool _mountainBackdrop;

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
        _ridgeArt = new ShaderMaterial { Shader = new Shader { Code = RidgeShader }, RenderPriority = -20 };
        _ridge = new MeshInstance3D
        {
            Mesh = new QuadMesh { Material = _ridgeArt, Size = Vector2.One },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        };
        _camera.AddChild(_ridge);
    }

    private void SetRegionalBackdrop(Terrain terrain, bool mountainPass)
    {
        _mountainBackdrop = mountainPass;
        string file = mountainPass ? "haze-ridges.jpg" : terrain switch
        {
            Terrain.Forest or Terrain.Jungle => "regional/woodland.jpg",
            Terrain.Coast or Terrain.River => "regional/estuary.jpg",
            Terrain.Mountain or Terrain.Hills => "regional/highland.jpg",
            _ => "regional/grassland.jpg",
        };
        if (_regionalBackdrop == file)
        {
            return;
        }
        _regionalBackdrop = file;
        if (!_regionalArt.TryGetValue(file, out Texture2D? texture))
        {
            texture = AtmosphereImage(file);
            _regionalArt.Add(file, texture);
        }
        if (texture is not null)
        {
            _ridgeArt!.SetShaderParameter("painting", texture);
        }
        _ridge!.Visible = texture is not null;
    }

    private void FrameAtmosphere(float distance, float halfSlope)
    {
        if (_ridge is null)
        {
            return;
        }
        if (!_ridge.Visible)
        {
            return;
        }
        float perspective = Mathf.Abs(_camera.RotationDegrees.X);
        float depth = distance + (_mountainBackdrop ? 235f : 142f);
        float height = depth * halfSlope * 2f;
        _ridge.Position = new Vector3(0f, height * 0.27f, -depth);
        _ridge.Scale = new Vector3(height * TownView.Width / TownView.Height, height * 0.49f, 1f);
        float parallax = Mathf.Sin((_followFocus.X + _followFocus.Z * 0.4f) * 0.0021f) * 0.045f
            + Mathf.Sin(Mathf.DegToRad(_orbitYaw)) * 0.058f;
        float span = _mountainBackdrop ? 0.69f : 0.77f;
        float opacity = _mountainBackdrop ? 0.91f : Mathf.Lerp(0.88f, 0f, Mathf.SmoothStep(31f, 51f, perspective));
        _ridgeArt!.SetShaderParameter("art_span", span);
        _ridgeArt.SetShaderParameter("opacity", opacity);
        _ridgeArt.SetShaderParameter("offset", (1f - span) / 2f + parallax);
    }

    private static Texture2D? AtmosphereImage(string name)
    {
        string path = "res://assets/travel-vistas/" + name;
        if (Godot.FileAccess.FileExists(path))
        {
            using var image = new Image();
            if (image.LoadJpgFromBuffer(Godot.FileAccess.GetFileAsBytes(path)) == Error.Ok)
            {
                return ImageTexture.CreateFromImage(image);
            }
        }
        return ResourceLoader.Exists(path) ? ResourceLoader.Load<Texture2D>(path) : null;
    }
}
