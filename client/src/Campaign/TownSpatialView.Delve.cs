using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // Keep the posts in the doorway's local frame. All variants occupy the
    // same picking volume, including after the world refills the site.
    internal enum Threshold { Found, Entered, Spent }

    private readonly Dictionary<Threshold, ArrayMesh> _thresholds = new();

    internal MeshInstance3D AddDelveThreshold(Node3D model)
    {
        // Keep the door at the foot of the building, with room for the
        // visitor between the two posts even on a road that runs across it.
        float turn = Mathf.AngleDifference(model.Rotation.Y, Mathf.DegToRad(_baseCameraYaw)) * .72f;
        var entrance = new MeshInstance3D
        {
            Mesh = DelveThreshold(Threshold.Found),
            Position = new Basis(Vector3.Up, turn) * new Vector3(0, 0, 7.5f),
            Rotation = Vector3.Up * turn,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        model.AddChild(entrance);
        return entrance;
    }

    internal ArrayMesh DelveThreshold(Threshold state)
    {
        if (_thresholds.TryGetValue(state, out var cached)) return cached;
        using var posts = FieldSurface();
        using var glass = FieldSurface();
        posts.SetSmoothGroup(uint.MaxValue);
        glass.SetSmoothGroup(uint.MaxValue);
        Color wood = new("#97492c"), stone = new("#71658a"), copper = new("#dc9f48");
        Color knot = new("#ff853b");
        bool spent = state == Threshold.Spent;
        for (int side = -1; side <= 1; side += 2)
        {
            float x = side * 11f;
            RackBox(posts, new(x, 0, 0), new(6, 4, 6), stone);
            RackBox(posts, new(x, 6, 0), new(2.5f, 9, 2.5f), wood);
            RackBox(posts, new(x, 10, 0), new(5, 1.5f, 5), copper);
            RackBox(posts, new(x, 15, 0), new(6, 1.5f, 6), stone);
            RackBox(posts, new(x, 16.3f, 0), new(3, 1.5f, 3), copper);
            if (spent)
            {
                RackBox(posts, new(x, 12.6f, 0), new(3, 4, 3), wood);
                RackBox(posts, new(0, 7, 2 * side), new(29, 2.8f, 1.8f), copper, side * .42f);
                continue;
            }

            bool returning = state == Threshold.Entered;
            RackBox(glass, new(x, 12.5f, 0), new(4, 4, 4), returning ? new("#ffbf55") : new("#5df9e3"));
            RackBox(glass, new(x, 12.5f, 2), new(1.6f, 3.4f, 1), new("#fffbd1"));
            if (returning)
            {
                RackBox(glass, new(x, 8, 1.6f), new(6, 2, 2), knot);
                RackBox(glass, new(x - 2, 5.4f, 2), new(2.6f, 6, 1), knot, -.4f);
            }
        }
        if (spent)
            RackBox(glass, new(0, 7, 3.1f), new(5, 5, 1), knot, Mathf.Pi / 4);
        posts.GenerateNormals();
        posts.Index();
        var mesh = FinishFieldSurface(posts, RackMaterial(.4f));
        glass.GenerateNormals();
        glass.Index();
        glass.SetMaterial(new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        });
        glass.Commit(mesh);
        _thresholds.Add(state, mesh);
        return mesh;
    }
}
