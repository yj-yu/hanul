using Godot;

namespace Hanul.Client.Campaign;

/// <summary>성 뒤의 산맥. 골짜기마다 바위의 턱과 구름이 서로 다른 깊이에서 겹친다.</summary>
internal static class JourneyValley
{
    private readonly record struct Spur(Vector3 Back, Vector3 Peak, Vector3 Ledge,
        Vector3 Cliff, Vector3 Skirt, Vector3 Foot);

    internal static void Draw(StoryGeometry land, int seed, bool port, bool cold, bool dry)
    {
        var rng = new Random(unchecked(seed * 397 ^ 0x514ca3));
        Color dawn = new("#ffc080"), sun = new("#ffe6a6");
        Color snow = new("#ffe3cf"), ice = new("#b2b9d3");
        Color haze = cold ? new("#ced0dc") : dry ? new("#efa77f") : new("#dea3a3");
        Color shade = cold ? new("#6b81a4") : dry ? new("#815360") : new("#4d527b");
        Color foot = cold ? new("#7e9cb1") : dry ? new("#935e49") : port ? new("#355969") : new("#36565d");

        // Short shelves interrupt the high summits. Keep the saddle open under
        // both sun positions, including the full orbit of the narrower view.
        Range(null, -241, -223, new("#a5728d"), haze, [
            (-336,23), (-264,18), (-234,41), (-228,37), (-222,40), (-204,24), (-192,29),
            (-168,13), (-150,19), (-138,31), (-132,32), (-120,52), (-114,55), (-108,54),
            (-102,40), (-96,42), (-84,26), (-66,34), (-60,32), (-48,18), (-36,20),
            (-18,9), (0,5), (18,8), (42,4), (60,7), (78,3), (96,7), (108,6),
            (132,20), (144,34), (156,26), (174,39), (180,32), (192,51), (198,49),
            (204,35), (222,26), (234,36), (252,25), (270,31), (336,20)]);
        Range(-223, -211, -194, new("#7e5d83"), haze.Lerp(shade, .19f), [
            (-336,16), (-252,25), (-222,14), (-204,29), (-192,26), (-174,46), (-168,45),
            (-162,29), (-156,36), (-144,23), (-138,24), (-126,11), (-108,21), (-96,16),
            (-84,19), (-72,35), (-66,36), (-60,25), (-54,27), (-48,16), (-30,12),
            (-12,4), (12,7), (24,4), (54,10), (78,6), (96,13), (108,11), (120,25),
            (126,20), (138,39), (144,38), (150,25), (162,29), (180,14), (204,22),
            (216,16), (228,29), (234,39), (246,33), (264,13), (336,18)]);
        Range(-194, -181, -163, shade, haze.Lerp(shade, .44f), [
            (-336,14), (-258,32), (-240,18), (-222,17), (-210,30), (-204,27), (-180,9),
            (-156,16), (-144,13), (-132,20), (-120,31), (-114,30), (-108,15), (-96,23),
            (-90,19), (-72,12), (-60,15), (-42,7), (-30,10), (-12,6), (6,8), (36,3),
            (60,8), (72,7), (84,19), (96,20), (102,11), (114,16), (132,8), (156,19),
            (168,32), (180,34), (192,19), (204,23), (216,14), (234,24), (264,11), (336,20)]);
        Range(-163, -151, -130, foot.Darkened(.22f), foot, [
            (-336,17), (-252,13), (-222,28), (-210,30), (-192,17), (-186,22), (-174,20),
            (-150,9), (-132,14), (-108,5), (-84,8), (-78,12), (-66,10), (-48,13),
            (-30,7), (12,3), (42,8), (66,5), (90,10), (102,8), (120,14), (138,25),
            (150,23), (156,17), (162,22), (186,12), (210,7), (240,22), (264,14), (336,19)]);

        // Low banks lie in the passes. A nearer spur naturally cuts through
        // a bank as the eye turns, leaving a little light around its shoulder.
        Color veil = haze.Lerp(dawn, .36f);
        Mist(-140, 26, -224, 89, 4.8f, haze);
        Mist(-78, 15, -222, 96, 3.4f, veil);
        Mist(67, 6, -222, 89, 2.8f, veil.Lerp(dawn, .42f));
        Mist(163, 24, -224, 116, 4.1f, veil);
        Mist(222, 16, -221, 61, 3.3f, haze);
        Color dusk = haze.Lerp(shade, .32f);
        Mist(-205, 17, -195, 96, 5.4f, dusk);
        Mist(-117, 9, -194, 101, 3.8f, dusk);
        Mist(109, 12, -195, 92, 5.3f, dusk.Lerp(veil, .23f));
        Mist(174, 10, -192, 69, 3.5f, dusk);

        static Vector3 ValleyFloor(float x, int z) =>
            new(x, 0, z == -130 ? z : z + 2.7f * Mathf.Sin(x * .066f + z * .037f));

        void Range(int? back, int ridge, int front, Color stone, Color fog, ReadOnlySpan<(int X, int Y)> profile)
        {
            float phase = rng.NextSingle() * Mathf.Tau;
            float height = (cold ? 1.06f : dry ? .9f : 1f) * (.92f + .13f * rng.NextSingle());
            float near = (ridge + 241) / 90f;
            float ledge = dry ? .78f : .9f;
            int segment = 1;
            Spur a = default;
            // The old editor panel can reveal the east shoulder before the
            // eye centres. Space the last eleven folds farther apart without
            // consuming another random number from any valley or cloud.
            for (int sample = -336; sample <= 336; sample += 6)
            {
                while (profile[segment].X < sample) segment++;
                var (left, lo) = profile[segment - 1];
                var (right, hi) = profile[segment];
                int x = sample + 4 * Math.Max(0, sample - 270);
                float fold = Mathf.Sin(phase + x * .094f);
                float spine = Mathf.Sin(phase + x * .038f);
                float px = x + 4.2f * spine + fold * 1.4f;
                float z = ridge + 2.8f * fold + 2.1f * Mathf.Sin(x * .17f - phase);
                float y = Mathf.Lerp(lo, hi, (sample - left) / (float)(right - left))
                    * height * (1f + .071f * fold) + rng.NextSingle() * 1.2f;
                if (x > 270) y += 8f * spine + 4f * fold;
                float gap = Mathf.SmoothStep(54f, 87f, Mathf.Abs(px - 49f));
                y = Mathf.Min(y, 8f + .36f * (z + 242f) + gap * 60f);
                // Each fold has a narrow lit lip and a longer, slanting
                // buttress. The foot meets the next range at exactly y = 0.
                float lean = 4.1f * Mathf.Sin(x * .051f + phase);
                Vector3 footPoint = ValleyFloor(x, front);
                var b = new Spur(back.HasValue ? ValleyFloor(x, back.Value) : default, new(px, y, z),
                    new(px + .35f * lean, y * (ledge + .04f * spine), z + 1.5f),
                    new(px + lean, y * (.58f + .09f * fold), Mathf.Lerp(z, footPoint.Z, .39f)),
                    new(x + lean, y * (.22f + .08f * spine), Mathf.Lerp(z, footPoint.Z, .74f)),
                    footPoint);
                if (x > -336)
                {
                    float glow = 1f - Mathf.SmoothStep(17f, 172f, Mathf.Abs(px - 52f));
                    float light = Mathf.SmoothStep(-2f, 6f,
                        (px < 52 ? 1 : -1) * (a.Peak.Y - y + (a.Peak.Z - z) * .48f));
                    Color air = fog.Lerp(dawn, .47f * glow * (1f - near));
                    Color ink = stone.Lerp(air, .36f * glow + .09f * (1f + fold));
                    Color face = ink.Lerp(air, .08f + .43f * light);
                    Color rim = face.Lerp(dawn, (.12f + .59f * light) * (1f - .85f * near));
                    if (cold && y > 22f) rim = ice.Lerp(snow, .15f + .8f * light);
                    // A back plane behind the last crest would show a straight
                    // edge across the low pass in the downward-looking camera.
                    if (back.HasValue) land.Face(a.Back, b.Back, b.Peak, a.Peak, air);
                    land.Face(a.Peak, b.Peak, b.Ledge, a.Ledge, rim);
                    land.Face(a.Ledge, b.Ledge, b.Cliff, a.Cliff, face);
                    land.Face(a.Cliff, b.Cliff, b.Skirt, a.Skirt, ink.Lerp(air, .23f + .36f * light));
                    land.Face(a.Skirt, b.Skirt, b.Foot, a.Foot, air.Lerp(ink, .16f));
                }
                a = b;
            }
        }

        void Mist(float x, float y, float z, float span, float depth, Color fog)
        {
            float drift = (rng.NextSingle() - .5f) * 10f;
            float crest = .31f + .4f * rng.NextSingle();
            Color lit = fog.Lerp(sun, z < -210 ? .57f : .28f);
            Vector3 top = default, edge = default, low = default;
            for (int i = 0; i <= 10; i++)
            {
                float t = i * .1f;
                float width = Mathf.Sin(t * Mathf.Pi);
                float billow = width * (.58f + .42f * Mathf.Cos((t - crest) * 12f));
                float u = x + drift + (t - .5f) * span;
                float v = z + width * 2.1f;
                var a = new Vector3(u, y + depth * (.6f * width + .4f * billow), v);
                var b = new Vector3(u, y + depth * .36f * width, v + width * 1.6f);
                var c = new Vector3(u, y, v + width * 2.4f);
                if (i > 0)
                {
                    land.Face(top, a, b, edge, fog.Lerp(lit, .46f + .54f * billow));
                    land.Face(edge, b, c, low, fog);
                }
                top = a;
                edge = b;
                low = c;
            }
        }
    }
}
