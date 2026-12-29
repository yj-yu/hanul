using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    internal readonly record struct Prop(string Name, Vector2 Feet, Rect2? Lot = null)
    {
        public bool IsCrop => Name is "ok_rice" or "ok_wheat" or "ok_millet" or "ok_tea" or "ok_veg" or "ok_herbs"
            or "ok_vines" or "ok_apples" or "ok_mulberry";
        public bool TradeStall => Name.Contains("stall") || Name is "sq_fruit" or "sq_cloth" or "sq_potter"
            or "sq_fish" or "st_spices" or "st_carpets";
        public Rect2 Bed => Lot is { } lot ? lot.Grow(-2.9f) : new Rect2(Feet + new Vector2(-13f, -24f), new Vector2(26f, 21f));
    }

    private void AddTownProps(IEnumerable<Prop> props, Material stone, Material structure, string? culture = null,
        Node3D? gateStalls = null)
    {
        Material timber = WeatheredTimber() ?? structure;
        Material iron = FieldMaterial(new Color("#454646"));
        Material terracotta = FieldMaterial(new Color("#aa6246"));
        Material glaze = FieldMaterial(new Color("#566f84"));
        Material grain = FieldMaterial(new Color("#bc9954"));
        Material linen = FieldMaterial(new Color("#bf9c64"));
        Material leaves = FieldMaterial(new Color("#626e37"));
        Material soil = FieldMaterial(new Color("#6e5036"));
        Material? riceWater = null;
        var furniture = new Dictionary<(PropMesh Shape, Material Material), List<Transform3D>>();
        var fields = new List<Prop>();
        var linenCanopies = new List<Transform3D>();
        var dyedCanopies = new List<Transform3D>();
        var crates = new List<Transform3D>();
        var baskets = new List<Transform3D>();
        var barrels = new List<Transform3D>();
        // Only load cargo for the field if a stall on this street sells it.
        ArrayMesh? crate = gateStalls != null ? null : PropMeshes.Load("kaykit-market-crate", FieldMaterial(new Color("#85664d")));
        ArrayMesh? basket = gateStalls == null || props.Any(p => Produce(p.Name))
            ? PropMeshes.Load("kaykit-market-basket", FieldMaterial(new Color("#99754d"))) : null;
        ArrayMesh? cask = gateStalls != null ? null : PropMeshes.Load("kaykit-market-barrel", FieldMaterial(new Color("#71543f")));
        var ceramic = new[] { glaze, terracotta, linen };
        (string plainCloth, string dyedCloth, string clothTrim) = culture switch
        {
            "haein_tidecourt" or "black_sails" => ("#b0a887", "#416c72", "#b79c68"),
            "amanagi" or "hanmoe" => ("#cebb91", "#814a4b", "#e1bf80"),
            "karamsar" or "mahadipa" => ("#cb9e63", "#884956", "#d4a452"),
            "solbaram_greatwood" or "misttower" => ("#b9aa7d", "#567052", "#c6a270"),
            "seorihol" or "eldmark" => ("#c7bba5", "#566077", "#a8956e"),
            "cheonwon" or "byeotnuri" => ("#cbbb86", "#a1773e", "#7d5b3a"),
            _ => ("#c3a575", "#a55942", "#d6ae73"),
        };

        foreach (Prop prop in props)
        {
            string name = prop.Name;
            Vector2 at = prop.Feet;
            uint variation = TownGround.Hash((int)at.X, (int)at.Y, 614);
            if (prop.IsCrop)
            {
                fields.Add(prop);
            }
            else if (prop.TradeStall)
            {
                Stall(at, dyed: variation % 3 != 0, trade: name);
            }
            else if (name.Contains("cart") || name.Contains("wagon") || name == "st_sled")
            {
                // Set the boards between the rims. A solid bed wider than
                // the axle used to swallow both wheels in the night view.
                Box(at, 3.65f, 16f, 2.3f, 6.8f, timber);
                Box(at, Deck + 3.8f, 1.15f, 1.15f, 8.25f, terracotta);
                for (int row = -1; row <= 1; ++row)
                    Board(at + Vector2.Down * (2.06f * row), 5.4f, 15.8f, 1.81f, row == 0 ? grain : linen);
                for (int side = -1; side <= 1; side += 2)
                {
                    Box(at + Vector2.Down * (3f * side), 5.9f, 15f, 2f, .8f, soil);
                    Box(at + Vector2.Down * (3f * side), 6.94f, 15f, .22f, .86f, terracotta);
                    Wheel(at + Vector2.Down * (4f * side), Deck + 3.8f, 3.8f, grain);
                    Box(at + new Vector2(10f, 2.7f * side), 3.7f, 8f, .9f, 1f, terracotta);
                }
            }
            else if (name.Contains("lamp") || name.Contains("lantern") || name == "st_garland_post")
            {
                Box(at, 0.7f, 4f, 1.4f, 3f, stone);
                Box(at, 6f, 1.2f, 11f, 1.2f, timber);
                Pot(at, 12.2f, 3.1f, 3.7f, _lanternPaper);
                Pot(at, 14.5f, 3.3f, 0.9f, timber);
            }
            else if (name == "sq_pond" && prop.Lot is { } pond)
            {
                AddGardenPond(pond, stone, soil, leaves, culture);
            }
            else if (name == "sq_yard" && prop.Lot is { } yard)
            {
                AddTrainingYard(yard, stone, timber, grain);
            }
            else if (name.Contains("fountain") || name.Contains("well") || name is "st_spout" or "st_lotus_tub")
            {
                bool well = name.Contains("well");
                Pot(at, 1.55f, 11f, 3.1f, stone);
                Pot(at, 3.2f, 8.8f, 0.35f, riceWater ??= WaterMaterial(new Color("#657c50")));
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
            else if (name is "ok_waterwheel" or "ok_windmill")
            {
                Vector2 centre = at + Vector2.Up * 6f;
                bool water = name == "ok_waterwheel";
                if (!AddWorkingMill(centre, water, variation))
                {
                    Stall(centre);
                    Wheel(centre + new Vector2(9f, 5f), water ? 5f : 15f, 5f, timber);
                }
            }
            else if (name is "ok_field_hut" or "ok_shrine" or "sq_pergola")
            {
                Stall(at + Vector2.Up * 6f);
            }
            else if (name == "prop_bench")
            {
                // Keep the original 13 by 4 seat and its height. A light
                // worn edge and a gap between slats separate it from the
                // pavement even when the reduced renderer turns shadows off.
                for (int side = -1; side <= 1; side += 2)
                    Box(at + Vector2.Right * (side * 5f), 1.1f, 1.6f, 2.7f, 2.6f, soil);
                Box(at, 2.09f, 9.8f, .72f, 1.1f, timber);
                Board(at + Vector2.Up * 1.09f, 3.55f, 13f, 1.82f, grain);
                Board(at + Vector2.Down * 1.09f, 3.55f, 13f, 1.82f, linen);
            }
            else if (name is "ok_fence" or "frame")
            {
                for (int side = -1; side <= 1; side += 2)
                    Box(at + Vector2.Right * (side * 5f), 3f, 1.6f, 6f, 2.6f, timber);
                Box(at, 6f, 13f, 1.1f, 1.6f, timber);
                Box(at, 3.24f, 13f, 1.1f, 1.6f, timber);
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
                if (name == "prop_crate" && crate is not null)
                {
                    crates.Add(CargoAt(at, Deck, new Vector3(7f, 4.6f, 5.3f), variation % 7 * 0.14f));
                    crates.Add(CargoAt(at + new Vector2(-4.5f, 1.7f), Deck, new Vector3(4.2f, 2.7f, 3.6f), -0.39f));
                }
                else
                {
                    Box(at, 2f, 7f, 4f, 5f, timber);
                    Box(at + new Vector2(-3.4f, 1.6f), 1.2f, 4.5f, 2.4f, 3f, timber);
                }
            }
            else if (name.Contains("barrel") || name.Contains("jar") || name is "prop_pot" or "st_drum" or "st_incense")
            {
                bool barrel = name.Contains("barrel");
                if (barrel && cask is not null)
                {
                    barrels.Add(CargoAt(at, Deck, new Vector3(5.2f, 5.4f, 5.0f), variation % 17 * 0.37f));
                    continue;
                }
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
        if (!EstateView)
        {
            var halos = furniture.TryGetValue((PropMesh.Pot, _lanternPaper), out var lamps)
                ? LampHalos(lamps, gateStalls ?? _fortifications) : null;
            if (gateStalls == null) _streetHalos = halos;
            else _gateStallHalos = halos;
        }
        foreach (var (key, batch) in furniture)
        {
            Mesh mesh = key.Shape switch
            {
                PropMesh.Pot => new CylinderMesh
                {
                    TopRadius = 0.5f, BottomRadius = 0.38f, Height = 1f, RadialSegments = 10,
                    Rings = ReferenceEquals(key.Material, riceWater) ? 4 : StraightRings, Material = key.Material,
                },
                PropMesh.Cluster => new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 8, Rings = 4, Material = key.Material },
                PropMesh.Rim => new TorusMesh { InnerRadius = .78f, OuterRadius = 1f, Rings = 12, RingSegments = 8, Material = key.Material },
                _ => new BoxMesh { Size = Vector3.One, Material = key.Material },
            };
            Batch(mesh, batch);
        }
        if (linenCanopies.Count != 0)
        {
            Batch(StallAwning(new Color(plainCloth), new Color(clothTrim)), linenCanopies);
        }
        if (dyedCanopies.Count != 0)
        {
            Batch(StallAwning(new Color(dyedCloth), new Color(clothTrim)), dyedCanopies);
        }
        if (crate is not null)
        {
            AddFieldInstances(crate, crates);
        }
        if (basket is not null)
        {
            Batch(basket, baskets);
        }
        if (cask is not null)
        {
            AddFieldInstances(cask, barrels);
        }
        AddFarmland(fields, stone, timber, culture == "cheonwon");

        void Batch(Mesh mesh, List<Transform3D> pieces)
        {
            AddFieldInstances(mesh, pieces, gateStalls);
            if (gateStalls == null || pieces.Count == 0) return;
            Transform3D frame = gateStalls.Transform;
            Aabb bounds = mesh.GetAabb();
            foreach (var part in pieces) _gateFurnitureBoxes.Add(frame * part * bounds);
        }

        static bool Produce(string? trade) => trade is "sq_fruit" or "sq_fish" or "st_spices";

        void Stall(Vector2 at, bool dyed = false, string? trade = null)
        {
            Vector2 centre = at + Vector2.Up * 3f;
            Box(centre, 2.5f, 12f, 5f, 4f, timber);
            Box(centre, 5.2f, 14f, 1f, 5f, timber);
            for (int i = 0; i < 4; i++)
            {
                Box(centre + new Vector2(i % 2 == 0 ? -7f : 7f, i < 2 ? -4f : 4f), 6f, 1.2f, 12f, 1.2f, timber);
            }
            (dyed ? dyedCanopies : linenCanopies).Add(new Transform3D(Basis.Identity, Spatial(centre)));
            Box(centre + Vector2.Down * 4.15f, 11.62f, 15.0f, 0.62f, 0.85f, timber);
            Box(centre, 13.04f, 15.6f, 0.60f, 0.85f, timber);
            if (!EstateView)
            {
                Vector2 lamp = centre + new Vector2(4.7f, 4.2f);
                Pot(lamp, 9.8f, 2.2f, 2.9f, _lanternPaper);
                Pot(lamp, 8.3f, 2.3f, 0.35f, timber);
            }
            if (basket is not null && Produce(trade))
            {
                baskets.Add(CargoAt(centre + Vector2.Left * 3.4f, 5.7f, new Vector3(5.4f, 2f, 3.8f), -0.12f));
                Material goods = trade switch { "sq_fruit" => terracotta, "sq_fish" => glaze, _ => grain };
                for (int i = 0; i < 4; i++)
                {
                    Cluster(centre + new Vector2(-4.75f + i * 0.91f, (i % 2 - 0.5f) * 0.93f),
                        6.93f, new Vector3(1.18f, 0.9f, 1.1f), goods);
                }
                Pot(centre + Vector2.Right * 3.0f, 6.7f, 2.4f, 2.1f, ceramic[0]);
            }
            else
            {
                for (int i = 0; i < 3; i++)
                {
                    Pot(centre + new Vector2(i * 3.2f - 3.2f, 0f), 6.7f, 2.4f, 2.1f, ceramic[i]);
                }
            }
        }

        static Transform3D CargoAt(Vector2 at, float height, Vector3 size, float yaw) =>
            new(new Basis(Vector3.Up, yaw).ScaledLocal(size), Spatial(at, height));

        // Keep the exposed wood lighter than its edges. Pegs and end grain
        // use the same box batches as the joinery and metal tools.
        void Board(Vector2 at, float top, float width, float depth, Material surface)
        {
            Box(at, top - .66f, width, .88f, depth, soil);
            Box(at, top - .11f, width, .22f, depth, surface);
            for (int side = -1; side <= 1; side += 2)
                Box(at + Vector2.Right * ((width * .5f - 1.5f) * side), top + .04f, .55f, .08f, .51f, iron);
        }

        void Wheel(Vector2 at, float height, float radius, Material spokes)
        {
            // One rim batch per street. The spokes share the seat boards'
            // box batch instead of creating three mesh nodes per wheel.
            Add(PropMesh.Rim, timber, at, height, Vector3.One * radius, Mathf.Pi / 2f);
            Vector3 size = new(radius * 1.68f, .62f, .8f);
            for (int i = 0; i < 3; i++)
                Part(PropMesh.Box, spokes, new Transform3D(
                    new Basis(Vector3.Back, i * Mathf.Pi / 3f).ScaledLocal(size), Spatial(at, height)));
        }

        void Box(Vector2 at, float height, float width, float tall, float depth, Material material, float pitch = 0f) =>
            Add(PropMesh.Box, material, at, height, new Vector3(width, tall, depth * DepthScale), pitch);

        void Pot(Vector2 at, float height, float width, float tall, Material material) =>
            Add(PropMesh.Pot, material, at, height, new Vector3(width, tall, width));

        void Cluster(Vector2 at, float height, Vector3 size, Material material) =>
            Add(PropMesh.Cluster, material, at, height, size);

        void Add(PropMesh shape, Material material, Vector2 at, float height, Vector3 size, float pitch = 0f) =>
            Part(shape, material, new Transform3D(new Basis(Vector3.Right, pitch).ScaledLocal(size), Spatial(at, height)));

        void Part(PropMesh shape, Material material, Transform3D pose)
        {
            if (!furniture.TryGetValue((shape, material), out List<Transform3D>? batch))
            {
                batch = new List<Transform3D>();
                furniture.Add((shape, material), batch);
            }
            batch.Add(pose);
        }
    }

    private enum PropMesh { Box, Pot, Cluster, Rim }

    internal static Image? LoadTownTimber()
    {
        const string path = "res://assets/town/materials/weathered_planks_pixel.png";
        if (Godot.FileAccess.FileExists(path))
        {
            var image = new Image();
            if (image.LoadPngFromBuffer(Godot.FileAccess.GetFileAsBytes(path)) == Error.Ok)
            {
                return image;
            }
            image.Dispose();
        }
        return ResourceLoader.Exists(path) ? ResourceLoader.Load<Texture2D>(path)?.GetImage() : null;
    }

    private StandardMaterial3D? _weatheredTimber;

    private StandardMaterial3D? WeatheredTimber() => _weatheredTimber ??= CreateWeatheredTimber();

    private static StandardMaterial3D? CreateWeatheredTimber()
    {
        using Image? image = LoadTownTimber();
        Texture2D? texture = null;
        if (image is not null)
        {
            image.GenerateMipmaps();
            texture = ImageTexture.CreateFromImage(image);
        }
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
