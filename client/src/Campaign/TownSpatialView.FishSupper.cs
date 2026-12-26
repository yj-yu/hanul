using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private enum SupperPose { Basket, Carry, Table }

    private sealed record SupperModel(MeshInstance3D Root, SupperPose Pose, int Count,
        MeshInstance3D? Steam, OmniLight3D? Lamp);

    private SupperModel? _fishSupper;

    // Rebuild only when a batch changes hands. Present() owns and clears the street nodes.
    internal void ShowFishSupper(Vector2? at, int count, bool carried, bool left, float time, bool waiting = false)
    {
        if (_fishSupper is { } old && !AttachedToField(old.Root)) _fishSupper = null;
        if (at is not { } foot)
        {
            _fishSupper?.Root.Hide();
            return;
        }

        count = Mathf.Clamp(count, 0, 3);
        SupperPose pose = count == 0 ? SupperPose.Basket : carried ? SupperPose.Carry
            : waiting ? SupperPose.Basket : SupperPose.Table;
        if (_fishSupper is not { } supper || supper.Pose != pose || supper.Count != count)
        {
            if (_fishSupper is { } previous)
            {
                _fortifications.RemoveChild(previous.Root);
                previous.Root.QueueFree();
            }
            _fishSupper = supper = BuildFishSupper(pose, count);
        }
        supper.Root.Show();
        if (pose == SupperPose.Carry)
        {
            // Follow the same hand across camera orbits as the actor's directional sprite.
            // Keep the open basket level and just in front of the torso in camera depth.
            Basis camera = _camera.Basis;
            supper.Root.Position = SpriteOrigin(foot) + camera.X * (left ? -3.1f : 3.1f)
                + camera.Y * 3.6f + camera.Z * 3.5f;
            supper.Root.Rotation = Vector3.Up * Mathf.Atan2(camera.Z.X, camera.Z.Z);
            return;
        }

        supper.Root.Position = GroundSpatial(foot);
        if (supper.Lamp is { } lamp) lamp.Visible = _lanternEmitting && !GameOptions.LowGraphics;
        if (supper.Steam is { } steam)
        {
            float phase = UiFx.Still || GameOptions.LowGraphics ? 0f : time * 2.6f;
            steam.Position = new Vector3(-6.8f + 0.6f * Mathf.Sin(phase), 9f + 0.65f * Mathf.Sin(phase * 1.4f), 2.7f);
        }
    }

    private SupperModel BuildFishSupper(SupperPose pose, int count)
    {
        bool table = pose == SupperPose.Table;
        bool carried = pose == SupperPose.Carry;
        using var mesh = FieldSurface();
        using var glow = FieldSurface();
        if (table) MakeFishTable(mesh, glow, count);
        WeaveFishBasket(mesh, table ? new Vector3(-15, 0, 3) : Vector3.Zero,
            table ? 0 : count, carried, table ? 0.73f : carried ? 0.91f : 1.16f);
        mesh.GenerateNormals();
        ArrayMesh body = FinishFieldSurface(mesh, RackMaterial(table ? 0.16f : 0.12f));
        if (table)
        {
            glow.GenerateNormals();
            glow.SetMaterial(RackMaterial(0.86f));
            glow.Commit(body);
        }
        var root = new MeshInstance3D { Name = "CarpSupper", Mesh = body };
        _fortifications.AddChild(root);
        if (!carried)
        {
            root.AddChild(new MeshInstance3D
            {
                Mesh = _contactMesh,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Scale = table ? new Vector3(3.3f, 1f, 2.45f) : new Vector3(1.55f, 1f, 1.45f),
                Position = Vector3.Up * (Deck + 0.15f),
            });
        }

        MeshInstance3D? steam = null;
        OmniLight3D? lamp = null;
        if (table)
        {
            using var wisps = FieldSurface();
            for (int i = 0; i < 4; i++)
                RackBox(wisps, new((i & 1) * 0.8f, i * 1.35f, 0), new(1.1f, 1.6f, 1.1f), Colors.White);
            wisps.GenerateNormals();
            steam = new MeshInstance3D
            {
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Mesh = FinishFieldSurface(wisps, new StandardMaterial3D
                {
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    AlbedoColor = new Color(1f, 0.93f, 0.80f, 0.46f),
                }),
            };
            root.AddChild(steam);
            if (!GameOptions.LowGraphics)
            {
                lamp = new OmniLight3D
                {
                    Position = new Vector3(-7f, 10f, -8f),
                    LightColor = new Color("#ffad65"), LightEnergy = 1.12f, OmniRange = 38f,
                    ShadowEnabled = false, Visible = false,
                };
                root.AddChild(lamp);
            }
        }
        return new SupperModel(root, pose, count, steam, lamp);
    }

    // The red carp knot stays on the rim after the last portion is gone.
    private static void WeaveFishBasket(SurfaceTool mesh, Vector3 p, int count, bool carried, float scale)
    {
        Color gold = new("#cf9848"), straw = new("#e2bf80"), reed = new("#925231"), ink = new("#35262b");
        Vector3 Edge(int i, float y, float r)
        {
            float a = Mathf.Tau * i / 8f;
            return p + scale * new Vector3(Mathf.Cos(a) * r * 6.9f, y, Mathf.Sin(a) * r * 4.6f);
        }
        for (int i = 0; i < 8; i++)
        {
            void Band(float y, float r, float h, float top, Color c) =>
                ColoredQuad(mesh, Edge(i, y, r), Edge(i + 1, y, r), Edge(i, h, top), Edge(i + 1, h, top), c);
            Band(0f, 0f, 0f, 0.71f, ink);
            Band(0f, 0.71f, 0.8f, 0.76f, reed);
            Band(0.8f, 0.76f, 1.7f, 0.84f, (i & 1) == 0 ? gold : reed);
            Band(1.7f, 0.84f, 2.5f, 0.92f, (i & 1) == 0 ? reed : gold);
            Band(2.5f, 0.92f, 3.2f, 1f, ink);
            Band(3.2f, 1f, 4f, 1f, gold);
            Band(4f, 1f, 4f, 0.81f, straw);
            Band(4f, 0.81f, 0f, 0.58f, new Color("#875038"));
        }
        void Box(float x, float y, float z, float w, float h, float d, Color color, float turn = 0f) =>
            RackBox(mesh, p + scale * new Vector3(x, y, z), scale * new Vector3(w, h, d), color, turn);
        for (int i = 0; i < count; i++)
        {
            float x = (i - (count - 1) * 0.5f) * 3.45f;
            float y = 6.5f - (i & 1);
            var blue = new Color("#245769");
            Box(x, y - 1.85f, 0, 3f, 5.9f, 2.5f, new Color("#91bbb6"), -x * 0.05f);
            Box(x - 1f, y - 1.5f, 0, 1.1f, 4.4f, 2.7f, blue, -x * 0.05f);
            Box(x + 0.55f, y, 0, 1.35f, 1.35f, 2.8f, ink);
            Box(x, y + 0.85f, 0, 2.4f, 0.8f, 2.6f, new Color("#e3e3bf"));
        }
        var silk = new Color("#c74730");
        float knot = carried ? 3.6f : 9.1f;
        if (!carried) Box(-5.4f, 5, 0, 1, 10, 1, gold);
        Box(-4.8f, knot, 1.3f, 4.7f, 3.1f, 2.2f, silk);
        Box(-6f, knot, 1.3f, 1.5f, 1.6f, 2.6f, straw);
        Box(-5.7f, knot + 0.1f, 1.3f, 0.85f, 0.85f, 2.9f, ink);
        for (int side = -1; side <= 1; side += 2)
            Box(-1.7f, knot + side, 1.3f, 2.9f, 1.3f, 1.5f, silk, side * 0.52f);
    }

    private static void MakeFishTable(SurfaceTool mesh, SurfaceTool glow, int count)
    {
        Color ink = new("#362536"), red = new("#a33926"), rim = new("#efa950"), ivory = new("#fff3cd");
        void Box(float x, float y, float z, float w, float h, float d, Color color, float turn = 0f) =>
            RackBox(mesh, new(x, y, z), new(w, h, d), color, turn);
        for (int side = -1; side <= 1; side += 2)
        {
            Box(side * 8, 2.1f, 0, 2, 4.6f, 10, red);
            Box(side * 8, 0.35f, 0, 2.8f, 1.1f, 11, ink);
        }
        Box(0, 3.5f, 0, 20, 2, 13, ink);
        Box(0, 4.6f, 0, 21, 1, 14, rim);
        Box(0, 5.2f, 0, 21, 0.75f, 14, red);
        Box(2.8f, 5.75f, 0, 13, 0.55f, 11, new Color("#22525a"));
        Box(2.8f, 6.12f, 0, 12, 0.35f, 10, new Color("#acd6b8"));
        for (int i = 0; i < count; i++)
        {
            float z = (i - (count - 1) * 0.5f) * 3.2f;
            Box(2, 6.92f, z, 7.8f, 1.45f, 2.5f, new Color("#e17326"));
            Box(-0.7f, 7.6f, z, 1.1f, 0.55f, 1.1f, ink);
            for (int side = -1; side <= 1; side += 2)
            {
                Box(3f + side, 7.6f, z, 0.88f, 0.65f, 2.4f, ivory);
                Box(6.6f, 6.75f, z + side * 0.7f, 2.5f, 1f, 1.1f, rim);
            }
        }
        for (int i = 0; i < Math.Min(2, count); i++)
        {
            float z = i == 0 ? 2.7f : -3.1f;
            Box(-6.75f, 6, z, 3.7f, 1.2f, 3.7f, ink);
            Box(-6.75f, 7, z, 5.3f, 1.5f, 4.6f, new Color("#599e98"));
            Box(-6.75f, 8, z, 4.2f, 1.3f, 3.8f, ivory);
        }
        // Clay brazier, charcoal and a lantern behind the low table.
        Box(15, 1.5f, 0, 6, 3.5f, 6, ink);
        Box(15, 3, 0, 8, 1.7f, 8, new Color("#8f503d"));
        Box(15, 4, 0, 7, 1, 7, ink);
        for (int i = -1; i <= 1; i++)
            RackBox(glow, new(15f + i * 1.9f, 4.7f, i), new(1.5f, 1.6f, 2.6f), i == 0 ? rim : red);
        Box(-7, 4, -8, 1.7f, 8.5f, 1.7f, ink);
        Box(-7, 7, -8, 5.5f, 1.2f, 5.5f, red);
        RackBox(glow, new(-7, 9.6f, -8), new(4.8f, 4.7f, 4.8f), new Color("#ffbd52"));
        Box(-7, 12.4f, -8, 6, 1.4f, 6, ink);
        Box(-7, 13.4f, -8, 2, 1.4f, 2, rim);
    }
}
