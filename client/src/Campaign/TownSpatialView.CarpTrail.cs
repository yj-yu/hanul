using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private sealed record CarpPost(MeshInstance3D Knot, MeshInstance3D Board);
    private readonly CarpPost?[] _carpPosts = new CarpPost?[2];
    private ArrayMesh? _carpCane, _carpPointer, _carpBarrier;

    // One at the arrival road, one at the fork. Both use the guide's basket knot.
    internal void ShowCarpTrail(Vector2? feet, Vector2 direction, bool blocked, int slot = 0)
    {
        ref CarpPost? post = ref _carpPosts[slot];
        if (post != null && !AttachedToField(post.Knot)) post = null;
        if (feet is not { } at || direction.IsZeroApprox())
        {
            post?.Knot.Hide();
            return;
        }
        if (post == null)
        {
            var knot = new MeshInstance3D
            {
                Name = $"CarpTrail{slot}",
                Mesh = _carpCane ??= BuildGuideKnot(),
                Scale = new Vector3(1f, 1.12f, 1f),
            };
            var board = new MeshInstance3D { Name = "CedarBoard" };
            _fortifications.AddChild(knot);
            knot.AddChild(board);
            post = new CarpPost(knot, board);
        }

        // The silk and crossed bars stay readable edge-on. Counter-rotate the
        // open pointer so its nose stays on the road through every orbit.
        Vector3 eye = _camera.Basis.Z;
        float yaw = Mathf.Atan2(eye.X, eye.Z);
        yaw -= 0.55f * Mathf.Sin(yaw - Mathf.DegToRad(_baseCameraYaw));
        post.Knot.Position = GroundActorSpatial(at);
        post.Knot.Rotation = Vector3.Up * yaw;
        post.Board.Rotation = Vector3.Up * (blocked ? 0f : TravelYaw(direction) - yaw);
        var mesh = blocked
            ? _carpBarrier ??= BuildCarpBoard(true)
            : _carpPointer ??= BuildCarpBoard(false);
        if (post.Board.Mesh != mesh) post.Board.Mesh = mesh;
        post.Knot.Show();
        AddContact(at, field: true, scale: 0.56f);
    }

    private static ArrayMesh BuildCarpBoard(bool blocked)
    {
        using var mesh = FieldSurface();
        void Wood(float x, float y, float w, float h, float d, Color tint, float angle = 0f) =>
            RackBox(mesh, new(x, y, 0f), new(w, h, d), tint, angle);
        Color bark = new("#482e26"), cedar = new("#b67940"), cut = new("#ffe1a0");
        Color silk = new("#c74730"), hem = new("#efa950");

        // Long red lappets bound around the post, with a short gold fringe.
        Wood(0, 6, 5, 2, 3, silk);
        Wood(-1.4f, 3.7f, 2.6f, 5.6f, 2.9f, silk, -0.14f);
        Wood(-1.75f, 1.5f, 2.8f, 1.1f, 3.1f, hem, -0.14f);
        Wood(1.7f, 4.7f, 2.5f, 4.3f, 2.8f, silk, 0.21f);
        Wood(2, 3, 2.7f, 1, 3, hem, 0.21f);
        if (blocked)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                float tilt = side * 0.55f;
                float depth = side > 0 ? 4f : 3f;
                Wood(0, 8, 21, 3.8f, depth, bark, tilt);
                Wood(0, 8, 19.5f, 2, depth + 0.2f, cut, tilt);
            }
            Wood(0, 8, 3.2f, 4, 4.6f, silk);
        }
        else
        {
            // Split tail and stepped nose cut through both the top and sides.
            Wood(-2.5f, 8.5f, 13, 4.6f, 4.6f, bark);
            Wood(-2.5f, 8.5f, 12, 2.5f, 4.9f, cedar);
            Wood(-2.5f, 10.8f, 12, 0.35f, 2.5f, cedar);
            for (int side = -1; side <= 1; side += 2)
                Wood(-10, 8.5f + side * 1.6f, 2, 1.4f, 4.6f, bark);
            Wood(5, 8.5f, 2, 8.4f, 9.6f, bark);
            Wood(7, 8.5f, 2, 7, 8, hem);
            Wood(9, 8.5f, 2, 5, 5.6f, cut);
            Wood(11, 8.5f, 2, 2.6f, 3.2f, cut);
        }
        mesh.GenerateNormals();
        return FinishFieldSurface(mesh, RackMaterial(0.24f));
    }
}
