using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private ImageTexture? _hearthYard, _hearthDawn;

    // Two small cached paintings. Cross-fade by campaign hour, even when the rider
    // is off screen or the clock has been restored part of the way through a ride.
    private void DrawSideYard()
    {
        float daylight = Mathf.Clamp(Mathf.Min(FieldHour - 4.4f, 20 - FieldHour) / 2.9f, 0, 1);
        if (daylight < 1) DrawTexture(_hearthYard ??= PaintSideYard(false), Vector2.Zero);
        if (daylight > 0) DrawTexture(_hearthDawn ??= PaintSideYard(true), Vector2.Zero, new Color(1, 1, 1, daylight));
    }

    private static ImageTexture PaintSideYard(bool morning)
    {
        using var canvas = Image.CreateEmpty(Width, Height, false, Image.Format.Rgba8);
        Color Tone(string dark, string gold) => new(morning ? gold : dark);
        void Box(int x, int y, int w, int h, Color colour)
        {
            int l = Math.Max(x, 0), r = Math.Min(Width, x + w);
            int t = Math.Max(y, (int)FieldHeaderHeight), b = Math.Min(Height, y + h);
            if (r > l && b > t) canvas.FillRect(new Rect2I(l, t, r - l, b - t), colour);
        }
        void Oval(int x, int y, int a, int b, Color colour)
        {
            for (int i = -b; i <= b; ++i)
            {
                int w = (int)MathF.Round(a * MathF.Sqrt(1 - i * i / (float)(b * b)));
                Box(x - w, y + i, 2 * w + 1, 1, colour);
            }
        }
        uint seed = 1908;
        int Jitter(int range)
        {
            seed = unchecked(1664525u * seed + 1013904223u);
            return (int)((seed >> 8) % range);
        }

        Color sky = Tone("#111832", "#695777"), haze = Tone("#485881", "#ffc38d");
        for (int y = 20; y < 134; y += 3)
            Box(0, y, Width, 3, sky.Lerp(haze, (y - 20) / 114f));
        for (int i = 0; i < 86; i++)
        {
            int x = Jitter(Width), y = 22 + Jitter(81);
            if (!morning) Box(x, y, 1 + i % 2, 1, i % 3 == 0 ? new("#d0dbda") : new Color("#858ba7"));
        }
        for (int i = 26; i >= 10; i -= 2)
            Oval(46, 63, i, i, sky.Lerp(Tone("#6577a0", "#ffb878"), 1 - (i - 10) / 22f));
        Oval(46, 63, 10, 10, Tone("#fff3c7", "#fff2b8"));
        if (!morning) Oval(50, 60, 9, 9, new Color("#394671"));
        for (int i = 0; i < 34; ++i)
            Box(Jitter(Width), 71 + Jitter(40), 15 + Jitter(43), 1 + Jitter(2), Tone("#4b5981", "#ebac8b"));
        for (int i = 0; i < Width; i += 2)
        {
            int y = (int)(95 + 8 * MathF.Sin(i * 0.065f) + 4 * MathF.Sin(i * 0.15f)) + Jitter(3);
            Box(i, y, 2, 50, Tone("#2f3859", "#a76a73"));
            int ridge = (int)(115 + 8 * MathF.Sin(i * 0.048f)) - Jitter(5);
            Box(i, ridge, 2, 36, Tone("#19283d", "#66475c"));
        }

        // Tile caps, low garden wall and warm windows beyond it.
        Color deep = Tone("#101627", "#31293c"), brick = Tone("#292b40", "#714651");
        for (int i = 0; i < 62; i++) Box(Jitter(Width), 116 + Jitter(13), 3, 2, Tone("#f9b457", "#e8a573"));
        Box(0, 128, Width, 30, deep);
        for (int y = 133; y < 154; y += 5)
            for (int x = -(y % 2) * 9; x < Width; x += 19) Box(x, y, 18, 4, brick);
        Box(0, 127, Width, 1, Tone("#648194", "#f8b67a"));
        for (int x = 0; x < Width; x += 6)
            Box(x, 128, 4, 3, Tone("#365166", "#764f58"));
        Color ground = Tone("#373445", "#a3664b"), edge = Tone("#151526", "#392c40");
        for (int y = 151; y < Height; y++)
            Box(0, y, Width, 1, ground.Lerp(edge, Mathf.Clamp(MathF.Abs(y - 169) / 54, 0, 1)));
        for (int i = 0; i < 610; i++)
            Box(Jitter(Width), 152 + Jitter(58), 1 + Jitter(7), 1, i % 4 == 0 ? ground : brick);
        for (int x = 0; x < Width; x += 20)
        {
            int y = 171 + Jitter(5);
            Box(x, y, 18, 4, edge);
            Box(x + 1, y, 16, 2, Tone("#595164", "#c18d61"));
        }

        // Trees at the edge of the yard, clear of the three interactable silhouettes.
        Color green = Tone("#163339", "#454740"), tip = Tone("#32565a", "#8e7142");
        for (int side = 0; side < 2; side++)
        {
            int x = side == 0 ? 12 : Width - 12, sign = side == 0 ? 1 : -1;
            for (int y = 0; y < 90; y++)
            {
                int lean = (int)(8 * MathF.Sin(y / 19f));
                Box(x + lean - 4, 77 + y, 10, 1, deep);
                if (y < 37) Box(x + sign * (43 - y), 79 + y, 6, 3, deep);
            }
            for (int i = 0; i < 53; i++)
            {
                int u = x + sign * Jitter(47), v = 85 + Jitter(36) - Math.Abs(u - x) / 3;
                Oval(u, v, 8 + Jitter(8), 4 + Jitter(5), i % 3 == 1 ? deep : green);
                Box(u, v - 6, 5, 1, tip);
            }
            for (int i = 0; i < 140; ++i)
            {
                int u = Jitter(125), v = 165 + u / 3 + Jitter(39);
                Oval(x + sign * u, v, 6 + Jitter(8), 6, i % 3 == 1 ? green : deep);
                Box(x + sign * u, v - 5, 4, 2, i % 9 == 0 ? new Color("#d78071") : tip);
            }
        }
        return ImageTexture.CreateFromImage(canvas);
    }

    private void DrawReturningParent(CampaignRun run, int parent, float walk)
    {
        var p = run.World.CharacterById(parent)!;
        var (sheet, src) = FieldPersonArt(run.World, p.Culture, p, walk * 90, walk < 1, false);
        if (sheet == null) return;
        Vector2 feet = _storyStage is { } stage
            ? stage.At(YardPath(1, .1f + .59f * walk))
            : new Vector2(CotFoot.X - 49 - (1 - walk) * 90, CotFoot.Y + 6);
        WorldContactShadow.Draw(this, feet, 1.6f);
        DrawTextureRectRegion(sheet, new Rect2((feet - new Vector2(32, 59)).Round(), Vector2.One * 64),
            src, new Color("#ffe4cf"));
        if (run.World.SwallowSentBy(run.HeroId) is { Tower: true } s && s.AtCot == parent)
            DrawJadeSash(feet, 1.6f);
    }
}
