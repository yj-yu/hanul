using Godot;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    private const string ChannelBankShader = """
        shader_type spatial;
        render_mode specular_disabled;

        float stone_hash(vec2 cell) {
            return fract(sin(dot(cell, vec2(63.9, 143.8))) * 21437.2);
        }

        void fragment() {
            vec2 gravel = vec2(UV.x * 1.75 + sin(UV.y * 13.0) * 0.3, UV.y * 7.6);
            float resolution = 1.0 - smoothstep(0.31, 1.1, length(fwidth(gravel)));
            float coarse = stone_hash(floor(gravel));
            float bedding = sin(UV.y * 21.5 + sin(UV.x * 1.32) * 1.9);
            float moss = (1.0 - smoothstep(0.24, 0.64, UV.y))
                * (0.45 + 0.55 * smoothstep(-0.36, 0.73, sin(UV.x * 1.31)));
            float wet = smoothstep(0.52, 0.98, UV.y);
            vec3 soil = mix(vec3(0.34, 0.32, 0.24), vec3(0.24, 0.29, 0.15), moss);
            soil *= mix(1.02, 0.59, wet);
            ALBEDO = soil * (0.86 + 0.28 * mix(0.5, coarse, resolution) + 0.07 * bedding);
            ROUGHNESS = 0.96;
        }
        """;

    private static Shader? _channelBankShader;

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
        _channelBankShader ??= new Shader { Code = ChannelBankShader };
        bank.SetMaterial(new ShaderMaterial { Shader = _channelBankShader });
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
        AddChannelOutletRevetment(terrain, channel, start, end, rows, size, biome, region);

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
            float heightA = OutskirtsHeight(a, size, biome, region);
            float heightB = OutskirtsHeight(b, size, biome, region);
            float shelfA = BankShelf(y0, sign);
            float shelfB = BankShelf(y1, sign);
            Vector3 topA = Spatial(a, heightA);
            Vector3 topB = Spatial(b, heightB);
            Vector3 elbowA = Spatial(a + inset * shelfA, Mathf.Lerp(heightA, Canal, 0.53f));
            Vector3 elbowB = Spatial(b + inset * shelfB, Mathf.Lerp(heightB, Canal, 0.53f));
            Span(topA, topB, elbowA, elbowB, 0f, 0.53f);
            Span(elbowA, elbowB, Spatial(a + inset, Canal + 0.07f), Spatial(b + inset, Canal + 0.07f), 0.53f, 1f);

            void Span(Vector3 startA, Vector3 startB, Vector3 endA, Vector3 endB, float upper, float lower)
            {
                float alongA = y0 * 0.092f;
                float alongB = y1 * 0.092f;
                if (sign > 0f)
                {
                    (startA, startB) = (startB, startA);
                    (endA, endB) = (endB, endA);
                    (alongA, alongB) = (alongB, alongA);
                }
                Vertex(startA, alongA, upper);
                Vertex(startB, alongB, upper);
                Vertex(endA, alongA, lower);
                Vertex(startB, alongB, upper);
                Vertex(endB, alongB, lower);
                Vertex(endA, alongA, lower);
            }

            void Vertex(Vector3 at, float along, float depth)
            {
                bank.SetUV(new Vector2(along, depth));
                bank.AddVertex(at);
            }

            static float BankShelf(float y, float side) =>
                0.62f + 0.24f * Mathf.Sin(y * 0.043f + side * 0.76f);
        }
    }
}
