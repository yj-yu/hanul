using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private void AddHarbourReefs(Vector2 size, int region)
    {
        var rocks = new List<Transform3D>();
        var caps = new List<Transform3D>();
        foreach ((float along, float distance, float scale) in new[] { (0.33f, 57f, 1f), (0.52f, 128f, 1.7f), (0.74f, 77f, 0.72f) })
        {
            uint hash = TownGround.Hash((int)(size.X * along), (int)distance, (ulong)region);
            Vector2 focus = new(size.X * along + (int)(hash % 43) - 21f, size.Y + distance);
            for (int i = 0; i < 5; i++)
            {
                Vector2 direction = Vector2.FromAngle(hash % 30 * 0.21f + i * 2.4f);
                Vector2 at = focus + direction * (4.5f * i * scale);
                float height = (7.5f - i * 0.86f) * scale;
                var turn = new Basis(Vector3.Up, i * 0.89f);
                rocks.Add(new Transform3D(turn.ScaledLocal(new Vector3(14f + i * 2f, height, 11f + i) * new Vector3(scale, 1f, scale)),
                    Spatial(at, Canal + height * 0.22f)));
                if (i < 2)
                {
                    caps.Add(new Transform3D(turn.ScaledLocal(new Vector3(11f * scale, height * 0.28f, 7.4f * scale)),
                        Spatial(at, Canal + height * 0.65f)));
                }
            }
        }
        AddFieldInstances(ReefMesh("#605d57"), rocks);
        AddFieldInstances(ReefMesh("#697157"), caps);

        static Mesh ReefMesh(string hex) => new SphereMesh
        {
            Radius = 0.5f,
            Height = 1f,
            RadialSegments = 7,
            Rings = 3,
            Material = FieldMaterial(new Color(hex)),
        };
    }

    private static bool HasOpenHarbour(TownPlan plan)
    {
        for (int x = 0; x < plan.Width; x++)
        {
            if (plan[x, plan.Height - 1] != TownTile.Water)
            {
                return false;
            }
        }
        return true;
    }

    private static float HarbourShore(TownPlan plan, int x, int tile)
    {
        int row = plan.Height - 1;
        while (row > 1 && plan[x, row - 1] == TownTile.Water)
        {
            row--;
        }
        return row * tile;
    }

    private static float HarbourShoreAt(float x, float border, float shore, int region)
    {
        float distance = Mathf.Abs(x - border);
        float shape = 16f * Mathf.Sin(distance * 0.014f + region * 0.21f) + 8f * Mathf.Sin(distance * 0.045f);
        return shore + shape * Mathf.SmoothStep(0f, 95f, distance);
    }

    private static void AddHarbourOutskirts(ArrayMesh terrain, Vector2 size, float margin, Material material,
        float west, float east, Terrain biome, int region)
    {
        var water = FieldSurface();
        water.SetMaterial(material);
        var beach = FieldSurface();
        beach.SetMaterial(FieldMaterial(new Color("#8c7860")));
        float horizon = size.Y + margin;
        SeaBand(0f, size.X, _ => size.Y, naturalShore: false);
        SeaBand(-margin, 0f, x => HarbourShoreAt(x, 0f, west, region), naturalShore: true);
        SeaBand(size.X, size.X + margin, x => HarbourShoreAt(x, size.X, east, region), naturalShore: true);
        water.Commit(terrain);
        beach.GenerateNormals();
        beach.Commit(terrain);

        void SeaBand(float left, float right, Func<float, float> shoreline, bool naturalShore)
        {
            int columns = Mathf.CeilToInt((right - left) / 40f);
            for (int col = 0; col < columns; col++)
            {
                float x0 = Mathf.Lerp(left, right, (float)col / columns);
                float x1 = Mathf.Lerp(left, right, (float)(col + 1) / columns);
                Vector2 a = new(x0, shoreline(x0));
                Vector2 b = new(x1, shoreline(x1));
                if (naturalShore)
                {
                    Vector2 edge = Vector2.Down * 7f;
                    Vector2 shallows = Vector2.Down * 17f;
                    Quad(water, a, b, a + edge, b + edge, 0f, 0.12f);
                    Quad(water, a + edge, b + edge, a + shallows, b + shallows, 0.12f, 1f);
                    Slope(a, b, a + edge, b + edge);
                    a += shallows;
                    b += shallows;
                }
                Quad(water, a, b, new Vector2(x0, horizon), new Vector2(x1, horizon), 1f, 1f);
            }
        }

        void Slope(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            Vector3 topA = Spatial(a, OutskirtsHeight(a, size, biome, region));
            Vector3 topB = Spatial(b, OutskirtsHeight(b, size, biome, region));
            Vector3 baseC = Spatial(c, Canal + 0.06f);
            Vector3 baseD = Spatial(d, Canal + 0.06f);
            AddQuad(beach, topA, topB, baseC, baseD, flip: false);
        }

        void Quad(SurfaceTool surface, Vector2 a, Vector2 b, Vector2 c, Vector2 d, float near, float far)
        {
            Vertex(a, near);
            Vertex(b, near);
            Vertex(c, far);
            Vertex(b, near);
            Vertex(d, far);
            Vertex(c, far);

            void Vertex(Vector2 point, float distance)
            {
                surface.SetColor(new Color(distance, 0f, 0f, 1f));
                FieldVertex(surface, point, Canal);
            }
        }
    }
}
