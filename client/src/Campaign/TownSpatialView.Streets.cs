using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private readonly record struct StreetPlantSite(Vector2 At, Vector2 Along, uint Seed, bool Plaza);
    private Node3D? _streetPlanting;

    private List<StreetPlantSite> AddStreetDetails(ArrayMesh ground, TownPlan plan, int tile, Color stone, Color timber,
        Color accent, string? street, bool plantedEdges)
    {
        bool softStreets = TownGround.HasSoftStreets(street);
        bool stonePaving = street is "flagstone" or "cobble";
        bool[]? inside = plan.Walled ? plan.Inside() : null;
        var trim = new SurfaceTool();
        trim.Begin(Mesh.PrimitiveType.Triangles);
        trim.SetMaterial(_streetMaterial);
        Vector2I[] neighbours = { Vector2I.Up, Vector2I.Right, Vector2I.Down, Vector2I.Left };
        var sites = new List<StreetPlantSite>();
        bool hasDetails = false;
        for (int y = 0; y < plan.Height; y++)
        {
            for (int x = 0; x < plan.Width; x++)
            {
                TownTile kind = plan[x, y];
                bool country = kind == TownTile.Road && inside is not null && !inside[y * plan.Width + x];
                if (!TownPlan.IsStreet(kind) || country)
                {
                    continue;
                }

                Vector2 centre = new Vector2(x + 0.5f, y + 0.5f) * tile;
                // The two courses at an east-west crossing belong to the paving.
                // Stay within the gate cells and leave the walking plane unchanged.
                if (stonePaving && kind == TownTile.Gate && x > 0 && x + 1 < plan.Width
                    && plan[x - 1, y] is TownTile.Road or TownTile.Lane
                    && plan[x + 1, y] is TownTile.Road or TownTile.Lane)
                {
                    for (int face = -1; face <= 1; face += 2)
                    for (int half = -1; half <= 1; half += 2)
                    {
                        Vector2 sill = centre + new Vector2(face * (tile * .5f - 1.8f), half * tile * .25f);
                        Color colour = stone.Darkened(face == half ? .19f : .28f);
                        Strip(sill, Vector2.Down, tile * .5f - .28f, 3.2f, Deck + .12f, colour);
                        Strip(sill + Vector2.Right * (face * 1.2f), Vector2.Down, tile * .5f - .28f, .6f,
                            Deck + .16f, colour.Lightened(.18f));
                    }
                }
                foreach (Vector2I normal in neighbours)
                {
                    int nx = x + normal.X;
                    int ny = y + normal.Y;
                    if (!plan.InBounds(nx, ny))
                    {
                        continue;
                    }

                    TownTile nearby = plan[nx, ny];
                    Vector2 across = new(normal.X, normal.Y);
                    Vector2 along = new(-across.Y, across.X);
                    if (!TownPlan.IsStreet(nearby) && nearby is not (TownTile.Wall or TownTile.Tower)
                        && kind is TownTile.Road or TownTile.Plaza)
                    {
                        Vector2 edge = centre + across * (tile / 2f - 1f);
                        Color border = kind == TownTile.Plaza ? stone.Lerp(accent, 0.36f) : stone;
                        if (stonePaving && nearby == TownTile.Open)
                        {
                            float offset = Mathf.Sin(x * 1.72f + y * 2.17f);
                            float first = tile * (0.48f + offset * 0.06f);
                            Curb(edge + along * (first - tile) * 0.5f, along, across, first - 0.32f, border);
                            Curb(edge + along * first * 0.5f, along, across, tile - first - 0.32f, border.Darkened(0.09f));
                        }
                        else if (!stonePaving && !softStreets)
                        {
                            Strip(edge, along, tile - 1f, 2f, Deck + 0.06f, border.Darkened(0.18f));
                            Strip(edge - across * 0.5f, along, tile - 2f, 0.65f, Deck + 0.08f, border.Lightened(0.12f));
                        }
                        if (plantedEdges && nearby == TownTile.Open && (stonePaving || kind == TownTile.Plaza))
                        {
                            uint seed = TownGround.Hash(x, y, (ulong)(1361 + normal.X + normal.Y * 3));
                            Vector2 soil = edge + across * 4.1f + along * ((int)(seed % 7) - 3f);
                            sites.Add(new StreetPlantSite(soil, along, seed, kind == TownTile.Plaza));
                        }
                    }
                }

                if (!softStreets && kind == TownTile.Plaza && (x & 1) == 0 && (y & 1) == 0)
                {
                    Strip(centre, new Vector2(0.7071f, 0.7071f), 3.6f, 3.6f, Deck + 0.09f,
                        stone.Lerp(accent, 0.56f).Darkened(0.15f));
                }
            }
        }

        if (hasDetails)
        {
            trim.Index();
            trim.Commit(ground);
        }

        AddTownBridges(plan, tile, timber, stone);
        return sites;

        void Curb(Vector2 centre, Vector2 along, Vector2 across, float length, Color tint)
        {
            const float raise = 0.92f;
            const float width = 1.76f;
            Vector2 axis = along * (length * 0.5f);
            Vector2 outside = centre + across * (width * 0.5f);
            Vector2 insideEdge = centre - across * (width * 0.5f);
            Vector3 outward = new(across.X, 0f, across.Y);
            Vector3 forward = new(along.X, 0f, along.Y);

            Strip(centre, along, length, width, Deck + raise, tint.Lightened(0.07f));
            Side(outside - axis, outside + axis, outward, tint.Darkened(0.22f));
            Side(insideEdge + axis, insideEdge - axis, -outward, tint.Darkened(0.12f));
            Side(insideEdge - axis, outside - axis, -forward, tint.Darkened(0.22f));
            Side(outside + axis, insideEdge + axis, forward, tint.Darkened(0.22f));

            void Side(Vector2 a, Vector2 b, Vector3 normal, Color color)
            {
                Vertex(a, Deck + raise, normal, color);
                Vertex(a, Deck, normal, color);
                Vertex(b, Deck + raise, normal, color);
                Vertex(b, Deck + raise, normal, color);
                Vertex(a, Deck, normal, color);
                Vertex(b, Deck, normal, color);
            }
        }

        void Strip(Vector2 centre, Vector2 along, float length, float width, float height, Color tint)
        {
            hasDetails = true;
            Vector2 a = along * (length / 2f);
            Vector2 b = new Vector2(-along.Y, along.X) * (width / 2f);
            Vector2 near = centre - a - b;
            Vector2 right = centre + a - b;
            Vector2 left = centre - a + b;
            Vector2 far = centre + a + b;
            Vertex(near, height, Vector3.Up, tint);
            Vertex(right, height, Vector3.Up, tint);
            Vertex(left, height, Vector3.Up, tint);
            Vertex(right, height, Vector3.Up, tint);
            Vertex(far, height, Vector3.Up, tint);
            Vertex(left, height, Vector3.Up, tint);
        }

        void Vertex(Vector2 at, float height, Vector3 normal, Color tint)
        {
            trim.SetColor(tint);
            trim.SetNormal(normal);
            trim.AddVertex(Spatial(at, height));
        }
    }

    private void AddStreetPlants(List<StreetPlantSite> sites, Vector2 square, IReadOnlyList<Building> buildings,
        IReadOnlyList<Prop> props, Terrain terrain, string? culture)
    {
        _streetPlanting = null;
        var placed = new List<Vector2>();
        var grass = new List<Transform3D>();
        var blossoms = new List<Transform3D>();
        var contrast = new List<Transform3D>();
        var leaves = new List<Transform3D>();
        (string blade, string bloom, string accent, float stature, bool broad) = (culture, terrain) switch
        {
            ("haein_tidecourt", _) or (_, Terrain.Coast) => ("#69825a", "#dccb9e", "#b8847b", 1.04f, true),
            ("amanagi", _) => ("#687f52", "#d5a8a5", "#ead8b2", 0.83f, false),
            ("solbaram_greatwood", _) or (_, Terrain.Jungle) => ("#638444", "#d1a660", "#bf7d55", 1.19f, true),
            ("seorihol", _) or (_, Terrain.Mountain) => ("#778265", "#d5d2b9", "#8a91a8", 0.77f, false),
            _ => ("#6e8d54", "#e5d2a6", "#be9a59", 1f, false),
        };
        ArrayMesh? broadLeaves = broad && sites.Count != 0
            ? PropMeshes.Load("kaykit-shore-leaves", FieldMaterial(new Color(blade))) : null;
        foreach (StreetPlantSite site in sites.OrderByDescending(site => site.Plaza).ThenBy(site => site.At.DistanceSquaredTo(square)))
        {
            if (buildings.Any(building => building.Bounds.Grow(3.5f).HasPoint(site.At)) ||
                props.Any(prop => prop.Feet.DistanceSquaredTo(site.At) < 49f || prop.Lot is { } lot && lot.Grow(2f).HasPoint(site.At)) ||
                placed.Any(other => other.DistanceSquaredTo(site.At) < 16f * 16f))
            {
                continue;
            }

            placed.Add(site.At);
            for (int i = 0; i < 4; i++)
            {
                uint variation = site.Seed ^ ((uint)i * 0x9e3779b9u);
                float height = (3.5f + (variation >> 4) % 9 * 0.29f) * stature;
                float yaw = (variation % 24) * 0.26f;
                Vector2 at = site.At + site.Along * ((i - 1.5f) * 2.25f) +
                    site.Along.Orthogonal() * ((int)((variation >> 9) % 5) - 2) * 0.54f;
                var turn = new Basis(Vector3.Up, yaw);
                var tuft = new Transform3D(turn.ScaledLocal(new Vector3(height * 1.64f, height, height * 1.28f)), Spatial(at, Deck));
                if (i == 1 && broadLeaves is not null)
                {
                    leaves.Add(tuft);
                }
                else
                {
                    grass.Add(tuft);
                }
                if (i != 1 && (site.Plaza || site.Seed % 3 != 0))
                {
                    Vector3 tip = tuft * new Vector3(0.34f, 0.79f, -0.21f);
                    (variation % 4 == 0 ? contrast : blossoms).Add(
                        new Transform3D(turn.ScaledLocal(new Vector3(1.75f, 1.08f, 1.75f)), tip));
                }
            }
            if (placed.Count == 18)
            {
                break;
            }
        }

        if (grass.Count == 0)
        {
            return;
        }

        _streetPlanting = new Node3D { Name = "StreetEdgePlanting" };
        _fortifications.AddChild(_streetPlanting);
        AddFieldInstances(GrassTuft(blade), grass, _streetPlanting, castShadows: false);
        AddFieldInstances(FieldOrb(bloom), blossoms, _streetPlanting, castShadows: false);
        AddFieldInstances(FieldOrb(accent), contrast, _streetPlanting, castShadows: false);
        if (broadLeaves is not null)
        {
            AddFieldInstances(broadLeaves, leaves, _streetPlanting, castShadows: false);
        }
    }
}
