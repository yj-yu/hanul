using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private ImageTexture? _moonSteps;

    // One small sheet, both facings. Only the crescent and the seams catch fire
    // underfoot. The chipped edge and its moss stay the colour of the road.
    private static ImageTexture PaintMoonSteps()
    {
        // Break up the front lip with tufts and bare soil. Both shapes share
        // the same footprint when their crescents light up.
        string[] stones =
        [
            "......daeeaaa........",
            "...dmtaaaaataaaadt...",
            "..mttatgaaaaagttatd..",
            "..dtcttggtttggtatcbm.",
            "mbmuttttgggggtccmumm.",
            ".mmmbbcrrccbbcmmbm.s.",
            "...ssmrdssdsbmsmss...",
            ".....sssss..ss.......",
            ".....................",

            ".........aaaaee......",
            "....aaataataaaatum...",
            "..datttgaaaaagtmmbm..",
            ".mttattggtttggtctaam.",
            "mdttctccgggggttmbcbd.",
            ".bmmbbccccccrrbbdss..",
            ".ssummsddsmdsrrss....",
            "....ss..sssss........",
            ".....................",
        ];
        string[] bird =
        [
            "...........",
            "......yyy..",
            ".....yllyo.",
            "..oyggybyyy",
            "...ggglly..",
            "oyyooggo...",
            "..oogoo....",
            "....o.o....",
            "...........",

            "..l........",
            "..yl..yyy..",
            "...ylyllyo.",
            "...yggybyyy",
            "...lgglly..",
            "lyyyoggo...",
            ".ooogoo....",
            "...........",
            "...........",

            "...........",
            "......yyy..",
            ".....yllyo.",
            "....lgybyyy",
            "..ygyllly..",
            "lyyogygo...",
            "o..ylyo....",
            "..ylo......",
            "..l........",
        ];
        const string inks = ".sdbctaemorgylu";
        Color[] paint =
        [
            Colors.Transparent, new(0.12f, 0.10f, 0.08f, 0.28f), new("#46463b"),
            new("#52574a"), new("#626e61"), new("#74877d"), new("#9da99b"),
            new("#c4c8b1"), new("#79783f"), new("#c27836"), new("#474d48"),
            new("#bdc5a8"), new("#ffbe54"), new("#fff6c4"), new("#ab9b56"),
        ];
        using Image sheet = Image.CreateEmpty(42, 63, false, Image.Format.Rgba8);
        void Stamp(string[] rows, int top)
        {
            int width = rows[0].Length;
            for (int y = 0; y < rows.Length; y++)
            for (int x = 0; x < width; x++)
            {
                Color ink = paint[inks.IndexOf(rows[y][x])];
                sheet.SetPixel(x, top + y, ink);
                sheet.SetPixel(width * 2 - x - 1, top + y, ink);
            }
        }
        Stamp(stones, 0);
        paint[inks.IndexOf('r')] = new Color("#ffbe54");
        paint[inks.IndexOf('g')] = new Color("#fff2aa");
        Stamp(stones, 18);
        paint[inks.IndexOf('b')] = new Color("#29484a");
        Stamp(bird, 36);
        return ImageTexture.CreateFromImage(sheet);
    }

    private void DrawMoonStone(Vector2 foot, Vector2 tangent, float size, int number, bool lit, bool leading, float time)
    {
        if (!new Rect2(0, 0, Width, Height).Grow(26 * size).HasPoint(foot)) return;
        var sheet = _moonSteps ??= PaintMoonSteps();
        float width = (number & 3) switch { 0 => 19, 1 => 17, 2 => 20, _ => 18 };
        Vector2 slab = (new Vector2(width, 9) * size).Round();
        Rect2 stone = new((foot - slab * 0.5f).Round(), slab);
        bool awake = lit || leading;
        int row = (number & 1) + (awake ? 2 : 0);
        Rect2 source = new((number >> 1 & 1) * 21, row * 9, 21, 9);
        float moon = _run is null ? 0 : FieldClock(_run.World).Moon;
        Color tint = awake ? Colors.White : new Color(1f - moon * 0.14f, 1f, 0.96f + moon * 0.04f, 0.76f + moon * 0.16f);
        DrawTextureRectRegion(sheet, stone, source, tint);
        if (awake)
            DrawFieldLight(foot, new Vector2(24, 11) * size, new Color(1f, 0.72f, 0.22f, leading ? 0.48f : 0.36f));
        if (!leading) return;

        // Perch, dart in the direction of the next turn and settle on the same
        // stone. Keep the bird clear of the crescent even on a southbound trail.
        bool still = UiFx.Still || GameOptions.LowGraphics;
        float phase = still ? 0f : time % 2.8f;
        float hop = Mathf.Clamp((phase - 1.2f) / 1.6f, 0f, 1f);
        float lift = 4f * hop * (1f - hop);
        Vector2 perch = tangent * 4f + Vector2.Up * 3f;
        perch.Y = Mathf.Min(perch.Y, -2f);
        Vector2 feet = foot + (perch + (tangent * 6f + Vector2.Up * 10f) * lift) * size;
        int pose = lift < 0.08f ? 0 : Mathf.Sin(hop * Mathf.Tau * 6f) > 0f ? 1 : 2;
        DrawTeaBird(feet, tangent, size, pose);
    }

    private void DrawTeaBird(Vector2 feet, Vector2 tangent, float size, int pose)
    {
        var sheet = _moonSteps ??= PaintMoonSteps();
        Vector2 extent = (new Vector2(11, 9) * size).Round();
        Rect2 sprite = new((feet - extent * new Vector2(0.5f, 0.89f)).Round(), extent);
        DrawFieldGlow(sprite.GetCenter(), 9f * size, new Color(1f, 0.74f, 0.24f, 0.44f));
        DrawTextureRectRegion(sheet, sprite, new Rect2(tangent.X < 0 ? 11 : 0, 36 + pose * 9, 11, 9));
    }
}
