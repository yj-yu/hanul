using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public enum WageScene { Purse, Boats, Stand, Orchard, Ferry }

/// <summary>Painted at the card's native resolution. Nothing here advances campaign state.</summary>
public partial class WageMiniature : Control
{
    private const int W = 156, H = 94;
    private static readonly ImageTexture?[] Plates = new ImageTexture?[Enum.GetValues<WageScene>().Length];
    private WageScene _scene;
    private double _elapsed;
    private int _frame;

    public WageScene Scene
    {
        get => _scene;
        set
        {
            if (_scene == value)
                return;
            _scene = value;
            QueueRedraw();
        }
    }

    public override void _Ready()
    {
        Size = CustomMinimumSize = new Vector2(W, H);
        TextureFilter = TextureFilterEnum.Nearest;
        MouseFilter = MouseFilterEnum.Ignore;
        SetProcess(!GameOptions.LowGraphics && !UiFx.Still);
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree() || GameOptions.LowGraphics || UiFx.Still)
            return;
        _elapsed += delta;
        if (_elapsed < 0.125)
            return;
        _elapsed %= 0.125;
        _frame = (_frame + 1) % 48;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var plate = Plates[(int)Scene];
        if (plate == null)
        {
            using var image = Image.CreateFromData(W, H, false, Image.Format.Rgb8, new Painter(Scene).Paint());
            Plates[(int)Scene] = plate = ImageTexture.CreateFromImage(image);
        }
        DrawTexture(plate, Vector2.Zero);
        if (GameOptions.LowGraphics || UiFx.Still)
            return;
        bool water = Scene is WageScene.Boats or WageScene.Ferry;
        int axis = Scene switch
        {
            WageScene.Purse => 37, WageScene.Boats => 119, WageScene.Stand => 96,
            WageScene.Orchard => 53, _ => 67
        };
        for (int i = 0; i < 7; i++)
        {
            float t = (_frame + 19 * i) * Mathf.Tau / 48;
            float x = axis + i % 3 * 5 + Mathf.Round(3 * Mathf.Sin(t)) - 5;
            float y = water ? 39 + i * 2 : 37 + i * 4 + Mathf.Round(3 * Mathf.Cos(t));
            DrawRect(new Rect2(x, y, water ? 2 + i % 4 : 1, 1), new Color(1, 0.88f, 0.51f, 0.4f + 0.4f * Mathf.Sin(t * 2)));
        }
    }

    // Back to front, with one RGB buffer per illustration. All scenery noise is local.
    private sealed class Painter(WageScene scene)
    {
        private const int Ink = 0x19172c, Plum = 0x40273e, Honey = 0xffbb54, Sun = 0xffedab;
        private readonly byte[] _pixels = new byte[W * H * 3];

        internal byte[] Paint()
        {
            Valley();
            switch (scene)
            {
                case WageScene.Purse: Tavern(); break;
                case WageScene.Boats: Landing(false); break;
                case WageScene.Stand: Garden(false); break;
                case WageScene.Orchard: Garden(true); break;
                case WageScene.Ferry: Landing(true); break;
            }
            for (int x = 0; x < W; x++)
                for (int y = 0; y < H; y++)
                {
                    int edge = Math.Min(x, W - 1 - x);
                    int rim = Math.Min(y, H - 1 - y);
                    if (Math.Min(edge, rim) <= 1)
                    {
                        bool corner = edge == 1 && rim < 8 || rim == 1 && edge < 10;
                        Dot(x, y, Math.Min(edge, rim) == 0 ? Ink : corner ? 0xe8aa61 : 0x865657);
                    }
                }
            return _pixels;
        }

        private void Dot(int x, int y, int rgb)
        {
            if ((uint)x >= W || (uint)y >= H)
                return;
            int i = (y * W + x) * 3;
            _pixels[i] = (byte)(rgb >> 16);
            _pixels[i + 1] = (byte)(rgb >> 8);
            _pixels[i + 2] = (byte)rgb;
        }

        private void Box(int x, int y, int width, int height, int rgb)
        {
            for (int v = y; v < y + height; v++)
                for (int u = x; u < x + width; u++)
                    Dot(u, v, rgb);
        }

        private void Line(int x, int y, int dx, int dy, int rgb)
        {
            int steps = Math.Max(1, Math.Max(Math.Abs(dx - x), Math.Abs(dy - y)));
            for (int i = 0; i <= steps; i++)
                Dot(x + (dx - x) * i / steps, y + (dy - y) * i / steps, rgb);
        }

        private void Oval(int x, int y, int rx, int ry, int rgb)
        {
            for (int j = -ry; j <= ry; j++)
            {
                int r = (int)Math.Round(rx * Math.Sqrt(1 - 1.0 * j * j / (ry * ry)));
                Box(x - r, y + j, r * 2 + 1, 1, rgb);
            }
        }

        private static int Tint(int a, int b, int pct)
        {
            int n = Math.Clamp(pct, 0, 100);
            return (((a >> 16) * (100 - n) + (b >> 16) * n) / 100 << 16)
                | ((((a >> 8) & 255) * (100 - n) + ((b >> 8) & 255) * n) / 100 << 8)
                | ((a & 255) * (100 - n) + (b & 255) * n) / 100;
        }

        private static int Fleck(int x, int y)
        {
            uint n = unchecked((uint)(x * 19349663 ^ y * 73856093));
            n = unchecked((n ^ (n >> 16)) * 0x7feb352d);
            return (int)((n ^ (n >> 15)) % 100);
        }

        private void Glow(int x, int y, int radius, int tint, int strength)
        {
            for (int v = Math.Max(0, y - radius); v < Math.Min(y + radius, H); v++)
                for (int u = Math.Max(0, x - radius); u < Math.Min(x + radius, W); u++)
                {
                    int d = (u - x) * (u - x) + (v - y) * (v - y);
                    if (d >= radius * radius)
                        continue;
                    int i = (v * W + u) * 3;
                    int rgb = _pixels[i] << 16 | _pixels[i + 1] << 8 | _pixels[i + 2];
                    int f = 100 - 100 * d / (radius * radius);
                    Dot(u, v, Tint(rgb, tint, strength * f * f / 10000));
                }
        }

        private void Valley()
        {
            bool night = scene is WageScene.Stand or WageScene.Purse;
            var (light, sky, horizon, river) = scene switch
            {
                WageScene.Purse => (64, 0x121638, 0xb78bd1, 0x334880),
                WageScene.Boats => (119, 0x476b96, 0xffdda0, 0x357688),
                WageScene.Stand => (108, 0x2a2157, 0xf48274, 0x514160),
                WageScene.Orchard => (56, 0x5695ad, 0xffe798, 0x498376),
                _ => (67, 0x694582, 0xff995a, 0x6c4970),
            };
            for (int y = 0; y <= 38; y++)
                Box(0, y, W, 1, Tint(sky, horizon, y * 4));
            for (int i = 0; i < 64; i++)
            {
                int x = i * 19 % W, y = 2 + Fleck(i, 3) % 23;
                if (night && y < 13)
                    Dot(x, y, Tint(sky, Sun, 25 + i));
                else
                    Box(x, y, 4 + i % 22, 1, Tint(sky, horizon, y * 4 + (i % 2 == 0 ? 12 : -18)));
            }
            int disc = night ? 12 : 18;
            Glow(light, disc, 34, night ? 0xfbdbee : 0xffba62, night ? 40 : 72);
            Oval(light, disc, 6, 6, night ? 0xfff0dc : Sun);
            Box(light - 15, disc + 3, 19, 1, Tint(horizon, Sun, 36));
            for (int x = 0; x < W; x++)
            {
                int h = Math.Abs(x - light);
                for (int z = 0; z < 3; z++)
                {
                    int ridge = 26 + z * 5 - Math.Min(10, h / 5) + (int)(Math.Sin(x * 0.16 + z * 2) * 4
                        + Math.Cos(x * 0.42 + z) * 1.5) - Fleck(x, z) % 2;
                    int stone = Tint(horizon, night ? 0x1c2243 : 0x1b3851, 44 + 26 * z);
                    for (int y = ridge; y < 38; y++)
                        Dot(x, y, Tint(stone, horizon, Math.Min(61, (y - ridge) * (7 - z * 2))));
                }
                int bank = 36 - Fleck(x, 22) % 3;
                Box(x, bank, 1, 38 - bank, Tint(river, Ink, 54));
                if (Fleck(x, 1) > 90)
                    Dot(x, 36, night ? Honey : horizon);
            }
            int tower = scene switch
            {
                WageScene.Boats => 87,
                WageScene.Ferry => 44,
                WageScene.Stand => 126,
                _ => 109,
            };
            Box(tower - 3, 22, 7, 13, Plum);
            for (int i = 0; i < 3; i++)
            {
                int y = 21 + i * 4;
                Box(tower - 3 - i, y, 7 + 2 * i, 2, Ink);
                Box(tower - 2, y - 1, 5, 1, Ink);
                Dot(tower - 4 - i, y - 1, Ink);
                Dot(tower + 4 + i, y - 1, Ink);
                Dot(tower - 2, y + 2, Honey);
                Dot(tower, y + 2, Honey);
            }
            Line(tower, 17, tower, 21, Ink);
            for (int i = 0; i < 4; i++)
            {
                int x = light + (tower > light ? 1 : -1) * (15 + i * 5);
                int y = 12 + (i - 1) * (i - 1) + i % 2;
                Line(x, y, x + 1, y + 1, Plum);
                Line(x + 1, y + 1, x + 3, y, Plum);
            }
            for (int y = 38; y < H; y++)
            {
                int blue = Tint(river, Ink, (y - 38) + 6);
                Box(0, y, W, 1, blue);
                for (int x = 0; x < W; x += 4)
                {
                    int value = Fleck(x, y);
                    bool shine = Math.Abs(x - light) <= 3 + value % 12;
                    if (value > 50 || shine)
                        Box(x + value % 4, y, 1 + value % 6, 1,
                            Tint(blue, shine ? Sun : horizon, shine ? 28 + value % 72 : value % 38));
                }
            }
        }

        private void Lantern(int x, int y, int height)
        {
            Box(x, y - height, 1, height, Ink);
            Box(x - 2, y - 6, 5, 13, Ink);
            Oval(x, y, 4, 5, 0xe33b26);
            Box(x - 2, y - 4, 5, 9, Honey);
            Box(x - 1, y - 3, 3, 7, Sun);
            Box(x - 3, y - 2, 7, 1, 0xf47b2e);
            Box(x - 3, y + 2, 7, 1, 0xf47b2e);
            Box(x, y + 7, 1, 4, 0xc4372d);
            Glow(x, y, 21, 0xff8929, 43);
            Box(x, y - 1, 1, 3, Sun);
        }

        // Both travellers keep the same coat colours in each scene.
        private void Traveller(int x, int y, bool companion, bool left = false)
        {
            int d = left ? -1 : 1;
            int coat = companion ? 0xa23933 : 0x1c606c;
            int seam = companion ? 0xff8350 : 0x70c2a0;
            Oval(x, y, 8, 2, Plum);
            Box(x - 4, y - 4, 9, 5, Ink);
            Box(x - 1, y - 1, 3, 2, Plum);
            Box(x - 4, y - 13, 9, 11, Ink);
            Box(x - 5, y - 7, 11, 5, Ink);
            Box(x - 3, y - 12, 7, 9, coat);
            Box(x - 4, y - 6, 9, 3, coat);
            Box(x - d * 3, y - 11, 1, 8, Tint(Ink, coat, 45));
            Line(x - d * 3, y - 12, x + d * 2, y - 8, seam);
            Box(x - 4, y - 8, 9, 1, Ink);
            Line(x + d, y - 5, x + d * 5, y - 5, Ink);
            Box(x + 3 * d - 1, y - 12, 3, 7, coat);
            Box(x + 4 * d, y - 12, 1, 6, seam);
            Box(x + d * 5, y - 7, 1, 2, Honey);
            Box(x - 3, y - 19, 7, 7, Ink);
            Box(x - 2, y - 20, 5, 3, Ink);
            Box(x - 1, y - 22, 3, 2, Ink);
            Box(x - 1, y - 20, 3, 1, Honey);
            Box(x + d * 2 - 1, y - 16, 3, 4, 0xe2884f);
            Line(x + d * 3, y - 16, x + d * 3, y - 14, Sun);
            Dot(x + d * 2, y - 15, Plum);
            if (!companion)
            {
                Box(x - 6, y - 17, 13, 2, Ink);
                Box(x - 4, y - 18, 9, 1, Ink);
                Box(x - 3, y - 18, 7, 1, 0x7e674e);
                Line(x, y - 12, x - 7 * d, y - 9, Honey);
            }
            else
            {
                Box(x - 3, y - 18, 7, 1, 0xdf4829);
                Line(x - d * 2, y - 17, x - d * 6, y - 14, 0xd94936);
            }
        }

        private void Basket(int x, int y)
        {
            Oval(x, y, 11, 2, Plum);
            Box(x - 8, y - 8, 17, 8, Ink);
            for (int i = 0; i < 7; i++)
            {
                int u = x - 6 + i * 2, v = y - 9 - i * (6 - i) / 3;
                Oval(u, v, 2, 2, 0xc23a1f);
                Box(u - 1, v - 1, 3, 2, i % 2 == 0 ? 0xff7821 : Honey);
                Dot(u, v - 2, 0x545327);
                Dot(u - 1, v - 1, Sun);
            }
            Box(x - 9, y - 8, 19, 2, 0x693539);
            Box(x - 9, y - 8, 18, 1, Honey);
            for (int j = 0; j < 5; j++)
                for (int i = -7; i <= 7; i++)
                    Dot(x + i, y - 6 + j, (i + j + 7) % 3 == 0 ? 0x894039 : i < 1 ? 0xdf8242 : 0xab5741);
        }

        private void Tavern()
        {
            foreach (int x in new[] { 0, 122 })
            {
                Box(x, 0, 34, 65, Ink);
                Box(x + 4, 5, 26, 46, 0x7f3431);
                for (int i = 0; i < 4; i++)
                    for (int j = 0; j < 7; j++)
                        Box(x + i * 6 + 5, j * 7 + 6, 4, 4, Tint(0xffce63, 0xa13b27, 14 * j));
                Box(x + 2, 0, 1, 55, 0xbb5635);
                Box(x + 31, 0, 1, 52, 0xb55a36);
            }
            Box(0, 0, W, 7, Ink);
            Box(0, 7, W, 1, 0x6c3440);
            Box(0, 44, W, 2, Ink);
            Box(0, 43, W, 1, 0x9d5647);
            for (int x = 34; x < 123; x += 10)
                Box(x, 46, 2, 8, Ink);
            Box(0, 50, W, 12, 0x48263a);
            Lantern(34, 24, 21);
            Lantern(121, 23, 17);
            // Foreground walnut counter, cast shadows and a small bronze cup.
            for (int y = 56; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int knot = Fleck(x / 8, y);
                    int slat = (y + x / 23) % 12;
                    int shade = Tint(0x482033, 0xae4e2c, knot / 3 + (H - y));
                    Dot(x, y, slat == 0 ? 0x2f1928 : slat == 1 ? 0xc66c37 : shade);
                }
            Glow(87, 64, 40, 0xffb140, 48);
            Traveller(79, 54, false);
            Traveller(100, 54, true, true);
            Oval(130, 70, 16, 4, Plum);
            Oval(127, 66, 9, 4, Ink);
            Box(118, 59, 19, 8, Ink);
            Oval(127, 59, 10, 4, Honey);
            Oval(127, 59, 8, 3, Plum);
            Box(119, 61, 2, 5, 0xde7231);
            Box(123, 58, 5, 1, 0xc97639);
            Oval(51, 78, 27, 5, 0x321829);
            Oval(49, 66, 19, 14, Ink);
            Oval(50, 64, 17, 13, 0x15404d);
            Oval(52, 62, 15, 10, 0x246064);
            Oval(60, 61, 6, 7, 0x428879);
            Line(48, 55, 36, 68, Ink);
            Line(50, 55, 46, 70, 0x143645);
            Line(55, 55, 60, 63, 0x164752);
            for (int i = 0; i < 5; i++)
            {
                int lip = 45 + i % 2 * 2;
                Box(39 + i * 4, lip, 5, 10, i % 2 == 0 ? 0x236064 : 0x194851);
                Box(40 + i * 4, lip, 4, 1, 0x73a882);
            }
            Box(39, 51, 23, 3, Plum);
            Box(39, 51, 23, 1, Honey);
            Oval(51, 52, 3, 2, 0xc36735);
            Line(49, 51, 53, 52, Sun);
            Line(55, 53, 68, 64, Honey);
            Line(68, 64, 71, 75, 0xcb672d);
            Box(69, 73, 5, 5, 0xcf3720);
            Box(69, 73, 5, 1, Honey);
            // A single square-holed coin remains.
            Oval(95, 76, 12, 5, Plum);
            Oval(93, 74, 11, 6, 0xa5401e);
            Oval(93, 72, 11, 6, Honey);
            Oval(93, 72, 9, 5, 0xe88725);
            Box(84, 70, 4, 1, Sun);
            Box(89, 70, 8, 5, Sun);
            Box(90, 70, 6, 4, 0x6c3226);
            Box(90, 70, 6, 1, 0x351e2a);
            Glow(88, 69, 12, Sun, 21);
        }

        private void Landing(bool ferry)
        {
            int mast = ferry ? 105 : 48;
            // Bow rises above the curved planking. Ribs on the sail follow its belly.
            Box(mast - 1, 10, 3, 52, Ink);
            Box(mast, 11, 1, 48, 0xbd6539);
            Line(mast, 15, mast + 37, 56, Plum);
            Line(mast, 15, mast - 29, 55, Plum);
            for (int i = 0; i < 32; i++)
            {
                int wind = i * (32 - i) / 54;
                int x = mast - 4 - i / 5 + wind;
                int span = 15 + i / 3;
                Box(x, 15 + i, span, 1, i % 6 == 1 ? 0x9c5842 : Tint(Sun, 0xc77043, 14 + i));
                Box(x + span - 4, 15 + i, 3, 1, i % 6 == 1 ? Plum : Honey);
                Dot(x, 15 + i, Ink);
            }
            Line(mast - 6, 14, mast + 13, 14, Plum);
            Line(mast - 11, 47, mast + 16, 47, Plum);
            for (int x = -12; x <= 0; x++)
                Box(mast + x, 9 + x * x / 55, 1, 4, 0xc7322e);
            int baseY = ferry ? 56 : 59;
            for (int i = -45; i <= 46; i++)
            {
                int y = baseY - i * i / 182;
                int x = mast + i;
                Box(x, y, 1, 2 + Math.Min(10, 46 - Math.Abs(i)), Ink);
                Dot(x, y, Honey);
                if (Math.Abs(i) < 42)
                    Box(x, y + 2, 1, 2, 0x9e4e35);
                if (Math.Abs(i) < 37)
                    Box(x, y + 5, 1, 2, 0x633544);
                if (Math.Abs(i) < 28 && i % 7 == 0)
                    Box(x, y + 1, 1, 8, Ink);
                if (i % 5 == 0)
                    Box(x, y + 13 + Fleck(i, 4) % 6, 6, 1, 0x382640);
            }
            if (ferry)
                Basket(122, 54);
            else
                Traveller(24, 56, true);
            for (int y = 61; y < H; y++)
            {
                int edge = (y - 61) * 3;
                int start = ferry ? 0 : Math.Max(0, 69 - edge);
                int end = ferry ? Math.Min(W, 81 + edge) : W;
                for (int x = start; x < end; x++)
                {
                    int board = (x + y / 2) % 13;
                    int colour = Tint(0xcc7643, Plum, (y - 61) * 2 + Fleck(x, y / 7) / 3);
                    Dot(x, y, board == 0 ? Ink : board == 1 ? 0xffab55 : colour);
                }
            }
            foreach (int x in new[] { 10, 79, 145 })
            {
                int y = x == 79 ? 68 : 88;
                Box(x - 3, y - 16, 7, 18, Ink);
                Box(x - 2, y - 15, 2, 17, 0x8b4940);
                Oval(x, y - 16, 4, 2, 0xd38955);
                Box(x - 4, y - 9, 9, 1, Honey);
                Box(x - 4, y - 7, 9, 1, 0xd37036);
            }
            if (ferry)
            {
                Box(12, 0, 5, 73, Ink);
                Line(17, 2, 42, 2, Ink);
                Lantern(30, 22, 20);
                Traveller(38, 69, true);
                Traveller(62, 73, false, true);
                Basket(31, 82);
                Basket(49, 86);
                Basket(90, 79);
                Basket(110, 86);
            }
            else
            {
                Traveller(60, 73, false, true);
                Box(41, 57, 7, 4, Plum);
                Box(41, 57, 7, 2, 0xda9857);
                Line(55, 65, 42, 56, 0xbf723c);
                Line(55, 64, 42, 55, Sun);
                Line(45, 55, 40, 60, Ink);
                Line(46, 55, 41, 60, Ink);
                for (int y = 0; y < 4; y++)
                {
                    Line(76, 73 + y, 118, 80 + y, y == 0 ? Honey : Ink);
                    Line(88, 70 + y, 132, 76 + y, y == 0 ? Sun : Plum);
                }
                for (int i = 0; i < 6; i++)
                {
                    Oval(126, 85 - i, 10, 3, 0xb76132);
                    Oval(126, 85 - i, 7, 2, Plum);
                }
                Box(120, 78, 9, 1, Honey);
            }
            Foliage(ferry ? 2 : 151, 10, false);
        }

        private void Foliage(int x, int y, bool fruit)
        {
            for (int i = 0; i < 120; i++)
            {
                int u = Fleck(i + x, 7) % 49 - 24;
                int v = Fleck(i, y) % 27 - 13;
                if (u * u + v * v * 3 > 590)
                    continue;
                int side = Fleck(i, x) / 4 - v * 3;
                int green = Tint(0x183432, 0x84a442, 20 + side);
                int red = Tint(0x4a1d37, 0xeb6a34, 30 + side);
                int colour = fruit ? green : red;
                Box(x + u, y + v, 6, 4, colour);
                Box(x + u + 1, y + v - 2, 3, 2, colour);
                if (side > 15)
                    Box(x + u, y + v, 4, 1, Tint(colour, Honey, 56));
            }
            if (!fruit)
                return;
            for (int i = 0; i < 10; i++)
            {
                int a = x + i * 4 - 17, b = y + Fleck(i, x) % 17 - 6;
                Oval(a, b, 2, 2, 0xbf3920);
                Box(a - 1, b - 1, 3, 2, 0xff8628);
                Dot(a - 1, b - 1, Sun);
                Box(a - 1, b - 2, 3, 1, 0x203726);
            }
        }

        private void Tree(int x, int foot, bool fruit)
        {
            Box(x, foot - 32, 6, 33, Ink);
            Box(x + 1, foot - 22, 2, 22, 0x653639);
            for (int i = 0; i < 3; i++)
            {
                Line(x, foot - 7 - i, x - 14, foot - 31 - i, Ink);
                Line(x + 2, foot - 10 - i, x + 17, foot - 34 - i, Ink);
            }
            Foliage(x, foot - 35, fruit);
            Foliage(x - 12, foot - 27, fruit);
        }

        private void Garden(bool fruit)
        {
            int path = fruit ? 68 : 79;
            for (int y = 41; y < H; y++)
            {
                int turn = path + (int)(Math.Sin(y * 0.15) * 10);
                for (int x = 0; x < W; x++)
                {
                    int shade = (y - 41) + Fleck(x / 4, y) / 3;
                    bool lane = Math.Abs(x - turn) < (y - 36) / 2;
                    int field = fruit ? 0xb4af43 : 0xbd6642;
                    int colour = Tint(lane ? 0xffc376 : field, lane ? 0x753747 : 0x242139, shade);
                    Dot(x, y, colour);
                }
            }
            for (int i = 0; i < 3; i++)
            {
                int x = fruit ? 73 + 13 * i : 87 + 14 * i;
                Box(x, 37, 12, 6, 0x75424a);
                Box(x - 1, 36, 14, 2, Ink);
                Box(x + 1, 34, 10, 2, Plum);
                Box(x + 2, 39, 3, 2, Honey);
                Dot(x + 7, 40, Honey);
            }
            if (fruit)
            {
                // Rows of more distant trees shrink towards the river.
                for (int i = 0; i < 6; i++)
                {
                    int x = 88 + i * 7, y = 47 + i * 2;
                    Box(x - 1, y - 6, 2, 7, Plum);
                    Oval(x, y, 4 + i, 1 + i / 3, 0x586236);
                    Oval(x - 1, y - 7, 5 + i, 4 + i / 2, 0x3a5436);
                    Oval(x - 3, y - 8, 4 + i, 3 + i / 2, 0x737c32);
                    Box(x - 3, y - 8, 2, 2, Honey);
                    Box(x + 2, y - 7, 2, 2, 0xf76b1b);
                }
                Tree(128, 57, true);
                Tree(11, 70, true);
                Tree(144, 79, true);
                Line(0, 8, 30, 17, Ink);
                Foliage(13, 7, true);
                Glow(61, 38, 39, Honey, 36);
            }
            else
            {
                Tree(146, 63, false);
                House();
            }
            // Slatted fence leaves the bend in the road open.
            for (int x = 0; x < W; x++)
            {
                if (x > 43 && x < 99)
                    continue;
                int y = x < 50 ? 58 + x / 4 : 68 - (x - 99) / 6;
                if (x % 9 < 3)
                    Box(x, y - 4, 1, 17, Ink);
                Box(x, y, 1, 3, Plum);
                Box(x, y + 6, 1, 3, Ink);
                Dot(x, y, Honey);
            }
            if (!fruit)
                Traveller(66, 70, false);
            Traveller(84, 73, true, true);
            if (fruit)
            {
                Basket(104, 75);
                Basket(116, 83);
                Basket(95, 85);
            }
            else
            {
                Box(111, 45, 3, 24, Ink);
                Box(111, 45, 1, 24, 0xb8714c);
                Box(103, 46, 13, 2, Plum);
                Box(103, 45, 13, 1, Honey);
                Line(107, 48, 111, 52, Ink);
                Lantern(105, 58, 8);
            }
            Foliage(2, 95, fruit);
            Foliage(153, 96, fruit);
            for (int i = 0; i < 30; i++)
            {
                int x = 38 + Fleck(i, 4) % 55;
                int y = 76 + Fleck(i, 5) % 16;
                Box(x, y, 2, 1, i % 2 == 0 ? Honey : 0x953236);
            }
        }

        private void House()
        {
            Box(0, 23, 68, 37, Ink);
            for (int x = 2; x < 67; x++)
            {
                int y = 30 + x / 8;
                Box(x, y, 1, 23, 0x813732);
                Box(x, y + 20, 1, 4, Plum);
                if (x % 14 > 2)
                {
                    Box(x, y + 2, 1, 16, Ink);
                    if (x % 14 is not (3 or 8 or 13))
                        Box(x, y + 4, 1, 11, x % 14 == 9 ? 0xff8f2d : Honey);
                    Dot(x, y + 7, Plum);
                    Dot(x, y + 11, Plum);
                }
                else
                    Dot(x, y + 18, Honey);
            }
            for (int i = 0; i < 18; i++)
            {
                int corner = 53 + i * 3 / 2;
                for (int x = 0; x < corner; x++)
                {
                    int curl = Math.Max(0, 19 - (corner - x));
                    int y = 9 + i + x / 8 - curl * curl / 38;
                    int tile = ((x + i) % 5) switch { 0 => 0xa27571, 1 => Ink, _ => 0x414164 };
                    Box(x, y, 1, 4, i == 0 || i > 14 ? Ink : tile);
                    if (i == 17)
                    {
                        Dot(x, y, Honey);
                        if (x % 4 == 0)
                            Dot(x, y + 2, 0xde6740);
                    }
                }
            }
            for (int i = 0; i < 3; i++)
            {
                Box(40 - i * 2, 58 + i * 2, 18 + i * 4, 3, Plum);
                Box(40 - i * 2, 58 + i * 2, 18 + i * 4, 1, 0xc76c47);
            }
            Lantern(64, 45, 13);
            Glow(43, 47, 25, 0xff8a2d, 43);
        }
    }
}
