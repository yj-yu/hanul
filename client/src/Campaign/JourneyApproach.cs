using Godot;

namespace Hanul.Client.Campaign;

/// <summary>다리에서 논 사이를 지나 고개로 이어지는 가도. 길과 양쪽 비탈은 같은 단면을 쓴다.</summary>
internal static class JourneyApproach
{
    internal static void Draw(StoryGeometry land, int seed, bool port, bool cold, bool dry)
    {
        Color turf = cold ? new("#accbd5") : dry ? new("#bd8857") : new("#548474");
        Color dark = cold ? new("#455678") : dry ? new("#573947") : new("#203746");
        Color shade = turf.Lerp(dark, .64f);
        Color grass = cold ? new("#e5e7de") : dry ? new("#da9c53") : new("#92ab57");
        Color grain = cold ? new("#fff0d6") : dry ? new("#efb965") : new("#d9bc59");
        Color earth = cold ? new("#8b8291") : dry ? new("#a55d41") : new("#756142");
        Color soil = new("#dfad74"), sun = new("#ffda88"), straw = new("#e5a34e");
        Color ink = new("#302437"), wood = new("#753e35");
        float phase = (seed % 131) * .047f;

        // 마차의 뒷바퀴까지 다리와 같은 높이와 방향을 유지한다.
        // 둑 너머로 지면 자체가 낮아져 좁은 출신지 창에서도 길 끝이 보이지 않는다.
        (float X, float Z)[] path =
        [
            (0, 90), (0, 106), (1, 123), (3, 140), (5, 159), (5, 178), (2, 199),
            (-2, 222), (-5, 245), (-6, 262), (-5, 279), (-2, 297), (3, 316),
            (7, 334), (10, 355), (11, 376), (9, 398), (4, 420), (-2, 444),
            (-7, 469), (-9, 495), (-8, 518), (-5, 540),
        ];
        Vector3 Centre(int i)
        {
            var (x, z) = path[i];
            return new(x, -.065f * Mathf.Max(0f, z - 245), z);
        }

        for (int i = 1; i < path.Length; i++)
        {
            Vector3 a = Centre(i - 1), b = Centre(i);
            float dusk = Mathf.SmoothStep(223, 510, b.Z);
            Color clay = soil.Lerp(new("#765052"), dusk * .79f);
            Color rut = clay.Lerp(earth, .35f);
            Color rim = clay.Lerp(sun, .34f * (1f - dusk));
            // 바퀴가 눌러 다진 두 줄과 양쪽 길섶. 길섶 끝은 비탈의 첫 꼭짓점이다.
            Strip(-3, 3, .15f, .15f, clay);
            for (int s = -1; s <= 1; s += 2)
            {
                Strip(s * 3, s * 4.8f, .15f, .15f, i == 1 ? clay : rut);
                Strip(s * 4.8f, s * 7, .15f, .15f, s < 0 ? rim : clay);
                Strip(s * 7, s * 9, .15f, 0, earth.Lerp(shade, s < 0 ? .16f : .48f));
                if ((i + s) % 3 != 0)
                {
                    Vector3 start = a.Lerp(b, s < 0 ? .2f : .55f) + new Vector3(s * 4.8f, .18f, 0);
                    Vector3 end = start + (b - a) * .18f;
                    land.Face(start, end, end + Vector3.Right * 1.2f, start + Vector3.Right * 1.8f, rim);
                }
            }

            void Strip(float left, float right, float h, float k, Color paint)
            {
                Vector3 l = new(left, h, 0), r = new(right, k, 0);
                land.Face(a + l, a + r, b + r, b + l, paint);
            }
        }

        float[] slope = [9, 17, 32, 51, 76, 106, 145, 194, 260, 340, 430];
        for (int side = -1; side <= 1; side += 2)
        {
            Furrows(side);
            // 245선의 높이는 기존 초지와 같다. 능선은 길에서 멀어질수록 높아진다.
            Vector3 Hill(int row, int column)
            {
                Vector3 c = Centre(row);
                float x = side > 0 && column == slope.Length - 1 ? 612 : slope[column];
                if (column == 0 || c.Z == 245) return c + Vector3.Right * (x * side);
                float wave = Mathf.Sin(x * .067f + phase + side * c.Z * .027f);
                float crest = Mathf.SmoothStep(245, 348, c.Z) * (1 - Mathf.SmoothStep(415, 540, c.Z));
                float rise = crest * Mathf.SmoothStep(12, 127, x) * (20 + 7 * wave);
                float bend = c.Z < 540 ? 6 * Mathf.Sin(x * .052f + phase * side + row * .48f) : 0;
                return c + new Vector3(side * (x + wave * 3), rise, bend);
            }
            for (int i = 9; i < path.Length; i++)
            {
                for (int j = 1; j < slope.Length; j++)
                {
                    Vector3 a = Hill(i - 1, j - 1), b = Hill(i - 1, j);
                    Vector3 c = Hill(i, j), d = Hill(i, j - 1);
                    float depth = Mathf.SmoothStep(241, 403, c.Z);
                    float slopeLight = Mathf.Clamp(side * (d.Y - c.Y) * .032f, -.16f, .16f);
                    Color bank = turf.Lerp(dark, Mathf.Clamp(.08f + depth * .78f - slopeLight, 0, .94f));
                    if (j == 1)
                    {
                        // 풀둑과 마른 도랑이 길 가장자리의 굴곡을 따른다.
                        Vector3 edge = a.Lerp(b, .48f) + Vector3.Up * 1.05f;
                        Vector3 next = d.Lerp(c, .48f) + Vector3.Up * 1.05f;
                        land.Face(a, edge, next, d, bank.Lerp(dark, .46f));
                        land.Face(edge, b, c, next, bank.Lerp(grass, (1 - depth) * .45f));
                    }
                    else if ((i == (side < 0 ? 12 : 13) && j is 4 or 6) || (i == 17 && j == 3))
                    {
                        // 줄기의 뿌리와 그늘을 같은 빗면에 놓는다.
                        Vector3 corner = a.Lerp(b, .65f);
                        land.Face(a, corner, c, d, bank.Lerp(dark, .66f));
                        land.Face(corner, b, c, c, bank);
                        Pine(a.Lerp(c, .42f), side, j == 6 ? 34 : 23);
                    }
                    else land.Face(a, b, c, d, bank);
                }
            }
        }

        // 큰 논 두 귀퉁이를 비워 원두막과 볏단을 놓는다.
        Shelter(-31, 170);
        Sheaf(24, 180, 8);
        Sheaf(31, 185, 10);
        Sheaf(25, 192, 7);

        void Furrows(int s)
        {
            float[] rows = s < 0 ? [115, 149, 193, 230] : [116, 145, 171, 204, 230];
            float previous = 102;
            for (int row = 0; row < rows.Length - 1; row++)
            {
                float z = rows[row], far = rows[row + 1];
                float inner = s < 0 && row == 1 ? 47 : s > 0 && row == 2 ? 38 : 21;
                float shift = 7 * Mathf.Sin(phase + s * row * 1.8f);
                float middle = 58 + shift + (inner - 21) * .5f;
                float height = .23f + row * .19f;
                Vector3 At(float x, float v, float lift = 0)
                {
                    float skew = Mathf.Lerp(Mathf.Sin(row * 1.68f + s), Mathf.Sin((row + 1) * 1.68f + s), v) * 2.6f;
                    return new(s * (x + skew), height + lift, Mathf.Lerp(z, far, v));
                }
                // 땅을 한 단씩 쌓고, 논두렁 햇빛과 그 아래 그늘을 분리한다.
                void Levee(Vector3 a, Vector3 b) =>
                    land.Beam(a, b, 2.3f, height + 1.1f, grass.Lerp(grain, .26f), shade, earth);
                Levee(At(inner, 0, 1), At(inner, 1, 1));
                Levee(At(middle, 0, 1), At(middle, 1, 1));
                Levee(At(102, 0, 1), At(102, 1, 1));
                Levee(At(inner, 1, 1), At(102, 1, 1));
                if (inner < previous) Levee(At(inner, 0, 1), At(previous, 0, 1));
                previous = inner;
                Plot(inner, middle, true);
                Plot(middle, 102, false);

                void Plot(float left, float right, bool first)
                {
                    bool wet = !dry && (first ? row % 2 == 0 : row % 2 == 1);
                    Color pond = cold ? new("#9dbbc9") : port ? new("#499394") : new("#619a85");
                    Color bed = wet ? pond : grass.Lerp(earth, .29f);
                    Color crop = wet ? turf.Lerp(grass, .53f) : grass.Lerp(grain, first ? .68f : .37f);
                    land.Face(At(left, 0), At(right, 0), At(right, 1), At(left, 1), bed);
                    int count = wet ? 3 : 5;
                    for (int k = 1; k <= count; k++)
                    {
                        float v = k / (float)(count + 1);
                        Vector3 a = At(left + 1, v), b = At(right - 1, v);
                        Vector3 top = new(0, wet ? .55f : .94f, -.8f);
                        land.Face(a, b, b + top, a + top, bed.Lerp(shade, .47f));
                        land.Face(a + top, b + top, b + Vector3.Forward * 2.7f, a + Vector3.Forward * 2.7f, crop);
                        // Short clumps leave gaps for the flooded rows to mirror the sky.
                        // The occasional raised ear is lit against the dark side of the levee.
                        uint key = TownGround.Hash(row * 11 + k, s, (ulong)seed + (first ? 1UL : 0UL));
                        int stems = (int)((right - left) / (wet ? 7f : 4.2f));
                        for (int stem = 0; stem < stems; stem++)
                        {
                            uint h = TownGround.Hash(stem, s, key);
                            if (h % 5 == 1) continue;
                            float u = (stem + .21f + (h >> 8) % 7 * .09f) / stems;
                            Vector3 root = a.Lerp(b, u) + top;
                            Vector3 tip = root + new Vector3(.56f, .84f + h % 4 * .38f, -.35f);
                            Vector3 width = Vector3.Right * (wet ? .6f : 1.23f);
                            Color ear = crop.Lerp(sun, .26f + (h >> 4) % 6 * .106f);
                            land.Face(root - width, root + width, tip, tip - width * .62f, ear);
                        }
                        if (wet && s > 0)
                        {
                            Vector3 glint = a.Lerp(b, .3f + .1f * (k % 2)) + new Vector3(0, .07f, 1);
                            Vector3 w = Vector3.Right * (k == 2 ? 12 : 7);
                            land.Face(glint, glint + w, glint + w + Vector3.Back * 1.6f,
                                glint + Vector3.Back * 1.6f, pond.Lerp(sun, .69f));
                        }
                    }
                }
            }
        }

        void Shelter(float x, float z)
        {
            Vector3 At(float dx, float h, float dz) => new(x + dx, h, z + dz);
            land.Face(At(-7, .08f, -3), At(7, .08f, -3), At(2, .08f, 14), At(-13, .08f, 14), shade);
            land.Cap(At(0, 2.5f, 0), 15, 10, 1.3f, straw, wood, ink);
            for (int s = -1; s <= 1; s += 2)
            {
                land.Cap(At(s * 6, 10, -4), 1.3f, 1.3f, 10, sun, ink, ink);
                land.Cap(At(s * 6, 10, 4), 1.5f, 1.5f, 10, sun, wood, ink);
                land.Cap(At(0, 9.5f, s * 4), 16, 1.3f, 1.5f, wood, ink, ink);
                Vector3 l = At(-10, 10, s * 7), r = At(10, 10, s * 7);
                Vector3 a = At(-5, 15, 0), b = At(5, 15, 0);
                land.Face(l, r, b, a, cold ? grass : straw);
                land.Face(At(10 * s, 10, -7), At(10 * s, 10, 7), At(5 * s, 15, 0),
                    At(5 * s, 15, 0), s > 0 ? sun : earth);
                land.Beam(l, r, 1, 1.6f, grain, earth, ink);
            }
            land.Cap(At(0, 15.7f, 0), 12, 2.3f, 1, sun, straw, earth);
            land.Cap(At(-3, 5, 1), 3.5f, 3.5f, 2.5f, straw, earth, wood);
            land.Cap(At(4, 6.8f, 4), 2, 2, 3, ink, new("#d95531"), wood);
            land.Cap(At(4, 8.5f, 4), .8f, .8f, 2, wood, ink, ink);
        }

        void Sheaf(float x, float z, float h)
        {
            Vector3 foot = new(x, 0, z);
            land.Face(foot + new Vector3(-3, .06f, -2), foot + new Vector3(3, .06f, -2),
                foot + new Vector3(-2, .06f, 8), foot + new Vector3(-8, .06f, 8), shade);
            Vector3 cap = foot + Vector3.Up * h;
            for (int j = 0; j < 6; j++)
            {
                Vector3 a = Vector3.Back.Rotated(Vector3.Up, j * Mathf.Pi / 3);
                Vector3 b = Vector3.Back.Rotated(Vector3.Up, (j + 1) * Mathf.Pi / 3);
                Color hue = j < 3 ? straw : earth.Lerp(straw, .36f);
                land.Face(foot + a * 3, foot + b * 3, cap + b * 1.2f, cap + a * 1.2f, hue);
                land.Face(cap + a * 1.6f, cap + b * 1.6f, cap + Vector3.Up * 2, cap + Vector3.Up * 2, sun);
            }
            land.Cap(foot + Vector3.Up * h * .69f, 4, 4, 1, wood, earth, wood);
        }

        void Pine(Vector3 foot, int side, float h)
        {
            Vector3 crown = foot + new Vector3(-side * h * .19f, h, 0);
            for (int j = 0; j < 4; j++)
            {
                Vector3 a = Vector3.Back.Rotated(Vector3.Up, j * Mathf.Pi / 2);
                Vector3 b = Vector3.Back.Rotated(Vector3.Up, (j + 1) * Mathf.Pi / 2);
                land.Face(foot + a * 2 + Vector3.Down, foot + b * 2 + Vector3.Down,
                    crown + b, crown + a, j == 0 ? wood : ink);
            }
            for (int j = 0; j < 3; j++)
            {
                Vector3 branch = foot.Lerp(crown, .42f + j * .19f);
                Vector3 centre = j == 2 ? crown : branch + new Vector3(side * (j == 0 ? 9 : -10), 5, 0);
                if (j < 2) land.Beam(branch, centre, 1.4f, 1.6f, wood, ink, ink);
                Vector3 w = Vector3.Right * (j == 2 ? 13 : 10);
                Vector3 r = centre + w, l = centre - w, top = centre + new Vector3(2, 6, 0);
                Vector3 near = centre + new Vector3(-2, 0, 7), far = centre - Vector3.Back * 7;
                Vector3 low = centre + Vector3.Down * 3;
                Color tips = cold ? turf : dry ? new("#935540") : new("#396754");
                land.Face(l, far, top, top, shade);
                land.Face(far, r, top, top, tips);
                land.Face(r, near, top, top, tips.Lerp(dark, .34f));
                land.Face(near, l, top, top, dark);
                land.Face(l, near, r, low, dark.Lerp(ink, .28f));
            }
        }
    }
}
