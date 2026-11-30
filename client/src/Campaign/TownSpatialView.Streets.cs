using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private void AddStreetDetails(ArrayMesh ground, TownPlan plan, int tile, Color stone, Color timber, Color accent)
    {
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
                if (!TownPlan.IsStreet(kind))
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
                    if (kind == TownTile.Bridge && nearby == TownTile.Water)
                    {
                        Vector2 rail = centre + across * (tile / 2f - 1f);
                        Strip(rail, along, tile, 1.5f, 1.65f, timber.Lightened(0.12f));
                        Strip(rail - across * 0.75f, along, tile, 1f, Deck + 0.06f, timber.Darkened(0.45f));
                        RailFace(rail - across * 0.75f, along, -across, timber.Darkened(0.30f));
                        RailFace(rail + across * 0.75f, -along, across, timber.Darkened(0.30f));
                    }
                    else if (!TownPlan.IsStreet(nearby) && nearby is not (TownTile.Wall or TownTile.Tower)
                        && kind is TownTile.Road or TownTile.Plaza)
                    {
                        Vector2 edge = centre + across * (tile / 2f - 1f);
                        Color border = kind == TownTile.Plaza ? stone.Lerp(accent, 0.36f) : stone;
                        Strip(edge, along, tile - 1f, 2f, Deck + 0.06f, border.Darkened(0.18f));
                        Strip(edge - across * 0.5f, along, tile - 2f, 0.65f, Deck + 0.08f, border.Lightened(0.12f));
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

        void RailFace(Vector2 centre, Vector2 along, Vector2 normal, Color tint)
        {
            Vector2 l = centre - along * (tile / 2f);
            Vector2 r = centre + along * (tile / 2f);
            Vector3 face = new(normal.X, 0f, normal.Y);
            Vertex(l, 1.65f, face, tint);
            Vertex(r, 1.65f, face, tint);
            Vertex(l, Deck, face, tint);
            Vertex(r, 1.65f, face, tint);
            Vertex(r, Deck, face, tint);
            Vertex(l, Deck, face, tint);
        }

        void Vertex(Vector2 at, float height, Vector3 normal, Color tint)
        {
            trim.SetColor(tint);
            trim.SetNormal(normal);
            trim.AddVertex(Spatial(at, height));
        }
    }
}
