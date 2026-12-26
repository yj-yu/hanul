using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public enum LetterScene { Message, Road, Reply, Court, Visit, Oath }

/// <summary>Paint each folio once at native size. Only the light and wind move.</summary>
public partial class LetterMiniature : Control
{
    private const int Width = 156, Height = 94;
    private static readonly ImageTexture?[] Pages = new ImageTexture?[Enum.GetValues<LetterScene>().Length];
    private LetterScene _scene;
    private double _elapsed;
    private int _frame;

    public LetterScene Scene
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
        Size = CustomMinimumSize = new Vector2(Width, Height);
        TextureFilter = TextureFilterEnum.Nearest;
        MouseFilter = MouseFilterEnum.Ignore;
        SetProcess(!GameOptions.LowGraphics && !UiFx.Still);
    }

    public override void _Process(double delta)
    {
        if (GameOptions.LowGraphics || UiFx.Still || !IsVisibleInTree())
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
        ref ImageTexture? page = ref Pages[(int)Scene];
        if (page == null)
        {
            using var image = Image.CreateFromData(Width, Height, false, Image.Format.Rgb8, new Folio().Paint(Scene));
            page = ImageTexture.CreateFromImage(image);
        }
        DrawTexture(page, Vector2.Zero);
        if (GameOptions.LowGraphics || UiFx.Still)
            return;

        if (Scene == LetterScene.Oath)
        {
            for (int snow = 0; snow < 17; ++snow)
            {
                float t = ((_frame + 11 * snow) % 64) / 64f;
                int dx = 11 + snow * 41 % 130 + (int)(4 * Mathf.Sin(t * Mathf.Tau + snow));
                int dy = 4 + snow % 4 * 12 + (int)(t * 47);
                DrawRect(new Rect2(dx, dy, 1, 1), new Color(0.85f, 0.95f, 1, 0.83f * Mathf.Sin(t * Mathf.Pi)));
            }
            return;
        }

        // Water glints, tumbling leaves, lamp sparks, dust in the hall and the tea's steam.
        (int x, int y) = Scene switch
        {
            LetterScene.Message => (80, 40),
            LetterScene.Road => (91, 10),
            LetterScene.Reply => (26, 46),
            LetterScene.Court => (78, 41),
            _ => (81, 63)
        };
        for (int i = 0; i < 6; ++i)
        {
            float progress = ((_frame + 29 * i) % 64) / 64f;
            float fade = Mathf.Sin(progress * Mathf.Pi);
            float drift = Mathf.Sin(i + progress * Mathf.Tau);
            bool leaf = Scene == LetterScene.Road;
            var tint = leaf ? new Color(1, 0.53f, 0.14f, fade)
                : new Color(1, 0.96f, 0.73f, fade * (Scene == LetterScene.Visit ? 0.32f : 0.58f));
            int dx = Scene switch
            {
                LetterScene.Message => i * 4 - 9 + (int)(drift * 5),
                LetterScene.Road => i * 4 - (int)(progress * 57 + drift * 6),
                LetterScene.Court => i * 11 - 27 + (int)(drift * 5),
                _ => i % 3 - 1 + (int)(drift * 2)
            };
            int dy = Scene switch
            {
                LetterScene.Message => i % 4 * 2,
                LetterScene.Road => (int)(progress * 39 + drift * 2),
                _ => -(int)(progress * 17)
            };
            int length = Scene == LetterScene.Message ? 2 + i % 3 : leaf && drift < 0 ? 2 : 1;
            DrawRect(new Rect2(x + dx, y + dy, length, Scene == LetterScene.Visit ? 2 : 1), tint);
        }
    }

    private sealed class Folio
    {
        private const int Ink = 0x16162b, Plum = 0x452538, Pine = 0x173442, Jade = 0x308887;
        private const int Vermilion = 0xce3427, Coral = 0xff7940, Gold = 0xffbd59, Light = 0xffefaf;
        private readonly byte[] _canvas = new byte[Width * Height * 3];

        public byte[] Paint(LetterScene scene)
        {
            switch (scene)
            {
                case LetterScene.Message: Message(); break;
                case LetterScene.Road: Road(); break;
                case LetterScene.Reply: Reply(); break;
                case LetterScene.Court: Court(); break;
                case LetterScene.Visit: Visit(); break;
                case LetterScene.Oath: Oath(); break;
            }
            for (int y = 0; y < Height; ++y)
            {
                for (int x = 0; x < Width; ++x)
                {
                    int h = Math.Min(x, Width - x - 1);
                    int v = Math.Min(y, Height - y - 1);
                    if (Math.Min(h, v) == 0) Pixel(x, y, Ink);
                    else if (Math.Min(h, v) == 1) Pixel(x, y, h + v < 11 ? 0xe8aa61 : 0x865657);
                    else if (h + v == 6 && h * v >= 8) Pixel(x, y, Gold);
                }
            }
            return _canvas;
        }

        private void Pixel(int x, int y, int color)
        {
            if ((uint)x >= Width || (uint)y >= Height)
                return;
            int k = (y * Width + x) * 3;
            _canvas[k] = (byte)(color >> 16);
            _canvas[k + 1] = (byte)(color >> 8);
            _canvas[k + 2] = (byte)color;
        }

        private void Rect(int x, int y, int width, int height, int color)
        {
            for (int v = y; v < y + height; ++v)
                for (int u = x; u < x + width; ++u)
                    Pixel(u, v, color);
        }

        private void Line(int x, int y, int endX, int endY, int color)
        {
            int dx = endX - x, dy = endY - y;
            int n = Math.Max(1, Math.Max(Math.Abs(dx), Math.Abs(dy)));
            for (int i = 0; i <= n; ++i)
                Pixel(x + dx * i / n, y + dy * i / n, color);
        }

        private void Disc(int x, int y, int rx, int ry, int color)
        {
            for (int j = -ry; j <= ry; ++j)
            {
                int r = (int)Math.Round(rx * Math.Sqrt(1.0 - (double)(j * j) / (ry * ry)));
                Rect(x - r, y + j, r * 2 + 1, 1, color);
            }
        }

        private void Shape(int color, params int[] points)
        {
            int top = Height, bottom = 0;
            for (int i = 1; i < points.Length; i += 2)
            {
                top = Math.Min(top, points[i]);
                bottom = Math.Max(bottom, points[i]);
            }
            Span<int> hits = stackalloc int[points.Length / 2];
            for (int y = Math.Max(0, top); y < Math.Min(Height, bottom); ++y)
            {
                int n = 0;
                for (int i = 0, j = points.Length - 2; i < points.Length; j = i, i += 2)
                {
                    int a = points[j + 1], b = points[i + 1];
                    if ((a > y) != (b > y))
                        hits[n++] = points[j] + (y - a) * (points[i] - points[j]) / (b - a);
                }
                hits[..n].Sort();
                for (int i = 0; i + 1 < n; i += 2)
                    Rect(hits[i], y, hits[i + 1] - hits[i] + 1, 1, color);
            }
        }

        private static int Mix(int left, int right, int n)
        {
            n = Math.Clamp(n, 0, 100);
            int Channel(int shift) => (((left >> shift) & 255) * (100 - n) + ((right >> shift) & 255) * n) / 100;
            return Channel(16) << 16 | Channel(8) << 8 | Channel(0);
        }

        // Local pigment grain. Never consumes a random number from the world.
        private static int Grain(int x, int y)
        {
            uint hash = unchecked((uint)(x * 9571457 ^ y * 131033111));
            hash = unchecked((hash ^ (hash >> 13)) * 0x61c88647U);
            return (int)((hash ^ (hash >> 16)) % 100);
        }

        private void Glow(int x, int y, int radius, int light, int power)
        {
            for (int v = Math.Max(0, y - radius); v < Math.Min(Height, y + radius); ++v)
                for (int u = Math.Max(0, x - radius); u < Math.Min(Width, x + radius); ++u)
                {
                    int d = (x - u) * (x - u) + (y - v) * (y - v);
                    int f = 100 - d * 100 / (radius * radius);
                    if (f <= 0) continue;
                    int k = (v * Width + u) * 3;
                    int old = (_canvas[k] << 16) | (_canvas[k + 1] << 8) | _canvas[k + 2];
                    Pixel(u, v, Mix(old, light, f * f * power / 10000));
                }
        }

        private void Hills(int sunX, int sky, int low, int distant, int near, bool night = false)
        {
            for (int y = 0; y < Height; ++y)
                Rect(0, y, Width, 1, Mix(sky, low, y * 4));
            for (int i = 0; i < 117; ++i)
            {
                int x = i * 83 % Width, y = Grain(i, 10) % 26;
                if (night) Pixel(x, y, Mix(sky, Light, 20 + i % 60));
                else Rect(x, y, 3 + i % 17, 1, Mix(sky, low, y * 4 + (i % 3 == 0 ? 13 : -8)));
            }
            Glow(sunX, 15, 36, night ? 0x91c9ef : Gold, night ? 43 : 59);
            Disc(sunX, 15, 7, 7, night ? 0xe2f8ff : 0xffffc7);
            if (night) Disc(sunX - 3, 13, 6, 6, Mix(sky, low, 39));
            Rect(sunX + 1, 19, 16, 1, Mix(low, Light, 45));
            for (int z = 0; z < 4; ++z)
            {
                int stone = Mix(distant, near, z * 33);
                for (int x = 0; x < Width; ++x)
                {
                    int slope = Math.Abs(x - sunX);
                    double a = x * (0.12 + z * 0.011) + z * 49;
                    int ridge = 26 + z * 5 - Math.Min(16, slope / 5)
                        + (int)(Math.Sin(a) * 3 + Math.Sin(2.3 * a) * 1.5) - Grain(x, z) % 2;
                    for (int y = ridge; y < 55; ++y)
                        Pixel(x, y, Mix(stone, low, Math.Min(71, (y - ridge) * (8 - z * 2))));
                }
            }
        }

        private void River(int top, int sunX, int near, int light)
        {
            for (int y = top; y < Height; ++y)
            {
                int blues = Mix(light, near, 67 + 2 * (y - top));
                Rect(0, y, Width, 1, blues);
                for (int j = 0; j < 12; ++j)
                {
                    int x = (Grain(j, y) * 17) % Width;
                    Rect(x, y, 1 + j % 9, 1, Mix(blues, light, Grain(y, j) / 4));
                }
                int w = 3 + Grain(y, 7) % 14;
                Rect(sunX - w / 2 - Grain(y, 2) % 8, y, w, 1, Mix(blues, light, Grain(w, y)));
            }
        }

        private void Pavilion(int x, int floor, int size, int roof, int wood, int light)
        {
            int y = floor - size / 2;
            Rect(x - size + 3, y, 2 * size - 5, floor - y, Mix(wood, Ink, 40));
            int spacing = Math.Max(3, size / 3);
            for (int i = -2; i <= 2; ++i)
            {
                int u = x + i * spacing;
                Rect(u, y + 1, spacing - 1, floor - y - 2, i == 0 ? roof : light);
                Rect(u - 1, y, 2, floor - y, wood);
                Pixel(u, y + 1, Gold);
            }
            Rect(x - size + 1, floor, 2 * size - 1, 2, roof);
            Rect(x - size, y, 2 * size + 1, 1, wood);
            int slope = size / 2;
            for (int i = -size; i <= size; ++i)
            {
                int e = Math.Abs(i);
                int u = x + i;
                int start = y - Math.Max(2, slope - Math.Max(0, e - slope) * 2 / 3);
                int lip = y - 1 - 3 * e * e * e / (size * size * size);
                Rect(u, start, 1, lip + 1 - start, i % 3 == 0 ? Mix(roof, light, 21) : roof);
                Pixel(u, lip, i % 2 == 0 ? Mix(roof, light, 44) : Ink);
                if (e < slope + 2) Pixel(u, start - 1, Mix(light, wood, 50));
                if (e == size) Rect(u, lip - 1, 1, 2, roof);
            }
            Rect(x - slope, y - slope, 2 * slope + 1, 1, roof);
            Rect(x - slope - 1, y - slope - 2, 1, 3, roof);
            Rect(x + slope + 1, y - slope - 2, 1, 3, roof);
        }

        private void Bough(int x, int y, int radius, int shade, int leaves, int tips)
        {
            Disc(x, y, radius, radius * 2 / 3, shade);
            for (int i = 0; i < radius * 7; ++i)
            {
                int u = (Grain(x, i) - 50) * radius / 44;
                int v = (Grain(i, y) - 50) * radius / 65;
                if (u * u + v * v * 2 > radius * radius + 3 * radius) continue;
                int c = v < -radius / 4 ? leaves : Mix(shade, leaves, Grain(u, v));
                Rect(x + u - 1, y + v, 2 + i % 4, 2, c);
                if (i % 5 == 0 || v < -radius / 2)
                    Rect(x + u, y + v, 2, 1, tips);
            }
        }

        private void Blossom(int x, int y)
        {
            for (int i = 0; i < 5; ++i)
            {
                double a = i * Math.Tau / 5;
                int u = x + (int)Math.Round(Math.Sin(a) * 2), v = y - (int)Math.Round(Math.Cos(a) * 2);
                Rect(u - 1, v - 1, 3, 3, v > y ? 0xffb5ad : 0xffd7bf);
                Rect(u, v - 1, 2, 1, 0xfffae1);
            }
            Rect(x - 1, y - 1, 3, 3, 0xd65b64);
            Pixel(x, y, Light);
            Pixel(x - 1, y - 1, Gold);
        }

        private void Lantern(int x, int y, int glow)
        {
            Rect(x, 0, 1, y - 5, Plum);
            Rect(x - 3, y - 7, 7, 15, Ink);
            Disc(x, y, 5, 6, Vermilion);
            Disc(x, y, 4, 5, Coral);
            Rect(x - 2, y - 5, 5, 11, Gold);
            Rect(x - 1, y - 4, 2, 9, Light);
            Rect(x - 4, y - 4, 9, 1, Vermilion);
            Rect(x - 4, y + 4, 9, 1, Vermilion);
            Rect(x, y + 8, 1, 4, Vermilion);
            Rect(x - 1, y + 11, 3, 4, Vermilion);
            Rect(x, y + 11, 1, 3, Coral);
            Glow(x, y, glow, 0xff912a, 50);
            Rect(x, y - 2, 1, 5, 0xfff9b0);
        }

        private void Table(int top, int wood, int edge)
        {
            for (int y = top; y < Height; ++y)
            {
                for (int x = 0; x < Width; ++x)
                {
                    int v = (y - top + x / 26) % 10;
                    int value = 43 + (x - 78) * (x - 78) / 85 + (y - top) / 2 - Grain(x / 6, y) / 4;
                    int tint = v == 0 ? Mix(wood, Ink, 47) : v == 1 ? Mix(wood, edge, 47) : Mix(edge, wood, value);
                    Pixel(x, y, tint);
                }
            }
            Rect(0, top, Width, 1, Plum);
        }

        // The carer's pale headcloth and the companion's red ribbon carry across the two close-ups.
        private void Profile(int x, int y, bool writer)
        {
            int d = writer ? -1 : 1;
            void Patch(int u, int v, int w, int h, int c) => Rect(x + d * u - (writer ? w - 1 : 0), y + v, w, h, c);
            void Mark(int u, int v, int a, int b, int c) => Line(x + d * u, y + v, x + d * a, y + b, c);
            int band = writer ? 0xd7372a : 0xb1cfbd;
            int seam = writer ? Coral : 0xffffd9;
            int hair = writer ? 0x43203a : 0x273354;

            // Tied hair, the knot and a dark edge against the window.
            Disc(x - d * 2, y - 4, 13, 15, Ink);
            Disc(x - d * 7, y - 19, 6, 5, Ink);
            Patch(-12, -21, 8, 2, hair);
            Patch(-11, -17, 8, 2, band);
            Patch(-7, -17, 4, 1, Gold);
            if (writer)
            {
                for (int i = 0; i <= 40; ++i)
                {
                    int u = -15 - (int)(i * 0.37 + 3 * Math.Sin(i * 0.26));
                    Patch(u - 3, i - 18, 9 - i / 7, 1, Ink);
                    Patch(u, i - 18, 2, 1, hair);
                }
            }
            else
            {
                Patch(-10, -16, 6, 1, Ink);
                Mark(-11, -20, -5, -21, 0x4a536a);
            }
            Disc(x - d * 3, y - 6, 11, 11, hair);
            Disc(x - d * 5, y - 4, 9, 11, Ink);
            Mark(-9, -12, -2, -16, hair);
            Mark(-8, -11, 1, -16, hair);
            Mark(0, -16, 5, -15, writer ? 0xf29261 : 0x687e99);
            Mark(5, -15, 9, -11, writer ? Gold : Light);

            Patch(-5, 4, 9, 12, 0xb45240);
            Patch(-4, 11, 5, 4, 0xff9f53);
            Patch(-2, -6, 12, 15, 0xd56b49);
            Patch(3, -6, 7, 15, 0xffb062);
            Patch(4, 6, 5, 5, 0xffa461);
            Patch(8, -4, 2, 6, Light);
            Patch(10, 1, 2, 2, Gold);
            Patch(7, 3, 4, 4, 0xffcc78);
            Patch(9, 5, 2, 1, 0x993941);
            Mark(8, 9, 5, 10, Gold);
            Patch(1, 2, 5, 2, 0xf78359);
            Patch(6, -3, 4, 1, Plum);
            Patch(5, -4, 2, 1, Plum);
            Patch(6, -1, 3, 1, Ink);
            Patch(8, -1, 1, 2, Ink);
            Patch(-3, -7, 5, 7, Ink);
            Patch(-7, -1, 5, 5, 0xf3814f);
            Patch(-6, 0, 2, 2, 0x9a3d43);
            Patch(-5, 4, 2, 2, writer ? Gold : 0xcf7751);
            if (!writer)
            {
                Mark(-1, 5, 4, 11, 0x532d3c);
                Patch(4, 10, 4, 2, Plum);
                Patch(7, 10, 2, 1, Plum);
            }
            for (int u = -14; u <= 10; ++u)
            {
                int v = -7 - Math.Abs(u + 2) / 6 + (u > 5 ? 1 : 0);
                Patch(u, v, 1, 4, band);
                Patch(u, v, 1, 1, seam);
                if (u < -7) Patch(u, v + 2, 1, 2, Mix(Ink, band, 62));
            }
            for (int i = 0; i < 22; ++i)
            {
                int u = -14 - i, v = -10 + i / 5 + (int)(2 * Math.Sin(i * 0.3));
                Patch(u, v, 1, 3 - i / 10, band);
                Patch(u, v, 1, 1, seam);
            }
        }

        private void Message()
        {
            Hills(82, 0x529da5, 0xffdd98, 0xd68d65, 0x326a6b);
            Pavilion(113, 36, 16, 0x234754, 0xa55142, 0xfeda83);
            Pavilion(65, 37, 9, 0x3c5562, 0x815149, Light);
            River(37, 82, 0x2d6973, Light);
            Bough(55, 41, 13, Pine, 0x63883a, 0xffc64c);
            Bough(130, 42, 16, Pine, 0x558338, 0xffb449);
            Rect(0, 0, 14, 65, Ink);
            Rect(9, 1, 4, 60, 0x773345);
            Rect(13, 1, 1, 60, Gold);
            Rect(0, 50, Width, 4, Plum);
            Rect(0, 50, Width, 1, Gold);
            for (int i = 0; i < Width; i += 16) Rect(i, 54, 4, 8, Ink);
            Glow(82, 23, 35, 0xffce66, 21);

            Profile(40, 29, false);
            Shape(Ink, 0,68, 8,50, 23,44, 33,36, 46,45, 57,54, 64,68);
            Shape(0x214356, 4,64, 14,51, 26,45, 34,39, 45,48, 56,62);
            Shape(Jade, 11,62, 16,52, 29,45, 37,48, 48,61);
            Shape(0xc0e7c2, 28,42, 33,38, 51,54, 49,60);
            Shape(0x5bb5a0, 24,44, 28,42, 47,60, 46,64);
            Line(24, 44, 39, 59, 0x285760);
            Line(15, 53, 30, 44, 0x90c3a7);
            Line(17, 58, 21, 54, Pine);
            Table(58, 0x693042, 0xff9751);

            // Apricots and folded linen at the edge of the infirmary table.
            Disc(16, 80, 28, 9, Plum);
            Rect(0, 68, 39, 10, 0x9d5540);
            for (int i = 0; i < 4; ++i)
            {
                int u = 6 + i * 7, v = 66 - i % 2 * 6;
                Disc(u, v, 7, 7, 0x942f27);
                Disc(u - 1, v - 2, 6, 5, i % 3 == 0 ? Gold : Coral);
                Rect(u + 2, v - 4, 2, 2, Light);
                Line(u - 1, v - 6, u - 2, v - 9, Ink);
                Line(u, v - 7, u + 5, v - 9, 0x8a9d39);
            }
            Shape(0x42223a, -3,69, 39,69, 33,81, 0,85);
            for (int i = 0; i < 6; ++i)
            {
                Line(0, 71 + i * 2, 37 - i, 70 + i * 2, i == 0 ? Gold : 0x975440);
                for (int j = 0; j < 8; ++j) Rect(j * 4 + i % 2, 71 + i * 2, 1, 1, 0xee9654);
            }

            // A foreshortened sleeve tucks the blossom under a loop of green thread.
            Shape(Ink, 32,51, 42,53, 49,57, 64,49, 73,56, 51,70, 41,68);
            Shape(0x467976, 34,52, 44,56, 47,60, 64,50, 70,56, 49,66, 41,64);
            Shape(0x9ac695, 50,59, 62,51, 66,55, 50,62);
            Shape(Light, 62,51, 66,49, 72,55, 69,59);
            Shape(0xe3794a, 66,49, 75,46, 85,49, 82,53, 73,52, 70,56);
            Line(67, 49, 75, 46, Light);
            Line(75, 46, 85, 49, Gold);
            Disc(93, 73, 45, 9, Plum);
            Shape(0x824139, 51,59, 112,50, 132,74, 67,85);
            Shape(0xffc174, 51,58, 112,50, 131,72, 67,82);
            Shape(0xffe19d, 52,58, 111,50, 130,70, 67,80);
            Line(67, 79, 83, 65, 0xd48b55);
            Line(129, 70, 104, 62, 0xd48b55);
            Shape(0xcd854b, 52,59, 111,51, 94,70);
            Shape(0xfff6ca, 51,58, 112,50, 94,68);
            Line(106, 51, 120, 73, 0xa7714f);
            Line(105, 51, 119, 73, Jade);
            Line(106, 51, 118, 73, 0x4db497);
            Disc(94, 66, 6, 5, 0x862332);
            Disc(94, 65, 5, 5, Vermilion);
            Blossom(94, 65);
            Line(118, 59, 103, 78, Pine);
            Line(116, 60, 109, 61, Jade);
            Line(111, 68, 105, 67, Pine);
            Blossom(117, 57);
            Blossom(127, 59);

            Shape(Ink, 156,3, 137,11, 122,9, 137,14, 156,13);
            Line(143, 9, 114, 24, Plum);
            for (int i = 0; i < 5; ++i)
                Bough(123 + i * 8, 4 + i % 3 * 6, 10, Pine, Jade, 0x93b451);
            for (int i = 0; i < 6; ++i)
                Blossom(114 + i * 7, 21 - i % 3 * 6);
            Bough(149, 89, 19, Ink, Pine, Jade);
            Bough(73, 96, 12, Ink, 0x214854, 0x57834d);
            Blossom(137, 83);
            Glow(91, 63, 28, 0xffbc42, 12);
        }

        private void Road()
        {
            Hills(65, 0x237181, 0xffe3ac, 0x7a9fa0, 0x107174);
            River(46, 66, Pine, 0xbeeee2);
            // A staircase between two crags, then the pass and a sunlit cairn.
            Shape(0x39535d, 71,94, 92,44, 110,35, 142,30, 156,22, 156,94);
            for (int i = 0; i < 17; ++i)
            {
                int u = 93 + i * 4, v = 44 - Math.Min(9, i * 2) - Grain(i, 5) % 4;
                Rect(u, v, 3, 12 + Grain(i, 7) % 27, i % 3 == 0 ? 0x243a4c : 0x4b6972);
                if (i % 2 == 0) Bough(u + 3, v - 2, 7, Pine, 0x4d8973, 0xc5b85e);
            }
            for (int i = 0; i < 17; ++i)
            {
                int u = 109 - i, v = 35 + i;
                Rect(u, v, 9 + i / 3, 1, i % 2 == 0 ? 0xedb462 : 0x936055);
            }
            Pavilion(113, 36, 15, 0x293c4a, 0x9e3930, 0xe19851);
            Rect(109, 29, 7, 7, Pine);
            Disc(112, 29, 3, 3, Pine);
            Rect(111, 30, 4, 6, 0x5b7873);
            Line(98, 34, 98, 18, Pine);
            Shape(Vermilion, 98,18, 90,18, 86,15, 90,21, 98,22);
            Glow(74, 44, 45, 0xffeaac, 28);
            Shape(Pine, 0,16, 15,22, 19,34, 32,41, 42,94, 0,94);
            for (int i = 0; i < 9; ++i)
            {
                int u = i * 4, v = 26 + i * 3 + Grain(i, 31) % 5;
                Rect(u, v, 3, 23, Mix(0x38576c, Ink, Grain(u, 3)));
                Bough(u, v, 7, 0x16313f, 0x386561, 0xbdac62);
            }
            Glow(49, 39, 27, 0xd1e8c4, 25);
            for (int i = 0; i < 4; ++i)
            {
                int x = 68 + i * 5, y = 13 + (i > 2 ? -2 : i * 2);
                Line(x - 2, y, x, y + 1, Pine);
                Line(x, y + 1, x + 2, y, Pine);
            }

            // Near timbers and their converging handrails.
            Shape(Ink, -6,88, 94,49, 108,50, 111,55, 49,94, 0,94);
            for (int i = 0; i < 29; ++i)
            {
                int v = 49 + i + i * i / 28;
                int left = 94 - (v - 49) * 5 / 2;
                int right = 108 - (v - 49) * 2;
                int color = i % 3 == 0 ? 0xb56c41 : i % 2 == 0 ? 0xdb944a : 0xfbb357;
                Line(left, v, right, v + i / 10, color);
                if (i > 14) Line(left, v + 1, right, v + 1 + i / 10, Mix(color, Plum, 39));
            }
            for (int i = 0; i < 7; ++i)
            {
                int x = 94 - 5 * i - 2 * i * i, y = 49 + (94 - x) * 2 / 5;
                Rect(x, y - 6 - i, i / 3 + 2, 8 + 2 * i, Ink);
                Rect(x, y - 6 - i, i / 3 + 2, 1, Gold);
            }
            Line(0, 74, 94, 44, Ink);
            Line(0, 73, 94, 43, Gold);

            Disc(65, 69, 10, 2, Plum);
            Line(63, 63, 58, 69, Ink);
            Line(64, 63, 59, 69, Ink);
            Rect(56, 68, 5, 2, Ink);
            Rect(67, 62, 3, 6, Ink);
            Rect(67, 67, 6, 2, Ink);
            Shape(Ink, 58,50, 66,44, 72,48, 73,59, 76,63, 56,66);
            Shape(0x8a2941, 61,51, 68,46, 71,49, 71,56, 74,62, 58,64);
            Shape(Vermilion, 64,48, 70,48, 72,58, 68,60, 64,62);
            Line(71, 51, 73, 60, Gold);
            Line(76, 46, 79, 69, Plum);
            Rect(74, 53, 4, 2, Gold);
            Rect(52, 45, 13, 15, Ink);
            Rect(54, 46, 10, 12, 0x986047);
            Rect(54, 46, 10, 5, Gold);
            Rect(57, 46, 1, 12, Pine);
            Rect(61, 46, 1, 12, Pine);
            Rect(53, 43, 10, 2, Light);
            Rect(62, 43, 2, 2, Coral);
            Disc(66, 42, 5, 5, Ink);
            Rect(69, 42, 2, 3, Gold);
            Shape(Vermilion, 68,45, 54,40, 48,43, 40,41, 49,46, 55,43, 65,48);
            Line(54, 40, 49, 43, Gold);
            Shape(Ink, 53,41, 65,32, 77,38, 76,41, 55,43);
            Shape(0xcd753d, 53,40, 65,32, 77,38, 76,40, 54,42);
            Shape(Gold, 65,32, 77,38, 64,40);
            Line(55, 40, 77, 38, Light);
            Line(65, 32, 75, 37, Light);

            for (int i = 0; i < 6; ++i)
            {
                int x = 108 - 4 * i - 2 * i * i, y = 49 + (108 - x) / 2;
                Rect(x, y - 6 - i, i / 2 + 2, 13 + 3 * i, Ink);
                Rect(x, y - 6 - i, 1, 11 + i, 0xe0914c);
            }
            Line(45, 73, 108, 47, Ink);
            Line(45, 74, 108, 48, Plum);
            Line(45, 72, 108, 46, Coral);
            for (int i = 0; i < 8; ++i)
            {
                Bough(130 + i * 3, 41 + i * 4, 18, Plum, 0xc63929, 0xff953d);
                Bough(i * 7, i % 3 * 6, 13, Plum, 0xcb3127, Coral);
                Bough(144 - i * 12, 80 + i * 2, 16, Ink, Pine, 0x44735c);
                Bough(i * 4, 96 - i % 2 * 3, 10, Plum, 0xcf4321, Gold);
            }
            Shape(Ink, 0,39, 11,20, 24,14, 53,14, 23,18, 13,26, 4,47);
            Line(31, 15, 49, 24, Ink);
            Shape(Ink, 150,94, 128,59, 111,57, 124,56, 117,42, 128,55, 147,64, 156,77);
            Bough(112, 47, 9, Plum, 0xc13428, Gold);
            Bough(142, 23, 17, Plum, 0xde492b, Gold);
            Bough(123, 86, 15, Ink, 0xa7292d, Coral);
            Bough(34, 20, 6, Plum, 0xd13726, Gold);
        }

        private void Manuscript(int x, int y, bool scroll)
        {
            int length = scroll ? 83 : 61;
            Shape(0x934642, x,y, x+length,y-7, x+length+20,y+15, x+18,y+27);
            Shape(0xe29856, x,y-1, x+length,y-8, x+length+19,y+13, x+18,y+25);
            Shape(0xffe097, x,y-2, x+length,y-9, x+length+19,y+11, x+18,y+23);
            Shape(0xffedaf, x+4,y-1, x+length-2,y-8, x+length+14,y+10, x+19,y+21);
            Line(x + 5, y, x + length - 1, y - 6, 0xd69b57);
            Line(x + 19, y + 20, x + length + 14, y + 9, 0xe7ae5a);
            for (int i = 0; i < (scroll ? 11 : 5); ++i)
                for (int j = 0; j < (i == 4 ? 7 : 11); ++j)
                {
                    int color = Grain(i, j) % 3 == 0 ? 0x814a35 : Plum;
                    int u = x + length - 4 - 5 * i + j;
                    int v = y - 3 + i / 2 + j + j / 4;
                    if (j % 3 != 2) Rect(u, v, 1 + Grain(i, j) % 3, 1, color);
                }
            if (!scroll) return;
            for (int i = 0; i < 2; ++i)
            {
                int u = x + i * length, v = y - i * 9;
                for (int j = -4; j <= 4; ++j)
                    Line(u + j, v - 2, u + j + 18, v + 21, Mix(0xbd6a48, Light, 100 - 24 * Math.Abs(j - 1)));
                Disc(u + 18, v + 21, 4, 3, Gold);
                Disc(u + 18, v + 21, 3, 2, 0x914448);
                Disc(u + 20, v + 22, 2, 2, Plum);
                Pixel(u + 20, v + 22, Gold);
            }
        }

        private void Reply()
        {
            Hills(48, 0x191b4c, 0x5477ac, 0x394775, 0x101532, true);
            Pavilion(71, 39, 13, 0x131634, 0x5c334e, Gold);
            River(39, 48, 0x17254f, 0x9ddeff);
            for (int i = 0; i < 6; ++i) Bough(i * 4, 39 + i % 2 * 4, 12, Ink, 0x35386c, 0x587591);
            Rect(0, 0, 13, 60, Ink);
            Rect(84, 0, Width - 84, 60, Ink);
            Rect(0, 48, Width, 13, 0x37213a);
            for (int i = 0; i < 4; ++i)
            {
                int u = i * 26 + 10;
                Rect(u, 0, 3, 48, Ink);
                Rect(u + 1, 0, 1, 48, 0x4c3050);
                Rect(u - 3, 0, 9, 8, Ink);
                Rect(u - 3, 38, 9, 1, Ink);
                Rect(u - 4, 38, 1, 7, Ink);
                Rect(u + 6, 38, 1, 7, Ink);
            }
            Rect(0, 0, 100, 4, Ink);
            Rect(0, 47, Width, 2, Ink);
            Rect(0, 49, Width, 1, 0xb0644b);
            Rect(0, 43, 85, 2, Ink);
            for (int u = 94; u < 156; u += 8)
            {
                Rect(u, 0, 7, 56, 0x491f38);
                Rect(u, 0, 1, 56, 0x803443);
            }
            Shape(0x251a32, 8,0, 34,0, 24,16, 13,25, 6,27, 12,38, 14,53, 0,54);
            Line(30, 1, 14, 19, 0x794359);
            Line(28, 1, 12, 18, 0x5b314e);
            Rect(4, 22, 8, 2, 0xcc713e);
            Glow(48, 15, 26, 0xbbceff, 12);

            Profile(115, 32, true);
            Shape(Ink, 86,66, 94,54, 117,45, 124,39, 146,47, 155,62, 155,85, 109,84);
            Shape(0x7c2539, 94,56, 114,46, 124,41, 143,50, 155,66, 155,79, 123,78);
            Shape(Vermilion, 97,56, 116,45, 126,45, 138,50, 131,65, 117,75);
            Shape(0xe9ad72, 105,53, 121,43, 125,44, 111,58);
            Line(125, 44, 134, 47, Gold);
            Line(126, 46, 115, 58, Plum);
            Table(60, 0x441d35, 0xe87a3e);
            Disc(80, 77, 55, 11, 0x451e2d);
            Manuscript(33, 64, false);

            // Rolled cuffs, bent wrist and writing brush over the unfinished line.
            Shape(Ink, 87,68, 119,58, 131,54, 151,70, 149,80, 119,82, 91,74);
            Shape(0x71243b, 90,67, 129,56, 149,70, 147,78, 118,80, 91,72);
            Shape(Vermilion, 96,67, 115,62, 128,55, 140,69, 119,75, 94,72);
            Shape(Coral, 98,66, 116,61, 128,56, 112,66);
            Shape(Gold, 93,66, 98,65, 100,74, 95,73);
            Shape(0xb35d45, 80,62, 85,57, 93,64, 94,72, 87,68, 81,67);
            Shape(0xffb46b, 80,62, 86,58, 93,64, 92,67, 85,64);
            Line(92, 40, 75, 70, Ink);
            Line(93, 40, 76, 70, Plum);
            Line(91, 41, 82, 57, Gold);
            Line(77, 67, 75, 69, Ink);
            Rect(91, 40, 3, 2, Ink);
            Rect(80, 61, 5, 2, 0xffc674);
            Line(80, 61, 84, 60, Light);
            Rect(81, 64, 4, 1, Gold);

            // Brass oil lamp on a carved stone foot.
            Disc(26, 72, 14, 4, Ink);
            Disc(26, 70, 10, 3, 0x91393a);
            Disc(26, 69, 9, 2, Gold);
            Rect(23, 55, 7, 14, Plum);
            Rect(27, 56, 2, 12, Gold);
            Disc(26, 61, 6, 2, Coral);
            Disc(26, 55, 11, 3, 0x8a3631);
            Disc(26, 54, 11, 2, Gold);
            Shape(Coral, 20,52, 26,35, 27,43, 31,50, 28,55);
            Glow(26, 52, 42, 0xff743a, 66);
            Glow(26, 51, 21, 0xffc13a, 63);
            Shape(Light, 23,51, 26,39, 27,45, 29,51, 26,54);
            Disc(26, 50, 2, 3, 0xffffe4);
            Disc(116, 87, 17, 5, Ink);
            Disc(116, 85, 15, 4, 0x735266);
            Disc(116, 85, 12, 3, Ink);
            Rect(119, 83, 5, 1, 0xe59d53);
            Line(23, 82, 51, 75, 0x6d4939);
            Blossom(41, 78);
            Blossom(49, 73);
            Glow(65, 59, 43, Gold, 18);
        }

        private void Court()
        {
            Hills(94, 0x863859, 0xffb455, 0xa6483f, 0x5d2542);
            for (int i = 0; i < 6; ++i) Pavilion(12 + i * 26, 44, 16, Pine, 0x8c2f38, 0xf8a93f);
            Rect(0, 42, Width, 17, 0x894237);
            for (int i = 0; i < 5; ++i)
                Rect(51 - 3 * i, 42 + 2 * i, 57 + 6 * i, 1, Gold);
            Pavilion(78, 42, 26, 0x182f43, 0xa12926, Gold);
            Pavilion(78, 33, 22, Pine, 0xc93720, Light);
            Pavilion(78, 24, 15, 0x153847, 0xa72c2b, 0xff9345);
            for (int i = 0; i < 2; ++i)
            {
                int level = 23 + 8 * i, span = 22 + i * 5;
                for (int u = -span; u <= span; ++u)
                {
                    int lip = level - u * u * 3 / (span * span);
                    Rect(78 + u, lip - 2, 1, 4, u % 3 == 0 ? 0x2b5657 : Ink);
                    Pixel(78 + u, lip + 1, u % 2 == 0 ? Gold : Pine);
                }
            }
            for (int i = 0; i < 6; ++i)
            {
                int x = i < 3 ? i * 17 + 5 : i * 17 + 64;
                int width = i == 0 || i == 5 ? 15 : i == 1 || i == 4 ? 10 : 7;
                Rect(x, 0, width, 58, 0x721b33);
                Rect(x + 2, 0, width / 2, 58, Vermilion);
                Rect(x + 1, 0, 1, 58, Coral);
                Rect(x - 1, 37 + width, width + 2, 2, Ink);
                Rect(x, 36 + width, width, 1, Gold);
            }
            Rect(0, 0, Width, 5, Ink);
            for (int i = 0; i < 2; ++i)
            {
                int u = i == 0 ? 0 : 117;
                Shape(0x69182a, u,2, u+44,2, u+36,18, u+23,24, u+11,21, u,10);
                Line(u + 2, 8, u + 21, 21, Gold);
                Line(u + 21, 21, u + 38, 12, Gold);
                Lantern(i == 0 ? 34 : 121, 30, 18);
            }
            Glow(81, 35, 36, Gold, 19);
            Table(51, 0x4c1830, 0xdc5a33);
            Disc(76, 81, 64, 10, Plum);
            Manuscript(21, 61, true);

            // The impression and the block share the same square frame.
            Rect(44, 65, 17, 13, Vermilion);
            Rect(46, 67, 13, 9, 0xffd88b);
            Rect(48, 68, 3, 7, Vermilion);
            Rect(52, 68, 6, 2, Vermilion);
            Rect(52, 71, 3, 4, Vermilion);
            Rect(56, 71, 2, 4, Vermilion);
            Rect(48, 70, 2, 2, 0xffe7a0);

            Disc(116, 77, 27, 7, Plum);
            Shape(Ink, 94,58, 124,55, 138,61, 138,77, 108,82, 94,74);
            Shape(0x9e3428, 95,59, 124,56, 137,61, 137,75, 108,80, 95,73);
            Shape(Vermilion, 109,65, 136,62, 136,74, 109,78);
            Shape(Gold, 93,57, 122,53, 138,60, 108,66);
            Shape(0xbf6433, 96,57, 122,54, 134,60, 108,64);
            Line(109, 67, 136, 62, Gold);
            Line(109, 77, 136, 73, Gold);
            for (int i = 0; i < 6; ++i)
            {
                int u = 111 + i * 4, v = 69 - i * 3 / 5;
                Rect(u, v, 3, 4, 0xc46236);
                Rect(u, v, 2, 2, Gold);
            }
            // Gilt tortoise finial.
            Disc(116, 59, 16, 3, 0x793336);
            for (int i = 0; i < 3; ++i) Disc(107 + i * 9, 58, 3, 3, Gold);
            Disc(117, 53, 14, 6, 0x934228);
            Disc(117, 52, 13, 5, 0xffa52f);
            for (int i = 0; i < 5; ++i)
            {
                int u = 107 + i * 5, v = 52 - Math.Min(i, 4 - i) * 2;
                Rect(u, v, 4, 3, 0xb04c24);
                Rect(u, v, 3, 2, Gold);
                Pixel(u, v, Light);
            }
            Shape(Gold, 110,57, 98,53, 97,47, 103,46, 110,52);
            Disc(98, 47, 6, 4, 0xffbe3f);
            Rect(94, 44, 8, 2, Light);
            Rect(97, 46, 2, 2, Plum);
            Rect(93, 49, 5, 1, Vermilion);
            Rect(96, 50, 7, 2, 0xc95420);
            Glow(113, 47, 17, Gold, 21);
            for (int i = 0; i < 3; ++i)
            {
                Line(134, 64 + i, 148, 69 + i, i == 0 ? Coral : Vermilion);
                Line(148, 69 + i, 141, 80 + i, i == 0 ? Coral : Vermilion);
                Line(141, 80 + i, 122, 85 + i, i == 0 ? Coral : Vermilion);
            }
            Shape(0xb31921, 123,83, 122,89, 91,93, 90,84);
            for (int i = 0; i < 4; ++i) Line(121, 85 + i, 95, 84 + i * 2, i % 2 == 0 ? Coral : 0x761b32);
            Rect(118, 83, 3, 7, Gold);
        }

        private void Visit()
        {
            Hills(76, 0x3b255f, 0xffaf67, 0xc95e56, 0x463354);
            River(38, 76, 0x19254e, 0xffb167);
            Pavilion(55, 40, 16, 0x23203a, 0x793043, Gold);
            Pavilion(102, 42, 15, 0x192b41, 0x8a3343, Gold);
            Pavilion(126, 49, 25, Ink, 0x762a3d, 0xff9440);
            Pavilion(16, 46, 25, Ink, 0x762a3d, 0xff9440);
            for (int i = 0; i < 6; ++i)
            {
                Bough(15 + i * 6, 33 - i % 2 * 8, 11, Ink, 0x8b3842, 0xeb7741);
                Bough(142 - i * 6, 17 + i % 3 * 5, 12, Plum, 0x8b3842, 0xff7e45);
            }
            Glow(76, 30, 29, 0xffb456, 25);
            Rect(0, 48, Width, 33, Plum);
            Rect(0, 49, Width, 2, Gold);
            for (int i = 0; i < Width; i += 16)
                Rect(i, 51, 4, 11, Ink);
            Rect(0, 1, Width, 7, Ink);
            Rect(0, 8, Width, 1, 0xb2513f);
            for (int i = 0; i < 16; ++i)
                Rect(i * 11, 1, 7, 5, 0x3a2232);
            for (int i = 0; i < 2; ++i)
            {
                int u = i == 0 ? 1 : 143;
                Rect(u, 0, 12, 68, Ink);
                Rect(u + 4, 7, 5, 65, Plum);
                Rect(u + 5, 8, 2, 61, 0x733339);
                Rect(u + 1, 17, 10, 3, 0x96543b);
                Lantern(i == 0 ? 25 : 132, i == 0 ? 20 : 25, 22);
            }
            Table(66, 0x331d32, 0xab4241);

            // The carer pours soup across a low table. The elder has put their pack aside.
            Profile(44, 40, false);
            Shape(Ink, 8,94, 18,67, 33,48, 47,54, 55,61, 64,70, 58,94);
            Shape(Pine, 11,94, 21,66, 34,50, 52,60, 55,71, 49,86, 40,94);
            Shape(Jade, 21,72, 27,60, 39,51, 50,61, 50,79, 35,88);
            Shape(0xeed29a, 31,55, 37,51, 51,62, 50,67);
            Shape(0x94b599, 29,55, 32,54, 48,67, 45,68);
            Shape(0x1d4457, 19,70, 28,64, 41,67, 58,60, 70,68, 56,76, 38,82);
            Shape(0x448e89, 24,69, 33,64, 43,68, 59,61, 64,66, 43,73);
            Line(43, 67, 60, 61, 0xc7ce95);
            Line(24, 67, 32, 64, 0x6ab8a1);
            Shape(Light, 58,61, 62,60, 69,67, 66,69);
            Shape(0xdb6c47, 62,60, 70,61, 76,65, 70,67, 66,65);
            Line(62, 60, 72, 61, Gold);

            Shape(Ink, 95,94, 97,67, 111,51, 132,56, 143,79, 148,94);
            Disc(120, 46, 14, 16, Ink);
            Disc(125, 33, 8, 7, Ink);
            Disc(125, 33, 6, 5, 0x67526d);
            Rect(120, 35, 10, 2, 0xc5784d);
            Disc(120, 44, 13, 13, 0x635574);
            Disc(121, 43, 11, 11, 0x8d7b85);
            Rect(107, 45, 12, 12, 0xe18a53);
            Rect(104, 51, 9, 3, Gold);
            Rect(108, 44, 2, 7, 0xffc872);
            Rect(110, 55, 3, 1, Plum);
            Pixel(113, 54, Plum);
            Rect(111, 48, 4, 1, Ink);
            Rect(112, 49, 2, 1, Ink);
            Rect(121, 49, 3, 4, 0xffb455);
            Line(108, 44, 118, 43, 0xffc17d);
            Line(111, 38, 121, 34, 0xffce84);
            Line(118, 41, 122, 48, 0xd7a876);
            Shape(0x553c5f, 103,67, 112,57, 127,54, 134,64, 142,81, 122,94, 100,94);
            Shape(0x906584, 107,66, 116,58, 126,56, 128,70, 122,82, 103,82);
            Shape(0xffc26f, 107,65, 112,58, 126,54, 118,58);
            Shape(0x974843, 93,69, 101,65, 113,68, 117,74, 110,78, 96,74);
            Shape(Coral, 95,68, 101,66, 111,69, 108,72);
            Line(122, 60, 114, 69, 0xe28a6a);

            Disc(80, 88, 37, 6, Ink);
            Rect(57, 78, 6, 12, 0x832b2b);
            Rect(98, 78, 6, 12, 0x832b2b);
            Disc(80, 77, 34, 7, Plum);
            Disc(80, 74, 34, 7, 0xf79441);
            Disc(80, 73, 33, 6, 0xca5831);
            Disc(81, 71, 13, 3, Plum);
            Shape(0x87463f, 69,61, 93,61, 88,70, 74,70);
            Shape(0xffc36c, 70,61, 92,61, 86,68, 76,68);
            Disc(81, 61, 12, 3, Light);
            Disc(81, 61, 10, 2, 0xa4392c);
            Rect(77, 60, 6, 1, 0xffc67d);
            Rect(84, 61, 3, 1, 0x7ca94c);
            Disc(61, 73, 7, 3, 0xedb267);
            Disc(61, 72, 6, 2, Light);
            Disc(61, 70, 5, 3, 0xffe3af);
            Line(79, 76, 104, 72, Plum);
            Line(81, 77, 105, 74, Gold);
            Glow(81, 59, 28, 0xff9d37, 27);

            Bough(12, 89, 16, Ink, Pine, 0x657d60);
            Bough(149, 88, 19, Ink, Pine, 0x856444);
            Blossom(19, 84);
            Blossom(136, 85);
        }

        private void Oath()
        {
            const int ice = 0xb8ecfd, frost = 0x779fce, silver = 0xf7fffd;
            Hills(78, 0x101639, 0x6486bb, 0x264975, 0x15213d, true);
            Glow(78, 17, 43, 0x4fa3f1, 58);
            Glow(78, 17, 23, ice, 58);
            Disc(78, 17, 11, 11, ice);
            Disc(78, 16, 10, 10, silver);
            Rect(58, 21, 17, 1, 0xb4e3f1);
            Rect(85, 14, 12, 1, ice);
            for (int i = 0; i < 18; ++i)
            {
                int u = 7 + i * 8, v = 37 + Grain(i, 17) % 4;
                if (Math.Abs(78 - u) > 14)
                {
                    Rect(u - 5, v - 5, 9, 6, 0x182445);
                    Rect(u - 3, v - 2, 2, 2, Gold);
                    Rect(u + 1, v - 2, 1, 2, Coral);
                    Line(u - 5, v - 4, u, v - 7, frost);
                    Line(u, v - 7, u + 4, v - 5, ice);
                }
            }
            Pavilion(32, 38, 15, 0x17223f, 0x733047, Gold);
            Pavilion(129, 39, 19, Ink, 0x813d47, 0xffad53);
            Pavilion(132, 29, 12, 0x182042, 0x924353, Gold);
            River(40, 78, 0x172d54, 0x7bdafa);
            for (int y = 40; y < 65; ++y)
            {
                int r = 1 + Grain(y, 7) % 8;
                Rect(78 - r + Grain(41, y) % 5 - 2, y, r * 2, 1, Mix(0x449bda, silver, Grain(8, y)));
                if (y % 2 == 0)
                    for (int x = 11; x < 151; x += 22)
                        if (Math.Abs(x - 78) > 17)
                            Rect(x + Grain(y, x) % 5, y, 1 + Grain(x, y) % 6, 1, Mix(0x844a52, Gold, Grain(y, x)));
            }
            Glow(78, 40, 22, ice, 24);
            Glow(32, 35, 16, 0xf57e36, 31);
            Glow(131, 35, 20, 0xf57e36, 35);

            // A bare plum bough and a hanging light frame the old landing.
            Shape(Ink, 0,4, 19,7, 37,3, 26,10, 53,11, 28,13, 12,11, 0,18);
            Line(5, 5, 21, 7, ice);
            Line(26, 9, 49, 10, frost);
            Line(32, 11, 58, 4, Ink);
            Line(23, 11, 36, 20, Ink);
            for (int i = 0; i < 7; ++i)
            {
                int x = 130 + i * 5, y = 2 + i % 3 * 6;
                Bough(x, y, 10, Ink, 0x242d56, 0x3b588b);
                Disc(x, y - 5, 8, 2, frost);
            }
            Blossom(29, 13);
            Blossom(46, 8);
            Lantern(15, 27, 20);
            Rect(9, 20, 12, 2, frost);
            Rect(11, 19, 9, 1, silver);
            Table(63, 0x15223a, 0x6689b1);
            Rect(0, 62, Width, 1, ice);

            for (int i = 0; i < 2; ++i)
            {
                int d = i == 0 ? 1 : -1;
                int x = i == 0 ? 50 : 106;
                int band = i == 0 ? 0xa7d7d6 : 0xeb4c33;
                int coat = i == 0 ? 0x194e65 : 0x802542;
                int fold = i == 0 ? 0x2d8586 : 0xb83136;
                int rim = i == 0 ? 0x74dbd4 : 0xff884f;
                Disc(x, 78, 27, 6, Ink);
                Disc(x - d * 4, 73, 21, 7, Ink);
                Disc(x - d * 4, 72, 19, 6, coat);
                Shape(Ink, x-21,78, x-16,57, x-5,51, x+4,51, x+16,57, x+22,78);
                Shape(coat, x-18,77, x-14,58, x-4,52, x+4,52, x+15,58, x+20,77);
                Shape(fold, x-d*12,58, x,52, x+d*13,58, x+d*9,68, x+d*3,61, x-d*7,62);
                Line(x - d * 14, 58, x - d * 5, 53, frost);
                Line(x + d * 12, 57, x + d * 18, 70, rim);
                Line(x + d * 7, 62, x + d * 10, 73, Ink);
                Line(x - d * 7, 63, x - d * 12, 74, Plum);
                Line(x - d * 9, 59, x + d * 3, 63, band);
                Line(x + d * 3, 63, x + d * 10, 57, rim);
                Rect(x - 8, 70, 17, 2, Ink);
                Rect(x - 7, 72, 15, 1, fold);
                Disc(x, 46, 10, 11, Ink);
                Disc(x, 35, 5, 4, Ink);
                Rect(x - 3, 37, 7, 2, band);
                Rect(x - 3, 32, 6, 1, frost);
                Line(x + d * 4, 37, x + d * 9, 41, ice);
                Rect(x + d * 9, 47, 2, 5, 0xe68a58);
                Disc(x - d, 43, 8, 5, 0x2a2745);
                Rect(x - 9, 43, 19, 3, band);
                Rect(x - 8, 43, 17, 1, i == 0 ? silver : Coral);
                for (int n = 0; n < 21; ++n)
                {
                    int u = x - d * (7 + n), v = 45 + n / 3 + (int)(2 * Math.Sin(n * 0.4));
                    Rect(u, v, 1, n < 14 ? 3 : 2, band);
                    Pixel(u, v, rim);
                    if (i == 1)
                    {
                        int lockX = x - d * (5 + n / 4 + (int)(2 * Math.Sin(n * 0.37)));
                        Rect(lockX, 38 + n, 4, 1, Ink);
                    }
                }
            }

            // Two cups joined by one red cord, directly below the moon's reflection.
            Disc(78, 82, 26, 5, Ink);
            Rect(60, 74, 4, 8, Plum);
            Rect(92, 74, 4, 8, Plum);
            Disc(78, 74, 24, 5, 0x64283c);
            Disc(78, 71, 24, 5, 0xe78753);
            Disc(78, 71, 23, 4, 0x934137);
            for (int u = 71; u <= 85; u += 14)
            {
                Rect(u - 3, 69, 7, 2, Gold);
                Disc(u, 66, 5, 3, frost);
                Disc(u, 65, 5, 2, silver);
                Disc(u, 65, 4, 1, 0xffb141);
                Rect(u - 2, 65, 3, 1, Light);
                Line(u, 71, 78, 76, Vermilion);
                Line(u, 70, 78, 75, Coral);
            }
            Disc(78, 76, 2, 2, Vermilion);
            Rect(77, 76, 2, 6, Coral);
            Pixel(78, 75, Light);
            Glow(78, 70, 21, Gold, 15);
            for (int i = 0; i < 12; ++i)
            {
                int u = i < 6 ? i * 9 : 156 - (i - 6) * 9;
                int v = i % 6 * 3 + 80;
                Bough(u, v, 15, Ink, 0x284664, frost);
                Disc(u, v - 7, 11, 3, frost);
                Disc(u + 1, v - 8, 8, 2, ice);
            }
        }
    }
}
