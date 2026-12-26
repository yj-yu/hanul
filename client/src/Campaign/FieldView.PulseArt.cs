using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private ImageTexture? _pulseJade;
    private static readonly Color PulseJade = new("#76ecbf");
    private static readonly Color PulseGold = new("#ffe393");
    private static readonly Color PulseRoot = new("#67927a");
    private static readonly Color PulseStem = new("#aedb83");
    private static readonly Color PulseLeaf = new("#6bbe8a");

    // Only the inlay lights up. Both facets of the stone stay dark in the evening.
    private static ImageTexture PaintPulseJade()
    {
        string[] rows =
        [
            ".....kkk.....",
            "....ksmmk....",
            "...ksmgddk...",
            "..ksmmmgdk...",
            "..kmmmgddbk..",
            ".kmmddgggbk..",
            ".kmddghdbbgk.",
            ".kddgddgbbbk.",
            "kddgddgbbbbk.",
            "kmdddbggbbbk.",
            "kdddbbbgbbbbk",
            "kbbbbbgbbbbkk",
            ".kkbbgbbkkk..",
            "...kkkkk.....",
        ];
        const string inks = ".kbdmsgh";
        Color[] colors =
        [
            Colors.Transparent, new("#191921"), new("#182c32"), new("#244944"),
            new("#35786a"), new("#8fc1a1"), new("#b78141"), new("#e7c56b")
        ];
        int width = rows[0].Length;
        using Image sheet = Image.CreateEmpty(width * 2, rows.Length, false, Image.Format.Rgba8);
        for (int y = 0; y < rows.Length; ++y)
        for (int x = 0; x < width; ++x)
        {
            char ink = rows[y][x];
            sheet.SetPixel(x, y, colors[inks.IndexOf(ink)]);
            if (ink is 'g' or 'h')
                sheet.SetPixel(x + width, y, ink == 'g' ? new Color("#ffcf65") : new Color("#fffadc"));
        }
        return ImageTexture.CreateFromImage(sheet);
    }

    // The second, warmer beat follows the first down the same root. Delaying the
    // local clock keeps the double beat intact even at the end of each cycle.
    private static float PulseBeat(float seconds, float delay)
    {
        if (seconds < delay) return 0f;
        float t = (seconds - delay) % 2.45f;
        return Mathf.Max(0f, 1f - Mathf.Abs(t - 0.14f) / 0.14f);
    }

    private void DrawPulseStones(Vector2 ground, Vector2 guest, float age, float scale)
    {
        bool still = UiFx.Still || GameOptions.LowGraphics;
        Color jade = PulseJade, honey = PulseGold;
        Vector2 along = ground.DirectionTo(guest);
        Vector2 across = along.Orthogonal();
        Vector2 foot = ground.Round();
        float lift = still ? 1f : Mathf.SmoothStep(0f, 0.33f, age);
        float heat = still ? 0.8f : Mathf.Max(PulseBeat(age, 0.18f), PulseBeat(age, 0.52f));
        DrawFieldLight(foot, new Vector2(29, 13) * scale, new Color(jade, 0.22f + heat * 0.32f));

        // A shallow, broken furrow, with darker soil on the downhill edge.
        ReadOnlySpan<sbyte> bends = [0, 2, 2, 5, 3, 4, 1, -3, -2, -4, -1, -2, 1, 0];
        Vector2 previous = foot;
        for (int i = 1; i < bends.Length; ++i)
        {
            float u = i / (bends.Length - 1f);
            float delay = 0.18f + 0.71f * u;
            if (!still && age < delay) break;
            Vector2 point = (ground.Lerp(guest, u) + across * (bends[i] * scale)).Round();
            float first = still ? 0.36f : PulseBeat(age, delay);
            float second = still ? 0.28f : PulseBeat(age, delay + 0.34f);
            float glow = Mathf.Max(first, second);
            Color vein = PulseRoot.Lerp(jade, first).Lerp(honey, second);
            if (i % 3 == 2)
            {
                float side = i % 2 == 0 ? 1f : -1f;
                Vector2 fork = (point + (across * (side * 5) + along * 2) * scale).Round();
                DrawLine(point, fork, new Color(vein, 0.44f + 0.5f * glow), 1f);
                DrawLine(fork, (fork + (along * 4 + across * side) * scale).Round(), new Color(vein, 0.55f), 1f);
            }
            DrawLine(previous + Vector2.Down, point + Vector2.Down, new Color(0.1f, 0.12f, 0.09f, 0.58f), 1f);
            DrawLine(previous, point, new Color(vein, 0.66f + glow * 0.34f), 1f);
            if (glow > 0.42f)
            {
                DrawFieldLight(point, new Vector2(16, 8) * scale, new Color(vein, glow * 0.44f));
                DrawRect(new Rect2(point, new Vector2(2, 1)), second > first ? honey : jade);
            }
            previous = point;
        }

        // Reveal the top facet first as the stone pushes up through its plinth.
        var sheet = _pulseJade ??= PaintPulseJade();
        int height = Mathf.RoundToInt(lift * 14);
        if (height > 0)
        {
            Vector2 size = (new Vector2(13, height) * scale).Round();
            Rect2 slab = new((foot - new Vector2(size.X * 0.5f, size.Y - 1)).Round(), size);
            DrawTextureRectRegion(sheet, slab, new Rect2(0, 0, 13, height));
            DrawTextureRectRegion(sheet, slab, new Rect2(13, 0, 13, height), new Color(1, 1, 1, heat));
            if (heat > 0f) DrawFieldGlow(slab.GetCenter(), 10f * scale, new Color(honey, heat * 0.34f));
        }

        float sprout = still ? 1f : Mathf.SmoothStep(0.92f, 1.34f, age);
        if (sprout <= 0f) return;
        float bloom = still ? 0.8f : PulseBeat(age, 1.23f);
        Vector2 seed = (guest + new Vector2(guest.X < ground.X ? 9 : -9, 1) * scale).Round();
        Vector2 tip = seed + Vector2.Up * Mathf.Round(6 * scale * sprout);
        DrawFieldGlow(tip, 8f * scale, new Color(honey, 0.18f + bloom * 0.42f));
        DrawLine(seed, tip, PulseStem, 1f);
        DrawRect(new Rect2(tip + new Vector2(-3, 1), new Vector2(3, 2)), PulseLeaf);
        DrawRect(new Rect2(tip + new Vector2(1, 0), new Vector2(3, 2)), jade);
        DrawRect(new Rect2(tip + new Vector2(0, -2), new Vector2(2, 2)), honey);
    }
}
