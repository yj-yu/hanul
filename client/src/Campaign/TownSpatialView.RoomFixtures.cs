using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    internal readonly record struct RoomProp(string Name, Vector2 Feet, Vector2 SpriteSize);

    private const string VolcanoForgePath = "res://assets/town/interiors/volcanopeak-forge.glb";
    private const string HaeinCounterPath = "res://assets/town/interiors/haein-fish-counter.glb";
    private const string CloudtowerAltarPath = "res://assets/town/interiors/cloudtower-altar.glb";
    private const string DeepgateAnvilPath = "res://assets/town/interiors/deepgate-anvil.glb";
    private const string AmanagiTeaCounterPath = "res://assets/town/interiors/amanagi-tea-counter.glb";
    private const string NorthernLanternPath = "res://assets/town/interiors/eldmark-lantern-stand.glb";
    private static readonly Dictionary<string, ArrayMesh?> RoomMeshes = new(StringComparer.Ordinal);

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
        Barrel,
        Sack,
        Plant,
        Screen,
        Hanging,
        Cushion,
    }

    internal static bool HasRoomModel(string piece) => RoomModelFor(piece) != RoomModel.Sprite;

    private static RoomModel RoomModelFor(string piece) => piece switch
    {
        "f_table" or "f_maptable" or "f_dice" or "f_counter" or "f_fish_counter" or "f_tea_counter" or "f_desk" or "f_stool" or "f_anvil" => RoomModel.Table,
        "f_crates" or "f_chest" or "f_bed" or "ir_chest_brass" => RoomModel.Storage,
        "f_shelf" or "f_rack" or "ir_bookcase" or "ir_wine_shelf" => RoomModel.Shelf,
        "f_jars" or "ir_pot" or "ir_vase" or "ir_tea" => RoomModel.Crocks,
        "f_hearth" or "f_forge" => RoomModel.Hearth,
        "f_lantern" or "ir_lantern_stand" => RoomModel.Light,
        "f_altar" or "f_idol" or "f_dummy" => RoomModel.Altar,
        "ir_kegs" => RoomModel.Barrel,
        "ir_sacks" => RoomModel.Sack,
        "ir_plant" => RoomModel.Plant,
        "ir_screen" => RoomModel.Screen,
        "ir_herbs" or "ir_spears" or "ir_birdcage" => RoomModel.Hanging,
        "ir_cushions" => RoomModel.Cushion,
        "ir_incense" => RoomModel.Altar,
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
        Material flax = FieldMaterial(new Color("#967655"));
        Material flora = FieldMaterial(new Color("#65744b"));
        Material bronze = FieldMaterial(new Color("#ac8658"));
        Material ember = new StandardMaterial3D
        {
            AlbedoColor = new Color("#e79a45"),
            EmissionEnabled = true,
            Emission = new Color("#f4a058"),
            EmissionEnergyMultiplier = 0.67f,
        };
        var boxes = new Dictionary<Material, List<Transform3D>>();
        var vessels = new Dictionary<Material, List<Transform3D>>();
        var soft = new Dictionary<Material, List<Transform3D>>();
        MisttowerMarketGoods? marketGoods = style?.Culture.Name == "misttower" &&
            fixtures.Count(prop => prop.Name == "f_counter") == 2 ? new MisttowerMarketGoods(bronze, wood) : null;

        foreach (RoomProp prop in fixtures)
        {
            bool hung = prop.Feet.Y < _roomBounds.Position.Y;
            Vector2 at = new(prop.Feet.X, Mathf.Max(prop.Feet.Y - 3.8f, _roomBounds.Position.Y + 3.8f));
            float width = Mathf.Clamp(prop.SpriteSize.X * 0.90f, 5.5f, 41f);
            float tall = Mathf.Clamp(prop.SpriteSize.Y * 0.68f, 6f, 24f);
            switch (RoomModelFor(prop.Name))
            {
                case RoomModel.Table when prop.Name == "f_fish_counter":
                    if (!AddRoomMesh(HaeinCounterPath, "HaeinFishCounter", at, new Vector3(1.3f, 1f, 1f)))
                    {
                        AddTable("f_counter", at, width, tall);
                    }
                    break;
                case RoomModel.Table when prop.Name == "f_anvil" && style?.Culture.Name == "dolme_deephold"
                    && AddRoomMesh(DeepgateAnvilPath, "DeepgateAnvil", at, Vector3.One):
                    break;
                case RoomModel.Table when prop.Name == "f_tea_counter":
                    if (!AddRoomMesh(AmanagiTeaCounterPath, "AmanagiTeaCounter", at, Vector3.One))
                    {
                        AddTable("f_counter", at, width, tall);
                    }
                    break;
                case RoomModel.Table:
                    AddTable(prop.Name, at, width, tall);
                    break;
                case RoomModel.Storage:
                    AddStorage(prop.Name, at, width, tall);
                    break;
                case RoomModel.Shelf:
                    float ledge = hung ? 10.5f : 0f;
                    bool books = prop.Name == "ir_bookcase";
                    Box(at + Vector2.Up * 1.9f, ledge + tall / 2f, new Vector3(width, tall, 4.4f), wood);
                    for (int row = 0; row < 3; row++)
                    {
                        float top = ledge + tall * (0.16f + row * 0.32f);
                        Box(at + Vector2.Down * 1.6f, top, new Vector3(width + 1f, 0.9f, 6.1f), plank);
                        if (books)
                        {
                            for (int book = 0; book < 5; book++)
                            {
                                float spine = 2.7f + (row + book) % 3 * 0.45f;
                                Box(at + new Vector2(-width * 0.33f + book * width * 0.15f, 1.8f),
                                    top + spine * 0.5f + 0.42f, new Vector3(width * 0.096f, spine, 3.2f),
                                    book % 2 == 0 ? oldPaper : row % 2 == 0 ? fabric : blue);
                            }
                        }
                        else
                        {
                            Pot(at + new Vector2(-width * 0.25f, 1.6f), top + 2f, 3.1f, 3.5f, row == 1 ? blue : clay);
                            Pot(at + new Vector2(width * 0.20f, 1.6f), top + 1.4f, 2.65f, 2.5f, oldPaper);
                        }
                    }
                    break;
                case RoomModel.Crocks when prop.Name == "ir_vase":
                    Pot(at, tall * 0.36f, 6.9f, tall * 0.72f, blue);
                    Pot(at, tall * 0.75f, 3.7f, tall * 0.19f, oldPaper);
                    Pot(at, tall * 0.85f, 4.5f, 0.9f, blue);
                    break;
                case RoomModel.Crocks:
                    Pot(at + Vector2.Left * width * 0.23f, 3f, 6f, 6f, clay);
                    Pot(at + Vector2.Right * (width * 0.19f), 2.3f, 4.6f, 4.6f, blue);
                    Pot(at + Vector2.Left * width * 0.23f, 6.6f, 3.7f, 0.9f, wood);
                    break;
                case RoomModel.Hearth when prop.Name == "f_forge" && style?.Culture.Name == "dueok_fireisles"
                    && AddRoomMesh(VolcanoForgePath, "VolcanoForge", at, Vector3.One):
                    AddRoomFixtureLight(at + Vector2.Left * 2.35f, 9.5f, new Color("#f2a25b"), 58f, 0.65f);
                    break;
                case RoomModel.Hearth:
                    Box(at, 3f, new Vector3(width, 6f, 11f), stone);
                    Box(at + Vector2.Up * 2.7f, 8f, new Vector3(width * 0.78f, 8f, 6f), stone);
                    Pot(at + Vector2.Down * 1.4f, 6.4f, 7f, 1.2f, ember);
                    AddRoomFixtureLight(at + Vector2.Down, 8f, new Color("#f2a25b"), 58f, 0.65f);
                    break;
                case RoomModel.Light when prop.Name == "ir_lantern_stand" && (style?.Culture.Name is "eldmark" or "seorihol")
                    && AddRoomMesh(NorthernLanternPath, "NorthernLanternStand", at, Vector3.One):
                    AddRoomFixtureLight(at, 16.6f, new Color("#f6bd77"), 56f, 0.72f);
                    break;
                case RoomModel.Light:
                    float lift = prop.Name == "ir_lantern_stand" ? 8.6f : 0f;
                    Box(at, 2.3f + lift * 0.5f, new Vector3(3f, 4.6f + lift, 3f), wood);
                    Pot(at, 6.5f + lift, 4.6f, 4.3f, ember);
                    Pot(at, 9.0f + lift, 5.0f, 1.3f, wood);
                    AddRoomFixtureLight(at, 8f + lift, new Color("#f6bd77"), 52f, 0.48f);
                    break;
                case RoomModel.Altar when prop.Name == "f_altar" && style?.Culture.Name == "misttower"
                    && AddRoomMesh(CloudtowerAltarPath, "CloudtowerAltar", at, Vector3.One):
                    Color altarLight = new("#f1b573");
                    AddRoomFixtureLight(at + new Vector2(-9.5f, 0.35f), 13.1f, altarLight, 24f, 0.30f);
                    AddRoomFixtureLight(at + new Vector2(9.5f, 0.35f), 13.1f, altarLight, 24f, 0.30f);
                    break;
                case RoomModel.Altar when prop.Name == "ir_incense":
                    Pot(at, 1.3f, 7.0f, 2.6f, bronze);
                    Pot(at, 2.8f, 5.9f, 1.1f, clay);
                    for (int stick = -1; stick <= 1; stick++)
                    {
                        Vector2 wick = at + new Vector2(stick * 1.45f, stick * 0.75f);
                        Box(wick, 5.6f, new Vector3(0.44f, 5.5f, 0.44f), wood);
                        Box(wick, 8.3f, new Vector3(0.52f, 0.45f, 0.52f), ember);
                    }
                    break;
                case RoomModel.Altar:
                    Box(at, 2.5f, new Vector3(width, 5f, 9f), stone);
                    Pot(at, 7.3f, 7.2f, 5.4f, prop.Name == "f_dummy" ? fabric : clay);
                    Pot(at, 11.4f, 4.6f, 3.5f, prop.Name == "f_dummy" ? oldPaper : blue);
                    break;
                case RoomModel.Barrel:
                    AddBarrel(at + Vector2.Left * width * 0.23f, 8.8f, 12.2f);
                    AddBarrel(at + new Vector2(width * 0.20f, 2.9f), 7.35f, 9.1f);
                    break;
                case RoomModel.Sack:
                    AddBag(at + Vector2.Left * width * 0.2f, 9.3f, 9.8f);
                    AddBag(at + new Vector2(width * 0.24f, 1.8f), 7.5f, 6.6f);
                    break;
                case RoomModel.Plant:
                    Pot(at, 2.5f, 7.5f, 5.0f, clay);
                    Pot(at, 5.45f, 8.1f, 1.2f, oldPaper);
                    for (int stem = 0; stem < 5; stem++)
                    {
                        Vector2 reach = Vector2.FromAngle(stem * 2.4f) * (1.8f + stem % 2 * 0.7f);
                        float top = 8.9f + (stem % 3) * 2.0f;
                        Box(at + reach * 0.44f, 5f + (top - 5f) * 0.5f,
                            new Vector3(0.8f, top - 5f, 0.84f), flora);
                        Batch(soft, flora, at + reach, top, new Vector3(3.5f, 1.8f, 3.8f));
                    }
                    break;
                case RoomModel.Screen:
                    float panel = Mathf.Max(4f, width / 3f);
                    for (int section = -1; section <= 1; section++)
                    {
                        Vector2 frame = at + new Vector2(section * panel, Math.Abs(section) * 1.35f);
                        Box(frame, tall * 0.51f, new Vector3(panel, tall, 1.9f), wood);
                        Box(frame + Vector2.Down * 0.84f, tall * 0.53f, new Vector3(panel - 2.1f, tall - 3.4f, 0.75f), oldPaper);
                        Box(frame + Vector2.Down, tall * 0.33f, new Vector3(panel - 2.15f, 1.3f, 0.94f), fabric);
                    }
                    break;
                case RoomModel.Hanging:
                    AddWallPiece(prop.Name, at, width);
                    break;
                case RoomModel.Cushion:
                    Batch(soft, fabric, at, 1.5f, new Vector3(width, 3.1f, 8.2f));
                    Batch(soft, oldPaper, at, 2.5f, new Vector3(width * 0.73f, 1.7f, 5.9f));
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

        foreach ((Material material, List<Transform3D> pieces) in soft)
        {
            AddFieldInstances(new SphereMesh { Height = 1f, Radius = 0.5f, RadialSegments = 8, Rings = 4,
                Material = material }, pieces);
        }

        void AddBarrel(Vector2 baseAt, float diameter, float height)
        {
            Pot(baseAt, height * 0.5f, diameter, height, plank);
            Pot(baseAt, height - 0.64f, diameter * 0.80f, 0.9f, wood);
            foreach (float fraction in new[] { 0.21f, 0.73f })
            {
                Pot(baseAt, height * fraction, diameter * (1.04f - fraction * 0.10f), 1.03f, iron);
            }
        }

        void AddBag(Vector2 baseAt, float diameter, float height)
        {
            Batch(soft, flax, baseAt, height * 0.47f, new Vector3(diameter, height, diameter * 0.82f));
            Pot(baseAt, height * 0.90f, diameter * 0.24f, 1.38f, oldPaper);
        }

        void AddWallPiece(string name, Vector2 baseAt, float width)
        {
            Box(baseAt, 22f, new Vector3(width, 1.3f, 1.5f), wood);
            if (name == "ir_birdcage")
            {
                Pot(baseAt, 10.3f, 8.7f, 1.3f, bronze);
                Pot(baseAt, 18.2f, 7.7f, 0.8f, bronze);
                for (int rib = 0; rib < 7; rib++)
                {
                    Vector2 point = baseAt + Vector2.FromAngle(rib * Mathf.Tau / 7f) * 3.65f;
                    Box(point, 14.1f, new Vector3(0.53f, 8f, 0.55f), bronze);
                }
                Box(baseAt, 20.65f, new Vector3(0.8f, 4.1f, 0.8f), bronze);
                return;
            }

            for (int i = -1; i <= 1; i++)
            {
                var point = baseAt + new Vector2(i * width * 0.29f, 0f);
                if (name == "ir_spears")
                {
                    Box(point, 14.12f, new Vector3(0.8f, 14.8f, 0.8f), wood);
                    Pot(point, 22.9f, 1.35f, 3.4f, iron);
                }
                else
                {
                    float length = 4.8f + Math.Abs(i) * 2.2f;
                    Box(point, 22f - length * 0.5f, new Vector3(0.49f, length, 0.65f), oldPaper);
                    Batch(soft, flora, point, 22f - length, new Vector3(3.4f, 5.1f, 2.8f));
                }
            }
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
            if (name == "f_counter" && marketGoods is not null)
            {
                marketGoods.Add(at, width, top + 1.55f, at.X < _roomBounds.GetCenter().X, Box, Pot);
            }
            else if (name == "f_counter")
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
            if (name is "f_chest" or "ir_chest_brass")
            {
                Box(at + Vector2.Down * 3.65f, tall * 0.67f, new Vector3(2f, 2.2f, 0.7f), name == "ir_chest_brass" ? bronze : iron);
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

    private bool AddRoomMesh(string path, string name, Vector2 at, Vector3 scale)
    {
        if (!RoomMeshes.TryGetValue(path, out ArrayMesh? mesh))
        {
            byte[] data = Godot.FileAccess.GetFileAsBytes(path);
            if (data.Length > 0)
            {
                using var gltf = new GltfDocument();
                using var state = new GltfState();
                if (gltf.AppendFromBuffer(data, "", state) == Error.Ok && state.GetMeshes() is { Count: 1 } meshes)
                {
                    mesh = meshes[0].Mesh?.GetMesh();
                }
            }
            RoomMeshes[path] = mesh;
        }

        if (mesh is null)
        {
            return false;
        }

        _fortifications.AddChild(new MeshInstance3D
        {
            Name = name,
            Mesh = mesh,
            Position = Spatial(at),
            Scale = scale,
        });
        return true;
    }

    private void AddRoomFixtureLight(Vector2 here, float height, Color color, float distance, float power)
    {
        var light = new OmniLight3D
        {
            Position = Spatial(here, height),
            LightColor = color,
            LightEnergy = power,
            OmniRange = distance,
            OmniAttenuation = 1.3f,
            ShadowEnabled = false,
        };
        _fortifications.AddChild(light);
        _roomLamps.Add((light, power));
    }
}
