using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private void AddQuays(TownPlan plan, int tile, IReadOnlyList<Building> buildings, Material stone, Material timber)
    {
        Material boards = WeatheredTimber() ?? timber;
        StandardMaterial3D canvas = FieldMaterial(new Color("#b28a51"));
        canvas.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
        var caps = new List<Transform3D>();
        var steps = new List<Transform3D>();
        var boats = new List<Transform3D>();
        Vector2I[] directions = { Vector2I.Up, Vector2I.Right, Vector2I.Down, Vector2I.Left };
        for (int y = 1; y < plan.Height - 1; y++)
        {
            for (int x = 1; x < plan.Width - 1; x++)
            {
                if (plan[x, y] is not (TownTile.Road or TownTile.Plaza))
                {
                    continue;
                }
                foreach (Vector2I direction in directions)
                {
                    if (plan[x + direction.X, y + direction.Y] != TownTile.Water)
                    {
                        continue;
                    }
                    Vector2 normal = direction;
                    Vector2 centre = (new Vector2(x + 0.5f, y + 0.5f) + normal * 0.5f) * tile;
                    var along = new Vector2(-normal.Y, normal.X);
                    float yaw = direction.X == 0 ? 0f : Mathf.Pi / 2f;
                    var basis = new Basis(Vector3.Up, yaw);
                    float stretch = direction.X == 0 ? 1f : DepthScale;
                    caps.Add(new Transform3D(basis.ScaledLocal(new Vector3(tile * stretch, 1.5f, 2.9f)),
                        Spatial(centre + normal * 0.5f, Deck - 0.54f)));
                    uint hash = TownGround.Hash(x, y, 768);
                    if (hash % 9 == 1)
                    {
                        for (int i = 0; i < 4; i++)
                        {
                            steps.Add(new Transform3D(basis.ScaledLocal(new Vector3(tile * stretch - 3f, 7.2f - i * 1.65f, 4f)),
                                Spatial(centre + normal * (2f + i * 2.15f), Canal + (7.2f - i * 1.65f) / 2f)));
                        }
                    }
                    else if (hash % 7 == 2)
                    {
                        Vector2 mid = centre + normal * 8.2f + along * 1.75f;
                        int aheadX = x + direction.X + (int)along.X;
                        int aheadY = y + direction.Y + (int)along.Y;
                        if (plan.InBounds(aheadX, aheadY) && plan[aheadX, aheadY] == TownTile.Water
                            && !boats.Any(boat => boat.Origin.DistanceSquaredTo(Spatial(mid, Canal)) < 38f * 38f))
                        {
                            boats.Add(new Transform3D(basis, Spatial(mid, Canal)));
                        }
                    }
                }
            }
        }
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = stone }, caps);
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = stone }, steps);
        if (HasOpenHarbour(plan))
        {
            foreach (Building building in buildings)
            {
                if (building.Shape != Hanul.Sim.Content.StructureShape.Dock)
                {
                    continue;
                }
                float dock = building.Bounds.GetCenter().X;
                foreach (float offset in new[] { -24f, 24f })
                {
                    float x = Mathf.Clamp(dock + offset, 19f, plan.Width * tile - 19f);
                    int col = Mathf.FloorToInt(x / tile);
                    float y = Mathf.Max(
                        HarbourShore(plan, Mathf.Max(0, col - 1), tile),
                        HarbourShore(plan, Mathf.Min(plan.Width - 1, col + 1), tile)) + 13f;
                    Vector3 mooring = Spatial(new Vector2(x, y), Canal);
                    if (y < plan.Height * tile - 5f && !boats.Any(boat => boat.Origin.DistanceSquaredTo(mooring) < 32f * 32f))
                    {
                        var yaw = new Basis(Vector3.Up, (offset < 0f ? -0.17f : 0.12f));
                        boats.Add(new Transform3D(yaw, mooring));
                    }
                }
            }
        }
        AddFieldInstances(SampanHull(boards), boats);
        AddFieldInstances(SampanCover(canvas), boats);
    }

    private static ArrayMesh SampanHull(Material material)
    {
        var hull = FieldSurface();
        hull.SetMaterial(material);
        Vector2[] knots = { new(-16f, 0.4f), new(-11f, 3.6f), new(-5.5f, 4.7f), new(5.5f, 4.7f), new(11f, 3.4f), new(16f, 0.35f) };
        for (int i = 1; i < knots.Length; i++)
        {
            Vector2 a = knots[i - 1], b = knots[i];
            for (int side = -1; side <= 1; side += 2)
            {
                AddQuad(hull,
                    new Vector3(a.X, 0.1f, a.Y * side * 0.66f),
                    new Vector3(b.X, 0.1f, b.Y * side * 0.66f),
                    new Vector3(a.X, a.Y < 1f ? 4.4f : 2.8f, a.Y * side),
                    new Vector3(b.X, b.Y < 1f ? 4.4f : 2.8f, b.Y * side), side < 0);
            }
            AddQuad(hull, new Vector3(a.X, 0.85f, -a.Y * 0.78f), new Vector3(b.X, 0.85f, -b.Y * 0.78f),
                new Vector3(a.X, 0.85f, a.Y * 0.78f), new Vector3(b.X, 0.85f, b.Y * 0.78f), flip: false);
        }
        hull.GenerateNormals();
        return hull.Commit();
    }

    private static ArrayMesh SampanCover(Material material)
    {
        var roof = FieldSurface();
        roof.SetMaterial(material);
        for (int i = 0; i < 8; i++)
        {
            float angle = i * Mathf.Pi / 8f;
            float next = (i + 1) * Mathf.Pi / 8f;
            Vector3 at = new(0f, 2.65f + Mathf.Sin(angle) * 4.2f, Mathf.Cos(angle) * 3.6f);
            Vector3 end = new(0f, 2.65f + Mathf.Sin(next) * 4.2f, Mathf.Cos(next) * 3.6f);
            AddQuad(roof, end + Vector3.Left * 5.2f, end + Vector3.Right * 5.2f,
                at + Vector3.Left * 5.2f, at + Vector3.Right * 5.2f, flip: false);
        }
        roof.GenerateNormals();
        return roof.Commit();
    }

    private static void AddQuad(SurfaceTool surface, Vector3 a, Vector3 b, Vector3 c, Vector3 d, bool flip)
    {
        surface.AddVertex(a);
        surface.AddVertex(flip ? c : b);
        surface.AddVertex(flip ? b : c);
        surface.AddVertex(c);
        surface.AddVertex(flip ? d : b);
        surface.AddVertex(flip ? b : d);
    }
}
