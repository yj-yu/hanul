using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client;

public partial class BattleRelief
{
    private Node3D? _hamlets;
    private static ImageTexture? _hamletTiles;

    internal void PresentHamlets(Terrain terrain, Vector2[] houses, Vector2[] courts)
    {
        if (_hamlets is not null)
        {
            _viewport.RemoveChild(_hamlets);
            _hamlets.QueueFree();
            _hamlets = null;
        }

        if (houses.Length == 0)
        {
            return;
        }

        _hamlets = new Node3D();
        _viewport.AddChild(_hamlets);
        (string plaster, string roofing) = terrain switch
        {
            Terrain.Mountain or Terrain.Hills => ("#cab18c", "#677a89"),
            Terrain.Coast => ("#ede0b8", "#b47a66"),
            Terrain.River => ("#debe87", "#92905a"),
            Terrain.Steppe => ("#deba89", "#927e63"),
            _ => ("#e2cca3", "#a56f57"),
        };
        Mesh body = new BoxMesh { Material = Paint(plaster) };
        Mesh stone = new BoxMesh { Material = Paint("#918570") };
        Mesh beam = new BoxMesh { Material = Paint("#56402d") };
        Mesh window = new BoxMesh { Material = Paint("#d7ae6d") };
        Mesh roof = Gable(new Color(roofing));
        Mesh barnRoof = Gable(new Color(roofing).Darkened(0.15f));
        Mesh basin = new CylinderMesh { Height = 1f, RadialSegments = 10, Material = Paint("#a69e82") };
        Mesh water = new CylinderMesh { Height = 1f, RadialSegments = 10, Material = Paint("#335854") };
        Mesh tree = Crown("#788c56", 8, 5);
        Mesh grass = Crown("#82965b", 7, 4);
        Mesh barrel = new CylinderMesh { Height = 1f, RadialSegments = 8, Material = Paint("#8f623a") };
        Mesh stool = new BoxMesh { Material = Paint("#9b794d") };
        var batches = new Dictionary<Mesh, List<Transform3D>>();
        for (int i = 0; i < houses.Length; i++)
        {
            Vector2 foot = houses[i];
            Vector3 at = GroundPosition(foot, HeightAt(foot));
            bool storehouse = BattleHamletArt.IsStorehouse(foot, courts);
            float width = storehouse ? 38f : 29f + i % 3 * 2.5f;
            float floor = terrain == Terrain.Coast ? 4f : 2f;
            float baseY = storehouse ? 18f : 13f + i % 2 * 1.3f;
            float depth = storehouse ? 31f : 25f + i % 3 * 1.2f;
            float roofHeight = storehouse ? 10.5f : terrain == Terrain.Mountain ? 11f : 8.5f;
            float yaw = storehouse ? 0.04f : (i % 4 - 1.5f) * 0.115f;
            Basis orientation = new(Vector3.Up, yaw);

            void Fit(Mesh mesh, Vector3 offset, Vector3 scale) =>
                Place(mesh, at, offset, scale, orientation);
            Fit(stone, new Vector3(0f, floor * 0.5f, 0f), new Vector3(width + 3f, floor, depth + 3f));
            Fit(body, new Vector3(0f, baseY * 0.5f, 0f), new Vector3(width, baseY, depth));
            Fit(storehouse ? barnRoof : roof, new Vector3(0f, baseY, 0f), new Vector3(width + 7f, roofHeight, depth + 7f));
            Fit(beam, new Vector3(0f, baseY + roofHeight + 0.4f, 0f), new Vector3(width + 9f, 1.5f, 2f));
            Fit(beam, new Vector3(0f, 5.9f, depth * 0.5f + 0.4f), new Vector3(7.2f, 10.4f, 1.2f));
            Fit(stone, new Vector3(0f, 1.3f, depth * 0.5f + 2.8f), new Vector3(10.2f, 2.6f, 6.4f));
            Fit(beam, new Vector3(0f, baseY - 2.5f, depth * 0.5f + 0.3f), new Vector3(width, 1.4f, 1.7f));
            foreach (float sign in new[] { -1f, 1f })
            {
                Fit(beam, new Vector3(sign * (width * 0.5f - 1.1f), baseY * 0.5f, depth * 0.5f + 0.2f), new Vector3(1.6f, baseY, 1.4f));
                Fit(window, new Vector3(sign * width * 0.27f, baseY * 0.55f, depth * 0.5f + 0.4f), new Vector3(5.4f, 4.5f, 1f));
            }
        }

        foreach (Vector2 court in courts)
        {
            Vector3 at = GroundPosition(court, HeightAt(court));
            Place(basin, at, new Vector3(37f, 3f, -4f), new Vector3(15f, 6f, 15f));
            Place(water, at, new Vector3(37f, 6.05f, -4f), new Vector3(11.4f, 0.4f, 11.4f));
            Place(beam, at, new Vector3(37f, 14f, -4f), new Vector3(18f, 1.2f, 2.2f));
            Place(beam, at, new Vector3(29f, 9f, -4f), new Vector3(2f, 11f, 2f));
            Place(beam, at, new Vector3(45f, 9f, -4f), new Vector3(2f, 11f, 2f));

            Place(beam, at, new Vector3(-55f, 10f, -4f), new Vector3(4.4f, 20f, 4.4f));
            Place(tree, at, new Vector3(-55f, 24f, -4f), new Vector3(32f, 24f, 27f));
            Place(tree, at, new Vector3(-43f, 21f, -2f), new Vector3(17f, 14f, 15f));
            Place(grass, at, new Vector3(-62f, 3.4f, 3f), new Vector3(12f, 6.8f, 10f));
            Place(barrel, at, new Vector3(54f, 3.5f, 4f), new Vector3(7f, 7f, 7f));
            Place(barrel, at, new Vector3(63f, 2.7f, 6f), new Vector3(6f, 5.4f, 6f));
            Place(stool, at, new Vector3(-36f, 2.2f, 9f), new Vector3(14f, 4.4f, 5f));

            foreach (float sign in new[] { -1f, 1f })
            {
                float x = sign * 79f;
                Place(stone, at, new Vector3(x, 2.3f, 1.5f), new Vector3(3.8f, 4.6f, 26f));
                Place(beam, at, new Vector3(x, 7f, 1.5f), new Vector3(2.2f, 2f, 26f));
                Place(beam, at, new Vector3(x, 5.2f, -10.5f), new Vector3(2.5f, 10.4f, 2.5f));
                Place(beam, at, new Vector3(x, 5.2f, 13.5f), new Vector3(2.5f, 10.4f, 2.5f));
            }
        }

        void Place(Mesh mesh, Vector3 origin, Vector3 offset, Vector3 scale, Basis? rotated = null)
        {
            if (!batches.TryGetValue(mesh, out List<Transform3D>? instances))
            {
                instances = [];
                batches.Add(mesh, instances);
            }

            Basis alignment = rotated ?? Basis.Identity;
            instances.Add(new Transform3D(alignment.ScaledLocal(scale), origin + alignment * offset));
        }

        foreach ((Mesh mesh, List<Transform3D> instances) in batches)
        {
            var batch = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                Mesh = mesh,
                InstanceCount = instances.Count,
            };
            for (int i = 0; i < instances.Count; i++)
            {
                batch.SetInstanceTransform(i, instances[i]);
            }

            _hamlets.AddChild(new MultiMeshInstance3D
            {
                Multimesh = batch,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }

        RefreshTerrain();
    }

    private static Mesh Gable(Color hue)
    {
        using var mesh = new SurfaceTool();
        mesh.Begin(Mesh.PrimitiveType.Triangles);
        var paint = new StandardMaterial3D
        {
            AlbedoColor = hue,
            AlbedoTexture = _hamletTiles ??= PaintHamletTiles(),
            EmissionEnabled = true,
            Emission = hue,
            EmissionEnergyMultiplier = 0.17f,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            Roughness = 1f,
        };
        mesh.SetMaterial(paint);
        Vector3 frontLeft = new(-0.5f, 0f, 0.5f);
        Vector3 frontRight = new(0.5f, 0f, 0.5f);
        Vector3 backLeft = new(-0.5f, 0f, -0.5f);
        Vector3 backRight = new(0.5f, 0f, -0.5f);
        Vector3 peakLeft = new(-0.5f, 1f, 0f);
        Vector3 peakRight = new(0.5f, 1f, 0f);
        Triangle(frontLeft, frontRight, peakLeft, new Vector3(0f, 0.5f, 1f));
        Triangle(peakLeft, frontRight, peakRight, new Vector3(0f, 0.5f, 1f));
        Triangle(backRight, backLeft, peakRight, new Vector3(0f, 0.5f, -1f));
        Triangle(peakRight, backLeft, peakLeft, new Vector3(0f, 0.5f, -1f));
        Triangle(backLeft, frontLeft, peakLeft, Vector3.Left);
        Triangle(frontRight, backRight, peakRight, Vector3.Right);
        return mesh.Commit();

        void Triangle(Vector3 a, Vector3 b, Vector3 c, Vector3 normal)
        {
            foreach (Vector3 vertex in new[] { a, c, b })
            {
                Vector2 uv = Mathf.Abs(normal.X) > 0f
                    ? new Vector2(vertex.Z + 0.5f, vertex.Y)
                    : new Vector2(vertex.X + 0.5f, vertex.Y);
                mesh.SetUV(uv);
                mesh.SetNormal(normal.Normalized());
                mesh.AddVertex(vertex);
            }
        }
    }

    private static ImageTexture PaintHamletTiles()
    {
        const int width = 48, height = 32;
        using var image = Image.CreateEmpty(width, height, false, Image.Format.Rgb8);
        for (int y = 0; y < height; y++)
        {
            int row = y / 5;
            for (int x = 0; x < width; x++)
            {
                int shift = x + row * 3;
                float pigment = (shift / 7 + row * 19) % 5 * 0.033f;
                float sun = (y % 5) switch { 0 => 0.94f, 4 => 0.57f, _ => 0.76f };
                if (shift % 7 == 0)
                {
                    sun *= 0.82f;
                }

                float value = Mathf.Min(1f, sun + pigment);
                image.SetPixel(x, y, new Color(value, value, value));
            }
        }

        return ImageTexture.CreateFromImage(image);
    }
}
