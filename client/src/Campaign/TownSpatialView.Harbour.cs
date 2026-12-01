using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private void AddHarbourReefs(Vector2 size, int region)
    {
        var tidalRocks = new List<Transform3D>();
        var shelves = new List<Transform3D>();
        var pebbles = new List<Transform3D>();
        foreach ((float along, float distance, float scale) in new[] { (0.33f, 57f, 1f), (0.52f, 128f, 1.7f), (0.74f, 77f, 0.72f) })
        {
            uint hash = TownGround.Hash((int)(size.X * along), (int)distance, (ulong)region);
            Vector2 focus = new(size.X * along + (int)(hash % 43) - 21f, size.Y + distance);
            float bearing = hash % 96 * 0.065f;
            Vector2 axis = Vector2.FromAngle(bearing);
            Vector2 across = axis.Orthogonal();
            for (int i = 0; i < 6; i++)
            {
                float angle = bearing + i * 2.4f;
                Vector2 foot = focus + axis * (i - 2.4f) * (5.2f * scale)
                    + across * (Mathf.Sin(angle) * 4.3f * scale);
                float height = Mathf.Max(2f, 7.9f - Mathf.Abs(i - 2f) * 1.67f) * scale;
                var turn = new Basis(Vector3.Up, -bearing + i * 0.29f);
                tidalRocks.Add(new Transform3D(turn.ScaledLocal(new Vector3(15f * scale, height, (11f + i) * scale)),
                    Spatial(foot, Canal + height * 0.17f)));
                if (height > 4.3f * scale)
                {
                    shelves.Add(new Transform3D(turn.ScaledLocal(new Vector3(9.4f * scale, height * 0.28f, 7f * scale)),
                        Spatial(foot + across * (1.6f * scale), Canal + height * 0.50f)));
                }

                Vector2 apron = foot + Vector2.FromAngle(angle) * (7.2f * scale);
                pebbles.Add(new Transform3D(turn.ScaledLocal(new Vector3(5.7f, 1.7f, 3.8f) * scale),
                    Spatial(apron, Canal + 0.2f * scale)));
            }
            AddFieldSurf(focus + Vector2.Down * (1.5f * scale), new Vector2(22f, 19f) * scale, Canal + 0.23f);
        }
        AddFieldInstances(CliffRock("#48524f"), tidalRocks);
        AddFieldInstances(CliffRock("#64745d"), shelves);
        AddFieldInstances(CliffRock("#4e6260"), pebbles, castShadows: false);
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
