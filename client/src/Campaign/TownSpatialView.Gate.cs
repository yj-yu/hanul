using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const float GateRidge = 43f;
    internal readonly record struct Building(Rect2 Bounds, StructureShape Shape, Facing Facing, string RoofStyle)
    {
        public bool Open => Shape is StructureShape.Stall or StructureShape.Market or StructureShape.Pavilion;
        public bool Civic => Shape is StructureShape.Hall or StructureShape.Palace or StructureShape.Temple
            or StructureShape.School or StructureShape.Library or StructureShape.Barracks;
        public float Ridge => Open ? 27f : Civic ? 44f : 34f;
        public float Eave => 27f * Ridge / GateRidge;
        public float RoofHeight => RoofStyle switch
        {
            "flat" => Eave + 5.5f,
            "felt" => Eave + 3f + (Ridge - Eave) * 0.72f,
            _ => Ridge + 3f,
        };
    }
    private readonly StandardMaterial3D _lanternPaper = new()
    {
        AlbedoColor = new Color("#d09449"),
        Emission = new Color("#ffb24d"),
        EmissionEnergyMultiplier = 1.2f,
        Roughness = 1f,
    };

    internal Vector2 ProjectHeight(Vector2 world, float height) => _camera.UnprojectPosition(Spatial(world, height));
    internal Vector2 ProjectRoof(Vector2 world) => ProjectHeight(world, GateRidge);

    private void AddGate(Vector2 centre, float span, Material stone, Material timber, Material ceramic)
    {
        // Keep both pillars outside the opening and put the beam above the walking space.
        float halfSpan = span / 2f;
        foreach (float side in new[] { -1f, 1f })
        {
            Vector2 pier = centre + new Vector2(side * (halfSpan + 2f), 0f);
            GatePiece(pier, 2f, new Vector3(7f, 4f, 17f), stone);
            GatePiece(pier, 12f, new Vector3(4f, 20f, 14f), timber);
            Vector2 lantern = pier + new Vector2(-side * 2f, 7f);
            GatePiece(lantern, 16f, new Vector3(4f, 6f, 4f), _lanternPaper);
            GatePiece(lantern, 19f, new Vector3(6f, 1.5f, 6f), timber);
            GatePiece(lantern, 13f, new Vector3(5f, 1.5f, 5f), timber);
        }
        GatePiece(centre, 22f, new Vector3(span + 10f, 5f, 16f), timber);
        GatePiece(centre, 25f, new Vector3(span + 14f, 3f, 28f), timber);
        GatePiece(centre, GateRidge, new Vector3(span + 18f, 2f, 3f), ceramic);
        _fortifications.AddChild(new MeshInstance3D
        {
            Mesh = GateRoof(halfSpan + 10f, ceramic),
            Position = Spatial(centre),
        });
    }

    private void AddBuildings(IReadOnlyList<Building> buildings, Shader shader, Material stone, Material timber,
        Material ceramic, TownStyleDef? style)
    {
        TownColors? colors = style?.Colors;
        Color roofColor = MaterialColor(colors?.Roof ?? "#68637b");
        Color accent = MaterialColor(colors?.Accent ?? "#a66b53");
        Material plaster = WallMaterial(shader, MaterialColor(colors?.Wall ?? "#ad8b6b"), new Vector2(17f, 14f), stagger: false);
        Material marketRoof = RoofMaterial(shader, roofColor.Lerp(accent, 0.58f), style?.Roof);
        Material houseRoof = RoofMaterial(shader, roofColor.Darkened(0.16f), style?.Roof);
        Material door = WallMaterial(shader, accent.Darkened(0.53f), new Vector2(4f, 21f), stagger: false);
        var crown = TreeCrown(new Color("#476746"));
        var tips = TreeCrown(new Color("#728648"));
        Material bark = WallMaterial(shader, new Color("#594335"), new Vector2(4f, 21f), stagger: false);
        foreach (Building building in buildings)
        {
            if (building.Shape is StructureShape.Tree or StructureShape.Garden)
            {
                if (building.Shape == StructureShape.Garden)
                {
                    Vector2 size = building.Bounds.Size;
                    GatePiece(building.Bounds.GetCenter(), 1f, new Vector3(size.X - 2f, 2f, (size.Y - 2f) * DepthScale), stone);
                }
                AddTree(building.Bounds, bark, crown, tips);
                continue;
            }
            Material roof = building.Open || building.Shape is StructureShape.Tavern or StructureShape.Shop ? marketRoof
                : building.Civic ? ceramic : houseRoof;
            AddBuilding(building, stone, timber, plaster, roof, door);
        }
    }

    private static SphereMesh TreeCrown(Color color) => new()
    {
        Radius = 9f,
        Height = 14f,
        RadialSegments = 8,
        Rings = 4,
        Material = new StandardMaterial3D
        {
            AlbedoColor = color,
            DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Toon,
            Roughness = 1f,
        },
    };

    private void AddTree(Rect2 lot, Material bark, Mesh crown, Mesh tips)
    {
        Vector2 centre = lot.GetCenter();
        GatePiece(centre, 6f, new Vector3(4f, 12f, 4f), bark);
        // Three unequal clusters leave a readable trunk, silhouette and sunlit crown.
        Leaf(crown, new Vector3(-5f, 15f, 2f), 0.88f);
        Leaf(crown, new Vector3(5f, 16f, -2f), 0.96f);
        Leaf(tips, new Vector3(-1f, 21f, -2f), 0.82f);

        void Leaf(Mesh mesh, Vector3 offset, float scale) =>
            _fortifications.AddChild(new MeshInstance3D
            {
                Mesh = mesh,
                Position = Spatial(centre) + offset,
                Scale = Vector3.One * scale,
            });
    }

    private void AddBuilding(Building building, Material stone, Material timber, Material plaster, Material ceramic, Material door)
    {
        Rect2 lot = building.Bounds;
        Vector2 centre = lot.GetCenter();
        float width = lot.Size.X;
        float depth = lot.Size.Y * DepthScale;
        float heightScale = building.Ridge / GateRidge;
        float eave = building.Eave;
        string roofStyle = building.RoofStyle;
        GatePiece(centre, 1.5f, new Vector3(width, 3f, depth), stone);
        if (!building.Open)
        {
            GatePiece(centre, 3f + eave / 2f, new Vector3(width * 0.74f, eave, depth * 0.70f), plaster);
            Vector2 front = building.Facing switch
            {
                Facing.North => Vector2.Up,
                Facing.East => Vector2.Right,
                Facing.West => Vector2.Left,
                _ => Vector2.Down,
            };
            Vector2 porch = centre + front * lot.Size * new Vector2(0.375f, 0.354f);
            Vector3 doorway = front.X == 0f ? new Vector3(7f, 10f, 1.5f) : new Vector3(1.5f, 10f, 7f);
            GatePiece(porch, 8f, doorway, door);
            Vector2 side = new(-front.Y, front.X);
            Vector3 pane = front.X == 0f ? new Vector3(4f, 4f, 1.6f) : new Vector3(1.6f, 4f, 4f);
            if ((side.X == 0f ? depth : width) >= 27f)
            {
                GatePiece(porch + side * 8f, 12f, pane, _lanternPaper);
                GatePiece(porch - side * 8f, 12f, pane, _lanternPaper);
            }
        }
        for (int i = 0; i < 4; i++)
        {
            var corner = new Vector2((i & 1) == 0 ? -0.42f : 0.42f, i < 2 ? -0.42f : 0.42f) * lot.Size;
            GatePiece(centre + corner, 3f + eave / 2f, new Vector3(3f, eave, 3f), timber);
        }
        GatePiece(centre, eave + 2f, new Vector3(width + 4f, 3f, depth + 4f), timber);
        if (roofStyle == "flat")
        {
            GatePiece(centre, eave + 4f, new Vector3(width + 6f, 3f, depth + 6f), ceramic);
            return;
        }
        if (roofStyle is "dome" or "shell" or "felt")
        {
            float lift = (building.Ridge - eave) * (roofStyle == "felt" ? 0.72f : 1f);
            _fortifications.AddChild(new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 1f, Height = 2f, IsHemisphere = true, RadialSegments = 12, Rings = 6, Material = ceramic },
                Position = Spatial(centre, eave + 3f),
                Scale = new Vector3(width / 2f + 3f, lift, depth / 2f + 3f),
            });
            return;
        }
        _fortifications.AddChild(new MeshInstance3D
        {
            Mesh = GateRoof(width / 2f + 4f, ceramic, curved: roofStyle == "curved_tile"),
            Position = Spatial(centre, 3f),
            Scale = new Vector3(1f, heightScale, (depth + 8f) / 38f),
        });
    }

    private void GatePiece(Vector2 centre, float height, Vector3 size, Material material)
    {
        _fortifications.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size, Material = material },
            Position = Spatial(centre, height),
        });
    }

    private static ArrayMesh GateRoof(float halfWidth, Material ceramic, bool curved = true)
    {
        var roof = new SurfaceTool();
        roof.Begin(Mesh.PrimitiveType.Triangles);
        roof.SetMaterial(ceramic);
        // Short outer eaves turn back up, and the ends of the ridge and eaves lift.
        float[] depth = { -19f, -15f, -7f, 0f, 7f, 15f, 19f };
        float[] height = curved ? new[] { 30f, 27f, 33f, GateRidge, 33f, 27f, 30f }
            : new[] { 27f, 30f, 37f, GateRidge, 37f, 30f, 27f };
        float[] x = { -halfWidth, -halfWidth + 6f, halfWidth - 6f, halfWidth };
        Vector3 Point(int column, int row) => new(x[column], height[row] + (curved && column is 0 or 3 ? 2f : 0f), depth[row]);
        for (int column = 0; column < x.Length - 1; column++)
        {
            for (int row = 0; row < depth.Length - 1; row++)
            {
                Vector3 a = Point(column, row);
                Vector3 b = Point(column + 1, row);
                Vector3 c = Point(column, row + 1);
                Vector3 d = Point(column + 1, row + 1);
                // Godot considers clockwise triangles front-facing.
                Vector3 normal = (c - a).Cross(b - a).Normalized();
                roof.SetNormal(normal);
                roof.AddVertex(a);
                roof.AddVertex(b);
                roof.AddVertex(c);
                roof.AddVertex(b);
                roof.AddVertex(d);
                roof.AddVertex(c);
            }
        }
        return roof.Commit();
    }
}
