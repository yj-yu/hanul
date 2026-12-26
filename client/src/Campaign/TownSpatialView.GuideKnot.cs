using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private MeshInstance3D? _guideKnot;

    // The staff passes from the guide's hand into the earth. PresentField
    // removes the whole field, including this node, when the traveller leaves.
    internal void ShowGuideKnot(Vector2? feet, bool planted, bool left, float time)
    {
        if (_guideKnot is { } previous && !AttachedToField(previous)) _guideKnot = null;
        if (feet is not { } at)
        {
            _guideKnot?.Hide();
            return;
        }
        if (_guideKnot == null)
        {
            _guideKnot = new MeshInstance3D { Name = "CarpKnot", Mesh = BuildGuideKnot() };
            _fortifications.AddChild(_guideKnot);
        }

        Basis camera = _camera.Basis;
        float yaw = Mathf.Atan2(camera.Z.X, camera.Z.Z);
        if (planted)
        {
            _guideKnot.Position = GroundActorSpatial(at);
            AddContact(at, field: true, scale: 0.32f);
            // Keep some of the field's bearing as the camera turns without
            // letting the two-sided knot disappear edge-on.
            yaw -= 0.55f * Mathf.Sin(yaw - Mathf.DegToRad(_baseCameraYaw));
        }
        else
        {
            // Keep the silk outside the face of the directional sprite.
            _guideKnot.Position = SpriteOrigin(at) + camera.X * (left ? -5f : 5f)
                + camera.Y * 1.2f + camera.Z * 0.5f;
        }
        if (!UiFx.Still && !GameOptions.LowGraphics) yaw += 0.12f * Mathf.Sin(time * 2.1f);
        _guideKnot.Rotation = Vector3.Up * (left ? yaw + Mathf.Pi : yaw);
        _guideKnot.Show();
    }

    private static ArrayMesh BuildGuideKnot()
    {
        using var mesh = FieldSurface();
        void Box(float x, float y, float w, float h, float d, Color tint, float turn = 0f) =>
            RackBox(mesh, new(x, y, 0f), new(w, h, d), tint, turn);

        Color cane = new("#c7964a"), joint = new("#68452f"), ink = new("#35262b");
        Color silk = new("#c74730"), gold = new("#efa950"), thread = new("#ffe1a0");
        Box(0, 10, 1.45f, 21, 1.45f, cane);
        Box(0, 1, 1.7f, 3, 1.7f, joint);
        Box(0, 8, 1.8f, 3, 1.8f, joint);
        Box(0, 20.5f, 2.2f, 1.3f, 2.2f, gold);

        // Red cord from the family's basket, wrapped round the bamboo.
        Box(0, 15, 2, 5, 2, silk);
        Box(0, 14, 2.3f, 1.1f, 2.3f, thread, 0.36f);
        Box(1.5f, 12.5f, 1.3f, 4, 1.25f, silk, 0.55f);
        Box(2.7f, 10.7f, 1.55f, 1.55f, 1.55f, gold);

        // Raised rim, eye and twin tails read on both faces, even at rest.
        Box(4.1f, 17, 7, 4.5f, 1.85f, silk);
        Box(4.2f, 19.2f, 3.6f, 1.3f, 1.45f, silk);
        Box(4.3f, 15.2f, 5.1f, 1.35f, 2.06f, gold);
        Box(1, 17, 1.25f, 5.2f, 2.2f, gold);
        Box(3.2f, 17.6f, 2.55f, 2.55f, 2.1f, thread);
        Box(3.1f, 17.6f, 1.3f, 1.3f, 2.4f, ink);
        for (int side = -1; side <= 1; side += 2)
            Box(8.55f, 17 + side * 1.25f, 4.5f, 1.9f, 1.35f, silk, side * 0.5f);

        mesh.GenerateNormals();
        return FinishFieldSurface(mesh, RackMaterial(0.14f));
    }
}
