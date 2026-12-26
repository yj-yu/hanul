using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

/// <summary>Roadside encounter and village ledger vignettes at the foot of the white peak.</summary>
internal partial class RoadsideMiniature : Control
{
    private const int Width = 156, Height = 94, Bleed = 4;
    private static ImageTexture? _peaks, _crossing;
    private static readonly ImageTexture?[] Scenes = new ImageTexture?[4];
    private int _stage, _frame;
    private double _time;
    public int Stage
    {
        get => _stage;
        set
        {
            int next = Math.Clamp(value, 0, Scenes.Length - 1);
            if (_stage == next) return;
            _stage = next;
            QueueRedraw();
        }
    }

    public override void _EnterTree()
    {
        GameOptions.GraphicsQualityChanged += Motion;
        Motion();
    }

    public override void _Ready()
    {
        Size = CustomMinimumSize = new Vector2(Width, Height);
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.Nearest;
    }

    public override void _ExitTree() => GameOptions.GraphicsQualityChanged -= Motion;

    private void Motion()
    {
        SetProcess(!GameOptions.LowGraphics && !UiFx.Still);
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree() || UiFx.Still) return;
        _time += delta;
        if (_time < .125) return;
        _time %= .125;
        _frame = (_frame + 1) % 96;
        QueueRedraw();
    }

    public override void _Draw()
    {
        // Pan the two distant planes behind a steady foreground. All six prints are shared.
        bool still = UiFx.Still || GameOptions.LowGraphics;
        float phase = _frame * Mathf.Tau / 96;
        float pan = still ? 0 : Mathf.Sin(phase);
        Plane(_peaks ??= new Print().Mountains(), Mathf.RoundToInt(pan * 3));
        Plane(_crossing ??= new Print().Bridge(), Mathf.RoundToInt(pan * 1.5f));
        Plane(Scenes[Stage] ??= new Print().Road(Stage), 0);
        if (still) return;

        for (int i = 0; i < 10; ++i)
        {
            float t = ((_frame + i * 7) % 24) / 24f;
            int x = 15 + (37 * i) % 125 + Mathf.RoundToInt(3 * Mathf.Sin(phase * 2 + i));
            int y = 70 - i * 3 - (int)(12 * t);
            DrawRect(new Rect2(x, y, 1, 1), new Color(1, .93f, .59f, .85f * Mathf.Sin(t * Mathf.Pi)));
        }
        if (Stage == 0)
        {
            for (int i = 0; i < 3; ++i)
            {
                float t = ((_frame + i * 5) % 16) / 16f;
                int x = 52 + i * 3 + Mathf.RoundToInt(Mathf.Sin(t * Mathf.Tau));
                DrawRect(new Rect2(x, 75 - (int)(10 * t), 1, 3), new Color(1, .96f, .83f, .55f * Mathf.Sin(t * Mathf.Pi)));
            }
        }
        int lamp = Stage == 3 ? 60 : 18;
        DrawRect(new Rect2(lamp - 1, 43, 3, 4), new Color(1, 1, .92f, .35f + .3f * Mathf.Sin(phase * 17)));
    }

    private void Plane(ImageTexture texture, int offset) =>
        DrawTextureRectRegion(texture, new Rect2(0, 0, Width, Height), new Rect2(Bleed + offset, 0, Width, Height));

    // Integer pixel coordinates are local to the visible print. Bleed is never drawn outside the card.
    private sealed class Print
    {
        private const int W = Width + 2 * Bleed;
        private const int Ink = 0x110f23, Plum = 0x432037, Brass = 0xf2a34f, Gold = 0xffce64, Cream = 0xfff0bc;
        private readonly byte[] _pixels = new byte[4 * W * Height];

        private ImageTexture Bake()
        {
            using var image = Image.CreateFromData(W, Height, false, Image.Format.Rgba8, _pixels);
            return ImageTexture.CreateFromImage(image);
        }

        private void Dot(int x, int y, int color)
        {
            if ((uint)(x + Bleed) >= W || (uint)y >= Height) return;
            int p = 4 * (x + Bleed + y * W);
            _pixels[p] = (byte)(color >> 16);
            _pixels[p + 1] = (byte)(color >> 8);
            _pixels[p + 2] = (byte)color;
            _pixels[p + 3] = 255;
        }

        private void Fill(int x, int y, int w, int h, int c)
        {
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++) Dot(x + i, y + j, c);
        }

        private void Line(int x, int y, int u, int v, int c)
        {
            int n = Math.Max(1, Math.Max(Math.Abs(u - x), Math.Abs(v - y)));
            for (int i = 0; i <= n; i++) Dot(x + (u - x) * i / n, y + (v - y) * i / n, c);
        }

        private void Oval(int x, int y, int rx, int ry, int c)
        {
            for (int j = -ry; j <= ry; j++)
            {
                int r = (int)Math.Round(rx * Math.Sqrt(1.0 - (double)(j * j) / (ry * ry)));
                Fill(x - r, y + j, 2 * r + 1, 1, c);
            }
        }

        private static int Tint(int a, int b, int t)
        {
            t = Math.Clamp(t, 0, 100);
            int Channel(int bit) => (((a >> bit) & 255) * (100 - t) + ((b >> bit) & 255) * t) / 100;
            return Channel(16) << 16 | Channel(8) << 8 | Channel(0);
        }

        private void Halo(int x, int y, int radius, int c, int strength)
        {
            for (int v = Math.Max(0, y - radius); v <= Math.Min(y + radius, Height - 1); ++v)
                for (int u = Math.Max(-Bleed, x - radius); u <= Math.Min(x + radius, Width + Bleed - 1); ++u)
                {
                    int p = 4 * (u + Bleed + W * v);
                    int t = 100 - ((u - x) * (u - x) + (v - y) * (v - y)) * 100 / (radius * radius);
                    if (t <= 0) continue;
                    if (_pixels[p + 3] == 0)
                    {
                        Dot(u, v, c);
                        _pixels[p + 3] = (byte)(t * t * strength / 4300);
                        continue;
                    }
                    int old = _pixels[p] << 16 | _pixels[p + 1] << 8 | _pixels[p + 2];
                    Dot(u, v, Tint(old, c, t * t * strength / 10000));
                }
        }

        public ImageTexture Mountains()
        {
            for (int y = 0; y < 49; y++)
            {
                int c = y < 17 ? Tint(0x351d67, 0xf1656b, y * 6) : Tint(0xf1656b, 0xffcd6a, 6 * (y - 17));
                Fill(-Bleed, y, W, 1, c);
            }
            Halo(46, 24, 33, Gold, 97);
            Oval(46, 24, 9, 9, 0xfff7b0);
            for (int i = 0; i < 13; ++i)
            {
                int x = i * 43 % 153, y = 6 + i * 7 % 20;
                Fill(x - 16, y, 24, 1, y > 15 ? 0xffcd7e : 0xdd6274);
                Fill(x - 7, y - 1, 14, 1, y > 15 ? 0xffb564 : 0xca4f79);
            }
            for (int i = 0; i < 3; ++i)
            {
                int x = 50 + i * 6, y = 16 - i * 2 + i % 2 * 5;
                Dot(x, y, Plum);
                Dot(x - 1, y - 1, Plum);
                Dot(x + 1, y - 1, Plum);
            }
            for (int x = -Bleed; x < Width + Bleed; x++)
            {
                int y = 30 + (int)(4 * Math.Sin((x + 4) * .15) + 2 * Math.Sin(x * .55));
                Fill(x, y, 1, 49 - y, Tint(0xab526e, 0xff9952, 99 - 3 * Math.Abs(x - 46)));
            }
            Peak(130, 13, 36, 0xd17284, 0x694d81);
            Peak(95, 5, 42, 0xb15b79, 0x433964);
            Peak(80, 18, 26, 0x965374, 0x433964);
            for (int x = -Bleed; x < Width + Bleed; x++)
            {
                int h = 43 - Math.Abs(x - 55) / 7 + (int)(2 * Math.Sin(x * .28));
                Fill(x, h, 1, 51 - h, Tint(0x38305a, 0xb75162, 86 - 2 * Math.Abs(x - 55)));
            }
            Halo(48, 36, 20, 0xff9442, 52);
            return Bake();
        }

        private void Peak(int x, int y, int span, int light, int shade)
        {
            for (int i = -span; i <= span; i++)
            {
                int h = y + Math.Abs(i) * (46 - y) / span + (int)(1.8 * Math.Sin(.45 * i)) + Math.Abs(i * 5 % 3);
                for (int j = h; j < 49; ++j)
                {
                    int d = j - y, facet = i - d / 5 + (int)(1.8 * Math.Sin(j * .51));
                    bool sun = facet <= 0;
                    int ray = (i * 19 / Math.Max(1, d) + d / 8 + 43) % 11;
                    bool snow = d < 7 + ray || (sun && h - y < 22 && j - h < 3);
                    int c = snow ? sun ? Cream : 0xb4a1ce : sun ? light : shade;
                    if (ray <= 2) c = Tint(c, sun ? Brass : 0x222548, 36);
                    Dot(x + i, j, Tint(c, 0xd46678, (j - 28) * 4));
                }
            }
        }

        private void Pine(int x, int y, int height, int c, int rim)
        {
            Fill(x, y - height, 1, height, c);
            for (int j = 0; j < height * 4 / 5; ++j)
            {
                int w = ((j % Math.Max(4, height / 6)) + j / 3) / 2;
                int v = y - height + j;
                Fill(x - w, v, 2 * w + 1, 1, c);
                if (x > 46 && j % 3 != 1) Fill(x - w, v, 1 + w / 3, 1, rim);
                if (x < 46 && j % 3 != 2) Fill(x + w - w / 3, v, 1 + w / 3, 1, rim);
                if (w > 2 && j % 2 == 0) Dot(x + w - 1, v + 1, c);
            }
        }

        public ImageTexture Bridge()
        {
            for (int x = -Bleed; x < Width + Bleed; ++x)
            {
                int h = 46 - Math.Abs(x - 60) / 9;
                Fill(x, h, 1, 37, 0x24304b);
                if (x % 3 == 0) Pine(x, h + 1, 4 + Math.Abs(x * 19 % 8), 0x24304b, 0x594160);
            }
            for (int y = 42; y < 84; y++)
            {
                int w = 3 + y - 42;
                int x = 54 + (int)(2.6 * (y - 42)) - w;
                Fill(x, y, w * 2, 1, Tint(0xfec072, 0x34768d, (y - 42) * 7));
                Fill(x + 2, y, (y * y % 14) + 1, 1, y < 52 ? Gold : 0x59bdba);
            }
            for (int i = 0; i < 18; ++i)
            {
                int n = i * i * 13 % 43;
                Pine(n, 52, 9 + i * 7 % 22, 0x192644, 0x654260);
                Pine(111 + i * 7 % 43, 53, 9 + i * i * 7 % 19, 0x12213b, 0x285064);
            }
            for (int d = -44; d <= 44; ++d)
            {
                int x = 99 + d, y = 46 + d * d / 265;
                int arch = 70 - (int)(17 * Math.Sqrt(Math.Max(0, 1 - d * d / 729.0)));
                Fill(x, y, 1, arch - y, 0x272342);
                for (int j = 2; j < arch - y - 2; ++j)
                {
                    if (j % 4 == 1 || (x + j / 4 * 4) % 9 == 0) continue;
                    Dot(x, y + j, j % 4 == 2 ? 0x926276 : 0x64475f);
                }
                Dot(x, arch - 2, 0x514161);
                Fill(x, y, 1, 2, 0xcc7c65);
                Dot(x, y - 1, 0xffbd70);
                Dot(x, y - 4, 0x633451);
                if (d % 8 == 0) Fill(x - 1, y - 6, 2, 6, Plum);
            }
            return Bake();
        }

        public ImageTexture Road(int stage)
        {
            for (int y = 64; y < Height; y++)
            {
                int tint = Tint(0xce7658, 0x361d40, (y - 64) * 4);
                Fill(0, y, Width, 1, tint);
                for (int i = 0; i < 11; ++i)
                    Fill((y * y + i * 31) % Width, y, 1 + y * i % 9, 1, Tint(tint, i % 2 == 0 ? Gold : Plum, 28));
            }
            Pine(7, 68, 66, Ink, 0x363052);
            Pine(151, 74, 68, Ink, 0x293955);
            for (int i = 0; i < 26; ++i)
            {
                int x = i * 11 % 67;
                Oval(x, 62, 6, 2 + x % 9, 0x153342);
                Oval(156 - x / 2, 64, 6, 2 + x % 7, 0x163140);
                Line(x, 58, x + 1, 57, 0xaf4b4a);
                Dot(x, 57, Gold);
            }

            if (stage == 3)
            {
                House();
                Villagers();
            }
            else
            {
                Wall();
                Lamp(18, 45);
                if (stage == 2)
                {
                    Horse(111, 80, 1);
                    Cart();
                }
                else
                {
                    Patient(38, 81);
                    if (stage == 0)
                    {
                        Healer(73, 82);
                        // A bowl of hot water and a roll of linen.
                        Oval(55, 82, 7, 2, Plum);
                        Oval(55, 79, 6, 3, 0x114456);
                        Oval(55, 78, 6, 2, 0x59ddd0);
                        Oval(55, 77, 5, 1, Cream);
                        Fill(83, 78, 8, 4, 0xfc9870);
                        Fill(83, 78, 8, 2, Cream);
                        Fill(86, 78, 2, 4, 0xab413e);
                    }
                    else
                    {
                        // A line of lanterns crests the bridge behind the first rider.
                        for (int i = 0; i < 5; ++i)
                        {
                            int x = 78 + 7 * i, y = 45 + (x - 99) * (x - 99) / 265;
                            Fill(x - 1, y - 5, 3, 6, Ink);
                            Oval(x, y - 6, 1, 1, Ink);
                            Fill(x - 2, y - 4, 1, 5, 0xdd5152);
                            Fill(x + 2, y - 8, 2, 3, 0xda4a34);
                            Dot(x + 2, y - 7, Cream);
                        }
                        Banner();
                        Horse(109, 80, -1);
                        Rider();
                    }
                }
            }

            // Wildflowers and close pine boughs make a dark proscenium.
            for (int i = 0; i < 86; i++)
            {
                int x = i * 49 % Width;
                int v = 91 - (x - 74) * (x - 74) / 330;
                Fill(x - 3, v, 7, 20, Ink);
                Line(x, v, x + i % 5 - 2, v - i % 6, 0x14404a);
                if (i % 6 == 0)
                {
                    Oval(x, v - 4, 2, 1, 0xc7424e);
                    Dot(x - 1, v - 4, Brass);
                }
            }
            for (int j = 0; j < Height; ++j)
                for (int i = 0; i < Width; ++i)
                {
                    int x = Math.Min(i, Width - i - 1), y = Math.Min(j, Height - j - 1);
                    if (x == 0 || y == 0) Dot(i, j, Ink);
                    else if (x == 1 || y == 1) Dot(i, j, x + y < 11 ? Brass : 0x865657);
                    else if (x + y == 6) Dot(i, j, Gold);
                }
            return Bake();
        }

        private void Wall()
        {
            for (int i = 0; i < 6; ++i)
            {
                int x = i * 10, y = 48 + i * 2;
                Fill(x, y, 10, 24 - 2 * i, Ink);
                for (int j = 0; j < 4 - i / 2; ++j)
                {
                    int h = y + j * 5;
                    Fill(x, h, 9, 4, j == 0 ? 0x8d5a6f : 0x403452);
                    Fill(x + 1, h, 7, 1, j == 0 ? Brass : 0x70536a);
                }
            }
            Fill(7, 32, 3, 42, Ink);
            Fill(10, 32, 1, 41, 0x944f32);
            Fill(6, 34, 15, 3, Ink);
            Line(10, 40, 15, 36, Ink);
            Fill(18, 36, 1, 4, Ink);
        }

        private void Lamp(int x, int y)
        {
            Halo(x, y, 22, 0xff6827, 64);
            Fill(x - 4, y - 6, 9, 12, Plum);
            Oval(x, y, 6, 5, 0xbd2723);
            Oval(x, y, 4, 5, 0xff7831);
            Oval(x, y, 3, 4, Gold);
            Fill(x - 1, y - 3, 3, 6, Cream);
            Fill(x - 3, y - 6, 7, 1, Brass);
            Fill(x - 3, y + 6, 7, 1, Brass);
            Fill(x - 1, y + 7, 3, 4, 0xb52232);
            Dot(x, y + 7, Gold);
        }

        // Keep the white wrap and green coat exclusive to the roadside encounter.
        private void Patient(int x, int y)
        {
            Oval(x + 5, y, 19, 3, Plum);
            Oval(x, y - 10, 10, 11, Ink);
            Oval(x, y - 10, 8, 10, 0x0f5064);
            Oval(x + 3, y - 11, 5, 9, 0x16adab);
            Oval(x - 3, y - 9, 5, 8, 0x29798a);
            Fill(x - 8, y - 5, 14, 3, 0xac2541);
            Fill(x - 5, y - 5, 11, 1, 0xf86547);
            // Bent knee and a boot stretched out along the ground.
            Oval(x + 11, y - 6, 6, 7, Ink);
            Oval(x + 11, y - 6, 4, 6, 0x423450);
            Oval(x + 8, y - 3, 7, 3, 0x23304b);
            Fill(x + 13, y - 3, 9, 4, Ink);
            Fill(x + 18, y - 5, 5, 5, Ink);
            Fill(x + 19, y - 5, 3, 1, Brass);
            Line(x + 10, y - 12, x + 14, y - 10, 0xab6263);
            // Arm sling.
            for (int j = 0; j < 4; j++)
                Line(x - 6, y - 9 + j, x + 6, y - 7 + j, j == 3 ? 0xcf7659 : Cream);
            Line(x + 5, y - 5, x + 8, y - 16, 0xe89c70);
            Fill(x + 6, y - 8, 4, 3, 0xf09358);
            Oval(x - 2, y - 23, 9, 9, Ink);
            Oval(x - 6, y - 30, 4, 4, Ink);
            Oval(x, y - 21, 6, 6, 0xb45347);
            Oval(x + 2, y - 21, 5, 5, 0xff9f64);
            Fill(x + 6, y - 21, 2, 2, 0xffb776);
            Line(x + 2, y - 21, x + 5, y - 21, Ink);
            Fill(x + 4, y - 18, 2, 1, 0x973536);
            for (int i = 0; i < 5; ++i)
                Line(x - 10, y - 29 + i, x + 6, y - 27 + i, i == 3 ? 0xe59971 : Cream);
            Oval(x - 10, y - 25, 2, 2, Cream);
            Line(x - 10, y - 25, x - 14, y - 20, 0xffb476);
            Fill(x - 2, y - 26, 3, 2, 0xc14839);
            Line(x - 4, y - 15, x + 4, y - 13, 0x63edd5);
        }

        private void Healer(int x, int y)
        {
            Oval(x - 2, y, 16, 3, Plum);
            Oval(x, y - 7, 12, 8, Ink);
            Oval(x - 2, y - 8, 10, 7, 0xa32942);
            Oval(x, y - 12, 8, 10, 0x63243e);
            Oval(x + 1, y - 14, 7, 7, 0xe2443c);
            Oval(x + 1, y - 13, 4, 6, 0xf77343);
            Line(x - 1, y - 18, x + 4, y - 16, Brass);
            Line(x + 4, y - 16, x + 5, y - 11, 0xffb65f);
            Line(x - 9, y - 5, x - 12, y - 4, 0xe95a3c);
            Line(x - 6, y - 4, x - 7, y - 3, 0xe95a3c);
            Fill(x - 8, y - 7, 15, 2, 0x6a2040);
            Fill(x - 6, y - 7, 12, 1, Brass);
            Line(x + 4, y - 8, x + 9, y - 3, 0xf36e4c);
            Oval(x - 3, y - 24, 9, 9, Ink);
            Oval(x + 5, y - 29, 5, 5, Ink);
            Oval(x - 7, y - 22, 5, 6, 0xf69b59);
            Oval(x - 1, y - 27, 8, 5, Ink);
            Line(x - 6, y - 30, x, y - 31, 0x69425e);
            Line(x + 1, y - 25, x - 1, y - 22, 0x58274b);
            Dot(x - 8, y - 19, 0xac3735);
            Fill(x - 4, y - 22, 2, 2, 0xe95835);
            Dot(x - 3, y - 21, Gold);
            Fill(x - 11, y - 23, 3, 2, Ink);
            Line(x - 6, y - 17, x + 3, y - 20, Cream);
            Fill(x + 1, y - 30, 11, 1, Brass);
            Oval(x + 6, y - 30, 2, 2, 0xdf3442);
            Dot(x + 6, y - 30, Gold);
            // An outstretched sleeve and a clean dressing.
            for (int j = 0; j < 6; ++j)
                Line(x, y - 13 + j, x - 12, y - 12 + j, j < 2 ? 0xff9550 : 0xbf303c);
            Fill(x - 13, y - 13, 3, 7, Gold);
            Fill(x - 19, y - 13, 6, 4, 0xf7955f);
            Fill(x - 21, y - 15, 8, 4, Cream);
            Fill(x - 20, y - 11, 3, 3, 0xffc883);
        }

        private void Banner()
        {
            Line(122, 13, 114, 67, Ink);
            Line(123, 13, 115, 67, Brass);
            Oval(122, 12, 2, 3, Gold);
            for (int i = 0; i < 25; i++)
            {
                int y = 17 + (int)(2 * Math.Sin(i * .25));
                int h = 16 - Math.Max(0, 6 - Math.Abs(i - 18));
                Fill(123 + i, y, 1, h, Ink);
                Fill(123 + i, y + 1, 1, h - 2, Tint(0xb01333, 0xff6941, (i % 14) * 6));
                Dot(123 + i, y + 1, Gold);
                if (i is > 2 and < 12)
                {
                    int d = 4 - Math.Abs(i - 7);
                    Fill(123 + i, y + 7 - d, 1, 2 * d + 1, Gold);
                }
            }
        }

        private void Horse(int x, int y, int direction)
        {
            Oval(x, y, 26, 3, Plum);
            for (int i = 0; i < 4; i++)
            {
                int a = x + (i < 2 ? -11 : 10) * direction, b = a + (i % 2 == 0 ? -6 : 4);
                for (int j = 0; j < 4; j++)
                    Line(a + j, y - 15, b + j, y - 1, j == 3 || i % 2 == 0 ? Ink : 0x73353b);
                Fill(b - 1, y - 2, 6, 3, Ink);
            }
            Oval(x, y - 18, 18, 9, Ink);
            Oval(x, y - 18, 17, 7, 0x783138);
            Oval(x, y - 21, 15, 4, 0xb34b32);
            for (int j = 0; j < 4; ++j)
                Line(x - 15 * direction, y - 22 + j, x - 22 * direction, y - 7 + j, Ink);
            for (int j = -6; j <= 6; ++j)
            {
                Line(x + (10 + j) * direction, y - 18, x + (17 + j) * direction, y - 33, Ink);
                if (Math.Abs(j - 1) < 5)
                    Line(x + (10 + j) * direction, y - 18, x + (17 + j) * direction, y - 33, 0x9d4737);
            }
            Line(x, y - 24, x - 13 * direction, y - 24, 0xdf8058);
            Line(x - 12 * direction, y - 24, x - 20 * direction, y - 14, 0xb95d45);
            Line(x + 4 * direction, y - 23, x + 10 * direction, y - 35, Brass);
            Line(x + 5 * direction, y - 22, x + 11 * direction, y - 34, 0xe55d2e);
            Line(x + 15 * direction, y - 17, x + 22 * direction, y - 32, 0xf88649);
            int nose = x + 21 * direction;
            Oval(nose, y - 33, 7, 5, Ink);
            Oval(nose, y - 33, 6, 4, 0xb6533b);
            Line(nose - 3 * direction, y - 36, nose - 4 * direction, y - 41, Ink);
            Line(nose - 2 * direction, y - 36, nose - 3 * direction, y - 41, Ink);
            Oval(nose + 5 * direction, y - 30, 4, 3, 0xed925e);
            Fill(nose + 4 * direction, y - 29, 4, 1, Plum);
            Line(nose + 2 * direction, y - 37, nose + 7 * direction, y - 32, 0xffbe6e);
            Line(nose - 3 * direction, y - 37, nose + 2 * direction, y - 37, Gold);
            Fill(nose, y - 34, 2, 2, Ink);
            Dot(nose, y - 34, Cream);
            Line(nose + 4 * direction, y - 34, nose + 2 * direction, y - 29, Gold);
            Line(nose + 2 * direction, y - 29, x, y - 24, Brass);
            Fill(x - 7, y - 25, 14, 10, 0x192545);
            Fill(x - 7, y - 16, 14, 2, Gold);
            Fill(x - 3, y - 22, 6, 6, 0x15828a);
            for (int i = 0; i < 5; i++) Dot(x - 6 + i * 3, y - 13, 0xfc6b37);
        }

        private void Rider()
        {
            for (int i = 0; i < 19; ++i)
            {
                int u = 111 + i, v = 41 + i / 2;
                Fill(u, v, 1, 11 - i / 2, i % 6 < 3 ? 0x982038 : 0xba283a);
                Dot(u, v, 0xee4935);
                Dot(u, 51, Brass);
            }
            Oval(108, 49, 7, 11, Ink);
            Oval(108, 47, 6, 7, 0xba3137);
            Fill(103, 47, 10, 3, Brass);
            Fill(106, 53, 4, 10, Ink);
            Fill(104, 62, 7, 2, 0x965049);
            Line(105, 45, 98, 51, Gold);
            Line(105, 46, 98, 52, 0xd35239);
            Fill(98, 51, 3, 3, 0xe49358);
            Oval(106, 37, 5, 6, Ink);
            Fill(101, 37, 7, 5, 0xffa56b);
            Fill(102, 38, 2, 1, Ink);
            Fill(99, 35, 15, 2, Ink);
            Fill(102, 34, 9, 1, Gold);
            Oval(108, 30, 3, 2, 0xd42d32);
            Line(109, 29, 116, 28, 0xf65032);
            Line(99, 42, 92, 44, Brass);
            Line(92, 44, 93, 47, Brass);
            Lamp(93, 53);
        }

        private void Cart()
        {
            Oval(61, 82, 32, 4, Plum);
            Line(64, 67, 115, 65, Ink);
            Line(64, 66, 115, 64, Brass);
            Fill(35, 41, 46, 25, 0x351a31);
            Oval(58, 41, 24, 13, Ink);
            Oval(58, 40, 23, 12, 0xcb5c3e);
            Oval(58, 38, 19, 9, Brass);
            for (int i = 0; i < 4; ++i)
                Line(46 + 7 * i, 31, 42 + 8 * i, 43, 0xa63e32);
            Fill(33, 40, 50, 4, 0x8b2735);
            Fill(33, 40, 50, 1, Gold);
            Fill(33, 41, 50, 2, 0x126368);
            for (int i = 0; i < 7; ++i)
            {
                int u = 37 + 7 * i;
                Line(u - 3, 41, u, 43, Cream);
                Line(u, 43, u + 3, 41, Brass);
            }
            Halo(57, 54, 22, 0xf35625, 60);
            // The village ledger records returning supplies, not the fate of the stranger.
            Oval(65, 58, 12, 9, 0xe59644);
            Oval(68, 58, 8, 8, 0xb4522c);
            Fill(62, 48, 9, 3, Brass);
            Fill(61, 51, 10, 2, Plum);
            for (int i = 0; i < 6; ++i)
                Line(64, 53, 54 + 4 * i, 63, i % 2 == 0 ? 0xffb65a : 0x8c422a);
            Bundle(49, 59, 0x1ac4a2, 0x117680);
            Bundle(67, 64, 0xe74953, 0x9c2646);
            for (int x = 35; x <= 81; x += 46)
            {
                Fill(x, 41, 3, 24, Ink);
                Fill(x + 1, 41, 1, 24, Brass);
            }
            Fill(32, 62, 54, 9, Ink);
            Fill(32, 63, 54, 6, 0x8e392e);
            Fill(32, 64, 54, 1, Gold);
            for (int i = 0; i < 5; i++) Fill(35 + 12 * i, 62, 2, 8, Brass);
            foreach (int x in new[] { 46, 73 })
            {
                Oval(x, 74, 10, 10, Ink);
                Oval(x, 74, 8, 8, Brass);
                Oval(x, 74, 7, 7, 0x30203b);
                for (int j = -1; j <= 1; j++) Line(x + j * 6, 68, x - j * 6, 80, 0xb7543e);
                Fill(x - 7, 74, 15, 1, 0xb7543e);
                Oval(x, 74, 2, 2, Gold);
            }
        }

        private void Bundle(int x, int y, int silk, int shade)
        {
            Oval(x, y, 11, 7, Ink);
            Oval(x, y, 10, 6, shade);
            Oval(x - 2, y - 2, 7, 4, silk);
            Line(x - 9, y + 2, x, y - 6, Gold);
            Line(x, y - 6, x + 7, y + 3, Brass);
            Oval(x - 3, y - 7, 3, 2, silk);
            Oval(x + 3, y - 7, 3, 2, shade);
            Fill(x - 1, y - 8, 3, 3, Gold);
            Dot(x - 4, y, Cream);
            Dot(x + 1, y - 1, Cream);
        }

        private void Villagers()
        {
            // The return is seen from the doorway. There is no particular family implied.
            Oval(94, 80, 29, 4, Plum);
            Fill(78, 73, 5, 8, Ink);
            Fill(86, 73, 6, 8, Ink);
            Bundle(76, 60, 0x1ac4a2, 0x117680);
            for (int i = 0; i < 22; i++)
            {
                int w = 5 + i / 4;
                Fill(85 - w, 54 + i, 2 * w, 1, Ink);
                Fill(86 - w, 54 + i, 2 * w - 2, 1, i < 11 ? 0xa75479 : 0x563350);
                Fill(85, 54 + i, w - 1, 1, i < 11 ? 0xd96d73 : 0x7a4263);
            }
            Fill(78, 64, 15, 2, Brass);
            Oval(86, 49, 7, 8, Ink);
            Oval(89, 50, 5, 5, 0xea965c);
            Fill(85, 45, 9, 3, 0x31203a);
            Fill(91, 49, 2, 1, Ink);
            Dot(92, 53, 0xa93a4a);
            Oval(82, 41, 3, 3, Ink);
            Line(81, 44, 85, 42, 0x936980);
            Line(80, 45, 84, 43, 0x936980);
            Line(83, 55, 90, 60, Cream);
            Line(90, 60, 93, 55, Gold);
            for (int i = 0; i < 7; ++i)
                Line(83, 58 + i, 96, 61 + i, i == 6 ? Plum : 0xd77071);
            Fill(94, 61, 3, 6, Gold);
            Fill(97, 63, 4, 3, 0xffae61);
            // A small neighbour reaches up from the step.
            Fill(102, 73, 10, 6, Ink);
            for (int i = 0; i < 9; i++)
            {
                int w = 4 + i / 2;
                Fill(107 - w, 68 + i, w * 2, 1, 0x922642);
                Fill(110 - w, 68 + i, w, 1, 0xe24442);
            }
            Fill(102, 64, 10, 6, Brass);
            Oval(107, 60, 6, 6, Ink);
            Oval(105, 61, 4, 4, 0xffae69);
            Fill(101, 56, 9, 3, Ink);
            Fill(102, 60, 2, 1, Ink);
            Oval(112, 58, 2, 2, 0xda3b4b);
            Dot(112, 58, Gold);
            Line(111, 59, 114, 64, Ink);
            Line(111, 60, 113, 64, Ink);
            for (int i = 0; i < 4; ++i) Line(106, 66 + i, 99, 63 + i, Gold);
            Fill(99, 63, 2, 4, Cream);
        }

        private void House()
        {
            Fill(47, 37, 91, 34, 0x43182a);
            Fill(40, 68, 104, 3, 0xb45b48);
            Fill(36, 71, 109, 4, 0x733446);
            Fill(36, 72, 109, 1, 0xe99060);
            for (int i = 0; i < 14; ++i)
            {
                int x = 52 + i * 6;
                Fill(x, 42, 5, 22, 0xd45524);
                for (int j = 0; j < 3; ++j)
                    Fill(x, 43 + j * 7, 5, 6, j == 1 ? Cream : Gold);
            }
            for (int x = 48; x <= 138; x += 22)
            {
                Fill(x - 2, 37, 5, 31, Ink);
                Fill(x - 1, 38, 3, 30, 0x852731);
                Fill(x, 38, 1, 30, 0xf16b38);
                Fill(x - 3, 39, 7, 2, Brass);
            }
            for (int i = -57; i <= 57; ++i)
            {
                int bottom = 39 - i * i / 378;
                int ridge = bottom - (60 - Math.Abs(i)) / 3;
                int x = 93 + i;
                Fill(x, ridge, 1, bottom - ridge + 2, Ink);
                Fill(x, ridge + 1, 1, bottom - ridge - 3, i % 3 == 0 ? 0x263559 : 0x403759);
                Dot(x, ridge, 0x8880a0);
                Dot(x, bottom - 1, 0x168688);
                Dot(x, bottom + 1, Brass);
            }
            Line(35, 29, 42, 33, Gold);
            Line(144, 33, 151, 29, Gold);
            Halo(96, 49, 40, 0xff692f, 32);
            Lamp(60, 45);
            Lamp(127, 45);
        }
    }
}
