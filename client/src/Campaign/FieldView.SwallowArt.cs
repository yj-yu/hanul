using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private ImageTexture? _swallowValley, _swallowDay, _swallowFolds;
    private const int WindowX = 404;

    private void DrawSwallowValley(bool highLit, bool lowLit)
    {
        float day = Mathf.Clamp(Mathf.Min(FieldHour - 6.8f, 18 - FieldHour) / 3.5f, 0, 1);
        if (day < 1) DrawTexture(_swallowValley ??= PaintSwallowValley(false), Vector2.Zero);
        if (day > 0) DrawTexture(_swallowDay ??= PaintSwallowValley(true), Vector2.Zero, new Color(1, 1, 1, day));
        bool still = GameOptions.LowGraphics || UiFx.Still;
        float t = still ? 0 : _time;
        Lantern(85, highLit, new Color("#ff992b"), new Color("#fff6ad"));
        Lantern(156, lowLit, new Color("#34eacc"), new Color("#dafff2"));
        void Lantern(int y, bool lit, Color halo, Color pane)
        {
            Vector2 at = new(WindowX, y);
            if (lit)
            {
                for (int i = -1; i <= 1; i++)
                    DrawRect(new Rect2(WindowX + i * 5 - 1, y - 5, 3, 11), pane);
                DrawFieldLight(at + new Vector2(0, 15), new Vector2(56, 9), new Color(halo, 0.57f));
                DrawFieldGlow(at, 15, new Color("#ffedb990"));
            }
            DrawFieldGlow(at, lit ? 38 : 19, new Color(halo, (lit ? 0.74f : 0.35f) + 0.045f * Mathf.Sin(4 * t)));
            for (int i = 0; i < (lit ? 7 : 3); i++)
            {
                float u = (i * 0.3819f + t * 0.4f) % 1;
                Vector2 p = at + new Vector2(-13 - 15 * u, (i * 13 % 19) - 8 + 2 * Mathf.Sin(t * 3 + i));
                DrawRect(new Rect2(p.Round(), new Vector2(2, 1)), new Color(pane, 1 - u));
            }
        }

        if (still) return;
        for (int i = 0; i < 12; i++)
        {
            float flash = Mathf.Sin(2.3f * t + i * 5.4f);
            if (flash < 0.55f) continue;
            int y = 139 + i * 4;
            int x = ValleyStream(y) + i * 17 % 23 - 11;
            Color glow = new(0.79f, 1f, 0.98f, (flash - 0.55f) * 2);
            DrawRect(new Rect2(x - 2, y, 5, 1), glow);
            DrawRect(new Rect2(x, y - 1, 1, 3), glow);
        }
    }

    private static int ValleyStream(int y) => 209 + (int)MathF.Round(
        39 * MathF.Sin((y - 136) * 0.091f) + 11 * MathF.Sin((y - 127) * 0.153f));

    private static ImageTexture PaintSwallowValley(bool day)
    {
        using var art = Image.CreateEmpty(Width, Height, false, Image.Format.Rgba8);
        // Local noise belongs to the painting, independent of campaign and frame clocks.
        uint seed = 90423;
        int Roll(int n)
        {
            seed = unchecked(1664525u * seed + 1013904223u);
            return (int)((seed >> 8) % n);
        }
        void Box(int x, int y, int w, int h, Color c)
        {
            int l = Math.Max(0, x), r = Math.Min(Width, x + w);
            int a = Math.Max((int)FieldHeaderHeight, y), b = Math.Min(Height, y + h);
            if (r > l && b > a) art.FillRect(new Rect2I(l, a, r - l, b - a), c);
        }
        void Oval(int x, int y, int rx, int ry, Color c)
        {
            for (int i = -ry; i <= ry; ++i)
            {
                int dx = (int)MathF.Round(rx * MathF.Sqrt(1 - i * i / (float)(ry * ry)));
                Box(x - dx, y + i, dx * 2 + 1, 1, c);
            }
        }
        Color ink = new("#16172c"), dark = new("#25223d"), smoke = new("#47405b");
        Color peach = new("#ffbd83"), gold = new("#ffe6a3"), clay = new("#d88554");
        Color plum = new("#662f40"), beam = new("#a54737"), rose = new("#ab5b66");
        Color leaf = new("#143541"), teal = new("#296062"), tip = new("#5c9482");
        Color sky = new("#52527f"), haze = new("#e38d84"), fog = new("#d3918a");
        Color lilac = new("#856482"), violet = new("#565472"), bay = new("#3d5269");

        if (day)
        {
            sky = new("#396891");
            haze = new("#79c3cf");
            fog = new("#93b6bd");
            lilac = new("#728a9b");
            violet = new("#567695");
            peach = new("#ffeebe");
        }
        for (int y = 20; y < 124; y += 3)
            Box(0, y, Width, 3, y <= 50 ? sky.Lerp(haze, (y - 20) / 34f)
                : haze.Lerp(peach, Mathf.Clamp((y - 50) / 34f, 0, 1)));
        for (int r = 38; r > 10; r -= 2)
            Oval(110, day ? 36 : 66, r, r * 3 / 4, haze.Lerp(gold, 1 - (r - 8) / 32f));
        Oval(110, day ? 36 : 66, 11, 11, new Color("#fff4bf"));
        for (int i = 0; i < 50; ++i)
        {
            int x = Roll(Width), y = 32 + Roll(51);
            Box(x, y, 18 + Roll(44), 1, i % 3 == 1 ? haze : peach);
            if (i % 4 == 0) Box(x + 8, y - 2, 21, 1, peach);
        }

        // Distant ridges lose contrast as they descend into the morning mist.
        void Ridge(int baseY, int phase, Color c, Color veil)
        {
            for (int x = 0; x < Width; x += 2)
            {
                float a = x + phase;
                int ridge = baseY + (int)MathF.Round(7 * MathF.Sin(a * 0.044f)
                    + 3 * MathF.Sin(a * 0.093f) + 2 * MathF.Cos(a * 0.17f))
                    - Math.Abs(x - 210) / 17 + Roll(3);
                Box(x, ridge, 2, 137 - ridge, c);
                if (x < 172 || x > 317)
                    Box(x, ridge, 2, 1 + Roll(3), c.Lerp(fog, 0.25f));
                int depth = 4 + Roll(4);
                for (int j = 0; j < 5; j++)
                    Box(x, ridge + depth + 3 * j, 2, 3, c.Lerp(veil, j * 0.095f));
                Box(x, ridge + depth + 15, 2, 137 - ridge - depth - 15, c.Lerp(veil, 0.38f));
            }
            for (int i = 0; i < 28; i++)
                Box(Roll(Width), baseY + 9 + Roll(10), 13 + Roll(54), 1, c.Lerp(veil, 0.49f));
        }
        Ridge(86, 37, day ? new Color("#a2a2a3") : new Color("#c2767b"), peach);
        Ridge(98, 111, lilac, fog);
        Ridge(114, 180, violet, fog);
        Ridge(129, 0, bay, lilac);

        Color water = new("#497a91"), sun = new("#f6ba9a"), gleam = new("#69b8be");
        for (int y = 132; y < Height; y++)
        {
            int d = y - 132;
            int middle = ValleyStream(y);
            int radius = 5 + d * 3 / 4 + Roll(3);
            int left = middle - radius;
            Box(0, y, Width, 1, bay.Lerp(leaf, d / 100f));
            Box(left - 5, y, 2 * radius + 11, 1, leaf);
            Box(left - 1, y, 2 * radius + 2, 1, d < 25 ? sun : gleam);
            Color river = d < 20 ? fog.Lerp(water, d / 20f) : water.Lerp(leaf, (d - 20) / 82f);
            Box(left, y, 2 * radius, 1, river);
            for (int j = 0; j < 4; j++)
            {
                int offset = Roll(2 * radius - 5);
                Box(left + offset, y, 1 + Roll(5), 1, river.Lerp(j == 2 && d < 47 ? peach : gleam, 0.57f));
            }
            if (y % 3 == 1) Box(middle - radius / 2 + Roll(5), y, 5, 1, d < 28 ? gold : gleam);
            for (int j = 0; j < 7; j++)
            {
                int x = Roll(Width);
                if (Math.Abs(x - middle) >= radius + 20)
                    Box(x, y, 3 + Roll(16), 1, d < 37 ? bay : teal);
            }
        }

        // The shadows of pines stretch from the right shore across the water.
        for (int y = 142; y <= 201; y++)
        {
            int bank = ValleyStream(y) + 8 + (y - 132) * 3 / 4;
            if (y % 4 == 0) Box(bank - Roll(9) - 7, y, 7, 1, bay);
            for (int i = 0; i < 3; i++)
            {
                int x = bank + 3 + Roll(18), reed = Roll(2 + (y - 142) / 10);
                Box(x, y - reed, 1, reed + 1, leaf);
                if (i == 1) Box(x, y - reed, 1, 1, tip);
            }
        }
        // Small roofs at the water's edge set the scale of the two nearer houses.
        for (int i = 0; i < 35; i++)
        {
            int x = i % 2 == 0 ? 8 + Roll(118) : 294 + Roll(193);
            int y = 132 + Roll(26);
            Oval(x + 2, y + 4, 10 + Roll(6), 2, leaf);
            Oval(x + 6, y + 1, 4, 3, leaf);
            Box(x - 4, y, 9, 5, smoke);
            Box(x - 6, y - 1, 13, 2, dark);
            Box(x - 4, y - 3, 9, 2, dark);
            Box(x - 3, y - 3, 5, 1, lilac);
            Box(x - 2, y + 1, 2, 2, i % 3 == 0 ? peach : clay);
        }
        void Grove(int x, int y, int spread, Color shade, Color crown, Color light)
        {
            Oval(x, y + 2, spread + 2, spread / 2, shade);
            for (int i = 0; i < 17; i++)
            {
                int u = x + Roll(spread * 2) - spread;
                int v = y + Roll(spread / 2) - (spread - Math.Abs(u - x)) / 2;
                int r = 3 + Roll(6);
                Oval(u, v, r, 2 + r / 3, i % 3 == 1 ? shade : crown);
                Box(u - 3, v - 3, 2 + Roll(5), 1, light);
            }
        }
        for (int i = 0; i < 15; i++)
            Grove(337 + Roll(160), 104 + Roll(23), 14 + Roll(11), dark, leaf, teal);

        // A timber hall rising from a low stone terrace. Tiled eaves turn up at both tips.
        Box(365, 96, 94, 15, ink);
        for (int row = 0; row < 3; row++)
            for (int i = 0; i < 9; i++)
            {
                int x = 365 + i * 10 + row % 2 * 4;
                Box(x, 99 + row * 4, 9, 3, smoke);
                Box(x, 99 + row * 4, 8, 1, i % 4 == 0 ? fog : lilac);
            }
        void Roof(int cx, int y, int r)
        {
            Box(cx - r + 5, y - 1, 2 * r - 9, 6, ink);
            Box(cx - r + 7, y + 2, 2 * r - 13, 1, clay);
            for (int dx = -r; dx <= r; ++dx)
            {
                int x = cx + dx, d = r - Math.Abs(dx);
                int up = d switch { 0 => 8, 1 => 6, < 4 => 4, < 7 => 3, < 12 => 2, < 19 => 1, _ => 0 };
                int lip = y - up, top = y - 10 + Math.Max(0, 7 - d / 2);
                Box(x, Math.Min(lip - 1, top - 1), 1, Math.Max(4, lip - top + 4), ink);
                for (int row = top; row < lip; row++)
                {
                    int stripe = (d + (d < 14 ? (y - row) / 2 : 0)) % 4;
                    Box(x, row, 1, 1, stripe switch { 0 => dark, 1 => teal, 2 => bay, _ => leaf });
                }
                Box(x, lip, 1, 1, d % 4 == 0 ? gold : tip);
                if (d > 2) Box(x, lip + 2, 1, 1, d % 4 < 2 ? beam : clay);
            }
            Box(cx - r + 12, y - 12, 2 * r - 23, 3, ink);
            Box(cx - r + 12, y - 12, 2 * r - 23, 1, peach);
            foreach (int side in new[] { -1, 1 })
                Box(cx + (r - 12) * side - 1, y - 14, 3, 3, gold);
        }
        void Window(int cx, int y, Color tint)
        {
            Box(cx - 10, y - 8, 21, 17, ink);
            Box(cx - 8, y - 7, 17, 15, plum);
            for (int pane = -1; pane <= 1; pane++)
            {
                int x = cx + 5 * pane - 1;
                Box(x, y - 5, 3, 11, tint);
                Box(x, y - 2, 3, 1, dark);
                Box(x, y + 3, 3, 1, dark);
            }
            Box(cx - 11, y + 8, 23, 1, clay);
        }
        const int c = WindowX;
        Box(c - 29, 69, 59, 29, ink);
        Box(c - 26, 74, 53, 22, plum);
        for (int i = -2; i <= 2; i++)
        {
            int post = c + 12 * i;
            Box(post - 2, 75, 4, 22, beam);
            Box(post - 2, 76, 1, 20, clay);
            Box(post - 3, 94, 6, 3, smoke);
        }
        Window(c, 85, new Color("#ffad3d"));
        Roof(c, 72, 40);
        for (int i = -1; i <= 1; i += 2)
        {
            int x = c + i * 31;
            Box(x - 2, 72, 5, 15, ink);
            Box(x - 3, 76, 7, 8, beam);
            Box(x - 2, 76, 5, 7, clay);
            Box(x - 1, 77, 3, 5, gold);
            Box(x, 86, 1, 4, rose);
            Box(c + i * 18 - 3, 80, 7, 10, dark);
            Box(c + i * 18 - 1, 80, 2, 8, rose);
        }
        Box(c - 35, 96, 71, 3, dark);
        Box(c - 34, 96, 69, 1, peach);
        Grove(466, 100, 25, dark, leaf, teal);
        Grove(365, 109, 18, dark, leaf, teal);
        Grove(426, 120, 20, plum, rose, clay);

        // The lower cottage has tied bundles of straw, a blue-green lamp and a plank porch.
        Oval(411, 175, 85, 16, leaf);
        Oval(415, 169, 74, 17, dark);
        Oval(412, 173, 65, 11, smoke);
        for (int i = 0; i < 65; i++)
            Box(361 + Roll(101), 171 + Roll(11), 1 + Roll(6), 1, i % 5 == 0 ? lilac : dark);
        for (int i = 0; i < 4; i++)
        {
            int x = 441 + i * 13, y = 165 + i * 3;
            Box(x, y, 13, 4, ink);
            Box(x, y, 13, 1, clay);
            Box(x, y - 6, 4, 17, plum);
            Box(x, y - 6, 4, 2, peach);
        }
        Grove(449, 148, 20, dark, leaf, tip);
        Box(363, 166, 91, 10, ink);
        Box(366, 167, 87, 3, plum);
        Box(374, 137, 61, 30, ink);
        Box(377, 142, 55, 24, new Color("#9a6047"));
        for (int i = -2; i < 3; i++)
        {
            Box(c + i * 12 - 2, 144, 4, 23, plum);
            Box(c + i * 12 - 2, 145, 1, 21, beam);
        }
        Color jade = new("#5df1cc");
        Window(c, 156, jade);
        for (int dx = -39; dx <= 39; dx++)
        {
            int edge = Math.Abs(dx), x = c + dx;
            int top = 125 + edge * edge / 97 + Math.Max(0, edge - 34);
            int bottom = 144 + Roll(3) - edge / 17;
            Box(x, top - 1, 1, bottom - top + 5, ink);
            Box(x, top, 1, bottom - top + 1, edge > 29 ? plum : beam);
            Box(x, top, 1, bottom - top - 1 - Roll(4), dx % 3 == 0 ? beam : clay);
            Box(x, top, 1, 1 + Roll(3), peach);
            if (edge % 9 == 0) Box(x, top + 1, 1, bottom - top - 2, plum);
        }
        for (int i = 0; i < 4; i++)
        {
            Box(386 - 3 * i, 168 + 3 * i, 36 + 6 * i, 2, smoke);
            Box(386 - 3 * i, 168 + 3 * i, 29 + 6 * i, 1, clay);
        }
        Box(380, 146, 7, 15, ink);
        Box(379, 150, 9, 8, leaf);
        Box(380, 150, 7, 7, teal);
        Box(381, 151, 5, 5, jade);
        Box(383, 160, 1, 4, tip);
        Box(419, 151, 9, 10, plum);
        Box(420, 152, 7, 8, dark);
        Box(423, 152, 1, 8, beam);
        Grove(449, 170, 17, dark, teal, tip);
        Grove(364, 172, 13, dark, teal, tip);

        // Frame the launch with a wind-bent pine and the end of a tiled roof.
        for (int y = 0; y < 138; y++)
        {
            int x = (int)(9 + 5 * MathF.Sin(y * 0.068f));
            Box(x - 8, 44 + y, 14, 1, ink);
            Box(x + 4, 44 + y, 2, 1, smoke);
            if (y < 30) Box(56 - y * 3 / 2, 62 + y, 8, 4, ink);
        }
        Grove(13, 55, 31, ink, leaf, teal);
        Grove(55, 58, 21, dark, leaf, tip);
        Grove(23, 96, 17, ink, leaf, teal);
        Box(0, 148, 57, 37, dark);
        for (int i = 0; i < 5; i++) Box(i * 12, 151, 4, 34, plum);
        Roof(9, 151, 55);
        for (int i = 0; i < 27; i++)
        {
            int x = i * 11;
            int y = 166 + x / 4 + Roll(13);
            Grove(x - 70, y, 19, ink, leaf, teal);
            Grove(Width + 66 - x, y + 8, 19, ink, leaf, teal);
        }
        for (int i = 0; i < 9; i++)
        {
            Grove(i * 22, 206 + i * 4, 28, ink, leaf, teal);
            Grove(Width - i * 21, 201 + i * 4, 28, ink, leaf, teal);
        }
        return ImageTexture.CreateFromImage(art);
    }

    private void DrawPaperSwallow(Vector2 p, float lift, bool still, bool homeward = false)
    {
        int pose = Mathf.RoundToInt(Mathf.Clamp(lift, -1, 1) * 2);
        int wing = still ? 1 : 1 + Mathf.RoundToInt(Mathf.Sin(_time * 11f));
        var area = new Rect2((p - new Vector2(18, 14)).Round(), new Vector2(homeward ? -32 : 32, 28));
        DrawFieldGlow(p, 15, new Color("#ffddb345"));
        DrawTextureRectRegion(_swallowFolds ??= PaintSwallowFolds(), area,
            new Rect2(wing * 32, (pose + 2) * 28, 32, 28));
    }

    // Five pitches, three folded wing positions. Rasterise the silhouette once so
    // the bird stays outlined against the sun, the river and both lit windows.
    private static ImageTexture PaintSwallowFolds()
    {
        using var art = Image.CreateEmpty(96, 140, false, Image.Format.Rgba8);
        const string keys = "xwvbsrtg";
        Color[] dye =
        [
            new("#192038"), new("#fffdef"), new("#ffe3b0"), new("#badfe9"),
            new("#6587aa"), new("#b51f39"), new("#ff5141"), new("#ffac32")
        ];
        for (int pose = -2; pose <= 2; pose++)
        for (int wing = 0; wing < 3; wing++)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                void Mark(int x, int y, char key)
                {
                    int u = 32 * wing + 18 + x;
                    int v = 28 * (pose + 2) + 14 + y - Mathf.RoundToInt(x * pose / 7f);
                    if (pass == 0) art.FillRect(new Rect2I(u - 1, v - 1, 3, 3), dye[0]);
                    else art.SetPixel(u, v, dye[keys.IndexOf(key)]);
                }

                for (int i = 0; i < 15; i++)
                {
                    int y = 1 + i / 5 + Mathf.RoundToInt(Mathf.Sin(i * 0.65f + wing));
                    Mark(-i, y, 't');
                    if (i < 11) Mark(-i, y + 1, 'r');
                }
                // The far wing peeks above the near fold during a downstroke.
                for (int j = 1; j <= 7; j++)
                    for (int x = 0; x <= (7 - j) * 2 / 3; x++)
                        Mark(2 - j / 2 - x, -j, x == 0 ? 'w' : 'b');
                string[] body =
                [
                    "w..............vv...",
                    ".bw...........wwwv..",
                    "..bwwwwwwwwwwwwwxwg.",
                    "....bbwwwwwwwwwwwwgg",
                    "..sbbbbbvvbwwwrtv...",
                    ".bb...ssssbbbbt.....",
                    "w.........sss......."
                ];
                for (int y = 0; y < body.Length; y++)
                    for (int x = 0; x < body[y].Length; x++)
                        if (body[y][x] != '.') Mark(x - 10, y - 3, body[y][x]);

                int span = 4 + 3 * wing;
                for (int j = 0; j <= span; j++)
                {
                    int leading = 3 - j * 8 / span;
                    int chord = 8 - j * 8 / span;
                    for (int i = 0; i <= chord; i++)
                        Mark(leading - i, -j, i == chord ? 'b' : i < 2 ? 'w' : 'v');
                }
                for (int j = 1; j <= 6 - wing; j++)
                    for (int i = 0; i <= 6 - wing - j; i++)
                        Mark(3 - j - i, j, i == 0 ? 'w' : i == 6 - wing - j ? 's' : 'b');
                Mark(4, 1, 't');
                Mark(4, 2, 'r');
            }
        }
        return ImageTexture.CreateFromImage(art);
    }
}
