using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    internal Node3D? AddWayGatherModel(string look, Vector2 feet, uint key, Vector2? water)
    {
        if (look is not ("herb" or "ginseng" or "tea" or "mushroom" or "reeds" or "vine" or "sheaf"
            or "ore" or "stone" or "salt" or "log" or "resin" or "hive" or "relic" or "fish"
            or "shell" or "trap" or "wool" or "remains"))
        {
            return null;
        }

        float spin = key % 37 * 0.17f;
        var node = new Node3D { Position = GroundSpatial(feet), Rotation = Vector3.Up * spin, Visible = false };
        _fortifications.AddChild(node);
        Material bark = FieldMaterial(new Color("#65513e"));
        Material soil = FieldMaterial(new Color("#686049"));

        switch (look)
        {
            case "herb":
            case "ginseng":
            case "tea":
            case "vine":
            case "reeds":
            case "sheaf":
                Plants(look);
                break;
            case "mushroom":
                Mushrooms();
                break;
            case "ore":
            case "stone":
            case "salt":
                Stones(look);
                break;
            case "log":
                Log();
                break;
            case "resin":
            case "hive":
                Snag(hive: look == "hive");
                break;
            case "relic":
                Pottery();
                break;
            case "shell":
                ScatterShells();
                break;
            case "fish":
                Basket(fish: true);
                break;
            case "trap":
                Basket(fish: false);
                break;
            case "wool":
                Wool();
                break;
            case "remains":
                Remains();
                break;
        }
        if (water is { } at && look is "fish" or "trap")
        {
            AddFishingTackle(node, at, rod: look == "fish");
        }
        return node;

        void Plants(string plant)
        {
            bool tall = plant is "reeds" or "sheaf";
            Color shade = new(plant switch
            {
                "sheaf" => "#ad8647",
                "reeds" => "#707a49",
                "ginseng" => "#5c8550",
                _ => "#4d7548",
            });
            Color pigment = plant == "sheaf" ? new Color("#c49a58") : shade.Lightened(0.19f);
            var stems = new List<Transform3D>();
            var tips = new List<Transform3D>();
            for (int i = 0; i < (tall ? 8 : 6); i++)
            {
                float turn = i * 2.40f;
                float reach = 2f + i % 3 * 0.9f;
                float height = tall ? 6.3f + i % 5 * 0.94f : 2.6f + i % 3;
                Vector3 foot = new(Mathf.Cos(turn) * reach, 0f, Mathf.Sin(turn) * reach);
                var tilt = new Basis(Vector3.Up, turn) * new Basis(Vector3.Right, 0.16f + i % 4 * 0.07f);
                stems.Add(new Transform3D(tilt.ScaledLocal(new Vector3(tall ? 0.9f : 1.15f, height, 0.75f)), foot + Vector3.Up * height * 0.50f));
                tips.Add(new Transform3D(tilt.ScaledLocal(tall
                    ? new Vector3(1.48f, 3.05f, 1.54f) : new Vector3(3.23f, 1.3f, 2.35f)), foot + Vector3.Up * height * 0.91f));
            }
            var stalk = new CylinderMesh { BottomRadius = 0.5f, TopRadius = 0.12f, Height = 1f,
                RadialSegments = 4, Material = FieldMaterial(shade) };
            AddFieldInstances(stalk, stems, node, castShadows: false);
            AddFieldInstances(FieldOrb("#" + pigment.ToHtml(includeAlpha: false)), tips, node, castShadows: false);
            if (plant is "ginseng" or "herb")
            {
                Mesh cap = FieldOrb(plant == "ginseng" ? "#9c614e" : "#cec68a");
                Model(cap, new Vector3(1.8f, 4.8f, 2.1f), new Vector3(1.6f, 1.6f, 1.4f));
                Model(cap, new Vector3(-1.8f, 3.9f, -2.6f), new Vector3(1.53f, 1.42f, 1.54f));
            }
        }

        void Mushrooms()
        {
            Mesh stem = Round("#ac926e");
            Mesh cap = FieldOrb("#b5754f");
            Mesh capDark = FieldOrb("#9c6249");
            for (int i = 0; i < 5; i++)
            {
                float angle = i * 2.4f;
                float height = 2.0f + (i + key) % 4 * 0.67f;
                Vector3 foot = new(Mathf.Cos(angle) * i * 0.88f, 0f, Mathf.Sin(angle) * i * 1.03f);
                Model(stem, foot + Vector3.Up * (height * 0.5f), new Vector3(0.88f, height, 0.85f));
                Model(i % 2 == 0 ? cap : capDark, foot + Vector3.Up * height, new Vector3(height * 1.03f, height * 0.46f, height));
            }
        }

        void Stones(string mineral)
        {
            Mesh baseStone = CliffRock(mineral == "salt" ? "#b9aea6" : "#776e61");
            Mesh seam = mineral == "ore" ? Round("#719c91", top: 0.02f, faces: 5)
                : CliffRock(mineral == "salt" ? "#e4d9c1" : "#8a8b80");
            Model(baseStone, new Vector3(-1.2f, 1.85f, 0.4f), new Vector3(6.45f, 4.6f, 5.0f), new Vector3(0f, 0.39f, -0.05f));
            Model(baseStone, new Vector3(3.5f, 0.75f, 1.0f), new Vector3(4.3f, 2.2f, 3.85f));
            for (int i = 0; i < 3; i++)
            {
                float height = mineral == "ore" ? 3.7f + i * 0.46f : 1.5f + i * 0.54f;
                Model(seam, new Vector3(i * 1.94f - 2f, 1.25f + height * 0.48f, i % 2 - 1f),
                    new Vector3(2.65f, height, 1.9f), new Vector3(0.13f, i * 0.49f, (i - 1f) * 0.18f));
            }
        }

        void Log()
        {
            Mesh barrel = new CylinderMesh { TopRadius = 0.46f, BottomRadius = 0.5f, Height = 1f,
                RadialSegments = 9, Material = bark };
            Model(barrel, new Vector3(0f, 2.0f, 0f), new Vector3(3.7f, 10.6f, 3.5f), new Vector3(0f, 0f, Mathf.Pi / 2f));
            Mesh cut = Round("#ac8e66", top: 0.5f);
            Model(cut, new Vector3(5.1f, 2.0f, 0f), new Vector3(3.1f, 0.6f, 3.1f), new Vector3(0f, 0f, Mathf.Pi / 2f));
            Mesh lichen = FieldOrb("#687445");
            Model(lichen, new Vector3(-2.6f, 3.35f, 0f), new Vector3(5.1f, 0.84f, 3.25f));
        }

        void Snag(bool hive)
        {
            Mesh trunk = new CylinderMesh { Height = 1f, TopRadius = 0.24f, BottomRadius = 0.5f,
                RadialSegments = 7, Material = bark };
            Model(trunk, new Vector3(0f, 4.25f, 0f), new Vector3(2.95f, 8.5f, 3.14f), new Vector3(0.08f, 0f, 0.22f));
            Model(trunk, new Vector3(1.6f, 6.4f, 1.0f), new Vector3(1.3f, 5.7f, 1.2f), new Vector3(-0.45f, 0f, -0.58f));
            if (hive)
            {
                Mesh cells = FieldOrb("#b99046");
                Model(cells, new Vector3(2.62f, 4.2f, 0.7f), new Vector3(3.65f, 4.39f, 3.26f));
                Model(FieldOrb("#755330"), new Vector3(2.77f, 3.37f, 1.99f), new Vector3(1.12f, 1.2f, 0.61f));
            }
            else
            {
                Mesh amber = FieldOrb("#c89951");
                Model(amber, new Vector3(-0.91f, 4.1f, 1.06f), new Vector3(1.42f, 5f, 1.28f));
            }
        }

        void Pottery()
        {
            Mesh clay = Round("#92766b", top: 0.45f);
            Model(clay, new Vector3(-1.2f, 2.42f, 0f), new Vector3(4.95f, 4.82f, 4.7f));
            Model(Round("#b7aa85"), new Vector3(-1.2f, 4.9f, 0f), new Vector3(3.35f, 1.1f, 3.42f));
            Model(FieldOrb("#7e715b"), new Vector3(2.46f, 0.5f, 1.28f), new Vector3(3.22f, 1.04f, 2.14f), new Vector3(0f, 0.65f, 0.31f));
        }

        void ScatterShells()
        {
            Mesh shell = FieldOrb("#d3c4a2");
            for (int i = 0; i < 4; i++)
            {
                float angle = 1.6f + i * 2.4f;
                Model(shell, new Vector3(Mathf.Cos(angle) * 3.9f, 0.66f, Mathf.Sin(angle) * 2.55f),
                    new Vector3(2.7f + i % 2 * 1.05f, 1.45f, 2.42f), new Vector3(0f, angle, 0.18f));
            }
        }

        void Basket(bool fish)
        {
            Mesh rim = Round(fish ? "#9a7e56" : "#8b7354", top: 0.5f);
            Model(rim, new Vector3(0f, 1.57f, 0f), new Vector3(7.8f, 3.2f, 6.05f));
            Model(Round("#544538"), new Vector3(0f, 3.27f, 0f), new Vector3(6.47f, 0.44f, 5.4f));
            if (!fish)
            {
                AddPiece(node, new Vector3(0f, 5.08f, 0f), new Vector3(8.4f, 0.72f, 7.5f), bark);
                AddPiece(node, new Vector3(3.0f, 2.85f, 1.83f), new Vector3(0.73f, 5.75f, 0.68f), soil, 0.14f);
                return;
            }
            Mesh skin = FieldOrb("#839f9a");
            for (int i = -1; i <= 1; i++)
            {
                Model(skin, new Vector3(i * 1.82f, 3.55f, 0f), new Vector3(1.39f, 0.78f, 4.64f), new Vector3(0f, i * 0.18f, 0f));
            }
        }

        void Wool()
        {
            Mesh fleece = FieldOrb("#b9ad93");
            Model(fleece, new Vector3(0f, 1.97f, 0f), new Vector3(8.2f, 3.9f, 5.89f));
            AddPiece(node, new Vector3(0f, 3.39f, 0.11f), new Vector3(0.87f, 0.65f, 6.0f), soil);
        }

        void Remains()
        {
            Mesh pale = FieldOrb("#aca181");
            Model(pale, new Vector3(-1.9f, 1.28f, -1.3f), new Vector3(3.63f, 3f, 3.29f));
            AddPiece(node, new Vector3(1.1f, 0.39f, 0.9f), new Vector3(4.2f, 0.84f, 0.8f), FieldMaterial(new Color("#a29473")), 0.14f);
            Model(FieldOrb("#77644e"), new Vector3(2.45f, 0.94f, -1.9f), new Vector3(3.12f, 2.07f, 4.02f));
        }

        static CylinderMesh Round(string color, float top = 0.34f, int faces = 8) => new()
        {
            Height = 1f,
            BottomRadius = 0.5f,
            TopRadius = top,
            RadialSegments = faces,
            Material = FieldMaterial(new Color(color)),
        };

        void Model(Mesh mesh, Vector3 at, Vector3 size, Vector3 rotation = default)
        {
            node.AddChild(new MeshInstance3D
            {
                Mesh = mesh,
                Position = at,
                Scale = size,
                Rotation = rotation,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }
    }

    private void AddFishingTackle(Node3D root, Vector2 water, bool rod)
    {
        float waterHeight = rod ? TravelChannelLevel : 0.23f;
        Vector3 end = root.Transform.AffineInverse() * Spatial(water, waterHeight + 0.12f);
        Vector3 forward = new Vector3(end.X, 0f, end.Z).Normalized();
        Vector3 side = forward.Cross(Vector3.Up);
        Vector3 grip = Vector3.Up * 3.5f - forward * 3.4f;
        var mesh = FieldSurface();

        if (rod)
        {
            Vector3 bend = Vector3.Up * 10.9f + forward * end.Length() * 0.31f;
            Vector3 tip = Vector3.Up * 9.1f + forward * end.Length() * 0.66f;
            Ribbon(grip, bend, 0.66f, new Color("#b3945b"));
            Ribbon(bend, tip, 0.38f, new Color("#d1b57a"));
            Ribbon(tip, end, 0.18f, new Color("#d4d5bf"));
        }
        else
        {
            Ribbon(grip + forward * 4f, end, 0.34f, new Color("#b29367"));
        }
        Ribbon(end - Vector3.Up * 0.10f, end + Vector3.Up * 0.82f, 1.15f, new Color("#e9d397"));
        Ribbon(end + Vector3.Up * 0.82f, end + Vector3.Up * 1.88f, 0.86f, new Color("#d98462"));
        root.AddChild(new MeshInstance3D
        {
            Name = "FishingTackle",
            Mesh = mesh.Commit(),
            MaterialOverride = _fishingTackleMaterial ??= new StandardMaterial3D
            {
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                VertexColorUseAsAlbedo = true,
                VertexColorIsSrgb = true,
                Roughness = 0.82f,
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        void Ribbon(Vector3 from, Vector3 to, float width, Color color)
        {
            Vector3 across = side * (width * 0.5f);
            Vector3 upright = (to - from).Normalized().Cross(side) * (width * 0.5f);
            Strip(across);
            Strip(upright);

            void Strip(Vector3 axis)
            {
                mesh.SetColor(color);
                mesh.SetNormal(Vector3.Up);
                mesh.AddVertex(from - axis);
                mesh.AddVertex(to - axis);
                mesh.AddVertex(to + axis);
                mesh.AddVertex(from - axis);
                mesh.AddVertex(to + axis);
                mesh.AddVertex(from + axis);
            }
        }
    }

    private StandardMaterial3D? _fishingTackleMaterial;
}
