using Godot;

namespace Hanul.Client.Campaign;

/// <summary>새벽의 고갯길과 물길. 지형부터 다리 난간까지 한 번에 그린다.</summary>
internal static class JourneyLandscape
{
    private const float BridgeStart = 20, Plank = 7;
    private const int Spans = 10;
    private static float Height(int i) => .15f + 2 * Mathf.Sin(Mathf.Pi * i / Spans);

    // Sample the straight planks between piers. Beyond the bridge both
    // approaches meet the road at the same height.
    internal static float Deck(float z)
    {
        float span = (z - BridgeStart) / Plank;
        if (span <= 0 || span >= Spans) return Height(0);
        int i = (int)span;
        return Mathf.Lerp(Height(i), Height(i + 1), span - i);
    }

    internal static Mesh Build(int seed, bool port, bool cold, bool dry, bool drawValley)
    {
        using var land = new StoryGeometry();
        // 세계 생성과 분리된 풍경의 변주. 같은 고을을 다시 고르면 능선과 물굽이도 같다.
        uint state = (uint)seed;
        float Dice() => (state = unchecked(state * 1664525u + 1013904223u)) / 4294967296f;
        float phase = Dice() * Mathf.Tau;
        Color grass = cold ? new("#accbd5") : dry ? new("#bd8857") : new("#548474");
        Color meadow = cold ? new("#f9eada") : dry ? new("#f2b768") : new("#adc367");
        Color bank = cold ? new("#667391") : new("#594455");
        Color water = cold ? new("#6898b9") : port ? new("#267b97") : new("#358d97");
        Color foam = cold ? new("#e2f3fc") : new("#99dbce");
        Color sun = new("#ffdd98"), sand = new("#dfad74"), shadow = new("#24364c");
        Color oak = new("#823f32"), wood = new("#4c2e37");
        void Patch(float x, float y, float z, float w, float d, Color color)
        {
            land.Face(new(x, y, z), new(x + w, y, z), new(x + w, y, z + d), new(x, y, z + d), color);
        }

        if (drawValley)
        {
            JourneyValley.Draw(land, seed, port, cold, dry);
        }

        // 강폭은 교각 근처에서 고정하고 포구 양옆에서만 넓힌다.
        for (int s = -1; s <= 1; s += 2)
        {
            float Shore(float x)
            {
                float t = Mathf.Clamp((Mathf.Abs(x) - 18) / 100, 0, 1);
                return 55 + s * 30 + t * (10 * Mathf.Sin(x * .041f + phase)
                    + s * (port ? 13 : -7) + 4 * (Dice() - .5f));
            }
            float left = Shore(-420), edge = s < 0 ? -130 : 245;
            // Coarser strips beyond the normal title view cover the wider
            // right edge of the departure shot. Preserve the seeded banks.
            for (int x = -420; x < 600;)
            {
                int end = x + (x < 360 ? 12 : 48);
                float right = Shore(end);
                // 물가를 따라 얕은 여울, 흙벽, 둑길, 초지가 차례로 이어진다.
                Vector3 A(float offset, float y) => new(x, y, left + s * offset);
                Vector3 B(float offset, float y) => new(end, y, right + s * offset);
                land.Face(A(-8, -2.96f), B(-8, -2.96f), B(0, -2.96f), A(0, -2.96f), water.Lerp(foam, .2f));
                land.Face(A(0, -3), B(0, -3), B(0, 0), A(0, 0), bank);
                land.Face(A(0, 0), B(0, 0), B(4, 0), A(4, 0), grass.Lerp(sand, .45f));
                land.Face(A(4, 0), B(4, 0), new(end, 0, edge), new(x, 0, edge), grass);
                if (Dice() < .55f)
                    land.Face(A(-2, -2.85f), B(-1, -2.85f), B(0, -2.85f), A(0, -2.85f), foam);
                left = right;
                x = end;
            }
        }

        // 물가의 돌무더기와 둑 아래 풀그늘. 작은 면을 모아 한 덩이로 읽히게 한다.
        Color stone = grass.Lerp(bank, .53f), moss = grass.Lerp(meadow, .38f);
        for (int side = -1; side <= 1; side += 2)
        {
            for (int i = 0; i < 12; i++)
            {
                float x = side * (24 + i * 23 + Dice() * 12);
                float z = i % 2 == 0 ? 28 + Dice() * 9 : 77 + Dice() * 7;
                for (int k = 0; k < 3; k++)
                {
                    float w = 2 + Dice() * 6, h = w * .51f, px = x + k * 5;
                    Patch(px - w, -2.57f, z + w * .2f, w * 2, 1.45f, foam);
                    land.Cap(new(px, h - 3, z), w, w * .7f, h, stone, bank, shadow);
                    land.Cap(new(px, h - 2.3f, z), w * .68f, w * .51f, .7f, grass.Lerp(sand, .45f), stone, bank);
                    z += Dice() * 5 - 2;
                }
            }
            for (int i = 0; i < 96; i++)
            {
                bool front = i % 2 == 0;
                float x = side * (14 + Dice() * 266);
                float z = front ? 110 + Dice() * 129 : Mathf.Abs(x) < 95 ? -5 + Dice() * 12 : -112 + Dice() * 109;
                if (front && Mathf.Abs(x) < 112) continue;
                Patch(x - 4, .036f, z, 6 + Dice() * 9, 2 + Dice() * 3, grass.Lerp(shadow, .25f));
                for (int k = 0; k < 3; k++)
                {
                    float px = x + k * (1 + Dice() * 2);
                    float h = 1 + Dice() * 2;
                    land.Face(new(px, 0, z), new(px + 2, 0, z), new(px + 3, h, z), new(px + 1, h, z), k == 0 ? moss : meadow);
                }
            }
        }

        // 14폭 가도와 낮은 홍예. 다리 앞뒤에서 난간과 길을 같은 좌표에 잇는다.
        Patch(-7, .15f, -12, 14, 32, sand);
        land.Face(new(-6, -2.66f, 25), new(9, -2.66f, 25), new(3, -2.66f, 85),
            new(-13, -2.66f, 85), shadow);
        for (int i = 0; i < Spans; i++)
        {
            float z = BridgeStart + i * Plank, h = Height(i), next = Height(i + 1);
            land.Beam(new(0, h, z), new(0, next, z + Plank), 16, 1.35f, i % 2 == 0 ? sand : sand.Darkened(.1f), wood, oak);
            for (int s = -1; s <= 1; s += 2)
            {
                float x = s * 7.6f;
                land.Beam(new(x, h + 3, z), new(x, next + 3, z + Plank), .85f, .9f, sun, oak, wood);
                if (i % 2 == 0 && i != 0)
                    land.Cap(new(x, h, z), 2, 3, 6, bank, wood, shadow);
                if (i == 0) land.Cap(new(x, h + 5, z), 2, 2, 6, sun, oak, wood);
                land.Cap(new(x, next + 4, z + Plank), 1.4f, 1.4f, 5, sun, oak, wood);
            }
        }

        JourneyApproach.Draw(land, seed, port, cold, dry);
        return land.Finish();
    }
}
