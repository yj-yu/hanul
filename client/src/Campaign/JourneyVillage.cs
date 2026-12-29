using Godot;

namespace Hanul.Client.Campaign;

/// <summary>장터에서 남문을 지나 내전까지. 지붕 골과 창호도 한 장의 불투명 메시로 묶는다.</summary>
internal static class JourneyVillage
{
    internal static Mesh Build(int seed, bool port, bool cold, bool dry, int walls = 3, bool capital = true)
    {
        using var g = new StoryGeometry();
        Color ink = new("#241f39"), shadow = new(cold ? "#64789a" : dry ? "#854f51" : "#304558");
        Color stone = new(cold ? "#939cba" : dry ? "#ab7260" : "#77677a");
        Color rim = new(cold ? "#ffeacd" : "#d49b75"), sun = new("#ffda89");
        // Opaque in both passes. The unused colour channel marks lit paper
        // for the village and its reflection, never bright tiles or snow.
        Color lamp = new(new Color("#fff1a9"), .5f);
        Color post = new("#ab4333"), beam = new("#59283b"), timber = new("#7e3a40"), red = new("#ea6635");
        Color jade = new(cold ? "#749ab9" : dry ? "#a45140" : port ? "#276175" : "#375667");
        Color tile = new(cold ? "#9cb5ce" : dry ? "#8f534d" : "#484b69");
        Color straw = new(cold ? "#bbccda" : "#b87647"), trim = new(dry ? "#d98d50" : "#58a098");
        uint state = (uint)seed;
        int Pick(int choices)
        {
            state = unchecked(state * 1664525u + 1013904223u);
            return (int)((state >> 8) % choices);
        }

        bool large = capital || walls >= 3, small = !large && walls < 2;
        int tower = port && large ? -1 : Pick(2) * 2 - 1;
        float extent = small ? 59 : large ? 80 : 70;
        float north = small ? -81 : large ? -98 : -91;
        float dais = large ? 14 : small ? cold ? 7 : 4 : 10;
        float front = north + (large ? 18 : 14);

        // 큰길은 문 앞의 14폭에서 내전 앞 월대로 이어진다. 골목 그늘은 외곽을 따라 꺾는다.
        g.Face(new(-7, .14f, -11), new(7, .14f, -11), new(11, .14f, front), new(-11, .14f, front), rim);
        Terrace(large ? 71 : small ? 45 : 57);
        if (large)
        {
            Hall(0, north, 66, 33, dais, 26, 13, jade, true);
            Hall(0, north, 47, 23, 28, 44, 14, jade, true);
            // 비대칭 목탑과 행랑채. 탑 상륜은 처마보다 가늘게 세운다.
            float x = tower * 56;
            Foot(x, -98, 28, 26, 6);
            for (int i = 0; i < 4; ++i)
                Hall(x, -98, 25 - i * 4, 22 - i * 3, 5 + i * 10, 14 + i * 10, 6, tile, true);
            g.Cap(new(x, 61, -98), 1, 1, 12, sun, rim, post);
            for (int i = 0; i < 3; ++i)
                g.Cap(new(x, 53 + i * 2.6f, -98), 6 - i, 5 - i, 1.8f, sun, rim, post);
            Foot(-x, -92, 36, 23, 8);
            Hall(-x, -92, 34, 21, 8, 19, 8, tile, true);
            Hall(-x - tower * 4, -93, 18, 15, 21, 29, 8, jade, true);
        }
        else
        {
            // 장터가 선 읍성에는 한 층의 관아, 작은 고을에는 회관과 사방이 트인 망루.
            Hall(0, north, small ? 42 : 54, 25, dais, dais + (small ? 11 : 13), small ? 9 : 12, jade, true);
            float x = tower * (small ? 39 : 48);
            Watch(x, north + 3);
            Foot(-x, north + 5, 27, 18, 3);
            Hall(-x, north + 5, 28, 17, 3, small ? 12 : 18, 7, small && !cold ? straw : tile, false);
        }
        // 회관의 양개문. 해가 비치는 창과 어두운 문설주를 구분한다.
        float door = north + (large ? 15.5f : 11.5f);
        Panel(0, door, 12, dais, dais + 9, ink);
        for (int s = -1; s <= 1; s += 2)
        {
            Panel(s * 4, door + .2f, 2.5f, dais, dais + 8, timber);
            Panel(s * 3, door + .4f, 1, dais + 3, dais + 4, sun);
            Quarter(s);
        }
        Gate();
        return g.Finish();

        void Terrace(float w)
        {
            Foot(0, north, w, (front - north) * 2, dais);
            int steps = Mathf.CeilToInt(dais / 1.5f);
            for (int i = 0; i < steps; i++)
            {
                float h = dais * (steps - i) / (steps + 1);
                g.Cap(new(0, h, front + i * 2 + 1), 16, 2, h, rim, stone, ink);
            }
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 a = new(s * 8, dais + 1, front), b = new(s * 10, 2, front + steps * 2);
                g.Beam(a, b, 2, 2, rim, stone, shadow);
                for (int i = 0; i <= 3; ++i)
                    g.Cap(a.Lerp(b, i / 3f) + Vector3.Up * 2, 2, 2, 3, sun, stone, shadow);
                Panel(s * w * .33f, front + .25f, w * .29f, dais - 2, dais - 1, ink);
            }
        }

        void Watch(float x, float z)
        {
            float floor = small ? 5 : 11, deck = floor + (cold ? 17 : 13);
            Foot(x, z, 20, 18, floor);
            for (int s = -1; s <= 1; s += 2)
            {
                g.Cap(new(x + s * 7, deck, z), 2, 11, deck - floor, rim, timber, beam);
                Band(new(x + s * 7, floor + 2, z + 6), new(x, deck, z + 6), 2, beam);
            }
            g.Cap(new(x, deck, z), 21, 17, 2, rim, timber, ink);
            Hall(x, z, 22, 18, deck, deck + 8, 7, tile, true);
        }

        void Quarter(int s)
        {
            bool high = s == tower;
            float corner = high ? -27 : -18, bend = high ? -10 : -16;
            float h = small ? walls == 0 ? 2.5f : 5 : large ? 9 : 7;
            Vector3 a = new(s * 12, 0, -10), b = new(s * extent * .56f, 0, bend), c = new(s * extent, 0, corner);
            Vector3 rear = new(s * (extent - 9), .08f, north - 8), inner = new(s * 6, .08f, north - 8);
            Color lane = shadow.Lerp(stone, .3f);
            g.Face(inner, rear, c + Vector3.Up * .08f, a + Vector3.Up * .08f, lane);
            g.Face(a + Vector3.Up * .1f, b + Vector3.Up * .1f, c + Vector3.Up * .1f, rear, lane);
            g.Face(a + Vector3.Up * .07f, b + Vector3.Up * .07f,
                new(s * (extent - 15), .07f, 4), new(s * 7, .07f, 3), stone.Lerp(rim, .4f));

            // 앞골목의 가로로 긴 상점과 뒤편 높은 집은 중심선과 지붕 폭이 겹치지 않는다.
            void House(float dx, float dz, float w, float height, float rise, Color roof)
            {
                float x = s * (dx + Pick(3)), z = dz + Pick(4), floor = dz < -48 ? 4 : 2;
                Foot(x, z, w - 2, 15, floor);
                Hall(x, z, w, 16, floor, height + Pick(3), rise, roof, false);
            }
            if (large)
            {
                House(21, -64, 17, 12, 5, tile);
                House(45, high ? -66 : -61, 27, high ? 17 : 21, 7, high ? straw : tile);
                House(68, -62, 17, 15, 6, high ? tile : straw);
            }
            else
            {
                House(22, small ? -51 : -60, 19, 12, 6, high ? tile : straw);
                House(extent - 18, small ? -54 : -61, 20, 14, 5, high ? straw : tile);
            }
            House(29, high ? -34 : -38, high ? 28 : 24, 9, 4, high ? tile : straw);
            if (!small) House(extent - 24, high ? -43 : -37, 18, high ? 15 : 12, 6, tile);

            Wall(a, b, h);
            Wall(b, c, small ? h : h + 2);
            float baseHeight = small ? 3 : h + 4;
            Foot(s * extent, corner - 3, 17, 15, baseHeight);
            Hall(s * extent, corner - 3, 19, 16, baseHeight, baseHeight + 7, small ? 4 : 6, small ? straw : jade, false);
            Market(s * (high ? extent * .5f : 29), high ? 0 : -2, high ? post : port ? trim : jade);
        }

        void Gate()
        {
            // 14 폭 남문. 등롱과 돌기둥은 다리 위 일행의 길 양옆에 선다.
            for (int s = -1; s <= 1; s += 2)
            {
                Foot(s * 11, -14, 8, 10, small ? 2 : 11);
                g.Cap(new(s * 9, 11, -9), 3, 2, 11, rim, beam, ink);
                Panel(s * 8, -7.8f, 1, 2, 11, post);
                g.Cap(new(s * 9, 2, -8), 4, 2, 2, rim, stone, ink);
                // Hang forward of the beams where both lamps remain visible
                // at the shallow pitch of the view from the south bank.
                g.Beam(new(s * 9, 11, -9), new(s * 12, 11, -4), 1, 1, rim, beam, timber);
                Lantern(s * 12, 10, -4);
            }
            g.Cap(new(0, .2f, -18), 14, 21, .1f, new("#412b43"), ink, ink);
            g.Cap(new(0, 13, -14), 31, 12, 2, rim, beam, ink);
            g.Cap(new(0, 11, -10), 25, 5, 1.5f, ink, ink, ink);
            Panel(0, -7.8f, 27, 11, 12, post);
            if (small) Roof(0, -14, 27, 13, 13, 5, tile, true);
            else
            {
                Hall(0, -15, large ? 34 : 29, 16, 13, 20, 6, jade, true);
                Panel(0, -8, 8, 13, 18, ink);
                Panel(0, -7.8f, 5, 14.5f, 16, sun);
            }
        }

        // 바라보는 범위가 남쪽 ±9°라 창살, 널판, 기와 끝은 두께 없는 면으로 충분하다.
        void Band(Vector3 a, Vector3 b, float h, Color c)
            => g.Face(a, b, b + Vector3.Down * h, a + Vector3.Down * h, c);
        void Panel(float x, float z, float w, float floor, float top, Color c)
            => Band(new(x - w / 2, top, z), new(x + w / 2, top, z), top - floor, c);

        void Shade(Vector3 a, Vector3 b, float length)
        {
            a.Y = b.Y = .23f;
            Vector3 cast = new(-length * .8f, 0, length);
            g.Face(a, b, b + cast, a + cast, shadow);
            a.Y = b.Y = .27f;
            g.Face(a, b, b + cast * .33f, a + cast * .33f, ink);
        }

        void Foot(float x, float z, float w, float d, float h)
        {
            Vector3 left = new(x - w / 2, 0, z + d / 2);
            float cast = 4 + h * .62f;
            Shade(left, left + Vector3.Right * w, cast);
            Shade(left - Vector3.Back * d, left, cast);
            g.Cap(new(x, h - 1, z), w, d, h - 1, rim, stone, shadow);
            g.Cap(new(x, h, z), w + 1, d + 1, 1, rim, stone.Lerp(rim, .6f), ink);
            Panel(x, left.Z + .1f, w, 0, 1, ink);
            if (h < 6) return;
            for (int row = 1; row * 2 < h - 1; ++row)
            {
                float y = row * 2;
                Panel(x, left.Z + .2f, w, y - .6f, y, stone.Lerp(ink, .26f));
                for (float dx = 1 + row % 2 * 3; dx < w - 3; dx += 7)
                    Panel(left.X + dx, left.Z + .3f, 3, y, y + 1, stone.Lerp(rim, .25f));
            }
        }

        void Wall(Vector3 a, Vector3 b, float h)
        {
            Shade(a, b, h);
            Vector3 up = Vector3.Up * h;
            if (small)
            {
                if (walls > 0) Band(a + up, b + up, h, timber);
                g.Beam(a + up, b + up, 1.6f, 1.4f, rim, beam, beam);
                for (int i = 0; i < 6; ++i)
                    g.Cap(a.Lerp(b, i / 6f) + up + Vector3.Up, 1.5f, 2, h + 1, rim, beam, ink);
                return;
            }
            Band(a + up, b + up, h, stone);
            Vector3 lip = new(0, h - 1.6f, .25f);
            Band(a + lip, b + lip, 1.2f, shadow);
            g.Beam(a + up, b + up, 5, 1, rim, ink, ink);
            for (int i = 0; i < 6; ++i)
            {
                Vector3 p = a.Lerp(b, (i + .5f) / 6);
                g.Cap(p + up + Vector3.Up * 2, 3.5f, 3, 2, rim, stone, ink);
                p.Z += .8f;
                Band(p + up * .56f, p + up * .56f + Vector3.Right * 1.6f, 1.2f, ink);
                Vector3 block = p + Vector3.Up * (1 + Pick(3));
                Band(block - Vector3.Right * 2, block + Vector3.Right, 1, stone.Lerp(i % 2 == 0 ? rim : ink, .45f));
            }
        }

        void Lantern(float x, float y, float z)
        {
            Panel(x, z, 1, y - 6, y, ink);
            Panel(x, z + .2f, 3, y - 4.5f, y - .5f, red);
            Panel(x, z + .4f, 3, y - 3, y - 1, lamp);
        }

        void Market(float x, float z, Color cloth)
        {
            // 기울인 천막과 매대, 짐짝, 바람에 갈라진 깃발.
            Shade(new(x - 10, 0, z), new(x + 11, 0, z), 5);
            Panel(x, z - 4, 17, 0, 7, beam);
            Panel(x, z, 18, 0, 2.5f, timber);
            for (int i = 0; i < 5; ++i)
            {
                Vector3 a = new(x - 10 + i * 4, 6, z + 1), back = new(0, 3, -8);
                Vector3 b = a + Vector3.Right * 4;
                Color stripe = i % 2 == 0 ? cloth : rim;
                g.Face(a, b, b + back, a + back, stripe.Lerp(sun, .2f));
                Band(a, b, 1.5f, stripe.Darkened(.25f));
                Panel(a.X + 2, z + .1f, 3, 2, 3 + Pick(2), Pick(2) == 0 ? straw : sun);
            }
            for (int s = -1; s <= 1; s += 2)
                Panel(x + s * 9, z + 1.2f, 1, 0, 6, ink);
            float pole = x + Mathf.Sign(x) * 13, h = port ? 22 : 18;
            Panel(pole, z, 1.2f, 0, h, beam);
            Vector3 tip = new(pole, h - 1, z), fold = new(pole - 6, h - 3, z - 1);
            Band(fold, tip, 6, cloth);
            Band(fold - new Vector3(5, -1, 0), fold, 4, cloth.Lightened(.2f));
            Panel(pole, z + .2f, 2, h - 1, h + 1, sun);
            if (small && port)
            {
                // 포구에 널어 둔 고기 그물과 그물을 고정한 가로대.
                Vector3 bottom = new(pole + Mathf.Sign(x) * 9, 5, z);
                Band(bottom, tip, 1, beam);
                for (int i = 1; i <= 5; ++i)
                {
                    Vector3 p = bottom.Lerp(tip, i / 6f);
                    Panel(p.X, p.Z + .1f, 1.2f, 5, p.Y, i % 2 == 0 ? trim : rim);
                }
            }
            g.Cap(new(pole, 4, z), 5, 5, 4, rim, timber, beam);
            g.Cap(new(pole + 3, 2, z + 2), 4, 4, 2, straw, beam, ink);
        }

        void Hall(float x, float z, float w, float d, float floor, float eave, float rise, Color roof, bool royal)
        {
            float face = z + d / 2 - 2;
            g.Cap(new(x, eave, z), w - 5, d - 4, eave - floor, ink, royal ? timber : beam, ink);
            Panel(x, face + .1f, w - 5, eave - 2, eave, ink);
            int count = Math.Max(2, (int)((w - 5) / 6));
            float step = (w - 5) / count;
            for (int i = 0; i < count; ++i)
            {
                float cx = x + (i - (count - 1) * .5f) * step;
                float sill = Mathf.Max(floor + 1, eave - (royal ? 8 : 6));
                Color paper = royal ? i % 3 == 1 ? sun : rim : Pick(3) == 0 ? sun : stone.Lerp(rim, .5f);
                Panel(cx, face + .2f, step - 1.8f, sill, eave - 2,
                    paper == sun ? new Color(paper, .5f) : paper);
                Panel(cx, face + .35f, .85f, sill, eave - 2, beam);
                if (!royal)
                {
                    if (eave - floor > 9)
                    {
                        Panel(cx - step / 2, face + .4f, 1.1f, floor, sill, timber);
                        Panel(cx, face + .45f, step - 1, floor + 1, sill - 1, ink);
                    }
                    continue;
                }
                Panel(cx - step / 2, face + .4f, 1.4f, floor, eave - 1, post);
                Panel(cx, face + .5f, step - 1, eave - 2, eave - 1, trim);
            }
            if (royal)
            {
                g.Cap(new(x, floor + 1, z), w - 2, d - 2, 1, rim, post, beam);
                Panel(x, face + .6f, w - 5, eave - 4.2f, eave - 3.4f, timber);
                if (w > 39)
                {
                    float gap = floor == dais ? 16 : 0;
                    float run = (w - 1 - gap) * .5f;
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float centre = x + s * (gap + run) * .5f;
                        Panel(centre, face + 1.2f, run, floor + 2, floor + 3, beam);
                        Panel(centre, face + 1.3f, run, floor + 3, floor + 3.8f, rim);
                    }
                    for (float dx = 8; dx < w / 2; dx += 4)
                        for (int s = -1; s <= 1; s += 2)
                            Panel(x + s * dx, face + 1.4f, 1, floor, floor + 4, post);
                }
                if (w > 28)
                    for (int s = -1; s <= 1; s += 2)
                        Lantern(x + s * (w / 2 - 1), eave, face + 1);
            }
            Roof(x, z, w, d, eave, rise, roof, royal);
        }

        void Roof(float x, float z, float w, float d, float eave, float rise, Color roof, bool royal)
        {
            // 용마루 → 굴곡점 → 추녀. 기와 한 골마다 같은 면을 둘로 나눠 햇빛 띠를 심는다.
            float span = w / 2 + (royal ? 3 : 1), ridge = span * (royal ? .57f : .46f);
            float lift = Mathf.Min(rise * .65f, royal ? 7 : roof == straw ? 1 : 3);
            float Turn(float t) => Mathf.Pow(Mathf.Max(0, Mathf.Abs(t) * 2 - 1), 2) * lift;
            Vector3 Crest(float t) => new(x + ridge * t, eave + rise, z);
            Vector3 Knee(float t) => new(x + span * .79f * t, eave + rise * .32f + Turn(t) * .56f, z + d * .24f);
            Vector3 Edge(float t) => new(x + span * t, eave + Turn(t), z + d * .5f);
            Color light = cold ? new("#ffedd8") : new("#ffc98b");
            Color glaze = roof.Lerp(cold ? light : new("#9bc7cb"), .42f);
            int ribs = Mathf.Max(5, Mathf.RoundToInt(w / (royal ? 2.75f : 3.6f)));
            for (int i = 0; i < ribs; ++i)
            {
                float t = i * 2f / ribs - 1, next = (i + 1) * 2f / ribs - 1;
                Vector3 a = Crest(t), b = Crest(next), c = Knee(t), e = Knee(next), f = Edge(t), j = Edge(next);
                // 동쪽에서 비치는 햇살은 오른쪽 추녀와 윗단에서만 금빛을 띤다.
                float glint = Mathf.Max(0, next) * .34f;
                Color upper = glaze.Lerp(light, glint);
                Color lower = roof.Lerp(ink, t < -.45f ? .4f : .17f);
                Vector3 crest = a.Lerp(b, .36f), knee = c.Lerp(e, .30f), edge = f.Lerp(j, .26f);
                g.Face(a, crest, knee, c, upper);
                g.Face(crest, b, e, knee, roof.Lerp(upper, .34f));
                g.Face(c, knee, edge, f, glaze);
                g.Face(knee, e, j, edge, lower);
                Band(f, j, royal ? 2.2f : 1.5f, ink);
                if (royal)
                    Band(f + Vector3.Back * .12f, j + Vector3.Back * .12f, .85f, i == ribs - 1 ? light : trim);
            }
            Vector3 Rear(int s) => new(x + s * (w / 2 - 1.4f), eave, z - d / 2 + 1);
            g.Face(Crest(-1), Crest(1), Rear(1), Rear(-1), glaze);
            for (int s = -1; s <= 1; s += 2)
            {
                Color hip = s < 0 ? roof.Lerp(ink, .6f) : roof.Lerp(light, .36f);
                Vector3 tip = Crest(s), corner = Edge(s);
                g.Face(Knee(s), corner, Rear(s), tip, hip);
                Band(corner, Rear(s), 1.6f, ink);
                if (!royal) continue;
                g.Beam(tip, tip + new Vector3(s * 2.5f, 2.2f, 0), 1.5f, 1.8f, sun, rim, beam);
            }
            g.Beam(Crest(-1), Crest(1), 1.8f, 1.5f, light, royal ? rim : glaze, ink);
        }
    }
}
