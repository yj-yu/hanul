using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const float GateRidge = 32f;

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
        }
        GatePiece(centre, 22f, new Vector3(span + 10f, 5f, 16f), timber);
        GatePiece(centre, 25f, new Vector3(span + 14f, 2f, 23f), timber);
        GatePiece(centre, GateRidge, new Vector3(span + 18f, 2f, 3f), ceramic);
        _fortifications.AddChild(new MeshInstance3D
        {
            Mesh = GateRoof(halfSpan + 10f, ceramic),
            Position = Spatial(centre),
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
        float[] depth = { -13f, -10f, -5f, 0f, 5f, 10f, 13f };
        float[] height = { 26f, 25f, 28f, GateRidge, 28f, 25f, 26f };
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
