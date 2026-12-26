using Godot;

namespace Hanul.Client.Campaign;

/// <summary>The high window is on the far bank. Both routes cross one level
/// flood plain, with only a shallow camber above the navigable channel.</summary>
internal sealed class SwallowSpan(bool tower)
{
    public const int FirstPier = 148, Bay = 52, FirstLight = 127, LampGap = 92;
    public const float Water = -54;
    private const float Edge = 16;
    private ArrayMesh? _mesh;
    public ArrayMesh Mesh => _mesh ??= Build();

    private static float Progress(float x) => Mathf.Clamp((x - 105) / 252, 0, 1);

    private Vector3 Centre(float x)
    {
        float u = Progress(x);
        float y = 158 + (tower ? -57 : 8) * Mathf.SmoothStep(0, 1, u);
        if (!tower) y -= 10 * Mathf.Pow(Mathf.Sin(u * Mathf.Pi), 2);
        return StoryStage.Floor(x, y);
    }

    public Vector3 Point(float x, float side = 0, float above = 0)
    {
        var p = Centre(x);
        float arc = Mathf.Sin(Mathf.Pi * Progress(x));
        if (side != 0)
        {
            var tangent = (Centre(x + 1) - Centre(x - 1)).Normalized();
            p += new Vector3(-tangent.Z, 0, tangent.X) * side;
        }
        p.Y = above + 4 * arc * arc;
        return p;
    }

    public Vector3 Waterline(float x, int side) => Centre(x) + Vector3.Up * Water + (Point(x, side) - Point(x));
    public Vector3 Lantern(float x) => Point(x, -Edge, 19);

    private ArrayMesh Build()
    {
        using var set = new StoryGeometry();
        Color ink = new("#201c30"), dark = new("#422733"), red = new("#9d4436");
        Color wood = new("#884537"), oak = new("#c27b4c"), trim = new("#f4bd76");
        Color slate = new("#244353"), tile = new("#49817d"), light = new("#ffe699");

        for (int x = FirstPier; x < 350; x += Bay)
        {
            foreach (int side in new[] { -10, 10 })
            {
                var foot = Waterline(x, side);
                var top = Point(x, side, -4);
                set.Cap(foot + Vector3.Up * 5, 13, 11, 6, slate, ink, dark);
                set.Cap(top, 6, 6, top.Y - foot.Y - 4, dark, wood, ink);
                set.Cap(top + Vector3.Down * 21, 7, 7, 3, oak, red, ink);
                foreach (int direction in new[] { -1, 1 })
                    set.Beam(top + Vector3.Down * 18, Point(x + direction * 18, side, -5),
                        3, 4, wood, dark, ink);
            }
        }
        // Short masonry quay at each end. The wall extends down behind the
        // bushes, and tapers instead of ending above empty water.
        for (int x = -12; x <= 372; x += 12)
        {
            if (x > 108 && x < 360) continue;
            int depth = x < 0 ? 24 : x <= 108 ? 24 - x / 12 : 12;
            var ledge = Point(x, x <= 108 ? 14 : 8, -4);
            set.Cap(ledge, 12, 7, depth, slate, ink, dark);
            for (int j = 0; j < depth - 3; j += 5)
                set.Cap(ledge + new Vector3(0, -j, 3), 11, 2, 4,
                    j == 0 ? oak : slate, j == 0 ? wood : new Color("#343047"), ink);
        }

        // The last few fathoms are a paved landing, continuous with the doorstep.
        for (int x = -24; x < 378; x += 6)
        {
            bool stone = x < 114 || x >= 354;
            float WidthAt(int station) => station > 354 ? Mathf.Max(9, Edge - (station - 354) / 2f) : Edge;
            float width = WidthAt(x), end = WidthAt(x + 6);
            Color board = (x / 6 % 4) switch { 1 => trim, 2 => new("#df9760"), _ => new("#d38d57") };
            if (stone) board = x % 12 == 0 ? new("#746278") : new("#66556a");
            Vector3 a = Point(x, -width), b = Point(x + 6, -end);
            Vector3 c = Point(x + 6, end), d = Point(x, width);
            set.Face(a, b, c, d, board);
            set.Face(a, d, d + Vector3.Down * 7, a + Vector3.Down * 7, dark);
            set.Face(d, c, c + Vector3.Down * 7, d + Vector3.Down * 7, stone ? ink : dark);
            var lift = Vector3.Up * 0.13f;
            if (stone)
            {
                // Stagger the pavers at the quay so it reads as masonry.
                var m = a.Lerp(d, .5f);
                var n = b.Lerp(c, .5f);
                Color joint = new("#47354b");
                set.Face(m + lift, n + lift, n.Lerp(c, .12f) + lift, m.Lerp(d, .12f) + lift, joint);
                if (x % 12 == 0)
                    set.Face(a + lift, m + lift, m.Lerp(n, .16f) + lift, a.Lerp(b, .16f) + lift, joint);
                else
                    set.Face(m + lift, d + lift, d.Lerp(c, .16f) + lift, m.Lerp(n, .16f) + lift, joint);
            }
            else
            {
                set.Face(a + lift, d + lift, d.Lerp(c, .16f) + lift, a.Lerp(b, .16f) + lift, wood);
                set.Beam(Point(x, Edge, 1), Point(x + 6, Edge, 1), 3, 4, trim, red, dark);
                set.Beam(Point(x, -Edge, 1), Point(x + 6, -Edge, 1), 3, 4, oak, dark, ink);
                set.Beam(Point(x, -Edge, 11), Point(x + 6, -Edge, 11), 2, 2, trim, red, dark);
                if (x % 12 == 0)
                {
                    set.Cap(Point(x, -Edge, 11), 2, 3, 11, oak, dark, ink);
                    set.Face(Point(x, -14, .23f), Point(x + 2, -14, .23f),
                        Point(x + 7, -6, .23f), Point(x + 5, -6, .23f), oak);
                }
            }
        }
        set.Cap(Point(114, 0, 0.25f), 4, 36, 7, oak, dark, ink);
        set.Cap(Point(354, 0, 0.25f), 4, 36, 7, oak, dark, ink);
        for (int x = FirstLight; x < 354; x += LampGap)
        {
            var p = Lantern(x);
            set.Cap(p, 4, 4, 20, oak, red, dark);
            set.Cap(p - Vector3.Up * 4, 9, 7, 2, oak, dark, ink);
            set.Cap(p + Vector3.Up * 4, 7, 6, 8, trim, light, trim);
            set.Cap(p + Vector3.Up * 5, 3, 7, 10, red, trim, red);
            set.Cap(p + Vector3.Up * 6, 12, 9, 2, tile, slate, ink);
            set.Cap(p + Vector3.Up * 8, 7, 5, 2, trim, slate, ink);
        }
        SwallowPorch.Build(set, this, tower);
        return set.Finish();
    }
}
