using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private ImageTexture? _archiveAtlas;

    private static ImageTexture PaintArchiveAtlas()
    {
        using var atlas = Image.CreateEmpty(128, 172, false, Image.Format.Rgba8);
        // The stand has two versions of the same brass cage. Its little horns
        // and the eyes in the flame are visible even with motion disabled.
        string[] stand =
        [
            ".......k..............................",
            "......kyk.............................",
            "...g..kgk..g..........................",
            "...kgkgwgkgk..........................",
            "....kgghggk...........................",
            "...kkgggggkk..........................",
            "..kgkccbcckgk.........................",
            "..kwcbbfbbcwk.........................",
            "..kwbfffffbwk.........................",
            "..kwbfkfkfbwk.........................",
            "..kwcbfffbcwk.........................",
            "..kgkcbfbckgk..............k..........",
            "...kkkkgkkkk..............kgk..k......",
            ".....kgwgk.....kkkkkkkkkkkgkkkkyk.....",
            "....kgwwwgk...khspppwpppskpppwssk.....",
            "...kkwwwwwkkkkkssfffrfffsksssrhhkkk...",
            "..kghggggghgkwdkkkkkrkkkkdwwwwwwwgk...",
            ".kwrhrrrrrrrwkpsfhpssshppppshspkwrwk..",
            ".krwwwwwwwwwksshssshpphssshpphsskwrk..",
            "kgghhhwwwhhkgpppppppppppppppppppgwhgk.",
            "kwrrrygrrrrrksgggggggggggggggggskryrk.",
            ".kgggddwwwwdddddddddyydddddddddwwggk..",
            "..kkwkdrrrrrrrrrrrrrgrrrrrrrrrrrkwkk..",
            "...kwgkkkkkkkkkkkkkkkkkkkkkkkkkkgwk...",
            "...krwk..kdwk..............kwdk.kwrk..",
            "...kwwk..kkk................kkk.kwwk..",
            "...kggk.........................kggk..",
            "..kkkkkk.......................kkkkkk.",
        ];
        const string inks = "kwdrghyspcbf";
        Color[] paints = [new("#211b27"), new("#814130"), new("#4c2430"), new("#aa3829"),
            new("#be833b"), new("#d9a05c"), new("#ffda80"), new("#ba9674"), new("#f2dfad"),
            new("#27615f"), new("#479b87"), new("#9cd7b7")];
        for (int variant = 0; variant < 2; ++variant)
        {
            if (variant == 1)
            {
                paints[9] = new("#098e91");
                paints[10] = new("#37efca");
                paints[11] = new("#ddfff4");
            }
            for (int y = 0; y < stand.Length; ++y)
            for (int x = 0; x < stand[y].Length; ++x)
                if (stand[y][x] != '.')
                    atlas.SetPixel(variant * 38 + x, 96 + y, paints[inks.IndexOf(stand[y][x])]);
        }

        // The ink on each slip occupies a different margin. Seen through the
        // lantern the two half seals form a steaming bowl in a roundel.
        string[] seal =
        [
            "......######......",
            "....##......##....",
            "...#....#.....#...",
            "..#..#...#..#..#..",
            ".#....#.#..#....#.",
            ".#...#......#...#.",
            "#......####......#",
            "#....########....#",
            "#..############..#",
            "#................#",
            "#...##########...#",
            "#....########....#",
            ".#....######....#.",
            ".#.....####.....#.",
            "..#...######...#..",
            "...#..........#...",
            "....##......##....",
            "......######......",
        ];
        string[] bowl =
        [
            ".......#.......",
            "....#.#...#....",
            "...#...#...#...",
            "....#.....#....",
            "......###......",
            "...###...###...",
            "###############",
            ".#...........#.",
            ".###..###..###.",
            "..#.##...##.#..",
            "...#########...",
            ".....#####.....",
        ];
        string[] gate =
        [
            ".......#.......",
            "....#######....",
            ".#.#########.#.",
            "..###########..",
            "....#..#..#....",
            "#..#########..#",
            ".#############.",
            "..#.........#..",
            ".#####...#####.",
            ".####.###.####.",
            ".####.#.#.####.",
            "###############",
        ];
        string[] scrape =
        [
            ".............../",
            "..._///.////.//.",
            "..//._///._///..",
            "._////.///._....",
            "///._//._.......",
            "./..............",
        ];
        string[] script = [".#.####.#", "###.#.##.", "#.####..#", "##.#..###", "###..###.", ".#.#.####"];
        for (int i = 0; i < 4; ++i)
        {
            bool register = (i & 1) != 0, lit = i >= 2;
            int left = register ? 64 : 0, top = lit ? 48 : 0;
            Color edge = new("#603630"), fold = new("#b98b54"), stroke = new("#473438");
            Color ink = register ? new("#274558") : new("#753b2d");
            Color red = lit ? new("#c72c20") : new("#ae3824");
            Color paper = lit ? new("#fff6c7") : register ? new("#e1d3ad") : new("#efd6a4");
            Color fibre = lit ? new("#e0dda7") : new("#d1b07f");
            Color rule = lit ? new("#dac999") : new("#c89971");
            void Dot(int x, int y, Color c) => atlas.SetPixel(left + x, top + y, c);
            void Mark(int x, int y, string[] rows, Color c)
            {
                for (int v = 0; v < rows.Length; ++v)
                for (int u = 0; u < rows[v].Length; ++u)
                    if (rows[v][u] != '.') Dot(x + u, y + v, rows[v][u] == '_' ? fold : c);
            }

            for (int y = 0; y < 48; ++y)
            for (int x = 0; x < 64; ++x)
            {
                int dx = Math.Min(x, 63 - x), dy = Math.Min(y, 47 - y);
                if (dx + dy < 2) continue;
                bool vacant = register ? x is >= 6 and <= 20 : x is >= 43 and <= 57;
                Color c = dx == 0 || dy == 0 || dx + dy == 2 ? edge
                    : dx == 1 || y == 46 ? fold
                    : dx == 3 || dy == 3 ? rule
                    : vacant && y is >= 7 and <= 41 && y % 4 == 1 ? fibre
                    : (x * 7 + y * 23 + x * y) % 91 < 3 ? fibre : paper;
                // Keep the outer border and both variants of the writing
                // legible while the upper sheet moves across the lower one.
                if (lit && register && dx > 0 && dy > 0)
                    c = new Color(c, x < 32 ? 0.24f : 0.67f);
                Dot(x, y, c);
            }
            int margin = register ? 43 : 6;
            Mark(margin, 7, register ? gate : bowl, ink);
            // A line on the meal slip was rubbed out with the edge of a blade.
            for (int line = 0; line < 5; ++line)
            {
                int y = 21 + line * 4;
                for (int col = 0; col < 4; ++col)
                {
                    string glyph = script[(line * 3 + col * 5 + i % 2) % script.Length];
                    for (int p = 0; p < glyph.Length; ++p)
                        if (glyph[p] == '#') Dot(margin + col * 4 + p % 3, y + p / 3, col == 0 ? red : stroke);
                }
            }
            if (!register) Mark(6, 24, scrape, new("#fffbee"));
            // Cord stitches run along opposite margins and leave the seal clear.
            int binding = register ? 60 : 3;
            for (int y = 6; y <= 41; ++y)
            {
                if (y % 7 == 0)
                {
                    Dot(binding - 1, y, edge);
                    Dot(binding + 1, y, edge);
                }
                Dot(binding, y, y % 7 == 1 ? paper : ink);
            }
            for (int x = register ? 32 : 23; x < (register ? 41 : 32); ++x)
            {
                Dot(x, 8, fold);
                Dot(x, 39, fold);
                Dot(x, 9, x % 3 == 0 ? ink : rule);
                Dot(x, 38, x % 3 == 0 ? ink : rule);
            }
            for (int y = 0; y < seal.Length; ++y)
            for (int x = register ? 9 : 0; x < (register ? 18 : 9); ++x)
                if (seal[y][x] == '#') Dot(23 + x, 15 + y, red);
        }
        PaintEchoBowl(atlas);
        return ImageTexture.CreateFromImage(atlas);
    }

    private static void PaintEchoBowl(Image atlas)
    {
        // Keep the porcelain separate so the small bowl on the ground has
        // the same cobalt rim and plum blossom as the one held to the ear.
        const string keys = "kbdmswpftcayg";
        Color[] palette = [new("#142438"), new("#244776"), new("#396eae"), new("#79b6d5"),
            new("#c2e3eb"), new("#fffbe2"), new("#ddfff4"), new("#45f1d2"),
            new("#168e95"), new("#195065"), new("#35e4e789"), new("#ffda87"), new("#ae682b")];
        void Mirror(int axis, int top, string[] rows)
        {
            for (int y = 0; y < rows.Length; y++)
            for (int x = 0; x < rows[y].Length; x++)
            {
                if (rows[y][x] == '.') continue;
                Color paint = palette[keys.IndexOf(rows[y][x])];
                int distance = rows[y].Length - x;
                atlas.SetPixel(axis - distance, top + y, paint);
                atlas.SetPixel(axis + distance - 1, top + y, paint);
            }
        }
        Mirror(80, 124, [
            ".......kkkkkkkkk",
            "...kkkkdmswwwwww",
            ".kkdswwddbbbbbbb",
            "kdswdbbmmmssssss",
            "kwwdmmsswwpppppp",
            "kbdswwwwwwwwwwww",
            ".kbddmmmssssssss",
            ".kswwwwwwwwwwwww",
            "..kmmssdsswwwwdd",
            "...kmswsdswwdwwd",
            "....kmsdsdwwwddw",
            ".....kbmssssdssd",
            "......kbbdmmmmmm",
            "........kkkkkkkk",
            ".........kbmssss",
            ".........kkkkkkk",
        ]);
        // The ink drawing of the ration house reappears between the curls of
        // steam. Two iron keepers hold one unbroken bar across both doors.
        Mirror(32, 125, [
            "...............f",
            "..............fp",
            ".........f.fffff",
            ".....f..fttttttt",
            ".....tffttctctct",
            "......ftcctctctc",
            ".....ffpppffffff",
            ".......ctttttttt",
            ".......fckkttckt",
            "..f...fftctttctt",
            "..tffffttcttcttc",
            "...fttcttcttcttc",
            "..ffpppfffffffff",
            "....cctttttttttt",
            ".....ftckkkkkkkk",
            ".....ftkctcctcck",
            ".....ftkctccyfck",
            ".....ftkckkkggck",
            ".....fyggtgggggg",
            ".....fyyypyyyyyy",
            ".....ftggtgggggg",
            ".....ftkckkkccck",
            ".....ftkctcctcck",
            "....tffttttttttt",
            "...fffppppffffff",
        ]);
        Mirror(32, 130, [
            "......a.....................",
            ".....aa.....................",
            ".....ata....................",
            "......ata...................",
            "......aftaa.................",
            "...a...afft.................",
            "........afta................",
            "....aaa.aata................",
            "..aatttaata.................",
            "..aftaaata..................",
            ".aftaa......................",
            ".afaa..aa...................",
            ".afaa.afta..................",
            ".atfta.aafta................",
            "..aapfffffta................",
            "....aatttaa.................",
            ".............aa.............",
            "...........aatfa............",
            ".......aa..atfaa............",
            ".......atffftaa.............",
            "........aatttaa....aaffaa...",
            "...........aafffffffppffta..",
            "..............aaaaaattftaa..",
            "..................aaaafta...",
            "..................aatfta....",
            ".................aatftaa....",
            ".................atftaa.....",
            "..................apftaa....",
            "...................aaffaa...",
            "......................aaa...",
        ]);
    }

    private void DrawEchoBowl(Vector2 centre, float scale, float age, bool listening)
    {
        var atlas = _archiveAtlas ??= PaintArchiveAtlas();
        Vector2 bowl = listening ? centre + new Vector2(0, 15) * scale : centre;
        var size = (new Vector2(32, 16) * scale).Round();
        DrawRect(new Rect2((bowl + new Vector2(-10, 6) * scale).Round(), (new Vector2(20, 3) * scale).Round()),
            new Color(0.06f, 0.08f, 0.14f, 0.5f));
        DrawTextureRectRegion(atlas, new Rect2((bowl - size * 0.5f).Round(), size), new Rect2(64, 124, 32, 16));
        if (!listening) return;
        bool still = UiFx.Still || GameOptions.LowGraphics;
        float breath = still ? 0 : Mathf.Sin(age * 2.9f);
        DrawFieldLight(centre, new Vector2(64, 46) * scale, new Color(0.05f, 0.96f, 0.88f, 0.53f + 0.08f * breath));
        Vector2 extent = (new Vector2(64, 48) * scale).Round();
        Vector2 origin = (centre - extent * 0.5f + new Vector2(0, breath * 0.65f) * scale).Round();
        DrawTextureRectRegion(atlas, new Rect2(origin, extent), new Rect2(0, 124, 64, 48));
    }

    private void DrawArchiveStand(Vector2 foot, float scale, float age, bool lit)
    {
        var atlas = _archiveAtlas ??= PaintArchiveAtlas();
        var origin = (foot - new Vector2(19, 27) * scale).Round();
        var lamp = origin + new Vector2(7.5f, 9) * scale;
        bool still = UiFx.Still || GameOptions.LowGraphics;
        float glow = still ? 0.88f : 0.88f + 0.08f * Mathf.Sin(age * 5.1f) + 0.04f * Mathf.Sin(age * 12);
        if (lit) DrawFieldLight(lamp, new Vector2(75, 48) * scale, new Color(0.1f, 1, 0.83f, 0.48f * glow));
        DrawRect(new Rect2((foot - new Vector2(18, 3) * scale).Round(), (new Vector2(36, 5) * scale).Round()),
            new Color(0.09f, 0.08f, 0.14f, 0.48f));
        DrawTextureRectRegion(atlas, new Rect2(origin, (new Vector2(38, 28) * scale).Round()),
            new Rect2(lit ? 38 : 0, 96, 38, 28));
        if (lit) DrawFieldGlow(lamp, 12 * scale, new Color(0.15f, 1, 0.86f, 0.47f * glow));
    }

    private void DrawArchiveLeaf(Vector2 centre, float scale, float age, bool register, bool lit)
    {
        var atlas = _archiveAtlas ??= PaintArchiveAtlas();
        var extent = (new Vector2(64, 48) * scale).Round();
        Rect2 paper = new((centre - extent * 0.5f).Round(), extent);
        if (!register || !lit)
            DrawRect(new Rect2(paper.Position + new Vector2(1, 2) * scale, extent), new Color(0.1f, 0.05f, 0.15f, 0.45f));
        if (lit && !register)
        {
            float pulse = UiFx.Still || GameOptions.LowGraphics ? 0.7f : 0.7f + 0.09f * Mathf.Sin(age * 4);
            DrawFieldLight(centre, new Vector2(105, 84) * scale, new Color(0.2f, 1, 0.85f, pulse));
        }
        DrawTextureRectRegion(atlas, paper, new Rect2(register ? 64 : 0, lit ? 48 : 0, 64, 48));
    }
}
