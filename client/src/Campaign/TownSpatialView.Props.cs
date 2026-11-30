using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    internal readonly record struct Prop(string Name, Vector2 Feet, Rect2? Lot = null);

    private void AddTownProps(IEnumerable<Prop> props, Material stone, Material structure)
    {
        Material timber = WeatheredTimber() ?? structure;
        Material iron = FieldMaterial(new Color("#454646"));
        Material terracotta = FieldMaterial(new Color("#aa6246"));
        Material glaze = FieldMaterial(new Color("#566f84"));
        Material grain = FieldMaterial(new Color("#bc9954"));
        Material linen = FieldMaterial(new Color("#bf9c64"));
        Material madder = FieldMaterial(new Color("#a85843"));
        Material leaves = FieldMaterial(new Color("#626e37"));
        Material soil = FieldMaterial(new Color("#6e5036"));
        Material raisedSoil = FieldMaterial(new Color("#957149"));
        Material riceWater = WaterMaterial(new Color("#657c50"));
        var furniture = new Dictionary<(PropMesh Shape, Material Material), List<Transform3D>>();
        var crops = new Dictionary<Material, List<Transform3D>>();
        var ceramic = new[] { glaze, terracotta, linen };

        foreach (Prop prop in props)
        {
            string name = prop.Name;
            Vector2 at = prop.Feet;
            uint variation = TownGround.Hash((int)at.X, (int)at.Y, 614);
            if (name is "ok_rice" or "ok_wheat" or "ok_millet" or "ok_tea" or "ok_veg" or "ok_herbs"
                or "ok_vines" or "ok_apples" or "ok_mulberry")
            {
                Plot(at, name, prop.Lot);
            }
            else if (name.Contains("stall") || name is "sq_fruit" or "sq_cloth" or "sq_potter" or "sq_fish" or "st_spices" or "st_carpets")
            {
                Stall(at, variation % 3 == 0 ? madder : linen);
            }
            else if (name.Contains("cart") || name.Contains("wagon") || name == "st_sled")
            {
                Box(at, 4f, 16f, 3f, 9f, timber);
                Box(at + Vector2.Up * 4f, 6f, 15f, 3f, 1.3f, timber);
                foreach (float side in new[] { -1f, 1f })
                {
                    Wheel(at + Vector2.Down * side * 4f, 3.9f, 3.8f);
                    Box(at + new Vector2(10f, 2.7f * side), 3.7f, 8f, 0.9f, 1f, timber);
                }
            }
            else if (name.Contains("lamp") || name.Contains("lantern") || name == "st_garland_post")
            {
                Box(at, 0.7f, 4f, 1.4f, 3f, stone);
                Box(at, 6f, 1.2f, 11f, 1.2f, timber);
                Pot(at, 12.2f, 3.1f, 3.7f, _lanternPaper);
                Pot(at, 14.5f, 3.3f, 0.9f, timber);
            }
            else if (name is "sq_pond" or "sq_yard")
            {
                Rect2 lot = prop.Lot!.Value;
                Vector2 centre = lot.GetCenter();
                if (name == "sq_pond")
                {
                    float width = Mathf.Min(lot.Size.X, lot.Size.Y);
                    Pot(centre, 0.65f, width * 0.9f, 1.8f, stone);
                    Pot(centre, 1.61f, width * 0.78f, 0.15f, riceWater);
                }
                else
                {
                    Box(centre, 0.01f, lot.Size.X - 3f, 0.3f, lot.Size.Y - 3f, raisedSoil);
                }
            }
            else if (name.Contains("fountain") || name.Contains("well") || name is "st_spout" or "st_lotus_tub")
            {
                bool well = name.Contains("well");
                Pot(at, 1.55f, 11f, 3.1f, stone);
                Pot(at, 3.2f, 8.8f, 0.35f, riceWater);
                if (well)
                {
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Box(at + Vector2.Right * side * 4.6f, 7f, 1.5f, 12f, 1.5f, timber);
                    }
                    Box(at, 13.6f, 13f, 1.3f, 7f, linen);
                }
                else
                {
                    Pot(at, 4.5f, 2.3f, 3f, stone);
                    Pot(at, 6.1f, 4.5f, 0.8f, stone);
                }
            }
            else if (name is "sq_planter" or "st_palm_pot" or "st_mushrooms")
            {
                Pot(at, 1.7f, 7.5f, 3.4f, terracotta);
                for (int i = 0; i < 6; i++)
                {
                    Vector2 dir = Vector2.FromAngle(i * Mathf.Tau / 6);
                    Cluster(at + dir * 2.1f, 3.8f + i % 3 * 0.6f, new Vector3(3f, 2.2f, 3f), i % 3 == 0 ? grain : leaves);
                }
            }
            else if (name is "ok_field_hut" or "ok_waterwheel" or "ok_windmill" or "ok_shrine" or "sq_pergola")
            {
                Vector2 centre = at + Vector2.Up * 6f;
                Stall(centre, linen);
                if (name is "ok_waterwheel" or "ok_windmill")
                {
                    Wheel(centre + new Vector2(9f, 5f), name == "ok_windmill" ? 15f : 5f, 5f);
                }
            }
            else if (name == "prop_bench" || name == "ok_fence" || name == "frame")
            {
                float height = name == "prop_bench" ? 3f : 6f;
                foreach (float side in new[] { -1f, 1f })
                {
                    Box(at + Vector2.Right * side * 5f, height / 2f, 1.6f, height, 2.6f, timber);
                }
                Box(at, height, 13f, 1.1f, name == "prop_bench" ? 4f : 1.6f, timber);
                if (name != "prop_bench")
                {
                    Box(at, height * 0.54f, 13f, 1.1f, 1.6f, timber);
                }
            }
            else if (name.Contains("notice") || name.Contains("banner") || name.Contains("rack")
                || name.Contains("frame") || name is "st_masks" or "st_nets" or "st_puppets")
            {
                Box(at, 4.2f, 1.1f, 8.4f, 1.1f, timber);
                Box(at, 7f, 7.2f, 4.1f, 0.8f, timber);
                Box(at + Vector2.Down * 0.4f, 7f, 5.7f, 3f, 0.3f, linen);
            }
            else if (name is "ok_haystack" or "prop_sacks" or "ok_sheep")
            {
                Material bundle = name == "ok_haystack" ? grain : linen;
                Cluster(at, 3.1f, new Vector3(9f, 6.4f, 7f), bundle);
                Cluster(at + new Vector2(-4f, 2f), 1.85f, new Vector3(5.5f, 3.7f, 4.4f), bundle);
                if (name == "ok_sheep")
                {
                    Cluster(at + Vector2.Right * 5f, 3.6f, new Vector3(2.8f, 2.8f, 2.8f), timber);
                }
            }
            else if (name is "prop_crate" or "sq_firewood" or "ok_bees" or "st_forge" or "st_hollow_log")
            {
                Box(at, 2f, 7f, 4f, 5f, timber);
                Box(at + new Vector2(-3.4f, 1.6f), 1.2f, 4.5f, 2.4f, 3f, timber);
            }
            else if (name.Contains("barrel") || name.Contains("jar") || name is "prop_pot" or "st_drum" or "st_incense")
            {
                bool barrel = name.Contains("barrel");
                Pot(at, 2.7f, 5f, 5.4f, barrel ? timber : ceramic[variation % 3]);
                Pot(at, 4.6f, 5.2f, 0.6f, barrel ? iron : linen);
                Pot(at, 1.0f, 5.2f, 0.6f, barrel ? iron : terracotta);
            }
            else
            {
                Pot(at, 0.65f, 5.8f, 1.3f, stone);
                Cluster(at, 2.7f, new Vector3(4.6f, 4.3f, 3.9f), name is "st_coral" or "st_crystal" ? glaze : stone);
                if (name.Contains("statue") || name is "st_obelisk" or "st_totem" or "st_rune_stone")
                {
                    Box(at, 4.7f, 2.8f, 8f, 2.6f, stone);
                }
            }
        }
        foreach (var (key, batch) in furniture)
        {
            Mesh mesh = key.Shape switch
            {
                PropMesh.Pot => new CylinderMesh { TopRadius = 0.5f, BottomRadius = 0.38f, Height = 1f, RadialSegments = 10, Material = key.Material },
                PropMesh.Cluster => new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 8, Rings = 4, Material = key.Material },
                _ => new BoxMesh { Size = Vector3.One, Material = key.Material },
            };
            AddFieldInstances(mesh, batch);
        }
        foreach ((Material material, List<Transform3D> plants) in crops)
        {
            var tuft = new CylinderMesh { TopRadius = 0.15f, BottomRadius = 1f, Height = 1f, RadialSegments = 5, Material = material };
            AddFieldInstances(tuft, plants);
        }

        void Plot(Vector2 feet, string name, Rect2? lot)
        {
            if (lot is { } field)
            {
                int columns = Mathf.Max(1, (int)(field.Size.X / 28f));
                for (int column = 0; column < columns; column++)
                {
                    Plot(new Vector2(field.Position.X + field.Size.X * (column + 0.5f) / columns, field.GetCenter().Y + 11f), name, null);
                }
                return;
            }
            Vector2 centre = feet + Vector2.Up * 11f;
            bool wet = name == "ok_rice";
            bool golden = name is "ok_wheat" or "ok_millet";
            Box(centre, 0.45f, 28f, 1.4f, 24f, soil);
            if (wet)
            {
                Box(centre, 1.17f, 25.8f, 0.15f, 21.6f, riceWater);
            }
            foreach (float sign in new[] { -1f, 1f })
            {
                Box(centre + Vector2.Right * sign * 13f, 1.22f, 1.7f, 1f, 24f, raisedSoil);
                Box(centre + Vector2.Down * sign * 11f, 1.22f, 25f, 1f, 1.7f, raisedSoil);
            }
            for (int row = -2; row <= 2; row++)
            {
                Vector2 line = centre + Vector2.Right * row * 4.8f;
                if (!wet)
                {
                    Box(line, 1.2f, 2.3f, 0.8f, 20f, raisedSoil);
                }
                for (int i = -3; i <= 3; i++)
                {
                    Vector2 point = line + Vector2.Down * (i * 2.8f + (row % 2) * 0.7f);
                    uint hash = TownGround.Hash((int)(point.X * 4f), (int)(point.Y * 4f), 917);
                    Material material = golden || (wet && hash % 4 == 0) ? grain : leaves;
                    if (!crops.TryGetValue(material, out List<Transform3D>? batch))
                    {
                        batch = new List<Transform3D>();
                        crops.Add(material, batch);
                    }
                    for (int shoot = -1; shoot <= 1; shoot++)
                    {
                        float height = 2.2f + hash % 4 * 0.38f;
                        Basis shape = new Basis(Vector3.Back, shoot * 0.38f)
                            .ScaledLocal(new Vector3(0.42f, height, 0.42f));
                        batch.Add(new Transform3D(shape, Spatial(point + Vector2.Right * shoot * 0.35f, 1.25f + height / 2f)));
                    }
                }
            }
        }

        void Stall(Vector2 at, Material canvas)
        {
            Vector2 centre = at + Vector2.Up * 3f;
            Box(centre, 2.5f, 12f, 5f, 4f, timber);
            Box(centre, 5.2f, 14f, 1f, 5f, timber);
            for (int i = 0; i < 4; i++)
            {
                Box(centre + new Vector2(i % 2 == 0 ? -7f : 7f, i < 2 ? -4f : 4f), 6f, 1.2f, 12f, 1.2f, timber);
            }
            Box(centre + Vector2.Up * 1.8f, 12.4f, 16f, 1f, 5.5f, canvas, -0.18f);
            Box(centre + Vector2.Down * 1.8f, 12.4f, 16f, 1f, 5.5f, canvas, 0.18f);
            Box(centre + Vector2.Down * 4.1f, 10.9f, 16f, 1.9f, 0.7f, canvas);
            for (int i = 0; i < 3; i++)
            {
                Pot(centre + new Vector2(i * 3.2f - 3.2f, 0f), 6.7f, 2.4f, 2.1f, ceramic[i]);
            }
        }

        void Wheel(Vector2 at, float height, float radius)
        {
            var wheel = new TorusMesh { InnerRadius = radius * 0.78f, OuterRadius = radius,
                Rings = 12, RingSegments = 8, Material = timber };
            _fortifications.AddChild(new MeshInstance3D { Mesh = wheel, Position = Spatial(at, height), Rotation = Vector3.Right * (Mathf.Pi / 2f) });
            for (int i = 0; i < 3; i++)
            {
                _fortifications.AddChild(new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(radius * 1.68f, 0.62f, 0.8f), Material = timber },
                    Position = Spatial(at, height),
                    Rotation = Vector3.Back * (i * Mathf.Pi / 3f),
                });
            }
        }

        void Box(Vector2 at, float height, float width, float tall, float depth, Material material, float pitch = 0f) =>
            Add(PropMesh.Box, material, at, height, new Vector3(width, tall, depth * DepthScale), pitch);

        void Pot(Vector2 at, float height, float width, float tall, Material material) =>
            Add(PropMesh.Pot, material, at, height, new Vector3(width, tall, width));

        void Cluster(Vector2 at, float height, Vector3 size, Material material) =>
            Add(PropMesh.Cluster, material, at, height, size);

        void Add(PropMesh shape, Material material, Vector2 at, float height, Vector3 size, float pitch = 0f)
        {
            if (!furniture.TryGetValue((shape, material), out List<Transform3D>? batch))
            {
                batch = new List<Transform3D>();
                furniture.Add((shape, material), batch);
            }
            batch.Add(new Transform3D(new Basis(Vector3.Right, pitch).ScaledLocal(size), Spatial(at, height)));
        }
    }

    private enum PropMesh { Box, Pot, Cluster }

    private static StandardMaterial3D? WeatheredTimber()
    {
        const string path = "res://assets/town/materials/weathered_planks_pixel.png";
        Texture2D? texture = null;
        if (Godot.FileAccess.FileExists(path))
        {
            using var image = new Image();
            if (image.LoadPngFromBuffer(Godot.FileAccess.GetFileAsBytes(path)) == Error.Ok)
            {
                image.GenerateMipmaps();
                texture = ImageTexture.CreateFromImage(image);
            }
        }
        texture ??= ResourceLoader.Exists(path) ? ResourceLoader.Load<Texture2D>(path) : null;
        if (texture is null)
        {
            return null;
        }
        return new StandardMaterial3D
        {
            AlbedoTexture = texture,
            AlbedoColor = new Color("#ab8c6c"),
            TextureFilter = BaseMaterial3D.TextureFilterEnum.NearestWithMipmaps,
            Roughness = 0.88f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            Uv1Triplanar = true,
            Uv1Scale = Vector3.One / 11f,
        };
    }
}
