using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class FieldView
{
    private ImageTexture? _keeperGateAtlas;

    // One courtyard, two independent leaves, two lights and three keepsakes.
    // The empty doorway shows the kitchen even when motion has been disabled.
    private static ImageTexture PaintKeeperGate()
    {
        using var atlas = Image.CreateEmpty(136, 176, false, Image.Format.Rgba8);
        const string keys = "xvmtgsqcfdrhayowikpb";
        Color[] palette =
        [
            new("#1d1825"), new("#202739"), new("#194450"), new("#246365"),
            new("#458b7b"), new("#89b797"), new("#35efc9"), new("#dbfff2"),
            new("#442333"), new("#692831"), new("#a13c2e"), new("#bf5735"),
            new("#d9873d"), new("#ffdc79"), new("#ffab36"), new("#fff4c5"),
            new("#464053"), new("#665565"), new("#a98c80"), new("#488dea")
        ];
        void Dot(int x, int y, char ink) => atlas.SetPixel(x, y, palette[keys.IndexOf(ink)]);
        void Box(int x, int y, int width, int height, char ink) =>
            atlas.FillRect(new Rect2I(x, y, width, height), palette[keys.IndexOf(ink)]);
        void Stamp(int x, int y, string[] rows, bool mirror = false)
        {
            for (int j = 0; j < rows.Length; j++)
            for (int i = 0; i < rows[j].Length; i++)
                if (rows[j][i] != '.') Dot(x + (mirror ? rows[j].Length - 1 - i : i), y + j, rows[j][i]);
        }

        // Light through the lattice beyond the doors. The kettle sits on
        // hot coals. The rim catches the orange light from the inner windows.
        Box(24, 24, 52, 32, 'x');
        Box(28, 27, 44, 24, 'f');
        for (int window = 0; window < 4; window++)
        {
            int x = 31 + window * 10;
            Box(x - 1, 30, 10, 13, 'd');
            Box(x, 31, 8, 10, 'a');
            for (int pane = 0; pane < 3; pane++)
            {
                Box(x + 3 * pane, 31, 2, 4, 'o');
                Box(x + 3 * pane, 36, 2, 5, window is 1 or 2 ? 'y' : 'o');
            }
            Box(x, 42, 8, 1, 'r');
        }
        Box(26, 47, 48, 5, 'd');
        Box(32, 47, 35, 2, 'r');
        Box(36, 49, 28, 2, 'h');
        Box(29, 52, 42, 1, 'r');
        Box(35, 53, 30, 1, 'd');
        Stamp(39, 30, [
            "............p.........",
            "...........wp.........",
            ".......p..wp..........",
            "......wp..pww...p.....",
            "......ww...pw..pw.....",
            ".......wp..p..pw......",
            "......wp......wp......",
            "........xxx....p......",
            ".......xkpkx..........",
            "....xxxiiiiixxxx......",
            "...xpppppppkkiikx.....",
            "..xvvvvvvvvvvvvvvx....",
            "xxxipppppkkkkkiiixxxx.",
            "xahxiiiiiiiiiiiixhax..",
            ".xxxvviiivvvvvivxxx...",
            "....xvvvvvvvvvvx......",
            ".....xvvvvvvvvx.......",
            "...xxxahhhhhaaxxx.....",
            "..xikxroohyhorxkix....",
            "..xpkxoyoywyohxipx....",
            ".xxiixhhyooahaxkixx...",
            "....xxxxxxxxxxxx......"
        ]);

        // Stone wings, lanterns, vermilion columns and worn granite shoes.
        string[] lantern =
        [
            ".....x.....",
            ".....a.....",
            "....xyx....",
            "..xxiiixx..",
            ".xahhhhahx.",
            ".xodddddox.",
            "xryyyoyyyrx",
            "xoyyywyyyox",
            "xoywwowwyox",
            "xoywwowwyox",
            "xryyyoyyyrx",
            ".xoyyoyox..",
            "..xrrrrx...",
            "..xxaaaxx..",
            "....xyx....",
            "....hox....",
            "....rdr....",
            "....hxh...."
        ];
        for (int side = 0; side < 2; side++)
        {
            bool right = side != 0;
            int wing = right ? 84 : 1, post = right ? 76 : 13;
            Box(wing, 37, 15, 20, 'x');
            for (int row = 0; row < 4; row++)
            {
                int y = 40 + row * 4;
                Box(wing + 1, y, 13, 3, row == 0 ? 'i' : 'k');
                Box(wing + 1, y, 13, 1, row == 0 ? 'i' : 'p');
                Box(wing + 4 + (row % 2 * 5), y, 1, 3, 'i');
                Dot(wing + 2 + row, y + 1, 'i');
            }
            Box(wing - 1, 35, 17, 4, 'v');
            Box(wing - 1, 36, 17, 1, 't');
            Box(post, 21, 11, 35, 'x');
            Box(post + 1, 24, 9, 28, 'd');
            Box(post + 2, 25, 6, 26, 'r');
            Box(post + 2, 27, 2, 19, 'h');
            Box(post + 6, 38, 1, 8, 'd');
            for (int band = 0; band < 2; band++)
            {
                int y = 26 + 20 * band;
                Box(post, y, 11, 4, 'f');
                Box(post + 1, y + 1, 9, 2, 'm');
                Box(post + 1, y, 9, 1, 'a');
                Dot(post + 5, y + 1, 'y');
            }
            Box(post - 1, 51, 13, 7, 'x');
            Box(post, 52, 11, 5, 'i');
            Box(post + 1, 52, 8, 4, 'k');
            Box(post, 52, 9, 1, 'p');
            Stamp(right ? 88 : 1, 19, lantern, right);
        }

        // Wide threshold and three courses of stone, staggered joints.
        for (int tier = 0; tier < 3; tier++)
        {
            int x = 22 - tier * 4, y = 56 + tier * 3, w = 100 - 2 * x;
            Box(x, y, w, 4, 'x');
            Box(x + 1, y + 1, w - 2, 2, 'i');
            Box(x + 2, y + 1, w - 4, 1, tier == 0 ? 'a' : 'p');
            for (int joint = x + 9 + tier % 2 * 10; joint < x + w - 2; joint += 22)
            {
                Box(joint, y + 1, 1, 2, 'v');
                Box(joint - 4, y + 2, 3, 1, 'k');
            }
        }

        // Eaves sweep upward at each corner. Each hip has curved tile
        // channels, a painted fascia, and pairs of stepped brackets.
        Box(11, 17, 78, 7, 'x');
        for (int x = 0; x < 100; x++)
        {
            int d = Math.Min(x, 99 - x);
            int lip = d switch { 0 => 7, 1 => 9, < 4 => 11, < 7 => 13, < 11 => 14,
                < 17 => 15, < 24 => 16, < 32 => 17, _ => 18 };
            int top = d < 2 ? lip - 1 : Math.Max(5, 14 - d / 2);
            if (d >= 2) top = Math.Min(top, lip - 1);
            int low = lip + Math.Min(4, d);
            Box(x, top, 1, low - top + 1, 'x');
            for (int y = top + 1; y < lip; ++y)
            {
                int channel = (d * 2 + (d < 23 ? y : 0)) % 10;
                Dot(x, y, channel switch
                {
                    < 2 => 'v', < 4 => 'm', < 6 => y < lip - 4 ? 'g' : 't', < 8 => 't', _ => 'm'
                });
            }
            if (d > 1) Dot(x, top, 'g');
            if (d > 18 && (d % 5 == 2 || d % 5 == 3))
            {
                Dot(x, 7, 't');
                Dot(x, lip - 2, 't');
                Dot(x, lip - 1, d % 5 == 2 ? 's' : 'g');
            }
            if (d == 0) continue;
            Dot(x, lip, d % 4 == 0 ? 's' : 'g');
            if (d > 2) Dot(x, lip + 1, d % 4 == 2 ? 'a' : 'm');
            if (d > 3) Dot(x, lip + 3, d % 4 < 2 ? 'd' : 'r');
        }
        Box(16, 3, 68, 3, 'v');
        Box(16, 3, 68, 1, 's');
        Box(17, 4, 66, 1, 't');
        for (int side = 0; side < 2; side++)
        {
            Stamp(side == 0 ? 12 : 79, 0, [
                ".sx......", ".gtx.....", "xgtgxx...", ".xssgggss",
                "..xgtmttt", "...xmvvmv", "....xxx.."
            ], side != 0);
            Stamp(side == 0 ? 10 : 72, 18, [
                "xggggggggggggggggx", ".xmmmmmmmmmmmmmmx.",
                "..xraaahhhhhaarx..", "...xtgytmmtygtx...",
                "....xmtgyygtmx....", ".....xfrrrrfx.....",
                "......xmmmmx......", ".......xxxx......."
            ]);
        }
        Stamp(40, 15, [
            ".xxxxxxxxxxxxxxxxxx.", "xaaaaaaaaaaaaaaaaaax", "xavvvvvyvayvyvvvvvax",
            "xavvvvvvvvvvvvvvvvax", "xavvavyyyyyyyyvavvax", "xavvvvvaayyaavvvvvax",
            "xavvvvvvvaavvvvvvvax", "xaaaaaaaaaaaaaaaaaax", ".xxxxxxxxxxxxxxxxxx."
        ]);

        // Woodcut leaves share a dark seam. The burnt timbers on the
        // left are the same ones recalled by the old gatekeeper.
        for (int x = 0; x < 52; ++x)
        {
            int d = Math.Min(x, 51 - x);
            Box(x, 66, 1, 32, 'x');
            if (d is 0 or 25) continue;
            int scorch = x is > 1 and < 14 ? 2 + (14 - x) / 2 + (x * 7 % 4) : 0;
            for (int y = 1; y < 31; ++y)
            {
                char ink = (d % 6) switch
                {
                    0 => 'f', 1 => 'd', 2 => 'h', _ => 'r'
                };
                if ((x * 5 + y * 9) % 41 < 3) ink = 'd';
                if (y <= 3 || y >= 29 || d <= 2) ink = 'f';
                if (scorch > 0 && y == 30 - scorch) ink = x % 2 == 0 ? 'h' : 'f';
                if (y >= 31 - scorch) ink = (x + y) % 4 == 0 ? 'i' : 'x';
                Dot(x, 66 + y, ink);
            }
            if (d > 8) continue;
            for (int band = 0; band < 2; ++band)
            {
                int y = 70 + 20 * band;
                if (x < 9 && band == 1) continue;
                Box(x, y, 1, 4, 'x');
                Box(x, y + 1, 1, 2, 'i');
                if (d is 2 or 6) Dot(x, y + 1, 'a');
            }
        }
        string[] ring =
        [
            ".......x.......",
            ".....xxaxx.....",
            "...xxayoyaxx...",
            "..xayoxxxoahx..",
            "..xoxxyyyxxax..",
            ".xaxwwyyyowxax.",
            "xxxyyyxxxyyyxxx",
            ".xyyxxaaaxxyyx.",
            ".xwoxdxxxfdxox.",
            ".xyoxddrrfdxox.",
            ".xoaxdfrrfdxax.",
            ".xoaaxdddxxoax.",
            "..xoaxxxxxoax..",
            "...xoyoooahx...",
            "....xhaahhx....",
            ".....xxxxx.....",
            "..............."
        ];
        Stamp(6, 74, ring);
        Stamp(32, 74, ring);
        for (int y = 0; y < ring.Length; ++y)
        for (int x = 0; x < ring[y].Length; ++x)
        {
            char ink = ring[y][x];
            if (ink is not ('.' or 'f' or 'd' or 'r'))
                Dot(52 + x, 66 + y, ink switch { 'x' => 'm', 'w' or 'y' => 'c', 'a' or 'h' => 'g', _ => 'q' });
        }

        // The left post carries the outcome, also visible from the road.
        Stamp(68, 66, [
            "xxxxxxxxxxxxxxxx", "xaaaaaaaaaaaaaax", ".xwwwwwwwwwwwwx.",
            ".xwxxwxxwwxxwwx.", ".xwwxwxwxwxxwwx.", ".xwxwwxxwwwwxwx.",
            ".xwwwwwwwwwwwwx.", ".xwxxwwxwwxxxwx.", ".xwxwxwxxwwxwwx.",
            ".xwwxwwxxwxwxwx.", ".xwwwwwwwwwwwwx.", ".xwxxwwxxwxxxwx.",
            ".xwxwxwwxwxxwwx.", ".xwwwwwwwwwwwwx.", ".xwwwwwwrrrrrwx.",
            ".xwwwwwwrwrwrwx.", ".xwwwwwwrrwwrwx.", ".xwwwwwwrwrwrwx.",
            ".xwwwwwwrrrrrwx.", ".xwwwwwwwwwwwwx.", "xaaaaaaaaaaaaaax",
            "xxxxxxxxxxxxxxxx"
        ]);
        Stamp(84, 66, [
            ".......xx.......", "......xyyx......", ".....xyxxyx.....",
            "......xyyx......", ".xxxxxxxxxxxxxx.", "xayyyyyyyyyyyyax",
            "xyrhhhrrrrrrrhyx", "xyrhyryyyryyyryx", "xyrhyrryryrryryx",
            "xyrhyryyyryyyryx", "xyrhyrrryryrrryx", "xyryyyryyryyyryx",
            "xyrhhhhrrrrrrryx", "xayyyyyyyyyyyyax", ".xxxxxxxxxxxxxx.",
            "......xyyx......", ".....xororx.....", ".....xryyrx.....",
            ".....xrhhrx.....", ".....xrhhrx.....", ".....xr..rx....."
        ]);
        Stamp(68, 95, [
            ".......xx.......", "......xbbx......", ".....xbcbbx.....",
            "..xxxxbxxbxxxx..", ".xbbbbxbbxbbbbx.", ".xbccbbccbbccbx.",
            ".xbbxxbbbbxxbbx.", "..xbbxbcbbxbbx..", "...xxbbccbbxx...",
            "....xbcbbcbx....", "....xbbxxbbx....", "....xbbyybbx....",
            "....xbx..xbx....", "...xbbx..xbbx...", "...xyyx..xyyx...",
            "...xbbx..xbbx...", "...xbxx..xcbx...", "...bbx....xbb...",
            "...bx......xb..."
        ]);
        PaintKeeperApproach(atlas);
        return ImageTexture.CreateFromImage(atlas);
    }

    // The distant gate has two extra strips. The worn earth runs beneath the
    // steps and the grass breaks the hard silhouette of both stone shoulders.
    private static void PaintKeeperApproach(Image atlas)
    {
        Color earth = new("#9f7a54"), dust = new("#c29662"), umber = new("#674d43");
        Color contact = new("#181522");
        for (int y = -16; y < 20; y++)
        for (int x = -68; x < 68; x++)
        {
            int seed = ((x + 70) * 397 ^ (y + 18) * 709 ^ (x + 87) * (y + 21) * 53) % 127;
            int across = Math.Abs(x);
            float edge = across + Math.Abs(y + 3) * 2.4f + seed % 9;
            float skirt = Mathf.Clamp((67 - edge) / 15f, 0, 1);
            float path = Mathf.Clamp((42 - across - y - seed % 7) / 16f, 0, 1);
            float wear = Mathf.Max(skirt, path) * Mathf.Clamp((20 - y) / 12f, 0, 1);
            if (wear <= 0) continue;
            Color soil = seed < 9 ? dust : seed < 35 ? umber : earth;
            int line = across < 36 ? 0 : -8;
            float shadow = Mathf.Clamp((line + 5 - y) / 6f, 0, 1) * Mathf.Clamp((59 - across) / 8f, 0, 1);
            Color ground = soil.Lerp(contact, shadow);
            ground.A = wear * (0.36f + seed % 4 * 0.045f + shadow * 0.44f);
            atlas.SetPixel(68 + x, 136 + y, ground);
        }
        // Keep the compacted middle clear for the three people on the step.
        void Pebble(int x, int y, int width)
        {
            atlas.FillRect(new Rect2I(68 + x, 169 + y, width + 1, 1), contact);
            atlas.FillRect(new Rect2I(68 + x, 168 + y, width, 1), new Color("#887769"));
            atlas.SetPixel(68 + x, 168 + y, new Color("#ccad82"));
        }
        Pebble(-55, -5, 5);
        Pebble(-44, 0, 3);
        Pebble(-39, 2, 2);
        Pebble(-23, 5, 2);
        Pebble(32, 4, 3);
        Pebble(44, -1, 5);
        Pebble(54, -7, 3);
        string[] tuft = ["...g.....", ".s.m..s..", "..gm.gmg.", ".smmmg..g", "..tmttmg.", "....ttt.."];
        Color[] grass = [new("#2e3328"), new("#44532b"), new("#747432"), new("#bfa747")];
        void Tuft(int x, int y, bool flip)
        {
            for (int j = 0; j < tuft.Length; ++j)
            for (int i = 0; i < tuft[j].Length; ++i)
                if (tuft[j][i] != '.')
                    atlas.SetPixel(68 + x + (flip ? 4 - i : i - 4), 163 + y + j, grass["tmgs".IndexOf(tuft[j][i])]);
        }
        Tuft(-51, -7, false);
        Tuft(-42, -3, true);
        Tuft(39, -1, false);
        Tuft(49, -6, true);
    }

    private void DrawKeeperGate(Vector2 foot, float scale, float age, float opened, int flash, int mark)
    {
        var atlas = _keeperGateAtlas ??= PaintKeeperGate();
        bool still = UiFx.Still || GameOptions.LowGraphics;
        float flicker = still ? 0 : 0.05f * Mathf.Sin(7 * age) + 0.03f * Mathf.Sin(11 * age);
        float gap = Mathf.Clamp(opened, 0, 1);
        Vector2 origin = foot - new Vector2(50, 66) * scale;
        // Snap both ends to the same grid to prevent half-pixel light leaks in the seam.
        Rect2 Area(float x, float y, float w, float h)
        {
            Vector2 a = (origin + new Vector2(x, y) * scale).Round();
            return new Rect2(a, (origin + new Vector2(x + w, y + h) * scale).Round() - a);
        }

        bool lane = scale < 1.15f;
        Color wood = Colors.White, ground = Colors.White;
        float dusk = 0;
        if (lane)
        {
            ref readonly var clock = ref FieldClock(_run!.World);
            wood = Colors.White.Lerp(clock.Tint, 0.76f);
            ground = clock.GroundTint;
            dusk = Mathf.Clamp((1 - clock.Tint.G) * 1.8f, 0, 1);
            DrawTextureRectRegion(atlas, Area(-18, 50, 136, 36), new Rect2(0, 120, 136, 36), ground);
        }
        else DrawRect(Area(7, 55, 86, 9), new Color(0.07f, 0.05f, 0.14f, 0.32f));
        DrawTextureRectRegion(atlas, Area(0, 0, 100, 66), new Rect2(0, 0, 100, 66), wood);
        if (gap > 0)
            DrawFieldGlow(foot + Vector2.Up * 20 * scale, 29 * scale, new Color(1f, 0.54f, 0.15f, gap * (0.47f + flicker)));
        float width = 26 - gap * 22;
        for (int side = 0; side < 2; side++)
        {
            float dest = side == 0 ? 24 : 76 - width;
            float shade = 1 - gap * 0.49f;
            DrawTextureRectRegion(atlas, Area(dest, 24, width, 32), new Rect2(side * 26, 66, 26, 32),
                wood * new Color(shade, shade, shade));
            Vector2 lamp = origin + new Vector2(side == 0 ? 6.5f : 93.5f, 27) * scale;
            DrawFieldGlow(lamp, 21 * scale, new Color(1f, 0.45f, 0.09f, 0.55f + flicker));
            if (dusk > 0)
                DrawFieldLight(foot + new Vector2(side == 0 ? -42 : 42, -5) * scale,
                    new Vector2(53, 20) * scale, new Color(1f, 0.57f, 0.21f, dusk * (0.28f + flicker)));
            if (flash != side || gap > 0) continue;
            float cx = side == 0 ? 37 : 63;
            var ring = origin + new Vector2(cx, 40) * scale;
            DrawFieldGlow(ring, 21 * scale, new Color(0.04f, 1f, 0.81f, 0.94f));
            DrawTextureRectRegion(atlas, Area(cx - 7, 32, 15, 17), new Rect2(52, 66, 15, 17));
        }
        if (mark is >= 0 and <= 2)
            DrawTextureRectRegion(atlas, Area(10, 29, 16, 22), new Rect2(mark == 1 ? 84 : 68, mark == 2 ? 94 : 66, 16, 22),
                Colors.White.Lerp(wood, 0.62f));
        if (lane)
        {
            DrawTextureRectRegion(atlas, Area(-18, 54, 136, 20), new Rect2(0, 156, 136, 20), ground);
            if (dusk * gap > 0)
                DrawFieldLight(foot + Vector2.Down * 3 * scale, new Vector2(76, 29) * scale,
                    new Color(1f, 0.58f, 0.19f, dusk * gap * (0.36f + flicker)));
        }
    }
}
