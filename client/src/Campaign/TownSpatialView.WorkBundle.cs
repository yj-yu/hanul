using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private MeshInstance3D? _workBundle;
    private readonly ArrayMesh?[] _bundleFolds = new ArrayMesh?[6];

    internal void HideWorkBundle()
    {
        if (_workBundle is not { Visible: true }) return;
        _workBundle.Hide();
        RefreshFieldPicture();
    }

    internal static float BundleHip(bool left) => left ? 6f : -6f;

    internal void ShowWorkBundle(Vector2 feet, int fold, bool home, bool carried, float hip, float lift, float scale = 1f)
    {
        if (_workBundle == null)
        {
            _workBundle = new MeshInstance3D { CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            _viewport.AddChild(_workBundle);
        }
        Transform3D pose;
        if (carried)
        {
            var camera = _camera.GlobalTransform.Basis;
            // Behind the walking sprite, clear of the sword at the hip.
            // Match its scale at the gate and indoors without growing the mesh cache.
            var grip = SpriteOrigin(feet) + scale * (camera.X * hip
                + camera.Y * (5.6f + lift) - camera.Z * 3.8f);
            pose = new(camera.Scaled(Vector3.One * (.78f * scale)) * new Basis(Vector3.Right, .25f), grip);
        }
        else
        {
            pose = FieldCartPose(feet, new Basis(Vector3.Up, home ? -.32f : .32f));
            AddContact(feet, field: true, scale: .72f);
        }
        var mesh = _bundleFolds[fold + (home ? 3 : 0)] ??= PackWorkBundle(fold, home);
        if (_workBundle.Visible && _workBundle.Mesh == mesh && _workBundle.Transform == pose) return;
        _workBundle.Transform = pose;
        _workBundle.Mesh = mesh;
        _workBundle.Show();
        RefreshFieldPicture();
    }

    internal static void DrawFlatWorkBundle(CanvasItem canvas, Vector2 foot, int fold, bool home,
        bool carried, float hip, float lift)
    {
        if (carried) foot += new Vector2(hip, -6 - lift);
        else canvas.DrawRect(new Rect2(foot - new Vector2(7, 1), new Vector2(14, 3)), new Color("#140f2588"));
        int tall = 4 + fold * 2;
        int half = 7 - fold;
        void Patch(int x, int y, int w, int h, string ink) =>
            canvas.DrawRect(new Rect2(foot.Round() + new Vector2(x, y), new Vector2(w, h)), new Color(ink));
        Patch(-half, -tall, 2 * half, tall, "#42243a");
        Patch(1 - half, 1 - tall, 2 * half - 2, tall - 2, "#c26038");
        if (fold < 2) Patch(-5, -tall - 1, 10, 2, "#b8d1e2");
        else Patch(-2, -tall - 2, 5, 2, "#ffd47c");
        Patch(-1, -tall, 2, tall, home ? "#5bf1d2" : "#ffc669");
    }

    // The unrolled cloth, turned edges, straps and knot share one material and one draw.
    private static ArrayMesh PackWorkBundle(int fold, bool home)
    {
        using var bag = FieldSurface();
        Color hem = new("#672d38"), cloth = new("#d46131"), lip = new("#ffac56");
        Color band = home ? new("#25d8bf") : new("#ffbc52");
        Color shine = home ? new("#b7fff1") : new("#fff0b2");
        float width = 14 - fold * 2, h = 2 + fold * 2;
        RackBox(bag, new(0, .7f, 0), new(width, 1.5f, 8), hem);
        RackBox(bag, new(0, 1 + h * .5f, 0), new(width - 1, h, 7), cloth);
        if (fold < 2)
        {
            RackBox(bag, new(0, h + 1.1f, 0), new(11, 1.6f, 4), new("#6a788c"));
            RackBox(bag, new(0, h + 2, 0), new(10, .45f, 1.4f), new("#d1e5ed"));
            RackBox(bag, new(-5, h + 2, 0), new(1.7f, 1.1f, 6), lip);
        }
        else
        {
            RackBox(bag, new(0, h + 1, 0), new(width - 3, 1.5f, 6), lip);
            RackBox(bag, new(-1.4f, 8.7f, 0), new(3.6f, 2.1f, 2.3f), band, -.42f);
            RackBox(bag, new(1.6f, 8.8f, 0), new(3.8f, 1.8f, 2.3f), shine, .54f);
        }
        RackBox(bag, new(0, 1 + h * .5f, 0), new(1.9f, h + 2, 8.6f), band);
        RackBox(bag, new(0, h + 2.2f, 0), new(2.2f, .65f, 7), shine);
        if (fold > 0) RackBox(bag, new(0, 3.5f, 0), new(width - .4f, 1.1f, 7.4f), lip);
        bag.GenerateNormals();
        return FinishFieldSurface(bag, RackMaterial(.56f));
    }
}
