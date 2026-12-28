using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const float RoomWindowSill = 13.8f;
    private const float RoomWindowLintel = 31.5f;
    internal static ReadOnlySpan<float> RoomWindowFractions => [0.125f, 0.425f, 0.725f];
    private static readonly Vector3 RoomSunAngles = new(-44f, 148f, 0f);
    private static readonly Vector3 RoomSunBack = Basis.FromEuler(RoomSunAngles * (Mathf.Pi / 180f)).Z;

    private static float RoomWindowWidth(float span) => span / 20f * 0.70f;

    internal static (Vector2 NearLeft, Vector2 NearRight, Vector2 FarLeft, Vector2 FarRight) RoomWindowProjection(
        Rect2 bounds, float fraction)
    {
        Vector2 window = bounds.Position + new Vector2(bounds.Size.X * fraction, 2.5f / DepthScale);
        Vector2 halfWidth = Vector2.Right * (RoomWindowWidth(bounds.Size.X) * 0.5f + 1.2f);
        Vector2 travel = new Vector2(-RoomSunBack.X, -RoomSunBack.Z / DepthScale) / RoomSunBack.Y;
        Vector2 near = window + travel * (RoomWindowSill - 2f);
        Vector2 far = window + travel * (RoomWindowLintel + 2f);
        return (near - halfWidth, near + halfWidth, far - halfWidth, far + halfWidth);
    }

    private const string RoomWindowFloorShader = """
        shader_type spatial;
        render_mode unshaded, blend_mix, cull_disabled, depth_draw_never;

        uniform float daylight;
        uniform vec4 window_color : source_color = vec4(1.0, 0.84, 0.59, 1.0);

        void fragment() {
            float edges = smoothstep(0.00, 0.20, min(UV.x, 1.0 - UV.x));
            float ends = smoothstep(0.00, 0.20, min(UV.y, 1.0 - UV.y));
            float mullion = smoothstep(0.014, 0.078, abs(UV.x - 0.5));
            ALBEDO = window_color.rgb;
            ALPHA = daylight * edges * ends * mix(0.28, 1.0, mullion) * 0.25;
        }
        """;

    private Vector2 _roomWorkplace;
    private StandardMaterial3D? _roomPanes;
    private Shader? _roomWindowFloorShader;
    private ShaderMaterial? _roomWindowFloorMaterial;
    private MeshInstance3D? _roomWindowFloor;

    private void AddRoomWindowFloor(Rect2 bounds)
    {
        var pools = FieldSurface();
        // Project the sill and lintel along the same rays as the directional room light.
        foreach (float fraction in RoomWindowFractions)
        {
            var (nearLeft, nearRight, farLeft, farRight) = RoomWindowProjection(bounds, fraction);

            // Project the horizontal cross rail as a gap in the same mesh.
            Stripe(0f, .466f);
            Stripe(.534f, 1f);

            void Stripe(float bottom, float top)
            {
                Vector2 a = nearLeft.Lerp(farLeft, bottom), b = nearRight.Lerp(farRight, bottom);
                Vector2 c = nearLeft.Lerp(farLeft, top), d = nearRight.Lerp(farRight, top);
                Vertex(a, 0f, bottom);
                Vertex(b, 1f, bottom);
                Vertex(c, 0f, top);
                Vertex(c, 0f, top);
                Vertex(b, 1f, bottom);
                Vertex(d, 1f, top);
            }
        }

        _roomWindowFloorShader ??= new Shader { Code = RoomWindowFloorShader };
        _roomWindowFloorMaterial ??= new ShaderMaterial { Shader = _roomWindowFloorShader };
        _roomWindowFloor = new MeshInstance3D
        {
            Mesh = FinishFieldSurface(pools, _roomWindowFloorMaterial),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        };
        _fortifications.AddChild(_roomWindowFloor);

        void Vertex(Vector2 at, float u, float v)
        {
            pools.SetUV(new Vector2(u, v));
            pools.AddVertex(Spatial(at, 0.035f));
        }
    }

    private void GradeRoomWindow(OmniLight3D lamp, float daylight)
    {
        // The window above the keeper doubles as reflected lamplight at
        // night. Reuse the same three small sources on every graphics tier.
        Vector2 sill = new(lamp.Position.X, lamp.Position.Z / DepthScale);
        float work = 1f - Mathf.SmoothStep(28f, 72f, sill.DistanceTo(_roomWorkplace));
        Color night = new Color("#8ba4cc").Lerp(new Color("#ffb66e"), work);
        lamp.LightColor = night.Lerp(new Color("#f4dfb3"), daylight);
        lamp.LightEnergy = Mathf.Lerp(.18f + .58f * work, .53f, daylight);
    }

    private void GradeRoomWindowFloor(float daylight)
    {
        if (_roomPanes != null)
        {
            _roomPanes.Emission = new Color("#6d99c5").Lerp(new Color("#ffdc9e"), daylight);
            _roomPanes.EmissionEnergyMultiplier = Mathf.Lerp(.58f, .90f, daylight);
        }
        if (_roomWindowFloor is { } floor)
        {
            floor.Visible = daylight > 0f;
            if (floor.Visible)
            {
                _roomWindowFloorMaterial!.SetShaderParameter("daylight", daylight);
            }
        }
    }
}
