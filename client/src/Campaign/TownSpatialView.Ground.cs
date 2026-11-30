using Godot;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const float Deck = -0.25f;
    private const float Canal = -7.6f;

    private static ArrayMesh BuildGround(TownPlan plan, int tile, Material ground, Material stone, Material outskirts, Material waterMaterial)
    {
        var surface = new SurfaceTool();
        var banks = new SurfaceTool();
        var waterSurface = new SurfaceTool();
        waterSurface.Begin(Mesh.PrimitiveType.Triangles);
        waterSurface.SetMaterial(waterMaterial);
        surface.Begin(Mesh.PrimitiveType.Triangles);
        banks.Begin(Mesh.PrimitiveType.Triangles);
        banks.SetMaterial(stone);
        bool hasBanks = false;
        bool hasWater = false;
        for (int y = 0; y < plan.Height; y++)
        {
            for (int x = 0; x < plan.Width; x++)
            {
                bool water = plan[x, y] == TownTile.Water;
                float height = water ? Canal : Deck;
                var origin = new Vector2(x, y);
                Vector2 right = origin + Vector2.Right;
                Vector2 down = origin + Vector2.Down;
                Vector2 diagonal = right + Vector2.Down;
                GroundVertex(origin);
                GroundVertex(right);
                GroundVertex(down);
                GroundVertex(right);
                GroundVertex(diagonal);
                GroundVertex(down);
                if (!water)
                {
                    continue;
                }

                hasWater = true;
                if (x > 0 && plan[x - 1, y] != TownTile.Water)
                {
                    Bank(origin, down, Vector3.Right);
                }
                if (x + 1 < plan.Width && plan[x + 1, y] != TownTile.Water)
                {
                    Bank(diagonal, right, Vector3.Left);
                }
                if (y > 0 && plan[x, y - 1] != TownTile.Water)
                {
                    Bank(right, origin, Vector3.Back);
                }
                if (y + 1 < plan.Height && plan[x, y + 1] != TownTile.Water)
                {
                    Bank(down, diagonal, Vector3.Forward);
                }

                void GroundVertex(Vector2 at)
                {
                    SurfaceTool patch = water ? waterSurface : surface;
                    patch.SetNormal(Vector3.Up);
                    patch.SetUV(new Vector2(at.X / plan.Width, at.Y / plan.Height));
                    patch.AddVertex(Spatial(at * tile, height));
                }
            }
        }

        surface.SetMaterial(ground);
        ArrayMesh mesh = surface.Commit();
        if (hasBanks)
        {
            banks.Commit(mesh);
        }
        if (hasWater)
        {
            waterSurface.Commit(mesh);
        }
        AddOutskirts(mesh, plan.Width * tile, plan.Height * tile, outskirts);
        return mesh;

        void Bank(Vector2 from, Vector2 to, Vector3 normal)
        {
            hasBanks = true;
            banks.SetNormal(normal);
            banks.AddVertex(Spatial(from * tile, Deck));
            banks.AddVertex(Spatial(from * tile, Canal));
            banks.AddVertex(Spatial(to * tile, Deck));
            banks.AddVertex(Spatial(to * tile, Deck));
            banks.AddVertex(Spatial(from * tile, Canal));
            banks.AddVertex(Spatial(to * tile, Canal));
        }
    }

    private static void AddOutskirts(ArrayMesh mesh, float width, float height, Material material)
    {
        // A decorative margin fills the corners of the oblique view, without adding walkable tiles.
        const float margin = 700f;
        const float textureSpan = 64f;
        var rim = new SurfaceTool();
        rim.Begin(Mesh.PrimitiveType.Triangles);
        rim.SetMaterial(material);
        GroundStrip(-margin, -margin, width + margin, 0f);
        GroundStrip(-margin, height, width + margin, height + margin);
        GroundStrip(-margin, 0f, 0f, height);
        GroundStrip(width, 0f, width + margin, height);
        rim.Commit(mesh);

        void GroundStrip(float left, float top, float right, float bottom)
        {
            Vertex(left, top);
            Vertex(right, top);
            Vertex(left, bottom);
            Vertex(right, top);
            Vertex(right, bottom);
            Vertex(left, bottom);
        }

        void Vertex(float x, float y)
        {
            var at = new Vector2(x, y);
            rim.SetNormal(Vector3.Up);
            rim.SetUV(at / textureSpan);
            rim.AddVertex(Spatial(at, Deck));
        }
    }
}
