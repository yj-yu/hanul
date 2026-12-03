using Godot;
using Hanul.Client.Campaign;

namespace Hanul.Client;

public partial class BattleRelief
{
    private sealed class EquipmentKit
    {
        internal readonly Mesh Ram;
        internal readonly Mesh Tower;
        internal readonly Mesh Beam;
        internal readonly Mesh Bridge;
        internal readonly Mesh Ladder;
        internal readonly Mesh Wheel;
        internal readonly Mesh Wreck;
        internal readonly Mesh Shade;

        internal EquipmentKit()
        {
            using Image? planks = TownSpatialView.LoadTownTimber();
            planks?.GenerateMipmaps();
            Material wood = new StandardMaterial3D
            {
                AlbedoTexture = planks is null ? null : ImageTexture.CreateFromImage(planks),
                AlbedoColor = new Color("#d0ae80"),
                TextureFilter = BaseMaterial3D.TextureFilterEnum.NearestWithMipmaps,
                Roughness = 0.96f,
                Uv1Triplanar = true,
                Uv1Scale = Vector3.One / 9f,
            };
            Material timber = Paint("#8b6240");
            Material iron = Paint("#45494a");
            Material hide = Paint("#82684f");
            Material rope = Paint("#b89a69");
            Material brass = Paint("#b7985e");
            Material charred = Paint("#3b2b25");
            Ram = RamShelter(wood, timber, hide, rope);
            Tower = SiegeTower(wood, timber, hide, iron);
            Beam = RamBeam(wood, iron);
            Bridge = SlattedBridge(wood, timber, iron);
            Ladder = WoodenLadder(wood, rope);
            Wheel = SpokedWheel(timber, iron, brass);
            Wreck = SplinteredCart(charred, timber, iron);
            Shade = new PlaneMesh
            {
                Size = Vector2.One,
                Material = new StandardMaterial3D
                {
                    AlbedoTexture = WorldLight.Glow,
                    AlbedoColor = new Color(0.04f, 0.046f, 0.05f, 0.46f),
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                },
            };
        }

        private static Mesh RamShelter(Material wood, Material timber, Material hide, Material rope)
        {
            var model = new EquipmentMesh();
            foreach (float z in new[] { -10f, 10f })
            {
                model.Box(timber, new Vector3(0f, 5f, z), new Vector3(43f, 3.5f, 3f));
                for (int i = -1; i <= 1; i++)
                {
                    float x = i * 18f;
                    model.Box(wood, new Vector3(x, 13f, z), new Vector3(3f, 19f, 3f));
                    model.Box(rope, new Vector3(x, 18f, z), new Vector3(3.5f, 1.5f, 3.5f));
                }
                model.Bar(timber, new Vector3(-18f, 7f, z), new Vector3(-5f, 19f, z), 2.4f);
                model.Bar(timber, new Vector3(18f, 7f, z), new Vector3(5f, 19f, z), 2.4f);
            }
            for (int section = -2; section <= 2; section++)
            {
                float x = section * 8.2f;
                model.Bar(hide, new Vector3(x, 20f, -13f), new Vector3(x, 28.5f, 0f), 0.9f, 8.7f);
                model.Bar(hide, new Vector3(x, 28.5f, 0f), new Vector3(x, 20f, 13f), 0.9f, 8.7f);
            }
            foreach (float x in new[] { -20.5f, -12.3f, -4.1f, 4.1f, 12.3f, 20.5f })
            {
                model.Bar(timber, new Vector3(x, 20.5f, -13f), new Vector3(x, 29f, 0f), 1.25f);
                model.Bar(timber, new Vector3(x, 29f, 0f), new Vector3(x, 20.5f, 13f), 1.25f);
            }
            model.Box(timber, new Vector3(0f, 28.6f, 0f), new Vector3(43f, 2f, 2.3f));
            foreach (float x in new[] { -12f, 10f })
            {
                model.Bar(rope, new Vector3(x, 24f, 0f), new Vector3(x, 10f, 0f), 1.2f);
            }
            return model.Create();
        }

        private static Mesh SiegeTower(Material wood, Material timber, Material hide, Material iron)
        {
            var model = new EquipmentMesh();
            model.Box(timber, new Vector3(0f, 5f, 0f), new Vector3(33f, 4f, 25f));
            model.Box(wood, new Vector3(0f, TowerDeck - 1.15f, 0f), new Vector3(28f, 2.3f, 24f));
            model.Box(wood, new Vector3(-2f, 33f, 0f), new Vector3(32f, 2f, 27f));
            foreach (float z in new[] { -11f, 11f })
            {
                foreach (float x in new[] { -13f, 12f })
                {
                    model.Box(timber, new Vector3(x, 18.5f, z), new Vector3(3.5f, 31f, 3.5f));
                    model.Box(iron, new Vector3(x, 22f, z), new Vector3(4f, 1.6f, 4f));
                }
                model.Box(wood, new Vector3(0f, 12f, z), new Vector3(24f, 13f, 1.6f));
                model.Box(hide, new Vector3(-3f, 27.3f, z), new Vector3(17f, 8f, 1.6f));
                model.Bar(timber, new Vector3(-12f, 5f, z), new Vector3(12f, TowerDeck, z), 2f);
                model.Bar(timber, new Vector3(12f, 5f, z), new Vector3(-12f, TowerDeck, z), 2f);
            }
            model.Box(wood, new Vector3(12f, 12f, 0f), new Vector3(2.2f, 13f, 22f));
            model.Box(timber, new Vector3(-14f, 22f, 0f), new Vector3(2.9f, 3f, 25f));
            for (int band = -1; band <= 1; band++)
            {
                model.Box(timber, new Vector3(-7f + band * 8f, 35f, -12f), new Vector3(3.8f, 2.1f, 2.2f));
                model.Box(timber, new Vector3(-7f + band * 8f, 35f, 12f), new Vector3(3.8f, 2.1f, 2.2f));
            }
            return model.Create();
        }

        private static Mesh RamBeam(Material wood, Material iron)
        {
            var model = new EquipmentMesh();
            model.Box(wood, new Vector3(1.5f, 0f, 0f), new Vector3(47f, 5f, 5.2f));
            foreach (float x in new[] { -16f, 17.3f, 23.2f })
            {
                model.Box(iron, new Vector3(x, 0f, 0f), new Vector3(2.2f, 6f, 6f));
            }
            model.Box(iron, new Vector3(24f, 0f, 0f), new Vector3(4.5f, 4.1f, 4.1f));
            return model.Create();
        }

        private static Mesh SlattedBridge(Material wood, Material timber, Material iron)
        {
            var model = new EquipmentMesh();
            for (int i = 0; i < 6; i++)
            {
                float width = BridgeLength / 6f;
                model.Box(wood, new Vector3((i + 0.5f) * width, 0f, 0f), new Vector3(width - 0.18f, 1.5f, 16f));
            }
            foreach (float z in new[] { -7f, 7f })
            {
                model.Box(timber, new Vector3(BridgeLength / 2f, -0.4f, z), new Vector3(BridgeLength, 1.7f, 2f));
                model.Box(iron, new Vector3(2f, 0.1f, z), new Vector3(3.4f, 2.1f, 2.5f));
            }
            return model.Create();
        }

        private static Mesh WoodenLadder(Material wood, Material rope)
        {
            var model = new EquipmentMesh();
            foreach (float z in new[] { -4f, 4f })
            {
                model.Box(wood, new Vector3(15f, 0f, z), new Vector3(30f, 1.8f, 1.8f));
            }
            for (int i = 1; i <= 7; i++)
            {
                float x = i * 3.8f;
                model.Box(wood, new Vector3(x, 0.15f, 0f), new Vector3(1.3f, 1.15f, 9.4f));
                foreach (float z in new[] { -4f, 4f })
                {
                    model.Box(rope, new Vector3(x, 0f, z), new Vector3(1.7f, 2.15f, 2.15f));
                }
            }
            return model.Create();
        }

        private static Mesh SpokedWheel(Material wood, Material iron, Material brass)
        {
            var model = new EquipmentMesh();
            for (int i = 0; i < 10; i++)
            {
                float angle = i * Mathf.Tau / 10f;
                Vector2 a = Vector2.FromAngle(angle) * (WheelRadius - 0.60f);
                Vector2 b = Vector2.FromAngle(angle + Mathf.Tau / 10f) * (WheelRadius - 0.60f);
                model.Bar(iron, new Vector3(a.X, a.Y, 0f), new Vector3(b.X, b.Y, 0f), 1.25f, 1.8f);
                if ((i & 1) == 0)
                {
                    model.Bar(wood, Vector3.Zero, new Vector3(a.X, a.Y, 0f), 0.85f, 1.3f);
                }
            }
            model.Box(brass, Vector3.Zero, new Vector3(1.8f, 1.8f, 2.6f));
            return model.Create();
        }

        private static Mesh SplinteredCart(Material wood, Material timber, Material iron)
        {
            var model = new EquipmentMesh();
            for (int i = 0; i < 8; i++)
            {
                float x = (i % 4 - 1.5f) * 9f;
                float z = (i / 4 - 0.5f) * 12f;
                float yaw = (i - 2) * 0.47f;
                model.Box(i % 3 == 0 ? timber : wood, new Vector3(x, 1.2f + i % 3, z),
                    new Vector3(17f - i % 4, 1.9f, 3.1f), new Basis(Vector3.Up, yaw));
            }
            model.Box(iron, new Vector3(-8f, 2.2f, 2f), new Vector3(4.5f, 2.3f, 5f));
            return model.Create();
        }
    }

    private sealed class EquipmentMesh
    {
        private readonly Dictionary<Material, (BoxMesh Box, SurfaceTool Surface)> _surfaces = [];

        internal void Box(Material material, Vector3 centre, Vector3 size, Basis? orientation = null)
        {
            if (!_surfaces.TryGetValue(material, out var part))
            {
                part = (new BoxMesh { Size = Vector3.One }, new SurfaceTool());
                part.Surface.Begin(Mesh.PrimitiveType.Triangles);
                _surfaces.Add(material, part);
            }
            Basis basis = (orientation ?? Basis.Identity).ScaledLocal(size);
            part.Surface.AppendFrom(part.Box, 0, new Transform3D(basis, centre));
        }

        internal void Bar(Material material, Vector3 a, Vector3 b, float thickness, float? width = null)
        {
            Vector3 x = (b - a).Normalized();
            Vector3 axis = Mathf.Abs(x.Y) > 0.98f ? Vector3.Back : Vector3.Up;
            Vector3 z = x.Cross(axis).Normalized();
            Vector3 y = z.Cross(x);
            Box(material, (a + b) * 0.5f, new Vector3(a.DistanceTo(b), thickness, width ?? thickness), new Basis(x, y, z));
        }

        internal Mesh Create()
        {
            var mesh = new ArrayMesh();
            foreach (var (material, part) in _surfaces)
            {
                part.Surface.SetMaterial(material);
                part.Surface.Commit(mesh);
                part.Surface.Dispose();
            }
            return mesh;
        }
    }
}
