using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    internal bool RoomView { get; init; }
    private Rect2 _roomBounds;
    private float _roomWallHeight;
    private Vector3? _roomRotation;
    private float _roomCameraZoom;
    private float _roomLightHour = -1f;
    private Godot.Environment? _roomEnvironment;
    private ShaderMaterial? _sanctuaryLight;
    private readonly List<OmniLight3D> _roomWindows = new();
    private readonly List<(OmniLight3D Light, float Strength)> _roomLamps = new();

    internal void PresentRoom(Image floor, Image wall, Rect2 bounds, IReadOnlyList<RoomProp> fixtures, TownStyleDef? style, string? venue)
    {
        _roomBounds = bounds;
        _roomRotation = null;
        _roomWallHeight = wall.GetHeight();
        _baseCameraYaw = 12f;
        _baseCameraTilt = 41f;
        _roomLightHour = -1f;
        _roomWindows.Clear();
        _roomLamps.Clear();
        _sanctuaryLight = null;
        ResetCamera();

        foreach (Node child in _fortifications.GetChildren())
        {
            _fortifications.RemoveChild(child);
            child.QueueFree();
        }

        StandardMaterial3D floorMaterial = RoomMaterial(floor, new Color(0.74f, 0.73f, 0.71f));
        StandardMaterial3D wallMaterial = RoomMaterial(wall, new Color(0.84f, 0.81f, 0.78f));
        _ground.Mesh = new PlaneMesh { Size = new Vector2(bounds.Size.X, bounds.Size.Y * DepthScale), Material = floorMaterial };
        _ground.Position = Spatial(bounds.GetCenter());
        _fortifications.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(bounds.Size.X, _roomWallHeight), Material = wallMaterial },
            Position = Spatial(new Vector2(bounds.GetCenter().X, bounds.Position.Y), _roomWallHeight / 2f),
        });

        var edgeMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color("#63473f"),
            Roughness = 0.92f,
        };
        float depth = bounds.Size.Y * DepthScale;
        var slab = new BoxMesh { Size = new Vector3(bounds.Size.X + 2f, 4.4f, depth + 1.8f), Material = edgeMaterial };
        _fortifications.AddChild(new MeshInstance3D { Mesh = slab, Position = Spatial(bounds.GetCenter(), -2.55f) });
        AddRoomStage(bounds, style);
        var backing = new BoxMesh { Size = new Vector3(bounds.Size.X + 1.5f, _roomWallHeight, 2.7f), Material = edgeMaterial };
        _fortifications.AddChild(new MeshInstance3D
        {
            Mesh = backing,
            Position = Spatial(new Vector2(bounds.GetCenter().X, bounds.Position.Y - 1.22f), _roomWallHeight / 2f),
        });
        var side = new BoxMesh { Size = new Vector3(3f, 8.2f, depth), Material = edgeMaterial };
        foreach (float x in new[] { bounds.Position.X, bounds.End.X })
        {
            _fortifications.AddChild(new MeshInstance3D { Mesh = side, Position = Spatial(new Vector2(x, bounds.GetCenter().Y), 2f) });
        }
        var threshold = new BoxMesh { Size = new Vector3(30f, 3f, 5f), Material = edgeMaterial };
        _fortifications.AddChild(new MeshInstance3D
        {
            Mesh = threshold,
            Position = Spatial(new Vector2(bounds.GetCenter().X, bounds.End.Y), -1.6f),
        });
        AddRoomArchitecture(bounds, style);
        AddRoomFixtures(fixtures, style, venue);
        if (venue == "temple")
        {
            AddSanctuaryWindowLight(bounds);
        }
        foreach (float frac in new[] { 0.125f, 0.425f, 0.725f })
        {
            var light = new OmniLight3D
            {
                Position = Spatial(bounds.Position + new Vector2(bounds.Size.X * frac, 8f), _roomWallHeight * 0.56f),
                LightColor = new Color("#f4dfb3"),
                LightEnergy = 0f,
                OmniRange = 79f,
                OmniAttenuation = 1.25f,
                ShadowEnabled = false,
            };
            _fortifications.AddChild(light);
            _roomWindows.Add(light);
        }
        AddRoomWindowFloor(bounds);
    }

    private void AddSanctuaryWindowLight(Rect2 bounds)
    {
        // Place the light in room space so it stays attached to the window as the camera moves.
        var window = bounds.Position + new Vector2(bounds.Size.X * 0.425f, 4.5f);
        var pool = window + new Vector2(23f, 61f);
        var mesh = new SurfaceTool();
        mesh.Begin(Mesh.PrimitiveType.Triangles);
        Quad(Spatial(window + Vector2.Left * 5.2f, _roomWallHeight * 0.68f),
            Spatial(window + Vector2.Right * 5.2f, _roomWallHeight * 0.68f),
            Spatial(pool + Vector2.Left * 18f, 0.18f), Spatial(pool + Vector2.Right * 18f, 0.18f));
        Quad(Spatial(pool + new Vector2(-18f, -23f), 0.18f), Spatial(pool + new Vector2(18f, -23f), 0.18f),
            Spatial(pool + new Vector2(-16f, 15f), 0.18f), Spatial(pool + new Vector2(16f, 15f), 0.18f));
        var shader = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode unshaded, cull_disabled, depth_draw_never, blend_add, shadows_disabled;
                uniform vec3 tint : source_color = vec3(0.71, 0.79, 0.96);
                uniform float strength = 0.0;
                void fragment() {
                    float sides = 1.0 - smoothstep(0.13, 0.5, abs(UV.x - 0.5));
                    float ends = smoothstep(0.0, 0.16, UV.y) * (1.0 - smoothstep(0.42, 1.0, UV.y));
                    ALBEDO = tint;
                    ALPHA = strength * sides * ends;
                }
                """,
        };
        _sanctuaryLight = new ShaderMaterial { Shader = shader };
        _fortifications.AddChild(new MeshInstance3D
        {
            Mesh = mesh.Commit(),
            MaterialOverride = _sanctuaryLight,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        void Quad(Vector3 upperLeft, Vector3 upperRight, Vector3 lowerLeft, Vector3 lowerRight)
        {
            Corner(upperLeft, 0f, 0f);
            Corner(upperRight, 1f, 0f);
            Corner(lowerLeft, 0f, 1f);
            Corner(lowerLeft, 0f, 1f);
            Corner(upperRight, 1f, 0f);
            Corner(lowerRight, 1f, 1f);
        }

        void Corner(Vector3 point, float u, float v)
        {
            mesh.SetUV(new Vector2(u, v));
            mesh.AddVertex(point);
        }
    }

    private static StandardMaterial3D RoomMaterial(Image art, Color grade)
    {
        art.GenerateMipmaps();
        return new StandardMaterial3D
        {
            AlbedoTexture = ImageTexture.CreateFromImage(art),
            AlbedoColor = grade,
            Roughness = 0.97f,
            SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps,
        };
    }

    internal static float RoomDaylight(float hour) =>
        Mathf.SmoothStep(5f, 8f, hour) * (1f - Mathf.SmoothStep(17.4f, 20.5f, hour));

    internal static Color RoomCanvasTint(float hour) =>
        new Color(0.68f, 0.71f, 0.83f).Lerp(Colors.White, RoomDaylight(hour));

    internal void BeginRoomFrame(float hour)
    {
        BeginActorFrame();
        if (_roomLightHour != hour)
        {
            _roomLightHour = hour;
            float day = RoomDaylight(hour);
            GradeRoomWindowFloor(day);
            _roomStage?.SetShaderParameter("daylight", day);
            _sun.RotationDegrees = new Vector3(-44f, 148f, 0f);
            _sun.LightColor = new Color("#9ba7c7").Lerp(new Color("#f5d7ad"), day);
            _sun.LightEnergy = Mathf.Lerp(0.07f, 0.36f, day);
            if (_roomEnvironment is { } environment)
            {
                // Background illumination changes less than the direct light to keep sprites legible away from lamps.
                environment.AmbientLightColor = new Color("#a7b6d4").Lerp(new Color("#e1e7f5"), day);
                environment.AmbientLightEnergy = Mathf.Lerp(0.43f, 0.58f, day);
            }

            foreach (OmniLight3D lamp in _roomWindows)
            {
                lamp.LightEnergy = day * 0.53f;
            }
            foreach ((OmniLight3D lamp, float strength) in _roomLamps)
            {
                lamp.LightEnergy = Mathf.Lerp(strength * 1.25f, strength * 0.72f, day);
            }
            if (_sanctuaryLight is { } sanctuary)
            {
                sanctuary.SetShaderParameter("strength", Mathf.Lerp(0.035f, 0.19f, day));
            }
        }
        ApplyCameraOrbit();
        float zoom = Mathf.Min(_fieldZoom, 1f);
        if (_camera.Rotation == _roomRotation && zoom == _roomCameraZoom)
        {
            return;
        }

        _roomRotation = _camera.Rotation;
        _roomCameraZoom = zoom;
        InvalidateFacingProjections();
        Basis basis = _camera.Basis;
        UpdateRoomCutaway(basis.Z.X);
        Vector3 origin = Spatial(_roomBounds.GetCenter(), _roomWallHeight / 2f);
        var projected = new Rect2();
        bool first = true;
        foreach (float x in new[] { _roomBounds.Position.X - 4f, _roomBounds.End.X + 4f })
        foreach (float y in new[] { _roomBounds.Position.Y - 2f, _roomBounds.End.Y + 2f })
        foreach (float z in new[] { -4f, _roomWallHeight + 3f })
        {
            Vector3 offset = Spatial(new Vector2(x, y), z) - origin;
            Vector2 point = new(basis.X.Dot(offset), basis.Y.Dot(offset));
            projected = first ? new Rect2(point, Vector2.Zero) : projected.Expand(point);
            first = false;
        }

        const float padding = 40f;
        Vector2 projectedCenter = projected.GetCenter();
        _camera.Position = origin + basis.X * projectedCenter.X + basis.Y * projectedCenter.Y + basis.Z * 400f;
        _camera.Size = Mathf.Max(projected.Size.Y / (TownView.Height - padding), projected.Size.X / (TownView.Width - padding)) * TownView.Height / zoom;
    }
}
