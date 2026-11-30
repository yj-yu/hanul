using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    internal readonly record struct RoomProp(string Name, Vector2 Feet, Vector2 SpriteSize);

    private enum RoomModel
    {
        Sprite,
        Table,
        Storage,
        Shelf,
        Crocks,
        Hearth,
        Light,
        Altar,
    }

    internal static bool HasRoomModel(string piece) => RoomModelFor(piece) != RoomModel.Sprite;

    private static RoomModel RoomModelFor(string piece) => piece switch
    {
        "f_table" or "f_maptable" or "f_dice" or "f_counter" or "f_desk" or "f_stool" or "f_anvil" => RoomModel.Table,
        "f_crates" or "f_chest" or "f_bed" => RoomModel.Storage,
        "f_shelf" or "f_rack" => RoomModel.Shelf,
        "f_jars" => RoomModel.Crocks,
        "f_hearth" or "f_forge" => RoomModel.Hearth,
        "f_lantern" => RoomModel.Light,
        "f_altar" or "f_idol" or "f_dummy" => RoomModel.Altar,
        _ => RoomModel.Sprite,
    };

    private void AddRoomFixtures(IReadOnlyList<RoomProp> fixtures, TownStyleDef? style)
    {
        var colors = style?.Colors;
        var shader = new Shader { Code = WallShader };
        Material wood = WallMaterial(shader, MaterialColor(colors?.Trim ?? "#84604c"), new Vector2(5f, 17f), false, 0.35f);
        Material plank = WeatheredTimber() ?? wood;
        Material stone = WallMaterial(shader, MaterialColor(colors?.Wall ?? "#807260"), new Vector2(6f, 3f), true, 0.47f);
        Material clay = FieldMaterial(new Color("#a16d54"));
        Material blue = FieldMaterial(new Color("#536d79"));
        Material fabric = FieldMaterial(MaterialColor(colors?.Accent ?? "#815349"));
        Material oldPaper = FieldMaterial(new Color("#c6a980"));
        Material iron = FieldMaterial(new Color("#525561"));
        Material ember = new StandardMaterial3D
        {
            AlbedoColor = new Color("#e79a45"),
            EmissionEnabled = true,
            Emission = new Color("#f4a058"),
            EmissionEnergyMultiplier = 0.67f,
        };
        var boxes = new Dictionary<Material, List<Transform3D>>();
        var vessels = new Dictionary<Material, List<Transform3D>>();

        foreach (RoomProp prop in fixtures)
        {
            Vector2 at = prop.Feet + Vector2.Up * 3.8f;
            float width = Mathf.Clamp(prop.SpriteSize.X * 0.90f, 5.5f, 41f);
            float tall = Mathf.Clamp(prop.SpriteSize.Y * 0.68f, 6f, 24f);
            switch (RoomModelFor(prop.Name))
            {
                case RoomModel.Table:
                    AddTable(prop.Name, at, width, tall);
                    break;
                case RoomModel.Storage:
                    AddStorage(prop.Name, at, width, tall);
                    break;
                case RoomModel.Shelf:
                    Box(at + Vector2.Up * 1.9f, tall / 2f, new Vector3(width, tall, 4.4f), wood);
                    for (int row = 0; row < 3; row++)
                    {
                        float top = tall * (0.16f + row * 0.32f);
                        Box(at + Vector2.Down * 1.6f, top, new Vector3(width + 1f, 0.9f, 6.1f), plank);
                        Pot(at + new Vector2(-width * 0.25f, 1.6f), top + 2f, 3.1f, 3.5f, row == 1 ? blue : clay);
                        Box(at + new Vector2(width * 0.20f, 1.6f), top + 1.4f, new Vector3(5f, 2.5f, 4f), oldPaper);
                    }
                    break;
                case RoomModel.Crocks:
                    Pot(at + Vector2.Left * width * 0.23f, 3f, 6f, 6f, clay);
                    Pot(at + Vector2.Right * (width * 0.19f), 2.3f, 4.6f, 4.6f, blue);
                    Pot(at + Vector2.Left * width * 0.23f, 6.6f, 3.7f, 0.9f, wood);
                    break;
                case RoomModel.Hearth:
                    Box(at, 3f, new Vector3(width, 6f, 11f), stone);
                    Box(at + Vector2.Up * 2.7f, 8f, new Vector3(width * 0.78f, 8f, 6f), stone);
                    Pot(at + Vector2.Down * 1.4f, 6.4f, 7f, 1.2f, ember);
                    AddRoomFixtureLight(at + Vector2.Down, 8f, new Color("#f2a25b"), 58f, 0.65f);
                    break;
                case RoomModel.Light:
                    Box(at, 2.3f, new Vector3(3f, 4.6f, 3f), wood);
                    Pot(at, 6.5f, 4.6f, 4.3f, ember);
                    Pot(at, 9.0f, 5.0f, 1.3f, wood);
                    AddRoomFixtureLight(at, 8f, new Color("#f6bd77"), 36f, 0.36f);
                    break;
                case RoomModel.Altar:
                    Box(at, 2.5f, new Vector3(width, 5f, 9f), stone);
                    Pot(at, 7.3f, 7.2f, 5.4f, prop.Name == "f_dummy" ? fabric : clay);
                    Pot(at, 11.4f, 4.6f, 3.5f, prop.Name == "f_dummy" ? oldPaper : blue);
                    break;
            }
        }
        foreach ((Material material, List<Transform3D> pieces) in boxes)
        {
            AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = material }, pieces);
        }
        foreach ((Material material, List<Transform3D> pieces) in vessels)
        {
            AddFieldInstances(new CylinderMesh { TopRadius = 0.44f, BottomRadius = 0.5f, Height = 1f,
                RadialSegments = 9, Material = material }, pieces);
        }

        void AddTable(string name, Vector2 at, float width, float height)
        {
            float top = name == "f_stool" ? 4.4f : Mathf.Clamp(height, 8f, 15f);
            float depth = name == "f_stool" ? 5.8f : name == "f_counter" ? 9.7f : 12f;
            bool solid = name is "f_counter" or "f_anvil";
            if (solid)
            {
                Box(at, top * 0.5f, new Vector3(width * 0.86f, top, depth * 0.77f), name == "f_anvil" ? iron : wood);
            }
            else
            {
                for (int side = -1; side <= 1; side += 2)
                for (int edge = -1; edge <= 1; edge += 2)
                {
                    Box(at + new Vector2(side * width * 0.34f, edge * depth * 0.22f), top / 2f,
                        new Vector3(1.6f, top, 1.65f), wood);
                }
            }
            Box(at, top + 0.6f, new Vector3(width, 1.9f, depth), name == "f_anvil" ? iron : plank);
            if (name is "f_maptable" or "f_desk" or "f_dice")
            {
                Box(at + new Vector2(width * 0.10f, 0f), top + 1.65f, new Vector3(width * 0.47f, 0.36f, depth * 0.58f), oldPaper);
            }
            if (name == "f_counter")
            {
                Pot(at + Vector2.Left * width * 0.32f, top + 2.8f, 3.1f, 2.8f, clay);
                Box(at + Vector2.Right * width * 0.29f, top + 1.65f, new Vector3(6f, 0.4f, 4.2f), oldPaper);
            }
        }

        void AddStorage(string name, Vector2 at, float width, float height)
        {
            float tall = Mathf.Clamp(height, 5f, 12f);
            Box(at, tall / 2f, new Vector3(width, tall, 9.8f), plank);
            Box(at, tall + 0.95f, new Vector3(width + 0.8f, 1.7f, 10.3f), name == "f_bed" ? fabric : wood);
            if (name == "f_chest")
            {
                Box(at + Vector2.Down * 3.65f, tall * 0.67f, new Vector3(2f, 2.2f, 0.7f), iron);
            }
            else if (name == "f_bed")
            {
                Box(at + Vector2.Up * 2.3f, tall + 2.15f, new Vector3(width * 0.71f, 1.4f, 3.2f), oldPaper);
            }
        }

        void Box(Vector2 at, float y, Vector3 size, Material material) => Batch(boxes, material, at, y, size);
        void Pot(Vector2 at, float y, float width, float height, Material material) =>
            Batch(vessels, material, at, y, new Vector3(width, height, width));

        static void Batch(Dictionary<Material, List<Transform3D>> batches, Material material, Vector2 at, float y, Vector3 size)
        {
            if (!batches.TryGetValue(material, out List<Transform3D>? instances))
            {
                instances = new List<Transform3D>();
                batches.Add(material, instances);
            }
            instances.Add(new Transform3D(Basis.Identity.ScaledLocal(size), Spatial(at, y)));
        }
    }

    private void AddRoomFixtureLight(Vector2 here, float height, Color color, float distance, float power)
    {
        _fortifications.AddChild(new OmniLight3D
        {
            Position = Spatial(here, height),
            LightColor = color,
            LightEnergy = power,
            OmniRange = distance,
            ShadowEnabled = false,
        });
    }
}
