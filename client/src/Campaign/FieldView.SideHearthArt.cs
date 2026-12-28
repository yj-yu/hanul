using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private ImageTexture? _sideHearthAtlas;

    // A cutaway under the same tiled eaves as the keeper's front gate.
    // The lower strip holds the removable parcels, lamp, fire and rice spirit.
    private static ImageTexture PaintSideHearth()
    {
        using var sheet = Image.CreateEmpty(152, 156, false, Image.Format.Rgba8);
        const string keys = "xvmtgsqcfdrhayowikpbu";
        Color[] palette =
        [
            new("#181523"), new("#252739"), new("#194450"), new("#246365"),
            new("#458b7b"), new("#89b797"), new("#35efc9"), new("#dbfff2"),
            new("#402331"), new("#662833"), new("#9c422c"), new("#c46234"),
            new("#e99a4a"), new("#ffda85"), new("#ff9620"), new("#fff6d6"),
            new("#494258"), new("#806074"), new("#cda691"), new("#488dea"), new("#294499")
        ];
        void Box(int x, int y, int width, int height, char ink) =>
            sheet.FillRect(new Rect2I(x, y, width, height), palette[keys.IndexOf(ink)]);
        void Stamp(int x, int y, string[] rows)
        {
            for (int dy = 0; dy < rows.Length; dy++)
            for (int dx = 0; dx < rows[dy].Length; dx++)
                if (rows[dy][dx] != '.') Box(x + dx, y + dy, 1, 1, rows[dy][dx]);
        }

        // Cool shadows under the rafters and a warm paper window behind the stove.
        Box(11, 18, 130, 51, 'x');
        Box(19, 26, 114, 37, 'f');
        for (int i = 0; i < 12; i++)
        {
            int x = 22 + i * 9;
            Box(x, 28, 8, 30, i < 7 ? 'd' : 'v');
            Box(x, 30, 1, 28, i < 7 ? 'r' : 'i');
            Box(x + 5, 29 + i % 3, 1, 11 + i % 5, 'f');
        }
        for (int i = 0; i < 4; i++)
        {
            int x = 24 + i * 14;
            Box(x, 28, 14, 22, 'x');
            Box(x + 1, 29, 12, 19, 'r');
            for (int j = 0; j < 3; j++)
            {
                int pane = x + 1 + 4 * j;
                Box(pane, 30, 3, 4, 'h');
                Box(pane, 35, 3, 7, i is 1 or 2 ? 'y' : 'a');
                Box(pane, 43, 3, 4, 'o');
            }
            Box(x, 48, 14, 1, 'a');
        }
        // Lidded crocks on the back shelf.
        Box(85, 41, 43, 3, 'x');
        Box(85, 41, 42, 1, 'h');
        for (int i = 0; i < 3; i++)
            Stamp(87 + 13 * i, 30, [
                "..xxxxxxxx..", ".xkppkkkkix.", ".xxxxxxxxxx.",
                "..xhrrrddx..", ".xpphrrrddx.", "xhpahrrdddfx",
                "xrphrrrdddfx", "xrhrrdddddxx", ".xrddddfffx.",
                "..xdfffffx..", "..xxxxxxx..."
            ]);

        // Planks recede into the back wall. Three courses of chipped stone
        // let the timber sill disappear into the ground at its two ends.
        for (int i = 0; i < 5; i++)
        {
            int x = 14 - 2 * i, y = 60 + 3 * i;
            Box(x, y, 152 - 2 * x, 3, 'x');
            Box(x + 1, y, 150 - 2 * x, 2, i < 3 ? 'r' : 'd');
            Box(26 - i, y, 37 + 2 * i, 1, 'h');
            Box(36 - i, y, 13 + i, 1, 'a');
            for (int j = x + 6 + i * 4; j < 148 - x; j += 27)
                Box(j, y, 1, 2, 'f');
        }
        for (int i = 0; i < 3; i++)
        {
            int x = 6 + i * 8, y = 75 + i * 3;
            Box(x, y, 152 - x * 2, 4, 'x');
            Box(x + 1, y + 1, 150 - x * 2, 2, i == 0 ? 'f' : 'v');
            Box(x + 1, y + 1, 150 - x * 2, 1, i == 0 ? 'k' : 'i');
            Box(30 + i, y + 1, 27 - i * 3, 1, i == 0 ? 'a' : 'k');
            for (int j = x + 8 + i * 6; j < 150 - x; j += 25)
            {
                Box(j, y + 1, 1, 2, 'x');
                Box(j - 3, y + 2, 2, 1, 'i');
            }
        }
        foreach (int post in new[] { 10, 132 })
        {
            Box(post, 20, 10, 49, 'x');
            Box(post + 1, 24, 8, 39, 'd');
            Box(post + 2, 25, 5, 37, 'r');
            Box(post + 3, 29, 1, 26, 'h');
            foreach (int band in new[] { 26, 56 })
            {
                Box(post, band, 10, 4, 'x');
                Box(post + 1, band + 1, 8, 2, 't');
                Box(post + 2, band + 1, 3, 1, 'a');
            }
            Box(post - 2, 62, 14, 8, 'x');
            Box(post - 1, 63, 12, 5, 'i');
            Box(post - 1, 63, 10, 4, 'k');
            Box(post - 1, 63, 10, 1, 'p');
        }

        // The outer tiles turn up toward the ends of the roof.
        Box(9, 19, 134, 6, 'x');
        Box(9, 22, 134, 1, 'a');
        for (int x = 0; x < 152; ++x)
        {
            int d = Math.Min(x, 151 - x);
            int lip = d switch { 0 => 7, 1 => 10, < 4 => 12, < 7 => 14, < 11 => 15,
                < 17 => 16, < 25 => 17, < 38 => 18, < 52 => 19, _ => 20 };
            int top = Math.Min(lip - 1, Math.Max(4, 14 - d / 2));
            Box(x, top, 1, lip - top + Math.Min(d, 4) + 1, 'x');
            for (int y = top; y < lip; y++)
            {
                int rib = (d + (d < 25 ? y / 2 : 0)) % 5;
                Box(x, y, 1, 1, rib switch
                {
                    0 => 'v', 1 => 'm', 2 => y < lip - 4 ? 'g' : 't', 3 => 't', _ => 'm'
                });
            }
            Box(x, lip, 1, 1, d % 5 == 2 ? 's' : 'g');
            if (d > 2) Box(x, lip + 1, 1, 1, d % 5 == 2 ? 'a' : 'm');
            if (d > 3) Box(x, lip + 3, 1, 1, d % 5 < 2 ? 'd' : 'r');
        }
        Box(16, 2, 120, 4, 'v');
        Box(16, 2, 120, 1, 's');
        Box(17, 3, 118, 1, 't');
        foreach (int x in new[] { 13, 133 })
        {
            Stamp(x, 0, [".sssg.", "sggggg", "gttttm", ".mmmm."]);
            Stamp(x - 6, 19, [
                "xggggggggggggggggx", ".xmmmmmmmmmmmmmmx.", "..xraaahhhhhaarx..",
                "...xtgytmmtygtx...", "....xmtgyygtmx....", ".....xfrrrrfx.....",
                "......xmmmmx......", ".......xxxx......."
            ]);
        }
        Stamp(8, 23, [
            "......xubx......", "......xubx......", "......xbux......",
            ".xxxxxxbbxxxxxx.", "xbbbbuxccxubbbbx", "xbcxxbbcbbbxxcbx",
            "xbxxxbccbcuxxxbx", ".xbbbuxbbxubbbx.", "..xxxubbbuxxxx..",
            "....xbbxxbbx....", "....xbbxcbux....", ".....xbbubx.....",
            "......xyyx......", ".....xbbubx.....", ".....xbuubx.....",
            "....xbuxxubx....", "....xbx..xbx....", "...xbbx..xubx...",
            "...xyyx..xyyx...", "...xbu...xubx...", "..xbux....xbx..."
        ]);

        // Iron pot with a rim lit from the window and a second reflection
        // from the embers underneath. The fire itself goes on the next layer.
        Box(21, 69, 43, 3, 'x');
        Box(22, 55, 40, 15, 'x');
        Box(23, 56, 38, 2, 'k');
        Box(24, 56, 35, 1, 'p');
        for (int i = 0; i < 3; i++)
        {
            foreach (int x in new[] { 23, 52 })
            {
                int y = 58 + i * 4;
                Box(x, y, 9, 3, 'i');
                Box(x, y, 8, 1, 'k');
                Box(x + (x == 23 ? 6 : 0), y, 3, 2, 'h');
                Box(x + i + 2, y + 1, 1, 1, 'k');
            }
        }
        Stamp(24, 37, [
            "................xxxx................",
            "...............xppkix...............",
            "..............xxiiivxx..............",
            ".........xxxxxkkkkkiiixxxxx.........",
            ".......xxppppppkkkiiiiiiiiixx.......",
            ".....xxpwwppkkkiiiiiiiiiivvvvxx.....",
            "....xppkkkkkiiiivvvvvvvvvvvvvvvx....",
            "...xxxxxxxxxxxxxxxxxxxxxxxxxxxxxx...",
            "xxxapppppppppkkkkkkkkkiiiiiiiiiiixxx",
            "xrhxiiiiiiiivvvvvvvvvvvvvvvvvvvvxhrx",
            "xxxxviiivvvvvvvvvvvvvvvvvvvvvvvvxxxx",
            "....xvipivvvvvvvvvvvvvvvvvvvvvvx....",
            "....xvkivvvvvvvvvvvvvvvvvvvvvvvx....",
            ".....xivvvvvvvvvvvvvvvvvvvvvvvx.....",
            ".....xvvvvvvvvvvvvvvvvvvvvvvvvx.....",
            "......xxvvvvvvvvvvvvvvvvvvvvxx......",
            "........xxffddddddddddddffxx........",
            "..........xxhraaaaaaaahrxx..........",
            "............xxxxxxxxxxxx............"
        ]);

        // The table projects slightly past the stone sill.
        foreach (int x in new[] { 68, 122 })
        {
            Box(x - 1, 66, 9, 10, 'x');
            Box(x, 66, 6, 9, 'r');
            Box(x, 69, 2, 5, 'h');
            Box(x, 72, 6, 1, 'f');
        }
        Box(71, 69, 55, 3, 'x');
        Box(71, 69, 55, 1, 'r');
        for (int i = 0; i < 4; i++)
        {
            int x = 67 - i;
            Box(x - 1, 58 + i * 2, 198 - 2 * x, 2, 'x');
            Box(x, 58 + i * 2, 196 - 2 * x, 2, i == 3 ? 'a' : 'h');
            Box(x + 1, 58 + i * 2, 194 - 2 * x, 1, i == 3 ? 'y' : 'r');
        }
        Box(64, 66, 68, 3, 'x');
        Box(65, 66, 66, 2, 'd');
        for (int i = 68; i < 130; i += 12) Box(i, 66, 2, 1, 'a');

        Stamp(0, 86, [
            "....xxxx....xxxx....", "...xbcbbx..xbbcbx...", "...xbbxbbxxbbxubx...",
            "....xubbbccbbuux....", ".....xxxbbubxxx.....", ".....xahxyyxaax.....",
            "...xaywwxbbxyyyax...", "..xywwwyxbuxyyyaax..", ".xywwyyyxbuxyyaahhx.",
            ".xwyyyaxbcbuxahhaax.", ".xyyyaxbbxubuxaahhx.", ".xyaxxubxaxubxxahrx.",
            ".xhbbubxahhxubbburx.", "..xuuuxaahhhxuuurx..", "...xhdrhhhrrrddfx...",
            "....xxxxxxxxxxxx...."
        ]);
        Stamp(22, 86, [
            "......ax.....", "......yx.....", ".....xyx.....", "...xxgggxx...",
            "..xggsssggx..", "..xmmgggmmx..", ".xgqqgqqqggx.", ".xqsqqqqqsqx.",
            "xgqccqcccsqgx", "xgqccqcccsqgx", "xgqccqcccsqgx", ".xqsqqqqqsqx.",
            ".xgqqgqqqggx.", "..xttgggttx..", "...xxgggxx...", ".....xyx.....",
            ".....xqx.....", "....xggtx....", "....xgtgx....", "....xg.tx...."
        ]);
        Stamp(36, 86, [
            "......h.............", "......o...r.........", ".....ho...h...a.....",
            "...r.ooa.oo..ho..r..", ".h.ohoyoooy..oo.ho..", ".ahoooyyyoyaooyohoh.",
            ".ooyoywyyooyoyyoaoh.", "hooyywyyoyyyowyooyr.", "rhyoyyoyyyoyoyyyohd.",
            "rrhhohhhohhhohhhohr.", ".drrrddrrrrddrrrrdd."
        ]);
        Stamp(58, 86, [
            "..........h.........", "..........o....r....", "....h....ho....o....",
            ".r..oh..hoo...hoh...", ".oh.ooh.ooyh..oyo.h.", ".oooyooaoyyo.hoyhoo.",
            "hoyooyyoywyyooyyoyo.", "royyoyyoyyyoyyoyyoh.", "rhoyywyyoyoyywooohr.",
            "rhhhohhhohhhohhohhr.", "ddrrrddrrrrddrrrrdd."
        ]);
        Stamp(80, 86, [
            ".....q.....", "....cq.....", "...gccg....", "..gcwwwg...",
            ".gcwwwwwg..", ".cwwwwwwc..", "gwwxwwxwwg.", "qcwpwwpwcq.",
            "..cwwwwwc..", "...ccccc...", "..q.....q.."
        ]);
        Stamp(92, 86, [
            "....w.", "...wp.", "..ww..", ".wp...", ".ww...",
            "..wp..", "...ww.", "....wp", "...ww.", "..ww..", ".wp...", ".w...."
        ]);
        // Short pennant and a wedge of firelight on the open canvas.
        Box(14, 113, 3, 39, 'x');
        Box(15, 113, 1, 38, 'a');
        Stamp(13, 111, [
            "..y...............", ".yay..............", "..h.xxxxx.........",
            "..ahrrhhrrxxxx....", "..ahryyyhrrrhaxxxx", "..ahyrrryhrrhhaax.",
            "..ahryyyhrrrhax...", "..ahrrhhrrxxxx....", "..ahrrxxxx........"
        ]);
        for (int y = 0; y < 28; y++)
        {
            int edge = y * 3 / 4;
            int x = 21 - edge, width = 14 + edge * 2;
            Box(x, 123 + y, width, 1, 'x');
            Box(x + 1, 123 + y, width - 2, 1, y < 24 ? 'r' : 'd');
            Box(x + 1, 123 + y, 11, 1, y < 24 ? 'h' : 'r');
            Box(x + 1, 123 + y, 2, 1, 'a');
            Box(x + 12, 123 + y, 2, 1, 'y');
            Box(x + width - 4, 123 + y, 2, 1, 'h');
            if (y < 4) continue;
            int angle = (y - 4) / 2;
            Box(33 - angle, 123 + y, 1 + angle * 2, 1, y < 22 ? 'o' : 'a');
            Box(32 - angle, 123 + y, 1, 1, 'f');
            Box(34 + angle, 123 + y, 1, 1, 'f');
            if (angle > 3) Box(33 - angle / 2, 123 + y, angle, 1, 'y');
        }
        Box(1, 151, 54, 1, 'x');
        Stamp(17, 121, [".a...............a.", "xaxxxxxxxxxxxxxxxax", ".hhaaaaaaaaaaaaahh."]);

        // A sleeping child under a patchwork quilt, two curved runners
        // and a lantern stand. Leave its paper shade on a separate layer.
        Box(64, 134, 33, 12, 'x');
        Box(65, 135, 31, 9, 'r');
        Box(66, 136, 29, 8, 'f');
        Stamp(65, 128, [
            "...xxxxxx......", "..xvvvvvvxx....", ".xvviivvvvvx...",
            ".xvvaaaaavvx...", "xvvayyyyaavvx..", "xvayyyyyyyavx..",
            "xvaxxyyyxxavx..", "xvahyyaayyhvx..", ".xhaayyyyaax...",
            "..xxaaaaaaxx...", "....xxxxxx....."
        ]);
        for (int i = 0; i < 19; i++)
        {
            int y = 132 + (i > 14 ? (i - 13) / 2 : 0);
            Box(77 + i, y, 1, 11, 'x');
            Box(77 + i, y + 1, 1, 10, i < 3 ? 's' : 't');
            Box(77 + i, y + 1, 1, 1, i < 3 ? 'c' : 'g');
            if (i % 6 == 5) Stamp(76 + i, y + 3, [".g.", "gyg", ".g."]);
        }
        foreach (int x in new[] { 62, 95 })
            Stamp(x, 132, [
                ".xxx.", "xayhx", "xhhrx", ".xax.", ".xhx.", ".xhx.",
                ".xhx.", ".xhx.", ".xhx.", ".xhx.", ".xhx.", ".xhx.",
                ".xrx.", ".xrx.", ".xrx.", ".xrx.", ".xrx.", ".xxx."
            ]);
        Box(64, 141, 34, 6, 'x');
        Box(65, 142, 32, 4, 'd');
        Box(65, 142, 32, 1, 'a');
        for (int i = 66; i < 97; i += 5) Box(i, 143, 2, 2, 'h');
        for (int i = 0; i < 42; i++)
        {
            int d = Math.Min(i, 41 - i);
            int y = 146 + Math.Min(5, (d * 2 + 1) / 3);
            Box(60 + i, y, 1, 3, 'x');
            Box(60 + i, y + 1, 1, 1, d < 4 ? 'a' : 'h');
        }
        Box(106, 144, 4, 8, 'x');
        Box(107, 144, 1, 8, 'a');
        Box(102, 151, 12, 3, 'x');
        Box(103, 151, 10, 1, 'h');
        return ImageTexture.CreateFromImage(sheet);
    }

    private void DrawSideHearth(Vector2 feet, float scale, bool spiritAtHome, bool shared)
    {
        var atlas = _sideHearthAtlas ??= PaintSideHearth();
        bool still = UiFx.Still || GameOptions.LowGraphics;
        float age = still ? 0 : _time;
        float ember = 0.55f + 0.06f * Mathf.Sin(7 * age) + 0.05f * Mathf.Sin(16 * age);
        Vector2 At(float x, float y) => (feet + new Vector2(x - 76, y - 85) * scale).Round();
        Rect2 Area(float x, float y, float w, float h) => new(At(x, y), At(x + w, y + h) - At(x, y));
        DrawFieldLight(At(76, 79), new Vector2(205, 31) * scale, new Color(0.05f, 0.04f, 0.11f, 0.92f));
        DrawTextureRectRegion(atlas, Area(0, 0, 152, 85), new Rect2(0, 0, 152, 85));
        DrawTextureRectRegion(atlas, Area(32, 58, 20, 11), new Rect2((int)(age * 5) % 2 == 0 ? 36 : 58, 86, 20, 11));
        DrawFieldLight(At(42, 75), new Vector2(73, 22) * scale, new Color(1f, 0.41f, 0.07f, ember * 0.7f));
        DrawFieldGlow(At(42, 65), 26 * scale, new Color(1f, 0.34f, 0.04f, ember));
        for (int i = 0; i < 2; i++)
        {
            float x = 30 + i * 18 + Mathf.Round(1.6f * Mathf.Sin(age * 2 + i));
            float y = 29 + Mathf.Round(2 * Mathf.Sin(age * 3 + i));
            DrawTextureRectRegion(atlas, Area(x, y, 6, 12), new Rect2(92, 86, 6, 12), new Color(1, 1, 1, 0.73f));
        }
        if (shared)
        {
            DrawTextureRectRegion(atlas, Area(129, 23, 13, 20), new Rect2(22, 86, 13, 20));
            DrawFieldGlow(At(135, 32), 23 * scale, new Color(0.08f, 0.95f, 0.76f, 0.73f));
            DrawFieldLight(At(136, 71), new Vector2(47, 15) * scale, new Color(0.08f, 0.95f, 0.76f, 0.31f));
        }
        if (!spiritAtHome) return;
        float spirit = shared ? 119 : 66;
        DrawRiceSpirit(At(spirit + 3 * Mathf.Sin(age), 34 + 2 * Mathf.Sin(age * 2.7f)), scale, shared);
    }

    private void DrawRiceSpirit(Vector2 centre, float scale, bool shared)
    {
        DrawFieldGlow(centre, 14 * scale, shared ? new Color(0.17f, 1, 0.81f, 0.85f) : new Color(1, 0.83f, 0.38f, 0.7f));
        DrawTextureRectRegion(_sideHearthAtlas!, new Rect2((centre - Vector2.One * (5 * scale)).Round(),
            (Vector2.One * (11 * scale)).Round()), new Rect2(80, 86, 11, 11));
    }

    private void DrawEmberParcel(Vector2 feet, float scale, bool shared)
    {
        var atlas = _sideHearthAtlas ??= PaintSideHearth();
        DrawTextureRectRegion(atlas, new Rect2((feet - new Vector2(10, 16) * scale).Round(),
            (new Vector2(20, 16) * scale).Round()), new Rect2(0, 86, 20, 16));
        float rise = UiFx.Still || GameOptions.LowGraphics ? 0 : Mathf.Sin(_time * 3);
        DrawRiceSpirit(feet + new Vector2(-8, -16 + rise) * scale, 0.83f * scale, shared);
    }

    private void DrawEmberStop(Vector2 feet, float scale, int left)
    {
        var atlas = _sideHearthAtlas ??= PaintSideHearth();
        DrawFieldLight(feet, new Vector2(79, 16) * scale, new Color(0.06f, 0.04f, 0.10f, 0.96f));
        DrawTextureRectRegion(atlas, new Rect2((feet - new Vector2(28, 46) * scale).Round(),
            (new Vector2(56, 46) * scale).Round()), new Rect2(left, 109, 56, 46));
    }

    private void DrawEmberCamp(Vector2 feet, float scale, int bundles)
    {
        DrawEmberStop(feet, scale, 0);
        DrawFieldGlow(feet + new Vector2(5, -14) * scale, 24 * scale, new Color(1, 0.46f, 0.09f, 0.62f));
        DrawFieldLight(feet, new Vector2(59, 12) * scale, new Color(1, 0.44f, 0.09f, 0.44f));
        for (int i = 0; i < Mathf.Clamp(bundles, 0, 2); ++i)
        {
            var at = feet + new Vector2(-16 + 15 * i, -1 + i) * scale;
            DrawTextureRectRegion(_sideHearthAtlas!, new Rect2((at - new Vector2(8, 13) * scale).Round(),
                (new Vector2(16, 13) * scale).Round()), new Rect2(0, 86, 20, 16));
        }
    }

    private void DrawEmberCradle(Vector2 feet, float scale, bool lit)
    {
        DrawEmberStop(feet, scale, 60);
        var lamp = feet + new Vector2(20, -16) * scale;
        DrawTextureRectRegion(_sideHearthAtlas!, new Rect2((lamp - new Vector2(6, 9) * scale).Round(),
            (new Vector2(13, 20) * scale).Round()), new Rect2(22, 86, 13, 20),
            lit ? Colors.White : new Color("#897083"));
        if (!lit) return;
        float pulse = UiFx.Still || GameOptions.LowGraphics ? 0 : 0.08f * Mathf.Sin(4 * _time);
        DrawFieldGlow(lamp, 24 * scale, new Color(0.14f, 1, 0.82f, 0.73f + pulse));
        DrawFieldLight(feet, new Vector2(70, 14) * scale, new Color(0.14f, 1, 0.82f, 0.41f));
    }
}
