using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private void AddStreetDetails(ArrayMesh ground, TownPlan plan, int tile, Color stone, Color timber, Color accent, string? street)
    {
        bool softStreets = TownGround.HasSoftStreets(street);
        bool stonePaving = street is "flagstone" or "cobble";
        bool[]? inside = plan.Walled ? plan.Inside() : null;
        var trim = new SurfaceTool();
        trim.Begin(Mesh.PrimitiveType.Triangles);
        trim.SetMaterial(_streetMaterial);
        Vector2I[] neighbours = { Vector2I.Up, Vector2I.Right, Vector2I.Down, Vector2I.Left };
        bool hasDetails = false;
        for (int y = 0; y < plan.Height; y++)
        {
            for (int x = 0; x < plan.Width; x++)
            {
                TownTile kind = plan[x, y];
                bool country = kind == TownTile.Road && inside is not null && !inside[y * plan.Width + x];
                if (!TownPlan.IsStreet(kind) || country || softStreets)
                {
                    continue;
                }

                Vector2 centre = new Vector2(x + 0.5f, y + 0.5f) * tile;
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
                        else if (!stonePaving)
                        {
                            Strip(edge, along, tile - 1f, 2f, Deck + 0.06f, border.Darkened(0.18f));
                            Strip(edge - across * 0.5f, along, tile - 2f, 0.65f, Deck + 0.08f, border.Lightened(0.12f));
                        }
                    }
                }

                if (kind == TownTile.Plaza && (x & 1) == 0 && (y & 1) == 0)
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
}
