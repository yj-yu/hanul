using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // The site point is the foot of the stair. Keep the open bay facing the
    // original approach when the player orbits the camera.
    internal Node3D AddShardPavilion(Vector2 feet, uint seed)
    {
        var site = new Node3D
        {
            Position = GroundSpatial(feet),
            Rotation = Vector3.Up * (Mathf.DegToRad(_baseCameraYaw) + 0.12f),
            Visible = false,
        };
        _fortifications.AddChild(site);
        using var frame = FieldSurface();
        using var lights = FieldSurface();
        using var stars = FieldSurface();
        Color ink = new("#282638"), jade = new("#136262"), gilt = new("#e4ac4c");
        Color red = new("#bd3c30"), cinnabar = new("#89302a"), stone = new("#ae9f8a");
        Color blue = new("#38d6ff"), white = new("#e0fcff");
        void Block(float x, float y, float z, float w, float h, float d, Color color) =>
            RackBox(frame, new(x, y, z), new(w, h, d), color);

        // A broad stone plinth, sockets and four ranks of stairs.
        site.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new(46, 7, 34), Material = SiteMasonry(new("#847e75")) },
            Position = new(0, 1, -29),
        });
        Block(0, 4.9f, -29, 47, 1.1f, 35, stone);
        Block(0, 5.8f, -30, 40, 1, 27, cinnabar);
        for (int i = 0; i < 4; i++)
        {
            float top = (i + 1) * 1.36f;
            Block(0, top / 2 - 0.5f, -2.5f - 2.6f * i, 21 - i, top + 1, 2.7f, stone.Darkened(i % 2 * 0.09f));
        }
        foreach (int side in new[] { -1, 1 })
        {
            foreach (int z in new[] { -41, -19 })
            foreach (float x in new[] { 18f * side, 8f * side })
            {
                Block(x, 7, z, 4, 2.4f, 4, stone);
                Block(x, 16, z, 2.6f, 17, 2.6f, red);
                Block(x, 9, z, 3, 1, 3, gilt);
                Block(x, 22, z, 3.5f, 1, 3.5f, gilt);
                Block(x, 23, z, 5, 1.5f, 5, jade);
                Block(x, 24.5f, z, 7, 1.5f, 7, cinnabar);
            }
            Block(18 * side, 25, -30, 3, 2, 28, jade);
            Block(0, 25, -30 + side * 11, 45, 2, 3, jade);
            Block(0, 26.3f, -30 + side * 11, 46, 0.7f, 3.5f, gilt);
            Block(19 * side, 10, -30, 1.5f, 1.3f, 22, red);
            for (int i = 0; i < 5; i++)
                Block(19 * side, 8, -38 + i * 4, 1, 4, 1, cinnabar);
            // Suspended silk lamps, attached to the upturned eaves.
            float lamp = side * 21;
            Block(lamp, 25, -16, 0.9f, 7, 0.9f, ink);
            Block(lamp, 22.2f, -16, 4.8f, 1.3f, 4.8f, ink);
            RackBox(lights, new(lamp, 19, -16), new(4.5f, 5.4f, 4.5f), new("#ff7327"));
            RackBox(lights, new(lamp, 19, -16), new(4.7f, 2.9f, 4.7f), new("#ffe38e"));
            Block(lamp, 16, -16, 4.7f, 1, 4.7f, ink);
            Block(lamp, 14.5f, -16, 1.1f, 3, 1.1f, red);
            // Small gilded birds at either end of the ridge.
            Block(24 * side, 39, -30, 4, 3, 3, jade);
            Block(25 * side, 41, -30, 2, 2, 2, gilt);
            Block(27 * side, 42, -30, 2, 1, 1, gilt);
            Block(side * 8, 19, -17.4f, 3, 4, 1, ink);
            RackBox(stars, new(side * 8, 19, -16.7f), new(2.1f, 3, 1.1f), blue);
        }
        var tiles = RoofMaterial(_siteStoneShader!, new("#235955"), "curved_tile");
        site.AddChild(new MeshInstance3D
        {
            Mesh = GateRoof(27, tiles),
            Position = new(0, 6, -30),
            Scale = new(1, 0.75f, 0.87f),
        });
        Block(0, 38.5f, -30, 53, 2, 3, jade);
        Block(0, 39.7f, -30, 46, 0.7f, 1.6f, gilt);
        Block(0, 40.6f, -30, 5, 1.8f, 4, ink);
        Block(0, 41.8f, -30, 4, 1, 3, gilt);

        // An offering cup at the front, echoed by a star over the ridge after a visit.
        Block(0, 5.7f, -12, 11, 1.2f, 9, ink);
        Block(0, 7.5f, -12, 7, 3, 6, jade);
        Block(0, 9.3f, -12, 9, 1, 8, gilt);
        Block(0, 10, -12, 7, 1, 6, ink);
        Crystal(lights, new(0, 17, -12), 4.8f, 7);
        Crystal(stars, new(0, 46, -30), 2.7f, 4);
        frame.GenerateNormals();
        site.AddChild(new MeshInstance3D { Mesh = FinishFieldSurface(frame, RackMaterial(0.16f)) });
        var silk = FabricMaterial();
        silk.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
        site.AddChild(new MeshInstance3D { Name = "StarOffering", Mesh = FinishFieldSurface(lights, silk) });
        site.AddChild(new MeshInstance3D { Name = "Awakened", Visible = false, Mesh = FinishFieldSurface(stars, silk) });
        return site;

        void Crystal(SurfaceTool mesh, Vector3 centre, float radius, float height)
        {
            float angle = (seed % 11) * 0.06f;
            Vector3 Ring(int i) => centre + (Vector3.Back * radius).Rotated(Vector3.Up, angle + i * Mathf.Tau / 6);
            for (int i = 0; i < 6; i++)
            {
                mesh.SetColor(i % 2 == 0 ? white : blue);
                mesh.AddVertex(Ring(i));
                mesh.AddVertex(Ring(i + 1));
                mesh.AddVertex(centre + Vector3.Up * height);
                mesh.SetColor(i % 2 == 0 ? new Color("#2878dd") : new Color("#44baff"));
                mesh.AddVertex(Ring(i + 1));
                mesh.AddVertex(Ring(i));
                mesh.AddVertex(centre - Vector3.Up * height);
            }
        }
    }
}
