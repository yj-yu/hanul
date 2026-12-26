using Godot;

namespace Hanul.Client.Campaign;

/// <summary>새벽의 고갯길과 물길. 지형부터 다리 난간까지 한 번에 그린다.</summary>
internal static class JourneyLandscape
{
    internal static Mesh Build(int seed, bool port, bool cold, bool dry)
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

        // 산의 뒷사면은 지평선 아래로 떨어진다. 두 능선 사이, 성 뒤에는 골을 둔다.
        void Ridge(float z, float step, float scale, Color rock, Color light)
        {
            Vector3 Top(float x)
            {
                float wave = Mathf.Abs(Mathf.Sin(x * .023f + phase + z * .09f));
                float crest = (.27f + .4f * wave + .33f * Dice()) * (.6f + .4f * Mathf.Min(1, Mathf.Abs(x) / 85));
                return new(x, scale * crest, z + 16 * Dice());
            }
            Vector3 a = Top(-420);
            for (float x = -420 + step; x <= 421; x += step)
            {
                Vector3 b = Top(x);
                var foot = new Vector3(x - step * .47f, 0, z + 31 + 17 * Dice());
                var slope = new Vector3(x - step * .8f, (a.Y + b.Y) * .36f, z + 21);
                // 해 아래의 안개로 가까이 갈수록 남보라에서 복숭아 빛으로 번진다.
                float haze = Mathf.Exp(-Mathf.Pow((x - 51) / 84, 2));
                Color baseHue = rock.Lerp(light, .4f * haze);
                Color dawn = light.Lerp(sun, .38f * haze);
                land.Face(a, b, slope, slope, baseHue.Lerp(dawn, b.Y > a.Y ? .72f : .2f));
                land.Face(a, slope, foot, new(a.X, 0, z + 30), baseHue.Lerp(dawn, Dice() * .45f));
                land.Face(slope, b, new(b.X, 0, z + 30), foot, baseHue);
                a = b;
            }
        }
        Ridge(-221, 21, 46, new("#a293b3"), cold ? new("#fff1df") : new("#f1b8a5"));
        Ridge(-181, 14, 38, new("#626b90"), cold ? new("#c9d4de") : new("#af9bad"));
        Patch(-420, -.1f, -200, 840, 80, new("#495c77"));

        // 강폭은 교각 근처에서 고정하고 포구 양옆에서만 넓힌다.
        Patch(-420, -3, 0, 840, 110, water);
        for (int s = -1; s <= 1; s += 2)
        {
            float Shore(float x)
            {
                float t = Mathf.Clamp((Mathf.Abs(x) - 18) / 100, 0, 1);
                return 55 + s * 30 + t * (10 * Mathf.Sin(x * .041f + phase)
                    + s * (port ? 13 : -7) + 4 * (Dice() - .5f));
            }
            float left = Shore(-420), edge = s < 0 ? -130 : 245;
            for (int x = -420; x < 420; x += 12)
            {
                float right = Shore(x + 12);
                // 물가를 따라 얕은 여울, 흙벽, 둑길, 초지가 차례로 이어진다.
                Vector3 A(float offset, float y) => new(x, y, left + s * offset);
                Vector3 B(float offset, float y) => new(x + 12, y, right + s * offset);
                land.Face(A(-8, -2.96f), B(-8, -2.96f), B(0, -2.96f), A(0, -2.96f), water.Lerp(foam, .2f));
                land.Face(A(0, -3), B(0, -3), B(0, 0), A(0, 0), bank);
                land.Face(A(0, 0), B(0, 0), B(4, 0), A(4, 0), grass.Lerp(sand, .45f));
                land.Face(A(4, 0), B(4, 0), new(x + 12, 0, edge), new(x, 0, edge), grass);
                if (Dice() < .55f)
                    land.Face(A(-2, -2.85f), B(-1, -2.85f), B(0, -2.85f), A(0, -2.85f), foam);
                left = right;
            }
        }
        for (int i = 0; i < 145; i++)
        {
            float x = Dice() * 570 - 285;
            Patch(x, -2.78f, 25 + Dice() * 58, 1 + Dice() * 11, 1 + Dice() * 2,
                Mathf.Abs(x - 53) < 15 ? sun : water.Lerp(foam, Dice() * .85f));
        }
        for (int i = 0; i < 12; i++)
            Patch(45 + Dice() * 12, -2.65f, 26 + i * 4.7f, 1 + Dice() * 8, 1.5f, sun.Lerp(foam, .35f));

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
                if (front && Mathf.Abs(x) is > 19 and < 106) continue;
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
        Patch(-5, -2.65f, 25, 19, 60, shadow);
        for (int i = 0; i < 10; i++)
        {
            float z = 20 + i * 7, h = .15f + 2 * Mathf.Sin(Mathf.Pi * i / 10);
            float next = .15f + 2 * Mathf.Sin(Mathf.Pi * (i + 1) / 10);
            land.Beam(new(0, h, z), new(0, next, z + 7), 16, 1.35f, i % 2 == 0 ? sand : sand.Darkened(.1f), wood, oak);
            for (int s = -1; s <= 1; s += 2)
            {
                float x = s * 7.6f;
                land.Beam(new(x, h + 3, z), new(x, next + 3, z + 7), .85f, .9f, sun, oak, wood);
                if (i % 2 == 0 && i != 0)
                    land.Cap(new(x, h, z), 2, 3, 6, bank, wood, shadow);
                if (i == 0) land.Cap(new(x, h + 5, z), 2, 2, 6, sun, oak, wood);
                land.Cap(new(x, next + 4, z + 7), 1.4f, 1.4f, 5, sun, oak, wood);
            }
        }

        // 길 옆 논밭과 근경의 고개. 가도 중앙은 비우고 양옆으로 흙을 높인다.
        for (int side = -1; side <= 1; side += 2)
        {
            for (int row = 0; row < 4; row++)
            {
                float z = 111 + row * 31, x = side < 0 ? -99 : 24;
                Color soil = grass.Lerp(meadow, .14f + .66f * Dice());
                Patch(x, .05f, z, 75, 28, soil);
                land.Cap(new(x + 37.5f, 1.15f, z + 28), 76, 2, 1.15f, moss, grass.Lerp(shadow, .4f), grass);
                float dx = Dice() * 22 + 19;
                land.Cap(new(x + dx, 1, z + 14), 2, 28, 1, moss, grass, grass);
                for (int i = 0; i < 5; i++)
                {
                    Patch(x + 2, .1f, z + 3 + i * 5, dx - 4, 2.4f, soil.Lerp(meadow, .43f));
                    Patch(x + dx + 2, .1f, z + 3 + i * 5, 71 - dx, 2.4f, soil.Lerp(meadow, .2f));
                }
            }
            Vector3 last = new(0, 0, 245);
            for (int i = 0; i <= 30; i++)
            {
                float x = side * i * 14;
                float rise = Mathf.Clamp((i - 2) / 6f, 0, 1);
                Vector3 tip = new(x, rise * (9 + 28 * Dice()), 300 + 67 * Dice());
                if (i > 0)
                {
                    land.Face(new(last.X, 0, 245), new(x, 0, 245), tip, last, grass.Lerp(shadow, .25f + .45f * Dice()));
                    land.Face(last, tip, new(x, 0, 480), new(last.X, 0, 480), shadow);
                }
                last = tip;
            }
        }
        float Bend(float t) => Mathf.Sin(t * 6) * 9 * Mathf.Min(1, t);
        for (int i = 0; i < 44; i++)
        {
            float x = Bend(i / 30f), next = Bend((i + 1) / 30f), z = 90 + i * 9;
            land.Face(new(x - 7, .15f, z), new(x + 7, .15f, z), new(next + 7, .15f, z + 9), new(next - 7, .15f, z + 9), sand);
            Patch(x - 5 + Dice() * 8, .2f, z + 1, 2 + Dice() * 3, 1.9f, sand.Lerp(sun, .55f));
        }
        return land.Finish();
    }
}
