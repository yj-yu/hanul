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

    private Vector2 _roomWorkplace;
    private StandardMaterial3D? _roomPanes;

    // The three openings share one slant and width. Invert the sill-to-lintel
    // projection in floor UVs so the cross rail can be finer than a light-map
    // texel. The floor and the framing in the back wall use the same rays.
    private static void ProjectRoomWindows(ShaderMaterial floor, Rect2 bounds)
    {
        var (left, right, far, _) = RoomWindowProjection(bounds, 0f);
        Vector2 offset = ((left + right) * .5f - bounds.Position) / bounds.Size;
        Vector2 reach = (far - left) / bounds.Size;
        var centres = RoomWindowFractions;
        floor.SetShaderParameter("pane_centres",
            new Vector3(centres[0] + offset.X, centres[1] + offset.X, centres[2] + offset.X));
        floor.SetShaderParameter("pane_span",
            new Vector4(offset.Y, 1f / reach.Y, reach.X, bounds.Size.X / (right.X - left.X)));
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
        // Moonlight crosses the same panes but leaves a much fainter print
        // than the daytime sun. Keep both inside the boards' single pass.
        _floorLight?.SetShaderParameter("window_color", new Color("#80ade0").Lerp(new Color("#ffd696"), daylight));
        _floorLight?.SetShaderParameter("daylight", Mathf.Lerp(.16f, 1f, daylight));
    }
}
