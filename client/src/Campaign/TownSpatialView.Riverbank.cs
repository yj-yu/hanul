using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private void AddRiverBanks(IReadOnlyList<Vector2> points, FieldRiverChannel channel, Func<Vector2, bool> canPlace)
    {
        var rocks = new List<Transform3D>();
        var moss = new List<Transform3D>();
        var chips = new List<Transform3D>();
        var willows = new List<(Vector2 Feet, float Height, uint Seed)>();
        var plants = new List<(Vector2 Feet, float Height, uint Seed)>();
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
                float width = channel.HalfWidthAt(centre.Y);
                for (int side = -1; side <= 1; side += 2)
                {
                    uint roll = TownGround.Hash((int)centre.X * side, (int)centre.Y, 741);
                    Vector2 at = centre + Vector2.Right * side * (width + 3f + roll % 6 * 0.78f);
                    Vector2 willow = centre + Vector2.Right * side * (width + 13f + roll % 6);
                    if (roll % 13 == 4 && willows.Count < 16 && canPlace(willow)
                        && !willows.Any(tree => tree.Feet.DistanceSquaredTo(willow) < 48f * 48f))
                    {
                        willows.Add((willow, 32f + roll % 15, roll));
                    }
                    if (roll % 7 < 2)
                    {
                        Vector2 edge = at + Vector2.Right * (side * (2.8f + (roll >> 12) % 4));
                        if (canPlace(edge))
                        {
                            plants.Add((edge, 9.7f + (roll >> 15) % 9, roll));
                        }
                    }
                    float angle = roll % 32 * 0.196f;
                    float height = 2.5f + roll % 8 * 0.58f;
                    var basis = new Basis(Vector3.Up, angle);
                    rocks.Add(new Transform3D(basis.ScaledLocal(new Vector3(5.8f + roll % 7, height, 5.2f)),
                        GroundSpatial(at, height * 0.37f)));
                    if (roll % 3 == 0)
                    {
                        Vector2 feet = at + new Vector2(side * 5.2f, roll % 5);
                        chips.Add(FieldTransform(feet, 0.2f, new Vector3(5.6f, 1.9f, 7.7f), angle));
                    }
                    if (roll % 3 != 0)
                    {
                        moss.Add(new Transform3D(basis.ScaledLocal(new Vector3(5.2f, 1.2f, 3.7f)),
                            GroundSpatial(at + new Vector2(side, 1f), height * 0.82f)));
                    }
                }
            }
        }
        AddFieldInstances(CliffRock("#777760"), rocks);
        AddFieldInstances(CliffRock("#918c72"), chips);
        AddFieldInstances(new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 6, Rings = 3,
            Material = FieldMaterial(new Color("#687145")) }, moss);
        AddWillows(willows, onField: true);
        AddRiverPlantClusters(plants);
    }
}
