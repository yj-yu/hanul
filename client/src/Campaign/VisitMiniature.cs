using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public enum VisitScene { Bundles, Ferry, Reunion, Empty }

/// <summary>Four views of the same crossing. One cached print per page and one moving boat.</summary>
public partial class VisitMiniature : Control
{
    private const int Width = 156, Height = 94;
    private static readonly ImageTexture?[] Pages = new ImageTexture?[Enum.GetValues<VisitScene>().Length];
    private static ImageTexture? _boat;
    private VisitScene _scene;
    private double _elapsed;
    private int _frame;

    public VisitScene Scene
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

    public override void _EnterTree() => GameOptions.GraphicsQualityChanged += UpdateMotion;

    public override void _Ready()
    {
        Size = CustomMinimumSize = new Vector2(Width, Height);
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.Nearest;
        UpdateMotion();
    }

    public override void _ExitTree() => GameOptions.GraphicsQualityChanged -= UpdateMotion;

    private void UpdateMotion()
    {
        SetProcess(!GameOptions.LowGraphics && !UiFx.Still);
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (UiFx.Still || !IsVisibleInTree())
            return;
        _elapsed += delta;
        if (_elapsed < 0.125)
            return;
        _elapsed %= 0.125;
        _frame = (_frame + 1) % 64;
        QueueRedraw();
    }

    public override void _Draw()
    {
        bool still = UiFx.Still || GameOptions.LowGraphics;
        DrawTexture(Pages[(int)_scene] ??= Texture(new Print().Paint(_scene)), Vector2.Zero);
        if (_scene == VisitScene.Ferry)
        {
            int lift = still ? 0 : Mathf.RoundToInt(Mathf.Sin(_frame * Mathf.Tau / 32));
            DrawTexture(_boat ??= Texture(new Print().Boat()), new Vector2(0, lift));
        }
        if (still)
            return;

        // Dust in the dawn light, a wake, fireflies or rain. Motion never advances the world.
        for (int i = 0; i < (_scene == VisitScene.Empty ? 26 : 9); ++i)
        {
            float t = ((_frame + i * 23) % 64) / 64f;
            float pulse = Mathf.Sin(t * Mathf.Pi);
            int sway = Mathf.RoundToInt(3 * Mathf.Sin(t * Mathf.Tau + i));
            switch (_scene)
            {
                case VisitScene.Bundles:
                    DrawRect(new Rect2(36 + i * 11 + sway, 16 + i * 7 % 18 + (int)(26 * t), 1, 1),
                        new Color(1, 1, 0.75f, 0.7f * pulse));
                    break;
                case VisitScene.Ferry:
                    DrawRect(new Rect2(38 + i * 13 - (int)(t * 24), 73 + i * 3 % 9, 2 + i % 6, 1),
                        new Color(0.93f, 1, 0.95f, 0.83f * pulse));
                    break;
                case VisitScene.Reunion:
                    int x = 15 + i * 14 + sway, y = 43 + i * 11 % 33 - (int)(t * 15);
                    DrawRect(new Rect2(x - 1, y - 1, 3, 3), new Color(0.64f, 1, 0.29f, 0.2f * pulse));
                    DrawRect(new Rect2(x, y, 1, 1), new Color(1, 1, 0.6f, pulse));
                    break;
                case VisitScene.Empty:
                    float fall = t * 5 % 1;
                    DrawLine(new Vector2(23 + i * 23 % 128, 4 + i * 11 % 6 * 12) + new Vector2(-7, 16) * fall,
                        new Vector2(21 + i * 23 % 128, 9 + i * 11 % 6 * 12) + new Vector2(-7, 16) * fall,
                        new Color(0.76f, 0.91f, 1, 0.5f * Mathf.Sin(fall * Mathf.Pi)));
                    break;
            }
        }
    }

    private static ImageTexture Texture(byte[] data)
    {
        using var image = Image.CreateFromData(Width, Height, false, Image.Format.Rgba8, data);
        return ImageTexture.CreateFromImage(image);
    }

    // Draw on a small integer grid. Both edges of a span are inclusive.
    private sealed class Print
    {
        private const int Ink = 0x111328, Berry = 0x57243d, Sand = 0xffc270, Paper = 0xfff4c6;
        private readonly byte[] _canvas = new byte[Width * Height * 4];

        public byte[] Paint(VisitScene scene)
        {
            switch (scene)
            {
                case VisitScene.Bundles: Bundles(); break;
                case VisitScene.Ferry: Ferry(); break;
                case VisitScene.Reunion: Reunion(); break;
                case VisitScene.Empty: Empty(); break;
            }

            // Ink and fine brass corners, matching the earlier letter pages.
            for (int y = 0; y < Height; ++y)
            {
                int v = Math.Min(y, Height - 1 - y);
                for (int x = 0; x < Width; ++x)
                {
                    int u = Math.Min(x, Width - 1 - x);
                    if (Math.Min(u, v) == 0) Dot(x, y, Ink);
                    else if (Math.Min(u, v) == 1) Dot(x, y, u + v < 11 ? 0xe8aa61 : 0x865657);
                    else if (u + v == 6 && u * v >= 8) Dot(x, y, Sand);
                }
            }
            return _canvas;
        }

        private void Dot(int x, int y, int c)
        {
            if ((uint)x >= Width || (uint)y >= Height)
                return;
            int i = (x + y * Width) * 4;
            _canvas[i] = (byte)(c >> 16);
            _canvas[i + 1] = (byte)(c >> 8);
            _canvas[i + 2] = (byte)c;
            _canvas[i + 3] = 255;
        }

        private void Box(int left, int top, int right, int bottom, int c)
        {
            for (int y = top; y <= bottom; ++y)
                for (int x = left; x <= right; ++x)
                    Dot(x, y, c);
        }

        private void Stroke(int x, int y, int x2, int y2, int c)
        {
            int n = Math.Max(1, Math.Max(Math.Abs(x2 - x), Math.Abs(y2 - y)));
            for (int i = 0; i <= n; ++i)
                Dot(x + (x2 - x) * i / n, y + (y2 - y) * i / n, c);
        }

        private void Oval(int x, int y, int w, int h, int c)
        {
            for (int i = -h; i <= h; ++i)
            {
                int r = (int)Math.Round(w * Math.Sqrt(1.0 - (double)(i * i) / (h * h)));
                Box(x - r, y + i, x + r, y + i, c);
            }
        }

        private void Shape(int c, params int[] xy)
        {
            int top = Height, bottom = 0;
            for (int i = 1; i < xy.Length; i += 2)
            {
                top = Math.Min(top, xy[i]);
                bottom = Math.Max(bottom, xy[i]);
            }
            Span<int> cuts = stackalloc int[xy.Length / 2];
            for (int y = top; y < bottom; ++y)
            {
                int n = 0;
                for (int p = 0, q = xy.Length - 2; p < xy.Length; q = p, p += 2)
                {
                    int a = xy[q + 1], b = xy[p + 1];
                    if ((a > y) != (b > y))
                        cuts[n++] = xy[q] + (y - a) * (xy[p] - xy[q]) / (b - a);
                }
                cuts[..n].Sort();
                for (int i = 0; i + 1 < n; i += 2)
                    Box(cuts[i], y, cuts[i + 1], y, c);
            }
        }

        private static int Mix(int a, int b, int ratio)
        {
            ratio = Math.Clamp(ratio, 0, 100);
            int Byte(int n) => (((a >> n) & 255) * (100 - ratio) + ((b >> n) & 255) * ratio) / 100;
            return Byte(16) << 16 | Byte(8) << 8 | Byte(0);
        }

        private static int Grain(int x, int y)
        {
            uint hash = unchecked((uint)(x * 9571457 ^ y * 131033111));
            hash = unchecked((hash ^ (hash >> 13)) * 0x61c88647U);
            return (int)((hash ^ (hash >> 16)) % 100);
        }

        private void Glow(int cx, int cy, int r, int c, int strength)
        {
            for (int y = Math.Max(0, cy - r); y < Math.Min(Height, cy + r); ++y)
            {
                for (int x = Math.Max(0, cx - r); x < Math.Min(Width, cx + r); ++x)
                {
                    int k = 100 - ((x - cx) * (x - cx) + (y - cy) * (y - cy)) * 100 / (r * r);
                    if (k <= 0) continue;
                    int i = (x + y * Width) * 4;
                    int old = _canvas[i] << 16 | _canvas[i + 1] << 8 | _canvas[i + 2];
                    Dot(x, y, Mix(old, c, k * k * strength / 10000));
                }
            }
        }

        private void Valley(VisitScene scene, int sun)
        {
            (int high, int low, int far, int near) = scene switch
            {
                VisitScene.Bundles => (0x715981, 0xffde8f, 0xc57870, 0x353558),
                VisitScene.Ferry => (0x508caa, 0xfff6bf, 0x78b2aa, 0x174655),
                VisitScene.Reunion => (0x192259, 0xf59d9c, 0x935b8e, 0x293962),
                _ => (0x122339, 0x9dbaca, 0x5c829d, 0x17354c)
            };
            bool dark = scene == VisitScene.Reunion;
            for (int y = 0; y < 48; ++y)
            {
                int color = Mix(high, low, y * 3);
                Box(0, y, 155, y, color);
                for (int j = 0; j < 4; ++j)
                {
                    int x = Grain(y, j) * 19 % Width;
                    if (dark && y < 25) Dot(x, y, Mix(color, Paper, 20 + x % 65));
                    else Box(x, y, x + Grain(j, y) / 4, y, Mix(color, low, Grain(y, j) / 4));
                }
            }
            if (scene != VisitScene.Empty)
            {
                int y = dark ? 18 : 21;
                Glow(sun, y, 40, dark ? 0x83afff : Sand, dark ? 54 : 74);
                Oval(sun, y, 9, 9, dark ? 0xeafaff : 0xffffdb);
                Box(sun + 3, y + 5, sun + 26, y + 5, Mix(low, Paper, 50));
                Box(sun - 21, y + 7, sun - 1, y + 7, Mix(low, Paper, 55));
            }
            for (int z = 0; z < 4; ++z)
            {
                int rock = Mix(far, near, z * 33);
                for (int x = 0; x < Width; ++x)
                {
                    double phase = x * 0.087 + 2.6 * z;
                    int ridge = 31 + z * 5 - Math.Min(21, Math.Abs(x - sun) / 3)
                        + (int)(Math.Sin(phase) * 3 + Math.Sin(phase * 2.4) * 2) - Grain(x, z) % 2;
                    for (int y = ridge; y <= 47; ++y)
                    {
                        int mist = Math.Min(62, (y - ridge) * (7 - z) + Grain(x, y) / 17);
                        Dot(x, y, Mix(rock, low, mist));
                    }
                }
            }
        }

        private void Water(int shine, int sky, int baseColor)
        {
            for (int y = 42; y < Height; ++y)
            {
                int c = Mix(sky, baseColor, 32 + (y - 42) * 2);
                Box(0, y, 155, y, c);
                for (int i = 0; i < 12; i++)
                {
                    int x = (Grain(i, y) * 17 + y * 3) % Width;
                    Box(x, y, x + i % 9, y, Mix(c, (i % 2 == 0 ? sky : Ink), Grain(i, y) / 3));
                }
                int drift = Grain(y, 9) % 13 - 6;
                int length = 1 + Grain(y, 2) % 10 + (y - 42) / 8;
                Box(shine + drift - length, y, shine + drift + length, y, Mix(c, sky, Grain(y, 4)));
            }
        }

        // Tiled eaves curve upward at the corners.
        private void Hanok(int x, int floor, int w, int tiles, int glow)
        {
            int h = w / 2;
            Box(x - w + 4, floor - h, x + w - 4, floor, Mix(tiles, Berry, 30));
            for (int i = 5; i < w * 2 - 5; i += 3)
                Box(x - w + i, floor - h + 1, x - w + i + 1, floor - 2, Mix(glow, tiles, i % 4 * 13));
            Box(x - w + 1, floor, x + w - 1, floor + 1, tiles);
            for (int i = -w; i <= w; ++i)
            {
                int y = floor - h - i * i * 3 / (w * w);
                int top = y - 1 - (w - Math.Abs(i)) / 2;
                Box(x + i, top, x + i, y, tiles);
                Dot(x + i, top, Mix(tiles, glow, 29));
                if ((i & 1) == 0) Dot(x + i, y + 1, Mix(tiles, glow, 38));
            }
            Box(x - w / 2, floor - w + 1, x + w / 2, floor - w + 2, tiles);
        }

        private void Lamp(int x, int y)
        {
            Glow(x, y, 18, 0xfc6532, 49);
            Box(x - 2, y - 6, x + 2, y + 6, Ink);
            Box(x, y + 7, x, y + 10, 0xff5927);
            Oval(x, y, 4, 5, 0xf13e24);
            Box(x - 3, y - 3, x + 3, y + 3, 0xff8d37);
            Box(x - 1, y - 4, x + 1, y + 4, 0xfff1aa);
            Box(x - 4, y, x + 4, y, 0xfb6429);
            Glow(x, y, 9, Sand, 36);
        }

        private void Parcel(int x, int y, bool red)
        {
            (int baseColor, int mid, int light, int edge) = red
                ? (0x611941, 0xb52b51, 0xef5648, 0xffab64)
                : (0x132f50, 0x136377, 0x1fa493, 0x91e7b3);
            void Fold(int color, params int[] points)
            {
                for (int i = 0; i < points.Length; i += 2)
                {
                    points[i] += x;
                    points[i + 1] += y;
                }
                Shape(color, points);
            }
            Oval(x, y + 1, 28, 4, 0x37192f);
            Fold(Ink, -24,0, -25,-11, -19,-19, -6,-24, 5,-24, 20,-18, 25,-12, 24,-2, 16,2, -14,3);
            Fold(baseColor, -23,0, -24,-11, -18,-18, -6,-23, 5,-23, 20,-17, 23,-11, 23,-3, 16,1, -14,2);
            Fold(mid, -22,-4, -22,-13, -13,-20, -1,-23, 16,-18, 22,-12, 22,-8, 13,-4, -9,0);
            Fold(light, -22,-13, -17,-18, 1,-23, 16,-18, 21,-13, 9,-9, -5,-14, -16,-10);
            Fold(edge, -21,-14, -16,-19, -2,-23, -7,-20);
            Fold(edge, 5,-23, 16,-19, 21,-14, 16,-17);
            Fold(baseColor, -22,-6, -9,-11, 5,-21, -1,-11, -9,-8);
            Fold(baseColor, 2,-21, 9,-16, 18,-10, 19,-5, 6,-14);
            Fold(light, -13,-3, -11,-9, 2,-21, 8,-16, 10,-6, -6,-3);
            Fold(mid, -11,-3, 2,-20, 9,-7, -8,-3);
            for (int i = -2; i <= 2; ++i)
            {
                Dot(x - 1 + i, y - 10 + Math.Abs(i), edge);
                Dot(x - 1 + i, y - 6 - Math.Abs(i), edge);
            }
            Dot(x - 1, y - 8, Paper);
            // Knotted ends and a gilt cord.
            Fold(Ink, -4,-22, -14,-29, -13,-35, -5,-34, 1,-28, 7,-33, 14,-33, 16,-27, 5,-22);
            Fold(mid, -3,-22, -13,-29, -12,-34, -5,-33, 2,-27, 10,-32, 14,-30, 14,-27, 4,-23);
            Fold(light, -12,-33, -6,-33, 0,-26, -4,-26);
            Fold(light, 3,-25, 8,-31, 13,-32, 13,-29);
            Stroke(x - 12, y - 34, x - 6, y - 34, edge);
            Stroke(x + 5, y - 29, x + 11, y - 33, edge);
            Oval(x, y - 25, 5, 4, baseColor);
            Oval(x - 1, y - 26, 3, 2, light);
            Stroke(x - 2, y - 27, x + 1, y - 27, Paper);
            Stroke(x + 2, y - 21, x + 10, y - 16, Sand);
            Stroke(x + 10, y - 16, x + 11, y - 10, Paper);
            Box(x + 10, y - 10, x + 12, y - 8, 0xff8d29);
            Box(x + 10, y - 7, x + 12, y - 4, Sand);
            Dot(x + 11, y - 9, Paper);
        }

        private void Bundles()
        {
            Valley(VisitScene.Bundles, 78);
            Hanok(39, 41, 16, 0x42344a, 0xffab50);
            Hanok(116, 41, 14, 0x463955, 0xffb454);
            Box(0, 41, 155, 56, 0x754255);
            for (int x = 0; x < Width; x += 6)
                Box(x, 43, x + 3, 47, 0xc16c50);
            Box(0, 41, 155, 41, 0xe5824e);
            Glow(78, 33, 41, 0xff962a, 58);
            // Looking out between the carved brackets of the magistrate's gate.
            for (int i = 0; i < 2; ++i)
            {
                int edge = i * 155, side = 1 - 2 * i;
                for (int x = 0; x < 52; ++x)
                {
                    int post = edge + side * x;
                    if (x < 14)
                    {
                        int wood = x < 8 ? 0x3c1c32 : x == 13 ? 0xff803b : 0x963036;
                        Box(post, 0, post, 53, wood);
                    }
                    int y = 2 + Math.Max(0, 41 - x) / 4;
                    Box(post, 0, post, y, Ink);
                    Dot(post, y, 0xb45e39);
                    if (x < 28) Box(post, y + 1, post, y + 3, x % 5 == 0 ? Sand : 0x287170);
                    if (x < 22) Box(post, 15, post, 16, 0x57263a);
                }
                Stroke(edge + side * 20, 16, edge + side * 20, 26, Ink);
                Lamp(edge + side * 20, 30);
            }
            for (int y = 53; y < Height; ++y)
            {
                Box(0, y, 155, y, Mix(0xdd8543, Berry, (y - 53) * 3));
                for (int i = 0; i < 7; ++i)
                {
                    int x = Grain(y, i) * 7 % Width;
                    Box(x, y, x + i * 3, y, Mix(Berry, Sand, Grain(i, y)));
                }
                if (y % 11 == 0) Box(0, y, 155, y, 0x592336);
            }
            Glow(78, 54, 34, 0xffda6b, 92);
            Parcel(108, 75, true);
            Parcel(49, 80, false);
        }

        private void Leaves(int x, int y, int width, int shade, int leaf, int light)
        {
            for (int i = -width; i <= width; ++i)
            {
                int top = y - (width - Math.Abs(i)) / 3 + Grain(x + i, y) % 4;
                int bottom = y + (width - Math.Abs(i)) / 3 + Grain(y, i) % 4;
                Box(x + i, top, x + i, bottom, shade);
                for (int j = top; j < bottom; j++)
                {
                    int value = Grain(x + i, j) + 10 * (y - j);
                    if (value > 39) Dot(x + i, j, value > 86 ? light : leaf);
                }
            }
        }

        private void Ferry()
        {
            Valley(VisitScene.Ferry, 101);
            Water(101, 0xfff1a8, 0x206477);
            // The far shore at the bend. Ochre rock catches light above blue-green water.
            Shape(0x286367, 155,26, 120,38, 102,43, 78,44, 93,47, 155,52);
            for (int i = 0; i < 7; ++i)
                Leaves(119 + i * 6, 38 - i * 2, 10, 0x245661, 0x498975, 0x91b861);
            Shape(0x234859, 0,18, 29,33, 39,38, 46,43, 70,46, 73,49, 20,53, 0,55);
            Shape(0x557263, 21,32, 43,41, 61,47, 46,46, 31,42);
            Shape(0xdda15b, 36,37, 41,40, 52,44, 58,46, 48,44);
            Hanok(32, 34, 15, 0x15324d, 0xffab55);
            for (int i = 0; i < 6; ++i)
                Leaves(9 * i, 29 + 3 * i, 10, 0x1c474e, 0x267262, 0x81a84c);
            for (int y = 49; y < 56; ++y)
                Box(0, y, 60 - (y - 49) * 7 + Grain(y, 6) % 10, y, Mix(0x214859, 0x769775, (y - 49) * 11));
            // Painted reflection, split into ribbons by the current.
            for (int i = 0; i < 12; ++i)
            {
                int x = Grain(i, 4) % 10;
                Box(40 + i * 2 + x, 71 + i, 124 - i * 3 + x, 71 + i, Mix(0x181d37, 0x357f85, i * 8));
                if (i % 2 == 0) Box(43 + x, 73 + i, 61 + x + i, 73 + i, 0x5fa9a4);
            }
            // White birds over the ridgeline.
            for (int i = 0; i < 3; ++i)
            {
                int x = 61 + i * 10, y = i == 1 ? 10 : 15;
                Stroke(x - 3, y - 2, x, y, 0x335569);
                Stroke(x, y, x + 4, y - 2, 0x335569);
            }
            Reeds(0x132941, 0x3c775b, 0xebb95d);
        }

        private void Reeds(int ink, int green, int tip)
        {
            for (int i = 0; i < 35; ++i)
            {
                int x = i * 7 % 29;
                int dir = i % 2 == 0 ? 1 : -1;
                int foot = (dir == 1 ? 0 : 155) + dir * x;
                int end = foot + dir * (Grain(i, 0) % 19 - 7);
                int y = 59 + x + Grain(i, 2) % 13;
                Stroke(foot, 93, end, y, green);
                Stroke(foot + dir, 93, end, y + 2, ink);
                if (i % 3 != 0) continue;
                Stroke(end, y, end + dir, y - 5, tip);
                Stroke(end + 1, y - 1, end + 1 + dir, y - 4, green);
            }
        }

        public byte[] Boat()
        {
            // Straw awning, hand-bound ribs and the open end of the covered ferry.
            Shape(Ink, 65,66, 65,51, 70,43, 77,40, 104,40, 111,44, 116,54, 116,66);
            for (int x = 79; x <= 114; ++x)
            {
                int ramp = Math.Max(0, x - 102);
                int top = 41 + ramp * ramp / 13;
                int end = 65 - (114 - x) / 6;
                for (int y = top; y < end; ++y)
                {
                    int fibre = 92 - (y - top) * 5 + Grain(x, y) / 6;
                    Dot(x, y, Mix(0x7a332f, 0xffcf68, fibre));
                }
            }
            Oval(77, 54, 12, 14, Ink);
            for (int i = 0; i < 3; ++i)
            {
                int x = 78 + i * 12;
                Shape(0x4e2936, x,40, x+6,41, x+12,48, x+13,55, x+13,65, x+11,65, x+10,50, x+6,43);
                Stroke(x + 7, 42, x + 11, 48, Paper);
            }
            Stroke(90, 55, 114, 55, 0x713335);
            Stroke(90, 56, 114, 56, 0xd56c32);
            // Passenger holding the red bundle.
            Oval(79, 54, 5, 5, 0x433048);
            Box(78, 47, 81, 49, 0x433048);
            Box(76, 52, 81, 56, 0xee975a);
            Stroke(82, 52, 82, 54, Paper);
            Dot(81, 53, Berry);
            Shape(0x278080, 70,65, 73,58, 77,56, 82,58, 85,65);
            Stroke(76, 56, 81, 61, Paper);
            Oval(85, 62, 4, 3, 0xce3340);
            Stroke(82, 57, 86, 60, 0xff8051);
            Stroke(87, 58, 85, 60, Sand);

            // The ferryman leans into the long pole.
            Shape(Ink, 43,66, 47,55, 47,48, 51,40, 57,39, 61,57, 66,66, 61,66, 53,57, 48,66);
            Shape(0x28506a, 46,63, 48,55, 58,54, 61,63, 53,58);
            Shape(0x194358, 45,55, 49,45, 53,40, 57,41, 59,54);
            Shape(0x50a7a1, 49,46, 53,40, 57,42, 57,51);
            Stroke(47, 52, 58, 52, 0xb74438);
            Box(53, 35, 58, 40, Ink);
            Box(56, 37, 58, 40, 0xed9458);
            Dot(59, 39, Sand);
            Shape(Ink, 46,37, 55,29, 65,36, 61,38, 49,39);
            Shape(0xe29745, 47,36, 55,30, 64,36);
            Shape(0xffd87f, 54,31, 56,31, 64,36, 59,35);
            Stroke(49, 35, 62, 35, Paper);
            Stroke(55, 31, 53, 35, 0xb26942);
            Shape(0x337884, 51,42, 54,41, 61,45, 63,48, 55,49, 51,46);
            Shape(0x296476, 49,42, 53,44, 47,52, 42,53, 44,48);
            Stroke(51, 42, 46, 48, 0x90d7ad);
            Stroke(45, 51, 49, 51, 0x50a7a1);

            Shape(Ink, 28,58, 48,63, 117,63, 136,57, 131,66, 117,73, 47,73, 34,68);
            Shape(0x914032, 31,60, 48,64, 118,64, 133,59, 130,65, 115,71, 47,71, 36,67);
            Shape(0xd77839, 31,60, 47,64, 116,64, 133,59, 129,63, 119,67, 46,67);
            Stroke(38, 67, 48, 68, Berry);
            Stroke(49, 68, 116, 68, Berry);
            Stroke(117, 68, 129, 64, Berry);
            Stroke(88, 64, 119, 64, Sand);
            Stroke(120, 64, 132, 60, Paper);
            for (int x = 47; x < 119; x += 12)
            {
                Stroke(x, 64, x + 1, 69, 0x572938);
                Dot(x, 65, Paper);
            }
            Stroke(24, 78, 66, 38, Ink);
            Stroke(23, 78, 66, 37, Ink);
            Stroke(24, 77, 65, 37, 0xa65934);
            Stroke(36, 65, 65, 37, Sand);
            Box(47, 50, 50, 51, 0xe38348);
            Box(58, 43, 61, 45, Sand);
            Box(22, 78, 28, 78, Paper);
            Box(125, 69, 132, 69, Paper);
            Box(120, 71, 128, 71, 0xc5efdf);
            return _canvas;
        }

        private void Willow(bool wet)
        {
            Shape(Ink, 0,22, 29,4, 49,0, 82,0, 67,5, 37,7, 12,19, 14,54, 23,84, 0,90);
            Shape(0x28203a, 4,14, 11,13, 8,43, 11,62, 6,55);
            Shape(0x372743, 12,32, 21,15, 37,8, 33,7, 20,13, 11,24);
            for (int j = 0; j < 16; ++j)
            {
                int x = 4 * j + 4, y = Math.Max(1, 14 - j);
                int height = 14 + Grain(j, 9) % 28 - Math.Max(0, j - 8) * 3;
                for (int i = 0; i < height; ++i)
                {
                    int off = (int)(Math.Sin(i * 0.19 + x) * (wet ? 1 : 2));
                    Dot(x + off, y + i, 0x1a3046);
                    if ((i + j) % 3 == 0)
                    {
                        int tip = wet ? 0x2b5863 : i % 2 == 0 ? 0x29907a : 0x49795b;
                        Stroke(x + off + (i % 2 == 0 ? -1 : 1), y + i, x + off, y + i + 2, tip);
                    }
                }
                Leaves(x, y - 3, 9, 0x0e2136, 0x134150, wet ? 0x286370 : 0x1b7565);
            }
        }

        private void Pier(bool wet)
        {
            Valley(wet ? VisitScene.Empty : VisitScene.Reunion, 80);
            Water(80, wet ? 0xaccada : 0xffd8b4, wet ? 0x233951 : 0x202d56);
            int roof = wet ? 0x162f45 : 0x282144;
            int window = wet ? 0xae7153 : Sand;
            Hanok(118, 43, 12, roof, window);
            Hanok(139, 42, 15, roof, window);
            Box(102, 43, 155, 45, roof);
            for (int i = 0; i < 20; ++i)
            {
                int x = i % 2 == 0 ? 119 : 138;
                int y = 46 + i / 2;
                int glint = Mix(0x37315e, window, Grain(x, i));
                x += Grain(y, x) % 13 - 7;
                Box(x, y, x + 1 + i % 5, y, glint);
            }
            Willow(wet);
            for (int y = 75; y < Height; ++y)
            {
                int wood = Mix(Ink, wet ? 0x6f909c : 0xcb7053, (y % 5) * 8 + 10);
                int right = 112 + 2 * (y - 75);
                Box(0, y, right, y, y % 5 == 0 ? Ink : wood);
                for (int i = 0; i < 12; ++i)
                {
                    int x = Grain(i, y) * right / 100;
                    Box(x, y, Math.Min(right, x + 1 + i % 9), y, Mix(wood, Ink, Grain(y, i)));
                }
            }
            // Warm jetty lamp in front of the distant roofs.
            Box(118, 39, 121, 88, Ink);
            Box(106, 40, 124, 42, Ink);
            Box(119, 43, 119, 79, 0xab503e);
            Stroke(110, 43, 110, 48, Ink);
            Lamp(110, 54);
            Glow(110, 79, 18, 0xff8223, 36);
            for (int i = 0; i < 6; ++i)
            {
                int x = 106 + Grain(21, i) % 6;
                Box(x, 64 + 2 * i, x + 4, 64 + 2 * i, Mix(Berry, Sand, Grain(i, 15)));
            }
            Reeds(Ink, 0x154154, 0x509384);
        }

        private void Reunion()
        {
            Pier(false);
            Oval(78, 82, 27, 3, Ink);
            // Two adults walking into each other's open hands.
            Shape(Ink, 52,82, 58,65, 57,50, 61,46, 67,46, 73,53, 78,54, 80,60, 72,65, 70,79, 64,82);
            Shape(0x196773, 55,79, 59,65, 58,51, 62,47, 67,48, 73,56, 77,55, 78,60, 70,62, 68,78);
            Shape(0x33ac9b, 62,48, 66,47, 70,53, 76,58, 72,62, 64,58);
            Shape(0x173f55, 55,79, 62,60, 65,64, 60,78, 65,76, 67,67, 67,78);
            Stroke(59, 61, 67, 61, Ink);
            Stroke(66, 48, 68, 52, Paper);
            Stroke(67, 49, 74, 54, Sand);
            Box(58, 79, 63, 81, 0x40344d);
            Box(65, 78, 68, 80, Paper);
            Oval(64, 40, 7, 9, Ink);
            Oval(61, 32, 3, 3, Ink);
            Stroke(58, 35, 64, 34, 0x735169);
            Box(66, 39, 70, 45, 0xf69d6c);
            Box(67, 46, 69, 47, 0xd97752);
            Box(70, 38, 71, 44, Sand);
            Stroke(68, 41, 70, 41, Ink);
            Dot(70, 43, 0xdc7051);
            Box(68, 44, 69, 44, 0xb5474a);
            Dot(71, 45, Paper);
            Stroke(63, 33, 69, 34, 0xe67e5f);

            Shape(Ink, 81,54, 86,50, 92,45, 97,46, 101,53, 98,59, 106,79, 98,83, 78,81, 83,63, 79,59);
            Shape(0x982044, 84,58, 91,53, 96,53, 103,78, 96,81, 80,80);
            Shape(0xf04649, 88,60, 93,55, 99,75, 93,79, 82,78);
            Shape(0xb32748, 90,63, 86,77, 90,76);
            Shape(0xff7452, 83,74, 87,62, 85,74);
            Shape(0xfdc878, 80,55, 87,52, 93,46, 96,47, 100,55, 95,59, 82,59);
            Shape(0xfd8b50, 90,54, 96,50, 99,55, 94,58, 82,58);
            Stroke(86, 55, 92, 47, Paper);
            Stroke(87, 58, 88, 62, Berry);
            Oval(93, 40, 7, 9, Ink);
            Oval(100, 45, 4, 4, Ink);
            Stroke(96, 39, 104, 43, Sand);
            Oval(103, 42, 1, 1, 0xfe4256);
            Dot(103, 42, Paper);
            Box(86, 39, 91, 44, 0xffbd90);
            Box(87, 45, 91, 46, 0xea8c67);
            Box(86, 38, 86, 43, Paper);
            Stroke(87, 41, 89, 41, Ink);
            Dot(87, 44, 0xbe555a);
            Stroke(89, 43, 91, 43, 0xf87b62);
            Stroke(89, 33, 95, 32, 0xc07971);
            Box(76, 54, 81, 56, 0xf8996a);
            Stroke(76, 54, 80, 53, Paper);
            Box(78, 57, 81, 58, 0xae5249);
            Glow(79, 54, 13, 0xffcf63, 43);
        }

        private void Empty()
        {
            Pier(true);
            // Vacant berth and its mooring rope. A straw hat waits on the low bench.
            Box(34, 60, 39, 83, Ink);
            Box(35, 61, 36, 71, 0x694148);
            Oval(36, 59, 3, 1, 0xb48665);
            for (int x = 36; x <= 119; ++x)
            {
                int y = 61 + (x - 36) * (119 - x) / 190;
                Dot(x, y, Ink);
                Dot(x, y + 1, x % 3 == 0 ? 0x65424c : 0xb98963);
            }
            Box(43, 73, 83, 77, Ink);
            Box(43, 73, 83, 73, 0x9e6c60);
            Box(46, 78, 49, 84, Ink);
            Box(76, 78, 79, 84, Ink);
            Oval(62, 71, 15, 3, Ink);
            Shape(0x956047, 47,70, 63,60, 77,71, 63,73);
            Shape(0xe0a050, 61,61, 64,61, 77,70, 64,72);
            Stroke(62, 61, 60, 70, 0x603043);
            Stroke(66, 62, 75, 69, Sand);
            Stroke(51, 71, 74, 71, 0xe39e58);
            for (int i = 0; i < 5; ++i)
                Stroke(63, 61, 53 + 5 * i, 70, i < 2 ? 0x673e3e : 0xffbf70);
            for (int i = 0; i < 88; ++i)
            {
                int x = Grain(i, 0) * 13 % Width;
                int y = Grain(4, i) % 91;
                if (x > 45 && x < 80 && y > 57) continue;
                Stroke(x, y, x - 1, y + 3, Mix(0x41677b, 0xbcd1db, i % 49));
            }
        }
    }
}
