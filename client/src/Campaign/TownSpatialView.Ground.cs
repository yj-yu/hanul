using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const float Deck = -0.25f;
    private const float Canal = -7.6f;

    // Keep the town and its approaches independently drawable. The first
    // view can prepare each material separately and snow can use the same
    // vertices without copying either surface back from the renderer.
    private sealed record StreetFloor(ArrayMesh Paving, ArrayMesh Rim);

    private StreetFloor BuildGround(TownPlan plan, int tile, Material ground, Material stone, Material outskirts, Material waterMaterial,
        Material? horizonWater, Terrain terrain, int region,
        bool stonePaving, GateSurvey? approach)
    {
        using var surface = new SurfaceTool();
        using var banks = new SurfaceTool();
        using var waterSurface = new SurfaceTool();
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
                bool water = ChannelTile(x, y);
                float paving = PavingAt(x, y);
                float height = water ? Canal : Deck;
                var origin = new Vector2(x, y);
                Vector2 right = origin + Vector2.Right;
                Vector2 down = origin + Vector2.Down;
                Vector2 diagonal = right + Vector2.Down;
                if (!water)
                {
                    // The deck is flat and its UVs are linear. One quad covers a whole run of the same paving.
                    int end = x + 1;
                    while (end < plan.Width && !ChannelTile(end, y) && PavingAt(end, y) == paving)
                    {
                        end++;
                    }
                    Quad(origin, new Vector2(end - x, 1f));
                    x = end - 1;
                    continue;
                }

                hasWater = true;
                for (int v = 0; v < 2; v++)
                {
                    for (int u = 0; u < 2; u++)
                    {
                        Quad(origin + new Vector2(u, v) * 0.5f, Vector2.One * 0.5f);
                    }
                }
                if (x > 0 && !ChannelTile(x - 1, y))
                {
                    Bank(origin, down, Vector3.Right);
                }
                if (x + 1 < plan.Width && !ChannelTile(x + 1, y))
                {
                    Bank(diagonal, right, Vector3.Left);
                }
                if (y > 0 && !ChannelTile(x, y - 1))
                {
                    Bank(right, origin, Vector3.Back);
                }
                if (y + 1 < plan.Height && !ChannelTile(x, y + 1))
                {
                    Bank(down, diagonal, Vector3.Forward);
                }

                void Quad(Vector2 at, Vector2 size)
                {
                    Vector2 east = at + new Vector2(size.X, 0f);
                    Vector2 south = at + new Vector2(0f, size.Y);
                    Vertex(at);
                    Vertex(east);
                    Vertex(south);
                    Vertex(east);
                    Vertex(at + size);
                    Vertex(south);
                }

                void Vertex(Vector2 at)
                {
                    SurfaceTool patch = water ? waterSurface : surface;
                    patch.SetNormal(Vector3.Up);
                    patch.SetUV(new Vector2(at.X / plan.Width, at.Y / plan.Height));
                    if (water)
                    {
                        patch.SetColor(new Color(ShoreDistance(at), 0f, 0f));
                    }
                    else
                    {
                        patch.SetUV2(new Vector2(paving, 0f));
                    }
                    patch.AddVertex(Spatial(at * tile, height));
                }
            }
        }

        surface.SetMaterial(ground);
        ArrayMesh mesh = surface.Commit();
        var shores = new Node3D();
        _fortifications.AddChild(shores);
        if (hasBanks) shores.AddChild(new MeshInstance3D { Mesh = banks.Commit() });
        if (hasWater)
        {
            shores.AddChild(new MeshInstance3D
            {
                Mesh = waterSurface.Commit(),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }
        var rim = BuildOutskirts(shores, plan, tile, outskirts, waterMaterial, horizonWater, terrain, region, approach);
        shores.AddChild(new MeshInstance3D { Mesh = rim });
        return new(mesh, rim);

        bool ChannelTile(int x, int y) => plan[x, y] is TownTile.Water or TownTile.Bridge;

        float PavingAt(int x, int y) => stonePaving ? plan[x, y] switch
        {
            TownTile.Plaza => 1f,
            TownTile.Road or TownTile.Gate => 0.72f,
            TownTile.Lane => 0.40f,
            _ => 0f,
        } : 0f;

        float ShoreDistance(Vector2 at)
        {
            int x = Mathf.FloorToInt(at.X);
            int y = Mathf.FloorToInt(at.Y);
            float nearest = 0.55f * 0.55f;
            for (int row = y - 1; row <= y + 1; row++)
            {
                for (int col = x - 1; col <= x + 1; col++)
                {
                    if (!plan.InBounds(col, row) || ChannelTile(col, row))
                    {
                        continue;
                    }
                    var corner = new Vector2(col, row);
                    nearest = Mathf.Min(nearest, at.DistanceSquaredTo(at.Clamp(corner, corner + Vector2.One)));
                }
            }
            return Mathf.Sqrt(nearest) / 0.55f;
        }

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

    private static ArrayMesh BuildOutskirts(Node3D shores, TownPlan plan, int tile, Material material, Material water,
        Material? horizonWater, Terrain terrain, int region, GateSurvey? approach)
    {
        // A decorative margin fills the corners of the oblique view, without adding walkable tiles.
        const float margin = 700f;
        Vector2 size = new(plan.Width * tile, plan.Height * tile);
        float width = size.X;
        float height = size.Y;
        float west = horizonWater == null ? height : HarbourShore(plan, 0, tile);
        float east = horizonWater == null ? height : HarbourShore(plan, plan.Width - 1, tile);
        const float textureSpan = 64f;
        using var rim = new SurfaceTool();
        rim.Begin(Mesh.PrimitiveType.Triangles);
        rim.SetMaterial(material);
        if (!ChannelStrip(north: true))
        {
            GroundStrip(-margin, -margin, width + margin, 0f);
        }
        if (horizonWater is not null)
        {
            GroundStrip(-margin, 0f, 0f, west, (x, y) => new Vector2(x, y * HarbourShoreAt(x, 0f, west, region) / west));
            GroundStrip(width, 0f, width + margin, east, (x, y) => new Vector2(x, y * HarbourShoreAt(x, width, east, region) / east));
            AddHarbourOutskirts(shores, size, margin, water, horizonWater, west, east, terrain, region);
        }
        else
        {
            if (!ChannelStrip(north: false))
            {
                GroundStrip(-margin, height, width + margin, height + margin);
            }
            GroundStrip(-margin, 0f, 0f, height);
            GroundStrip(width, 0f, width + margin, height);
        }
        rim.GenerateNormals();
        return rim.Commit();

        bool ChannelStrip(bool north)
        {
            if (FindChannel(plan, tile, north, region) is not { } channel)
            {
                return false;
            }
            float top = north ? -margin : height;
            float bottom = north ? 0f : height + margin;
            GroundStrip(-margin, top, channel.Left, bottom, (x, y) => new Vector2(
                x + (x + margin) / (channel.Left + margin) * (channel.Banks(y).X - channel.Left), y));
            GroundStrip(channel.Right, top, width + margin, bottom, (x, y) => new Vector2(
                x + (width + margin - x) / (width + margin - channel.Right) * (channel.Banks(y).Y - channel.Right), y));
            var river = new ArrayMesh();
            AddChannelOutskirts(river, channel, top, bottom, size, water, terrain, region);
            shores.AddChild(new MeshInstance3D { Mesh = river });
            return true;
        }

        void GroundStrip(float left, float top, float right, float bottom, Func<float, float, Vector2>? deform = null)
        {
            const float spacing = 40f;
            int columns = Mathf.CeilToInt((right - left) / spacing);
            int rows = Mathf.CeilToInt((bottom - top) / spacing);
            for (int row = 0; row < rows; row++)
            {
                float y0 = Mathf.Lerp(top, bottom, (float)row / rows);
                float y1 = Mathf.Lerp(top, bottom, (float)(row + 1) / rows);
                for (int col = 0; col < columns; col++)
                {
                    float x0 = Mathf.Lerp(left, right, (float)col / columns);
                    float x1 = Mathf.Lerp(left, right, (float)(col + 1) / columns);
                    Vector2 p00 = Point(x0, y0);
                    Vector2 p10 = Point(x1, y0);
                    Vector2 p01 = Point(x0, y1);
                    Vector2 p11 = Point(x1, y1);
                    Vertex(p00);
                    Vertex(p10);
                    Vertex(p01);
                    Vertex(p10);
                    Vertex(p11);
                    Vertex(p01);
                }
            }
            Vector2 Point(float x, float y) => deform?.Invoke(x, y) ?? new Vector2(x, y);
        }

        void Vertex(Vector2 at)
        {
            float outside = at.DistanceTo(at.Clamp(Vector2.Zero, size));
            rim.SetColor(new Color(Mathf.SmoothStep(3f, 123f, outside), 0f, 0f));
            rim.SetUV(at / textureSpan);
            rim.AddVertex(Spatial(at, ApproachHeight(at, size, terrain, region, approach, at.X < 0f ? west : east)));
        }
    }
}
