using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private void AddQuays(TownPlan plan, int tile, IReadOnlyList<Building> buildings, Material stone, Material timber)
    {
        Material boards = WeatheredTimber() ?? timber;
        Material sailcloth = AwningCloth(new Color("#a48153"), new Color("#594b39"), archedCover: true);
        Material binding = FieldMaterial(new Color("#614b32"));
        Material gunwale = FieldMaterial(new Color("#99724b"));
        var caps = new List<Transform3D>();
        var steps = new List<Transform3D>();
        var boats = new List<Transform3D>();
        var moorings = new List<(Transform3D Boat, Vector3 Bank)>();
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
                            Vector2 bank = centre - normal * 1.65f + along * 5.7f;
                            Berth(new Transform3D(basis, Spatial(mid, Canal)), bank);
                        }
                    }
                }
            }
        }
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = stone }, caps);
        AddFieldInstances(new BoxMesh { Size = Vector3.One, Material = stone }, steps);
        if (HasOpenHarbour(plan))
        {
            int firstOpenBerth = moorings.Count;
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
                        Vector2 bank = new(x + (offset < 0f ? 5.3f : -5.3f), HarbourShore(plan, col, tile) - 2.4f);
                        Berth(new Transform3D(yaw, mooring), bank);
                    }
                }
            }
            AddHarbourLedges(plan, tile, boats);
            AddHarbourMooringRipples(moorings, firstOpenBerth);
        }
        var sheltered = new List<Transform3D>();
        var freight = new List<Transform3D>();
        for (int i = 0; i < boats.Count; i++)
        {
            (i % 3 == 1 ? freight : sheltered).Add(boats[i]);
        }
        AddFieldInstances(SampanHull(boards, trim: false), boats);
        AddFieldInstances(SampanHull(gunwale, trim: true), boats);
        AddFieldInstances(SampanCover(sailcloth, ribs: false), sheltered);
        AddFieldInstances(SampanCover(binding, ribs: true), sheltered);
        if (freight.Count != 0)
        {
            ArrayMesh? cargo = LoadFixtureMesh("res://assets/town/outdoors/quay-cargo.glb");
            if (cargo?.SurfaceGetMaterial(0) is BaseMaterial3D paint && !paint.VertexColorUseAsAlbedo)
            {
                paint.VertexColorUseAsAlbedo = true;
            }
            Mesh load = cargo is not null ? cargo
                : new BoxMesh { Size = new Vector3(4.6f, 2.6f, 5.5f), Material = boards };
            float lift = cargo is null ? 2.2f : 0.93f;
            AddFieldInstances(load, freight.Select(boat => boat.TranslatedLocal(new Vector3(-1.4f, lift, 0f))).ToList());
        }
        AddMooringLines(moorings, boards);

        void Berth(Transform3D boat, Vector2 bank)
        {
            boats.Add(boat);
            moorings.Add((boat, Spatial(bank, Deck)));
        }
    }

    private void AddMooringLines(IReadOnlyList<(Transform3D Boat, Vector3 Bank)> moorings, Material timber)
    {
        var posts = new List<Transform3D>(moorings.Count);
        var lines = new List<Transform3D>(moorings.Count * 5);
        foreach ((Transform3D boat, Vector3 bank) in moorings)
        {
            Vector3 at = bank + Vector3.Up * 2.8f;
            posts.Add(new Transform3D(Basis.Identity.ScaledLocal(new Vector3(2f, 4.1f, 2f)),
                bank + Vector3.Up * 2f));

            Vector3 towardsBank = bank - boat.Origin;
            float bow = towardsBank.Dot(boat.Basis.X) < 0f ? -9.8f : 9.8f;
            float side = towardsBank.Dot(boat.Basis.Z) < 0f ? -3.1f : 3.1f;
            Vector3 knot = boat * new Vector3(bow, 3.1f, side);
            float sag = Mathf.Min(1.8f, at.DistanceTo(knot) * 0.11f);
            const int segments = 5;
            Vector3 previous = at;
            for (int i = 1; i <= segments; i++)
            {
                float t = i / (float)segments;
                Vector3 next = at.Lerp(knot, t) - Vector3.Up * (Mathf.Sin(t * Mathf.Pi) * sag);
                Vector3 up = (next - previous).Normalized();
                Vector3 reference = Mathf.Abs(up.X) > 0.9f ? Vector3.Forward : Vector3.Right;
                Vector3 right = up.Cross(reference).Normalized();
                var span = new Basis(right, up, right.Cross(up)).ScaledLocal(
                    new Vector3(0.43f, previous.DistanceTo(next) + 0.10f, 0.43f));
                lines.Add(new Transform3D(span, (previous + next) * 0.5f));
                previous = next;
            }
        }

        AddFieldInstances(new CylinderMesh
        {
            Height = 1f, TopRadius = 0.39f, BottomRadius = 0.5f, RadialSegments = 6, Rings = StraightRings, Material = timber,
        }, posts);
        AddFieldInstances(new CylinderMesh
        {
            Height = 1f, RadialSegments = 5, Rings = StraightRings, Material = FieldMaterial(new Color("#997845")),
        }, lines, castShadows: false);
    }

    private static readonly Vector2[] SampanOutline =
        { new(-16f, 0.4f), new(-11f, 3.6f), new(-5.5f, 4.7f), new(5.5f, 4.7f), new(11f, 3.4f), new(16f, 0.35f) };
    private const float SampanWaterlineScale = 0.66f;

    private static ArrayMesh SampanHull(Material material, bool trim)
    {
        var hull = FieldSurface();
        hull.SetMaterial(material);
        for (int i = 1; i < SampanOutline.Length; i++)
        {
            Vector2 a = SampanOutline[i - 1], b = SampanOutline[i];
            for (int side = -1; side <= 1; side += 2)
            {
                float lipA = a.Y < 1f ? 4.4f : 2.8f;
                float lipB = b.Y < 1f ? 4.4f : 2.8f;
                Vector3 topA = new(a.X, lipA, a.Y * side);
                Vector3 topB = new(b.X, lipB, b.Y * side);
                if (trim)
                {
                    AddQuad(hull, topA + new Vector3(0f, -0.45f, 0.16f * side),
                        topB + new Vector3(0f, -0.45f, 0.16f * side),
                        topA + new Vector3(0f, 0.18f, 0.18f * side),
                        topB + new Vector3(0f, 0.18f, 0.18f * side), side < 0);
                }
                else
                {
                    Board(new Vector3(a.X, 0.1f, a.Y * side * SampanWaterlineScale),
                        new Vector3(b.X, 0.1f, b.Y * side * SampanWaterlineScale),
                        topA, topB, side < 0);
                }
            }
            if (!trim)
            {
                Board(new Vector3(a.X, 0.85f, -a.Y * 0.78f), new Vector3(b.X, 0.85f, -b.Y * 0.78f),
                    new Vector3(a.X, 0.85f, a.Y * 0.78f), new Vector3(b.X, 0.85f, b.Y * 0.78f), flip: false);
            }
        }
        hull.GenerateNormals();
        return hull.Commit();

        void Board(Vector3 a, Vector3 b, Vector3 c, Vector3 d, bool flip)
        {
            Point(a);
            Point(flip ? c : b);
            Point(flip ? b : c);
            Point(c);
            Point(flip ? d : b);
            Point(flip ? b : d);
        }

        void Point(Vector3 point)
        {
            hull.SetUV(new Vector2(point.X / 21f, (point.Y + point.Z * 0.42f) / 6.3f));
            hull.AddVertex(point);
        }
    }

    private static ArrayMesh SampanCover(Material material, bool ribs)
    {
        var roof = FieldSurface();
        roof.SetMaterial(material);
        for (int i = 0; i < 8; i++)
        {
            float angle = i * Mathf.Pi / 8f;
            float next = (i + 1) * Mathf.Pi / 8f;
            float rise = ribs ? 4.37f : 4.2f;
            float reach = ribs ? 3.79f : 3.6f;
            Vector3 at = new(0f, 2.65f + Mathf.Sin(angle) * rise, Mathf.Cos(angle) * reach);
            Vector3 end = new(0f, 2.65f + Mathf.Sin(next) * rise, Mathf.Cos(next) * reach);
            if (ribs)
            {
                Strip(-5.2f, -4.8f);
                Strip(-0.23f, 0.23f);
                Strip(4.8f, 5.2f);
            }
            else
            {
                Strip(-5.2f, 5.2f);
            }

            void Strip(float left, float right)
            {
                float u0 = (left + 5.2f) / 10.4f;
                float u1 = (right + 5.2f) / 10.4f;
                float v0 = (i + 1) / 8f;
                float v1 = i / 8f;
                Vertex(end + Vector3.Right * left, u0, v0);
                Vertex(end + Vector3.Right * right, u1, v0);
                Vertex(at + Vector3.Right * left, u0, v1);
                Vertex(at + Vector3.Right * left, u0, v1);
                Vertex(end + Vector3.Right * right, u1, v0);
                Vertex(at + Vector3.Right * right, u1, v1);
            }
        }
        roof.GenerateNormals();
        return roof.Commit();

        void Vertex(Vector3 point, float u, float v)
        {
            roof.SetUV(new Vector2(u, v));
            roof.AddVertex(point);
        }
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
