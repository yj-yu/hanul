using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private readonly record struct ChannelOutlet(float Left, float Right, float Border, float Phase)
    {
        public Vector2 Banks(float y)
        {
            float distance = Mathf.Abs(y - Border);
            float fade = Mathf.SmoothStep(0f, 105f, distance);
            float bend = (Mathf.Sin(distance * 0.0125f + Phase) * 38f + Mathf.Sin(distance * 0.030f) * 11f) * fade;
            float seaward = Phase < 0f ? 1.10f : 0.87f;
            float widening = (3f + Mathf.Sin(distance * 0.013f - Phase) * 5f + distance * 0.012f) * fade * seaward;
            return new Vector2(Left + bend - widening, Right + bend + widening);
        }
    }

    private static ChannelOutlet? FindChannel(TownPlan plan, int tile, bool north, int region)
    {
        int row = north ? 0 : plan.Height - 1;
        int first = -1;
        int end = -1;
        for (int x = 0; x < plan.Width; x++)
        {
            if (plan[x, row] != TownTile.Water)
            {
                if (first >= 0 && end < 0)
                {
                    end = x;
                }
                continue;
            }
            if (end >= 0)
            {
                return null;
            }
            if (first < 0)
            {
                first = x;
            }
        }
        if (first <= 0 || end < 0 || end - first > plan.Width / 3)
        {
            return null;
        }

        float phase = (region * 0.37f + 0.4f) * (north ? 1f : -1f);
        return new ChannelOutlet(first * tile, end * tile, north ? 0f : plan.Height * tile, phase);
    }

    private static void AddChannelOutskirts(ArrayMesh terrain, ChannelOutlet channel, float start, float end,
        Vector2 size, Material material, Terrain biome, int region)
    {
        var water = FieldSurface();
        water.SetMaterial(material);
        var bank = FieldSurface();
        bank.SetMaterial(FieldMaterial(new Color("#786f55")));
        int rows = Mathf.CeilToInt((end - start) / 40f);
        for (int row = 0; row < rows; row++)
        {
            float y0 = Mathf.Lerp(start, end, (float)row / rows);
            float y1 = Mathf.Lerp(start, end, (float)(row + 1) / rows);
            Vector2 a = channel.Banks(y0);
            Vector2 b = channel.Banks(y1);
            for (int col = 0; col < 4; col++)
            {
                float t0 = col * 0.25f;
                float t1 = (col + 1) * 0.25f;
                WaterVertex(a, y0, t0);
                WaterVertex(a, y0, t1);
                WaterVertex(b, y1, t0);
                WaterVertex(a, y0, t1);
                WaterVertex(b, y1, t1);
                WaterVertex(b, y1, t0);
            }
            Bank(a.X, b.X, y0, y1, 1f);
            Bank(a.Y, b.Y, y0, y1, -1f);
        }
        water.Commit(terrain);
        bank.GenerateNormals();
        bank.Commit(terrain);

        void WaterVertex(Vector2 reach, float y, float amount)
        {
            float distance = Mathf.Clamp(Mathf.Min(amount, 1f - amount) * (reach.Y - reach.X) / 7f, 0f, 1f);
            water.SetColor(new Color(distance, 0f, 0f, 1f));
            FieldVertex(water, new Vector2(Mathf.Lerp(reach.X, reach.Y, amount), y), Canal);
        }

        void Bank(float x0, float x1, float y0, float y1, float sign)
        {
            Vector2 a = new(x0, y0);
            Vector2 b = new(x1, y1);
            Vector2 inset = new(sign * 2.1f, 0f);
            AddQuad(bank,
                Spatial(a, OutskirtsHeight(a, size, biome, region)),
                Spatial(b, OutskirtsHeight(b, size, biome, region)),
                Spatial(a + inset, Canal + 0.07f),
                Spatial(b + inset, Canal + 0.07f), flip: sign > 0f);
        }
    }
}
