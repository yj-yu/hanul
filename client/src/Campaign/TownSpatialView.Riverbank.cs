using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private void AddRiverBanks(IReadOnlyList<Vector2> points, float width, Func<Vector2, bool> canPlace)
    {
        var rocks = new List<Transform3D>();
        var moss = new List<Transform3D>();
        for (int i = 1; i < points.Count; i++)
        {
            Vector2 segment = points[i] - points[i - 1];
            int steps = Mathf.Max(1, Mathf.FloorToInt(segment.Length() / 14f));
            for (int step = 0; step < steps; step++)
            {
                Vector2 centre = points[i - 1] + segment * ((step + 0.5f) / steps);
                if (!canPlace(centre))
                {
                    continue;
                }
                for (int side = -1; side <= 1; side += 2)
                {
                    uint roll = TownGround.Hash((int)centre.X * side, (int)centre.Y, 741);
                    Vector2 at = centre + Vector2.Right * side * (width + 2f + roll % 5 * 0.7f);
                    float angle = roll % 32 * 0.196f;
                    float height = 2.7f + roll % 5 * 0.65f;
                    var basis = new Basis(Vector3.Up, angle);
                    rocks.Add(new Transform3D(basis.ScaledLocal(new Vector3(5.8f + roll % 7, height, 5.2f)),
                        Spatial(at, height * 0.40f)));
                    if (roll % 3 != 0)
                    {
                        moss.Add(new Transform3D(basis.ScaledLocal(new Vector3(5.2f, 1.2f, 3.7f)),
                            Spatial(at, height * 0.83f)));
                    }
                }
            }
        }
        Material rock = RoadMaterial("#6d6854", TerrainMaterial.Granite, 0.64f);
        AddFieldInstances(new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 7, Rings = 3, Material = rock }, rocks);
        AddFieldInstances(new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 6, Rings = 3,
            Material = FieldMaterial(new Color("#687145")) }, moss);
    }
}
