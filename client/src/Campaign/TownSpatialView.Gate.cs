using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const float GateRidge = 43f;
    private readonly StandardMaterial3D _lanternPaper = new()
    {
        AlbedoColor = new Color("#d09449"),
        Emission = new Color("#ffb24d"),
        EmissionEnergyMultiplier = 1.2f,
        Roughness = 1f,
    };

    internal Vector2 ProjectRoof(Vector2 world) => _camera.UnprojectPosition(Spatial(world, GateRidge));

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

    private void AddGuardhouse(Rect2 lot, Material stone, Material timber, Material ceramic)
    {
        Vector2 centre = lot.GetCenter();
        float width = lot.Size.X;
        float depth = lot.Size.Y * DepthScale;
        GatePiece(centre, 2f, new Vector3(width, 4f, depth), stone);
        // The upper platform leaves the porch open on all sides, including the existing venue entrance.
        GatePiece(centre, 19f, new Vector3(width * 0.63f, 27f, depth * 0.58f), timber);
        foreach (float x in new[] { -1f, 1f })
        {
            foreach (float z in new[] { -1f, 1f })
            {
                Vector2 corner = centre + new Vector2(x * (lot.Size.X * 0.42f), z * (lot.Size.Y * 0.42f));
                GatePiece(corner, 16f, new Vector3(4f, 24f, 4f), timber);
            }
        }
        GatePiece(centre, 29f, new Vector3(width + 4f, 3f, depth + 4f), timber);
        _fortifications.AddChild(new MeshInstance3D
        {
            Mesh = GateRoof(width / 2f + 4f, ceramic),
            Position = Spatial(centre, 4f),
            Scale = new Vector3(1f, 1f, (depth + 8f) / 38f),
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

    private static ArrayMesh GateRoof(float halfWidth, Material ceramic)
    {
        var roof = new SurfaceTool();
        roof.Begin(Mesh.PrimitiveType.Triangles);
        roof.SetMaterial(ceramic);
        // Short outer eaves turn back up, and the ends of the ridge and eaves lift.
        float[] depth = { -19f, -15f, -7f, 0f, 7f, 15f, 19f };
        float[] height = { 30f, 27f, 33f, GateRidge, 33f, 27f, 30f };
        float[] x = { -halfWidth, -halfWidth + 6f, halfWidth - 6f, halfWidth };
        Vector3 Point(int column, int row) => new(x[column], height[row] + (column is 0 or 3 ? 2f : 0f), depth[row]);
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
