using Godot;

namespace Hanul.Client.Campaign;

/// <summary>남문에서 내전까지 이어지는 고을. 기와와 창호도 불투명한 한 면 묶음에 담는다.</summary>
internal static class JourneyVillage
{
    internal static Mesh Build(int seed, bool port, bool cold, bool dry)
    {
        using var g = new StoryGeometry();
        Color ink = new("#231d38"), shadow = new(cold ? "#687799" : dry ? "#774758" : "#344556");
        Color stone = new(cold ? "#8c93aa" : "#816978"), rim = new(cold ? "#f2f2e1" : "#e9b783");
        Color post = new("#79313c"), beam = new("#582b3b"), gold = new("#f9ba56"), lamp = new("#ffde89");
        Color jade = new(cold ? "#7fa6c5" : dry ? "#c05f47" : port ? "#285b72" : "#2e5066");
        Color tile = new(cold ? "#b8d4e4" : dry ? "#a95f42" : "#384460");
        Color straw = new(cold ? "#8daec4" : "#c48143");
        uint state = (uint)seed;
        int Pick(int choices)
        {
            state = unchecked(state * 1664525u + 1013904223u);
            return (int)((state >> 8) % choices);
        }

        // 전각 아래 축대와 남문으로 이어지는 돌계단.
        g.Cap(new(0, .12f, -48), 16, 74, .12f, new("#ba7860"), stone, stone);
        g.Cap(new(0, .24f, -21), 14, 23, .14f, new("#39243b"), beam, ink);
        g.Cap(new(0, .27f, -27), 4, 12, .12f, new("#88504a"), shadow, shadow);
        Foot(0, -94, 56, 36, 6);
        for (int i = 0; i < 5; i++)
            g.Cap(new(0, 5 - i, -75 + i * 2), 14, 2, 5 - i, rim, stone, ink);
        Hall(0, -94, 57, 34, 6, 18, 12, jade, true);
        Hall(0, -94, 42, 24, 25, 34, 9, jade, true);
        Hall(0, -94, 26, 18, 39, 47, 10, jade, true);
        g.Cap(new(0, 63, -94), 1.5f, 1.5f, 7, gold, gold, post);
        g.Cap(new(0, 60, -94), 4, 4, 2, lamp, gold, post);

        int tallSide = Pick(2) * 2 - 1;
        for (int side = -1; side <= 1; side += 2)
        {
            // 비대칭 망루와 골목마다 다른 기와·초가 지붕.
            int tower = side == tallSide ? 29 : 19;
            float x = side * (49 + Pick(12));
            Foot(x, -95, 24, 22, 3);
            Hall(x, -95, 24, 20, 3, tower - 9, 6, tile, true);
            Hall(x, -95, 18, 16, tower - 6, tower, 9, jade, true);
            for (int row = 0; row < 2; row++)
            for (int lane = 0; lane < 3; lane++)
            {
                float cx = side * (21 + lane * 23 + Pick(3));
                float cz = -64 + row * 25 + Pick(6);
                int h = 8 + Pick(9), w = 17 + Pick(6);
                Foot(cx, cz, w - 3, 14, 1.5f);
                Hall(cx, cz, w, 16, 1.5f, h, 5 + Pick(3), Pick(3) == 0 ? straw : tile, false);
            }

            float wall = port ? 4 : 7;
            Foot(side * 45, -15, 70, 6, wall);
            g.Cap(new(side * 45, wall + 1, -15), 70, 7, 1, rim, ink, stone);
            for (int i = 15; i < 78; i += 6)
                g.Cap(new(side * i, wall + 3, -14), 3, 3, 2, rim, stone, ink);
            Foot(side * 76, -17, 14, 14, wall + 2);
            Hall(side * 76, -17, 18, 16, wall + 2, wall + 9, 6, jade, false);

            // 기둥 사이 폭 14를 남겨 다리와 안길을 연결한다.
            Foot(side * 11, -14, 8, 10, 11);
            g.Cap(new(side * 9, 11, -9), 3, 2, 11, gold, beam, ink);
            g.Cap(new(side * 8, 10, -8), 1, 1, 9, gold, new("#c85837"), ink);
            g.Cap(new(side * 9, 2, -8), 4, 1, 2, rim, shadow, ink);
            for (int i = 18; i < 68; i += 7)
            {
                g.Cap(new(side * i, wall - 1, -12), 2, .8f, 1, ink, ink, shadow);
                g.Cap(new(side * (i - 2), 2, -12), 4, .6f, 1, stone, shadow, ink);
            }
            Lantern(side * 13, 10, -8);
            if (port || side == tallSide)
            {
                float flag = side * 39;
                g.Cap(new(flag, 25, -14), 1, 1, 25, gold, beam, ink);
                g.Cap(new(flag + 3, 24, -14), 6, 1, 10, gold, port ? jade : post, ink);
                g.Cap(new(flag + 3, 20, -13.4f), 3, .5f, 3, gold, lamp, gold);
            }
        }
        g.Cap(new(0, 13, -14), 31, 11, 2, rim, beam, ink);
        g.Cap(new(0, 11, -10), 25, 5, 1.5f, ink, ink, ink);
        g.Cap(new(0, 12, -8), 27, 1.2f, 1, rim, new("#ac593f"), beam);
        Hall(0, -15, 34, 15, 13, 20, 7, jade, true);
        g.Cap(new(0, 15, -9), 8, 1, 4, gold, ink, ink);
        g.Cap(new(0, 14, -8.4f), 5, .5f, 1.5f, gold, gold, post);
        return g.Finish();

        void Foot(float cx, float z, float w, float d, float h)
        {
            Vector3 left = new(cx - w / 2, .22f, z + d / 2);
            Vector3 right = left + Vector3.Right * w;
            Vector3 cast = new(4, 0, 4);
            g.Face(left, right, right + cast, left + cast, shadow);
            g.Face(right, right - Vector3.Back * d, right - Vector3.Back * d + cast, right + cast, shadow);
            g.Cap(new(cx, h, z), w, d, h, rim, stone, shadow);
            g.Cap(new(cx, 1, z), w + .5f, d + .5f, 1, stone, ink, ink);
        }

        void Lantern(float x, float y, float z)
        {
            g.Cap(new(x, y, z), 2.7f, 2.7f, 4.5f, ink, new("#ea6034"), post);
            g.Cap(new(x, y - 1, z), 3, 3, 2.5f, gold, lamp, gold);
        }

        void Hall(float x, float z, float w, float d, float floor, float eave, float rise, Color roof, bool royal)
        {
            float face = z + d / 2 - 2;
            g.Cap(new(x, eave, z), w - 5, d - 4, eave - floor, ink, royal ? post : beam, ink);
            int count = Math.Max(2, (int)((w - 5) / 6));
            float step = (w - 5) / count;
            for (int i = 0; i < count; ++i)
            {
                float cx = x + (i - (count - 1) * .5f) * step;
                Color paper = royal ? i % 3 == 1 ? lamp : new("#df9356") : Pick(3) == 0 ? gold : new("#c48366");
                g.Cap(new(cx, eave - 2.5f, face), step - 2, .5f, Mathf.Min(4, eave - floor - 3),
                    ink, paper, beam);
                if (royal)
                    g.Cap(new(cx, eave - 2, face + .35f), .8f, .4f, Mathf.Min(5, eave - floor - 2), ink, beam, ink);
            }
            if (royal)
            {
                g.Cap(new(x, floor + 1, z), w - 2, d - 2, 1, rim, post, beam);
                g.Cap(new(x, eave - .5f, face), w - 1, 2, 1.5f, ink, ink, ink);
                for (float pole = x - w / 2 + 3; pole < x + w / 2; pole += step)
                    g.Cap(new(pole, eave - 2, face + .45f), 1.1f, 1, eave - floor - 2, gold, new("#ac4532"), beam);
                Lantern(x - w / 2 + 1, eave, face);
                Lantern(x + w / 2 - 1, eave, face);
            }

            // 추녀 끝이 들린 네 면과 처마 아래의 검은 선.
            float half = w / 2, ridge = half * .40f;
            Vector3 l = new(x - ridge, eave + rise, z), r = new(x + ridge, eave + rise, z);
            Vector3 up = Vector3.Up * (royal ? 5.2f : 3.4f);
            Vector3 over = Vector3.Right * (half + (royal ? 3 : 1));
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 middle = new(x, eave, z + side * d / 2);
                Vector3 a = middle - over + up, b = middle - over * .51f;
                Vector3 c = middle + over * .51f, end = middle + over + up;
                g.Face(a, b, l, l, roof.Lightened(.15f));
                g.Face(b, c, r, l, side > 0 ? roof : roof.Darkened(.22f));
                g.Face(c, end, r, r, roof.Darkened(.12f));
                Vector3 corner = new(x + side * over.X, eave + up.Y, z);
                Vector3 tip = side < 0 ? l : r;
                Vector3 edge = Vector3.Back * (d / 2);
                g.Face(corner - edge, corner + edge, tip, tip, side < 0 ? roof.Lightened(.3f) : roof.Darkened(.42f));
                if (side < 0) continue;
                // 등성이 아래 햇빛과 내려오는 기왓골. 빛 받는 왼쪽과 처마 그늘을 분리한다.
                Color glaze = roof.Lightened(.24f);
                Vector3 offset = Vector3.Up * .14f;
                g.Face(l + offset, r + offset, r.Lerp(c, .28f) + offset, l.Lerp(b, .28f) + offset, glaze);
                g.Face(b + offset, c + offset, c.Lerp(r, .25f) + offset, b.Lerp(l, .25f) + offset, roof.Darkened(.34f));
                int ribs = royal ? 9 : 4;
                for (int i = 0; i <= ribs; ++i)
                {
                    float t = i / (float)ribs;
                    g.Beam(l.Lerp(r, t) + offset * 2, b.Lerp(c, t) + offset * 2, .75f, .25f, glaze, ink, ink);
                }
                g.Beam(l + offset, a + offset, 1.2f, .7f, glaze, ink, ink);
                g.Beam(r + offset, end + offset, 1.2f, .7f, roof, ink, ink);
                g.Beam(a, b, 1, 1.5f, rim, ink, ink);
                g.Beam(b, c, 1, 1.5f, rim, ink, ink);
                g.Beam(c, end, 1, 1.5f, rim, ink, ink);
            }
            g.Beam(l - Vector3.Right, r + Vector3.Right, 1.8f, 1.5f, rim, royal ? gold : stone, ink);
            if (royal)
            {
                g.Cap(l + Vector3.Up * 2, 1.8f, 2, 3, gold, gold, post);
                g.Cap(r + Vector3.Up * 2, 1.8f, 2, 3, gold, gold, post);
            }
        }
    }
}
