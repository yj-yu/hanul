using Godot;

namespace Hanul.Client.Campaign;

// Both renderers use the same stroke. The head rises first, then the tail
// follows the arc. The still pose keeps its height and heading on the road.
internal readonly record struct CarpStroke(float Rise, float Pitch, float Yaw, float Sweep)
{
    internal static CarpStroke At(float time, bool still)
    {
        if (still) return default;
        float phase = time * 3.8f;
        float lift = Mathf.Max(0, Mathf.Sin(phase));
        float beat = time * 10.5f;
        return new(6f * lift * lift, 0.5f * lift * Mathf.Cos(phase),
            0.08f * Mathf.Sin(beat), 0.55f * Mathf.Sin(beat - 1.4f));
    }
}

internal sealed partial class TownSpatialView
{
    private sealed record CarpSpirit(MeshInstance3D Body, MeshInstance3D Tail, MeshInstance3D Spray);
    private CarpSpirit? _carpSpirit;

    internal void ShowCarpSpirit(Vector2? feet, Vector2 direction, float time, bool still)
    {
        if (feet is not { } at || direction.IsZeroApprox())
        {
            _carpSpirit?.Body.Hide();
            return;
        }
        CarpSpirit fish = _carpSpirit ??= BuildCarpSpirit();
        var stroke = CarpStroke.At(time, still);
        fish.Body.Position = GroundActorSpatial(at, 9f + stroke.Rise);
        fish.Body.Rotation = new Vector3(stroke.Yaw, TravelYaw(direction) + stroke.Yaw, stroke.Pitch);
        fish.Tail.Rotation = new Vector3(0, stroke.Sweep, -stroke.Pitch * 0.7f);
        fish.Spray.Visible = !still;
        fish.Spray.Position = new Vector3(-8f - stroke.Rise * 0.45f, -2f - stroke.Rise * 0.7f, 0);
        fish.Body.Show();
        AddContact(at, field: true, scale: 0.73f - stroke.Rise * 0.035f);
    }

    private CarpSpirit BuildCarpSpirit()
    {
        Color silk = new("#fff2cb"), red = new("#eb3c22"), wine = new("#912529");
        Color gold = new("#ffb52e"), ink = new("#281a2d"), light = new("#fffabe");
        using var body = FieldSurface();
        // +X is the nose. Step down the spine in pixels to leave a narrow
        // wrist for the forked tail and a patch of ivory behind the red cap.
        RackBox(body, new(-4, 0, 0), new(3, 3, 3), red);
        RackBox(body, new(-2, 0, 0), new(3, 4.5f, 4.5f), gold);
        RackBox(body, new(0, 0, 0), new(4, 6, 5.6f), red);
        RackBox(body, new(2.7f, 0, 0), new(3.5f, 6.3f, 6), silk);
        RackBox(body, new(4.5f, 0, 0), new(3, 5, 5), red);
        RackBox(body, new(6.2f, -0.5f, 0), new(1.6f, 2.8f, 3.5f), gold);
        RackBox(body, new(4.5f, 2.6f, 0), new(2.8f, 1.8f, 3.6f), red);
        RackBox(body, new(3, -2.6f, 0), new(5, 1.25f, 4), gold);
        RackBox(body, new(-1, 3, 0), new(4, 1.7f, 1.2f), wine, 0.2f);
        RackBox(body, new(-1, 3.9f, 0), new(4, 0.9f, 1.3f), gold, 0.2f);
        for (int side = -1; side <= 1; side += 2)
        {
            RackBox(body, new(4.5f, 1.1f, side * 2.6f), new(2.4f, 2.6f, 1.5f), silk);
            RackBox(body, new(4.7f, 1.4f, side * 3f), new(1.3f, 1.6f, 1.3f), ink);
            RackBox(body, new(0, -0.8f, side * 3.4f), new(4, 1.25f, 2.6f), wine, 0.35f);
            RackBox(body, new(-1, -0.9f, side * 4.5f), new(3, 1, 2), gold, 0.35f);
        }
        // Mount on the viewport like other travellers, outside the scenery
        // cleared on each new field. Reuse the three batches between walks.
        var trunk = Part(body, _viewport, 0.33f);
        using var tail = FieldSurface();
        RackBox(tail, new(-1, 0, 0), new(3, 2.4f, 2.6f), silk);
        for (int side = -1; side <= 1; side += 2)
        {
            RackBox(tail, new(-3, side * 1.2f, side * 0.7f), new(4, 2.5f, 2), red, -side * 0.46f);
            RackBox(tail, new(-5, side * 2.2f, side * 1.2f), new(2.4f, 1.8f, 2), gold, -side * 0.46f);
        }
        var fin = Part(tail, trunk, 0.35f);
        fin.Position = Vector3.Left * 5f;
        using var spray = FieldSurface();
        RackBox(spray, new(-4, -1, 2), Vector3.One * 1.25f, light);
        RackBox(spray, new(-6, 1, -2), Vector3.One, gold);
        RackBox(spray, new(-9, -1, 0), Vector3.One * 0.85f, light);
        return new CarpSpirit(trunk, fin, Part(spray, trunk, 0.94f));

        static MeshInstance3D Part(SurfaceTool mesh, Node parent, float emission)
        {
            mesh.GenerateNormals();
            var node = new MeshInstance3D
            {
                Mesh = FinishFieldSurface(mesh, RackMaterial(emission)),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            parent.AddChild(node);
            return node;
        }
    }
}
