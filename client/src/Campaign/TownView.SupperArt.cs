using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private static ImageTexture? _supperTray;

    // Rice in celadon, pickles and a lacquered tray. Light falls from the lantern side.
    private static ImageTexture MakeSupperTray()
    {
        string[] rows =
        [
            "...www.......",
            "..wwwws......",
            ".hwwwwss.rrg.",
            "#httccca#htc#",
            "b#tccca#b#a#b",
            "lb#aaa#bbbbbb",
            "#lllllllllld#",
            ".###########.",
        ];
        const string inks = ".#wshtcargbld";
        Color[] palette =
        [
            Colors.Transparent, new("#231e2c"), new("#fff6d4"), new("#d5c8af"),
            new("#ffdd9c"), new("#a1e4cf"), new("#4a968d"), new("#285562"),
            new("#ea6740"), new("#98b958"), new("#975134"), new("#dc914b"), new("#613235"),
        ];
        using var image = Image.CreateEmpty(rows[0].Length, rows.Length, false, Image.Format.Rgba8);
        for (int y = 0; y < rows.Length; y++)
            for (int x = 0; x < rows[y].Length; x++)
                image.SetPixel(x, y, palette[inks.IndexOf(rows[y][x])]);
        return ImageTexture.CreateFromImage(image);
    }

    // The carrier's feet while moving, or the centre of the little table once set down.
    private void PaintSupperBowl(Node2D canvas, Vector2 feet, bool left, float warmth, bool settled)
    {
        Vector2 foot = ToView(feet);
        if (!new Rect2(0, 0, Width, Height).Grow(24 * _zoom).HasPoint(foot)) return;
        warmth = Mathf.Clamp(warmth, 0f, 1f);
        if (settled)
        {
            WorldContactShadow.Draw(canvas, foot, _zoom);
            for (int leg = -4; leg <= 4; leg += 8)
            {
                Vector2 corner = (foot + new Vector2(leg - 1, -4) * _zoom).Round();
                canvas.DrawRect(new Rect2(corner, new Vector2(2, 4) * _zoom), new Color("#48252b"));
                canvas.DrawRect(new Rect2(corner, new Vector2(1, 3) * _zoom), new Color("#aa6037"));
            }
        }

        // Leave the pole hand free. The bowl stays inboard when the sprite turns.
        float side = left ? 1f : -1f;
        Vector2 basePoint = foot + (settled ? new Vector2(0, -3) : new Vector2(side * 8, -6)) * _zoom;
        ImageTexture tray = _supperTray ??= MakeSupperTray();
        Vector2 size = tray.GetSize();
        Vector2 origin = (basePoint - new Vector2(size.X / 2, size.Y) * _zoom).Round();
        Rect2 source = new(Vector2.Zero, size);
        Color tint = new Color(0.71f, 0.78f, 0.89f).Lerp(Colors.White, warmth);
        canvas.DrawTextureRectRegion(tray, new Rect2(origin, size * _zoom), source, tint);
        if (warmth <= 0) return;

        Vector2 rice = origin + Vector2.Right * (size.X / 2 - side * 2) * _zoom;
        bool still = UiFx.Still || GameOptions.LowGraphics;
        float phase = still ? 0f : _time * 3f;
        int height = Mathf.CeilToInt(warmth * (still ? 5 : 8));
        for (int i = 1; i <= height; i++)
        {
            float curl = Mathf.Round(Mathf.Sin(i * 0.95f - phase));
            Vector2 p = (rice + new Vector2(curl, -i) * _zoom).Round();
            float alpha = 0.72f * warmth * (1 - i / (height + 1f));
            canvas.DrawRect(new Rect2(p, Vector2.One * _zoom), new Color(1f, 0.93f, 0.83f, alpha));
        }
    }

    // The last ten rows of each tiny landscape sheet hold the travelling general.
    // The mist, birds and footfalls all use the local telling clock, never the town's RNG.
    private static readonly ImageTexture?[] TaleLandscapes = new ImageTexture?[3];

    private static ImageTexture MakeTaleLandscape(bool tell, bool water)
    {
        const int width = 96, height = 40;
        var pixels = new Color[width * (height + 10)];
        Color ink = new("#0c172f"), night = new("#122646"), blue = new("#23516a"),
            jade = new("#3e8b90"), mist = new("#8fdace"), snow = new("#def3df"),
            gold = new("#ffbe54"), light = new("#fff2aa"), ember = new("#d95926");
        void Bar(int x, int y, int length, Color c) =>
            Array.Fill(pixels, c, y * width + x, length);

        // Three overlapping folds of rock. The illuminated face always points towards the moon.
        int[] far = [20, 18, 10, 16, 9, 14, 7, 15, 12, 17, 8, 12, 5, 13, 11, 17, 19];
        int[] near = tell
            ? [25, 21, 16, 9, 18, 16, 19, 22, 19, 18, 14, 16, 11, 17, 19, 21, 23]
            : [23, 17, 13, 6, 15, 11, 19, 22, 21, 22, 19, 16, 8, 15, 12, 19, 22];
        for (int x = 0; x < width; x++)
        {
            int Ridge(int[] peaks) => Mathf.RoundToInt(Mathf.Lerp(peaks[x / 6], peaks[x / 6 + 1], x % 6 / 6f));
            int back = Ridge(far) + (x * 17 % 7 == 2 ? 1 : 0);
            int front = Ridge(near) + (x * 13 % 9 == 1 ? 1 : 0);
            int bank = 22 + Mathf.RoundToInt(2 * Mathf.Sin(x * 0.14f) - Mathf.Abs(x - 48) * 0.07f);
            for (int y = 0; y < height; y++)
            {
                int fleck = (x * 59 + y * 31 + x * y * 7) % 101;
                float moon = new Vector2(x - 42, y - 8).Length();
                Color c = night.Lerp(blue, Mathf.Clamp(y / 17f, 0f, 1f));
                c = c.Lerp(gold, 0.58f * (1 - Mathf.SmoothStep(3, 13, moon)));
                if (fleck == 3 || fleck == 61) c = mist;
                if (moon < 4.4f) c = moon < 3.7f ? light : gold;
                if (y >= back)
                {
                    bool lit = (x < 42) == (far[x / 6] < far[x / 6 + 1]);
                    c = lit ? jade : blue;
                    if (y == back || y < back + 3 && fleck < 25) c = lit ? snow : mist;
                    c = c.Lerp(mist, 0.67f * Mathf.SmoothStep(13, 22, y));
                }
                if (y >= front)
                {
                    bool lit = (x < 42) == (near[x / 6] < near[x / 6 + 1]);
                    c = lit ? blue : night;
                    if (lit && (y == front || y < front + 4 && fleck < 21)) c = jade;
                    c = c.Lerp(jade, 0.63f * Mathf.SmoothStep(17, 24, y));
                }
                if (y >= bank)
                {
                    c = y == bank ? jade : y < 30 && fleck < 18 ? blue : night;
                    if (y >= 30) c = fleck < 9 ? night : ink;
                    if (tell && y >= 21)
                    {
                        float ford = 49 - (y - 21) * 0.78f + Mathf.Sin(y * 0.73f) * 3;
                        float edge = Mathf.Abs(x - ford) - (y - 19) * 0.52f;
                        if (edge < 1.1f)
                            c = edge > 0 ? mist : water ? (fleck < 25 ? jade : blue) : (fleck < 25 ? gold : ember);
                    }
                }
                pixels[y * width + x] = c;
            }
        }
        void Pine(int x, int y, int size)
        {
            for (int i = 0; i < size; i++)
            {
                int half = i >= size - 2 ? 0 : (i + 1) / 3 - (i % 3 == 0 && i > 0 ? 1 : 0);
                Bar(x - half, y - size + i, 2 * half + 1, ink);
                if (half > 0) Bar(x + (x < 42 ? half : -half), y - size + i, 1, jade);
            }
        }
        Pine(13, 28, 11);
        Pine(20, 31, 16);
        Pine(25, 28, 8);
        Pine(80, 29, 13);
        Pine(85, 31, 9);

        if (tell)
        {
            // A causeway followed by two standards and a line of waiting guards.
            for (int x = 20; x <= 72; x++)
            {
                int y = 30 - (x - 20) / 7;
                if (x > 55) y = 25;
                Bar(x, y, 1, x % 4 == 0 && water ? blue : mist);
                Bar(x, y + 1, 1, blue);
            }
            foreach (int x in new[] { 63, 73 })
            {
                for (int y = 13; y < 26; y++) Bar(x, y, 1, gold);
                Bar(x, 12, 1, light);
                Bar(x + 1, 14, 6, new Color("#ff7653"));
                Bar(x + 1, 15, 5, new Color("#db2840"));
                Bar(x + 1, 16, 5, new Color("#b71f44"));
                Bar(x + 1, 17, 6, new Color("#811838"));
                Bar(x + 2, 15, 1, gold);
            }
            for (int x = 60; x <= 72; x += 6)
            {
                int y = x == 66 ? 28 : 26;
                Bar(x - 1, y - 6, 3, mist);
                Bar(x - 2, y - 5, 5, ink);
                Bar(x - 1, y - 4, 2, gold);
                Bar(x - 2, y - 3, 5, jade);
                Bar(x - 1, y - 2, 3, ink);
                Bar(x - 2, y - 1, 5, ember);
                Bar(x - 2, y, 5, ink);
            }
        }
        else
        {
            // Stone steps wind up to a warm timber hall beneath a double sweep of tiled eaves.
            int[] stairs = [55, 54, 50, 46, 45, 49, 55, 58, 56, 49, 41, 36, 34, 38, 44, 46, 45];
            for (int i = 1; i < stairs.Length; i++)
            {
                int start = Math.Min(stairs[i], stairs[i - 1]) - 1;
                int length = Math.Abs(stairs[i] - stairs[i - 1]) + 3;
                Bar(start, 21 + i, length, ember);
                Bar(start, 21 + i, length - 1, gold);
            }
            Pine(34, 27, 10);
            Pine(70, 28, 15);
            for (int x = -11; x <= 11; x++)
            {
                int d = Math.Abs(x);
                int lift = Math.Max(0, d - 8);
                int crest = 11 + d / 2 - lift;
                for (int y = crest; y <= 17 - lift; y++)
                    Bar(55 + x, y, 1, y == crest ? mist : y == 17 - lift ? gold : d % 3 == 1 ? blue : ink);
                if (d > 7) continue;
                for (int y = 18; y <= 21; y++)
                    Bar(55 + x, y, 1, d % 4 == 3 ? ink : y == 18 || y == 21 ? ember : light);
            }
            Bar(54, 10, 3, gold);
            Bar(55, 9, 1, light);
            Bar(45, 22, 21, jade);
        }

        using var image = Image.CreateEmpty(width, height + 10, false, Image.Format.Rgba8);
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                float u = (x - 47.5f) / 47f, v = (y - 20) / 19f;
                float veil = u * u * u * u + v * v + 0.08f * Mathf.Sin(x * 0.43f + y * 0.91f);
                float alpha = 1 - Mathf.SmoothStep(0.69f, 1.04f, veil);
                image.SetPixel(x, y, new Color(pixels[y * width + x], alpha));
            }
        string[] general = ["....g...", "...lll..", "..#####.", "...#lg..", "..ggggg.", ".ccg#g..", "cccg#g..", "cgggggg.", "..##.#..", ".###.##."];
        for (int y = 0; y < general.Length; y++)
            for (int x = 0; x < general[y].Length; x++)
                image.SetPixel(x, height + y, general[y][x] switch
                {
                    'g' => gold, 'l' => light, 'c' => mist, '#' => ink, _ => Colors.Transparent,
                });
        return ImageTexture.CreateFromImage(image);
    }

    private void PaintTaleMirage(Node2D canvas, Vector2 foot, bool tell, bool water, float age)
    {
        if (age < 0 || age >= 6 || !new Rect2(0, 0, Width, Height).Grow(58 * _zoom).HasPoint(foot)) return;
        int variant = tell ? water ? 2 : 1 : 0;
        ImageTexture scene = TaleLandscapes[variant] ??= MakeTaleLandscape(tell, water);
        bool still = UiFx.Still || GameOptions.LowGraphics;
        float t = still ? 4.5f : age;
        float fade = Mathf.SmoothStep(0, 0.42f, t) * (1 - Mathf.SmoothStep(5.5f, 6, t));
        Vector2 origin = (foot - new Vector2(48, 56 + (still ? 0 : 0.5f + 0.5f * Mathf.Sin(t * 2))) * _zoom).Round();
        Vector2 At(float x, float y) => (origin + new Vector2(x, y) * _zoom).Round();
        Color tint = new(Colors.White, fade);
        Color light = new(1f, 0.86f, 0.45f, fade);
        canvas.DrawTextureRectRegion(scene, new Rect2(origin, new Vector2(96, 40) * _zoom), new Rect2(0, 0, 96, 40), tint);

        // Bright flecks in the vapour draw the eye from the rice up to the ford or the steps.
        for (int i = 0; i < (still ? 3 : 9); i++)
        {
            float rise = (t * 0.54f + i * 0.37f) % 1f;
            Vector2 p = At(47 + Mathf.Sin(i * 3 + t * 2) * rise * 16, 39 - rise * 12);
            canvas.DrawRect(new Rect2(p, new Vector2(i % 3 + 1, 1) * _zoom),
                new Color(light, fade * Mathf.Sin(rise * Mathf.Pi)));
        }
        if (!tell) return;
        float crossing = Mathf.SmoothStep(0.45f, 4.1f, t);
        int x = 26 + Mathf.RoundToInt(28 * crossing);
        int y = 30 - (x - 20) / 7;
        int stride = crossing > 0 && crossing < 1 ? x % 2 : 0;
        canvas.DrawTextureRectRegion(scene, new Rect2(At(x - 4, y - 9 - stride), new Vector2(8, 10) * _zoom),
            new Rect2(0, 40, 8, 10), tint);
        for (int i = 0; i < 3; i++)
        {
            float phase = t * 4 + i * 1.9f;
            float bx = x - 3 + i * 6, by = y - 14 - (i == 1 ? 3 : 0) + Mathf.Sin(phase);
            float lift = Mathf.Sin(phase * 2) > 0 ? -2 : 1;
            for (int wing = -1; wing <= 1; wing += 2)
                canvas.DrawLine(At(bx, by), At(bx + wing * 2, by + lift), light, _zoom);
        }
    }
}
