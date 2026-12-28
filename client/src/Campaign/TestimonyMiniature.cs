using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;

namespace Hanul.Client.Campaign;

/// <summary>The broken seal stays on the order even when all five tallies have been tied.</summary>
internal partial class TestimonyMiniature : Control
{
    private const int Width = 156, Height = 96, Places = CampaignWorld.ReliefPlaces;
    private static readonly ImageTexture?[,] Panels = new ImageTexture?[Enum.GetValues<FieldKitchenChoice>().Length, Places + 1];
    private double _elapsed;
    private int _frame;

    internal Testimony Report { get; set; }

    public override void _EnterTree() => GameOptions.GraphicsQualityChanged += UpdateMotion;

    public override void _Ready()
    {
        Size = CustomMinimumSize = new Vector2(Width, Height);
        TextureFilter = TextureFilterEnum.Nearest;
        MouseFilter = MouseFilterEnum.Ignore;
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
        _frame = (_frame + 1) % 48;
        QueueRedraw();
    }

    public override void _Draw()
    {
        int hands = Math.Clamp(Report.Hands, 0, Places);
        ref ImageTexture? panel = ref Panels[(int)Report.Meal, hands];
        if (panel is null)
        {
            using var image = Image.CreateFromData(Width, Height, false, Image.Format.Rgb8, new StillLife().Paint(Report.Meal, hands));
            panel = ImageTexture.CreateFromImage(image);
        }
        DrawTexture(panel, Vector2.Zero);
        // Match the rack in the lane. If the levy was short, an empty socket
        // replaces the red mark on each place that nobody could fill.
        if (Report.Stage == TestimonyStage.Mustered)
        {
            for (int i = Math.Max(0, Report.Diverted); i < hands; ++i)
            {
                int offset = i - 2;
                int x = 77 + 16 * offset, y = 74 - offset * offset;
                DrawRect(new Rect2(x - 3, y - 4, 7, 9), new Color("#292235"));
                DrawRect(new Rect2(x - 2, y, 5, 1), new Color("#ffde96"));
            }
        }
        if (GameOptions.LowGraphics || UiFx.Still)
            return;

        // Only the wick and air move. The print remains readable with either effect disabled.
        int bend = Mathf.RoundToInt(Mathf.Sin(_frame * 0.9f));
        DrawRect(new Rect2(28 + bend, 14 + bend, 2, 5), new Color(1, 0.97f, 0.74f, 0.8f));
        for (int i = 0; i < 9; i++)
        {
            float f = ((_frame + 13 * i) % 48) / 48f;
            bool steam = i < 4 && Report.Meal == FieldKitchenChoice.Tend;
            int x = steam ? 119 + 6 * i : 10 + 7 * i;
            int y = steam ? 44 : 35 - i % 4 * 3;
            x += Mathf.RoundToInt(2 * Mathf.Sin(f * Mathf.Tau + i));
            y -= (int)(21 * f);
            float light = Mathf.Sin(f * Mathf.Pi);
            DrawRect(new Rect2(x, y, 1, steam ? 4 : 1), new Color(1, 0.94f, 0.76f, light * (steam ? 0.52f : 0.78f)));
        }
    }

    private sealed class StillLife
    {
        private const int Ink = 0x110f23, Brass = 0xe79a44, Gold = 0xffcf67, Ivory = 0xfff0bc;
        private readonly byte[] _pixels = new byte[Width * Height * 3];

        public byte[] Paint(FieldKitchenChoice meal, int hands)
        {
            Night();
            Desk();
            Lamp();
            Order();
            if (meal == FieldKitchenChoice.Tend) Bowl();
            else if (meal == FieldKitchenChoice.Share) Sack();
            else Chest();
            Seal();

            for (int i = 0; i < Places; ++i)
                Tally(i - 2, i >= hands);
            Border();
            return _pixels;
        }

        private void Dot(int x, int y, int c)
        {
            if ((uint)x >= Width || (uint)y >= Height) return;
            int k = 3 * (x + Width * y);
            _pixels[k] = (byte)(c >> 16);
            _pixels[k + 1] = (byte)(c >> 8);
            _pixels[k + 2] = (byte)c;
        }

        private void Box(int l, int t, int r, int b, int c)
        {
            for (int y = t; y <= b; ++y)
                for (int x = l; x <= r; ++x)
                    Dot(x, y, c);
        }

        private void Line(int x, int y, int u, int v, int c)
        {
            int n = Math.Max(1, Math.Max(Math.Abs(x - u), Math.Abs(y - v)));
            for (int i = 0; i <= n; ++i)
                Dot(x + (u - x) * i / n, y + (v - y) * i / n, c);
        }

        private void Oval(int x, int y, int rx, int ry, int c)
        {
            for (int j = -ry; j <= ry; ++j)
            {
                int w = (int)Math.Round(rx * Math.Sqrt(1.0 - (double)(j * j) / (ry * ry)));
                Box(x - w, y + j, x + w, y + j, c);
            }
        }

        private static int Blend(int a, int b, int ratio)
        {
            ratio = Math.Clamp(ratio, 0, 100);
            int Channel(int n) => (((a >> n) & 255) * (100 - ratio) + ((b >> n) & 255) * ratio) / 100;
            return Channel(16) << 16 | Channel(8) << 8 | Channel(0);
        }

        private void Light(int x, int y, int rx, int ry, int c, int power)
        {
            for (int v = Math.Max(0, y - ry); v <= Math.Min(Height - 1, y + ry); ++v)
            {
                for (int u = Math.Max(0, x - rx); u <= Math.Min(Width - 1, x + rx); ++u)
                {
                    int f = 100 - (u - x) * (u - x) * 100 / (rx * rx) - (v - y) * (v - y) * 100 / (ry * ry);
                    if (f <= 0) continue;
                    int k = 3 * (u + v * Width);
                    int old = _pixels[k] << 16 | _pixels[k + 1] << 8 | _pixels[k + 2];
                    Dot(u, v, Blend(old, c, f * f * power / 10000));
                }
            }
        }

        private void Night()
        {
            // A cold band of moonlight between two paper screens.
            for (int y = 0; y < 32; ++y)
                Box(0, y, 155, y, Blend(0x141844, 0x95d5e1, y * 4));
            Light(75, 11, 22, 22, 0x85e6ff, 72);
            Oval(75, 11, 6, 6, 0xc5ffff);
            Box(77, 13, 96, 13, 0x9adbfc);
            Box(57, 15, 72, 15, 0xb1effa);
            for (int x = 38; x < 118; x++)
            {
                int h = 20 - Math.Abs(x - 75) / 5 + (int)(3 * Math.Sin(x * 0.21));
                Box(x, h, x, 31, Blend(0x36538a, 0x3e2563, (x + 5) % 7));
                Box(x, h + 4 + x % 3, x, 31, 0x1d3055);
            }
            for (int i = 0; i < 3; i++)
            {
                int x = 53 + i * 24, y = 22 + 4 * (i % 2);
                for (int u = -13; u <= 13; u++)
                {
                    int eave = y - u * u / 44;
                    int tile = eave - (15 - Math.Abs(u)) / 2;
                    Box(x + u, tile, x + u, eave, Ink);
                    Dot(x + u, tile, 0x5383ae);
                }
                for (int j = 0; j < 5; ++j)
                    Box(x - 7 + 3 * j, y + 1, x - 6 + 3 * j, y + 3, j % 3 == 0 ? Brass : 0x985454);
            }
            for (int side = 0; side < 2; ++side)
            {
                int x = side * 112;
                Box(x, 0, x + 43, 31, Ink);
                for (int i = 0; i < 5; ++i)
                    for (int j = 0; j < 3; ++j)
                    {
                        int u = x + 3 + i * 8, v = 1 + j * 10;
                        Box(u, v, u + 5, v + 7, Blend(0x21182f, 0x446694, 12 + j * 16 + (side == 0 ? i : 4 - i) * 8));
                        Dot(u + 2, v + 3, 0x29304c);
                    }
                Box(x + (side == 0 ? 41 : 2), 0, x + (side == 0 ? 41 : 2), 31, 0x936264);
            }
            Box(0, 28, 155, 33, Ink);
            Box(43, 28, 111, 28, 0x566697);
            // A few plum blossoms lean into the window.
            Line(154, 21, 134, 12, Ink);
            Line(154, 22, 134, 13, Ink);
            Line(134, 12, 112, 9, Ink);
            Line(124, 11, 116, 5, Ink);
            Line(141, 16, 120, 22, Ink);
            Line(132, 18, 123, 16, Ink);
            Bloom(117, 6);
            Bloom(126, 11);
            Bloom(121, 21);
            Bloom(134, 16);

            void Bloom(int x, int y)
            {
                Oval(x, y, 2, 1, 0xbf3d5c);
                Oval(x, y, 1, 2, 0xe96a70);
                Dot(x - 1, y - 1, 0xffac90);
                Dot(x, y, Gold);
            }
        }

        private void Desk()
        {
            for (int y = 33; y < Height; y++)
            {
                int timber = Blend(0x713547, 0x27152d, (y - 33) * 2);
                Box(0, y, 155, y, timber);
                for (int i = 0; i < 8; i++)
                {
                    int x = (i * 67 + y * y * 19 + i * y * 3) % 156;
                    Box(x, y, x + (y * i) % 13, y, Blend(timber, i % 2 == 0 ? Brass : Ink, 15));
                }
            }
            for (int y = 34; y < Height; y += 17)
            {
                Line(0, y, 155, y + 3, Ink);
                Line(0, y + 1, 155, y + 4, 0x843e4b);
            }
            Light(46, 45, 112, 67, 0xf96627, 73);
            Light(31, 46, 62, 40, 0xffdc71, 80);
            // Loose coins at the edge of the table.
            for (int i = 0; i < 3; ++i)
            {
                int x = 16 + (i % 2) * 12 + i * 2, y = 65 + i * 6;
                Oval(x, y + 2, 8, 4, Ink);
                Oval(x, y, 8, 4, 0x8b5240);
                Oval(x, y - 1, 7, 3, Brass);
                Line(x - 5, y - 3, x + 4, y - 3, Ivory);
                Box(x - 2, y - 2, x + 2, y, 0x6f3031);
                Box(x - 2, y + 1, x + 2, y + 1, Gold);
            }
        }

        private void Seal()
        {
            Oval(134, 83, 15, 5, Ink);
            Box(124, 75, 144, 82, 0x58152c);
            Box(124, 75, 127, 81, 0xb12236);
            Box(124, 73, 143, 77, 0xd43b32);
            Box(125, 73, 141, 73, 0xff9955);
            Box(129, 66, 138, 75, Ink);
            Oval(133, 68, 6, 5, 0x1c484b);
            Oval(131, 66, 4, 3, 0x31ad94);
            Line(129, 65, 132, 64, Ivory);
            Box(129, 71, 138, 71, Brass);
        }

        private void Lamp()
        {
            Oval(27, 53, 20, 5, 0x732440);
            Oval(27, 50, 15, 5, Ink);
            Oval(27, 49, 14, 4, Brass);
            Oval(27, 48, 13, 4, 0x842f23);
            Oval(27, 47, 10, 3, 0xe1711d);
            Box(24, 33, 30, 47, Ink);
            Box(26, 35, 27, 47, Gold);
            Oval(27, 40, 5, 2, 0x411424);
            Box(23, 39, 30, 39, Gold);
            Oval(27, 30, 14, 7, Ink);
            Oval(27, 29, 14, 6, 0x852830);
            Oval(27, 27, 16, 5, Gold);
            Oval(27, 27, 14, 4, 0xaa4220);
            Oval(27, 27, 12, 2, 0xed771e);
            Box(12, 29, 15, 29, Ivory);
            Box(32, 31, 37, 31, Ivory);
            Light(29, 21, 42, 42, 0xf95918, 76);
            Light(29, 20, 20, 23, 0xffc132, 86);
            Oval(29, 22, 4, 5, 0xfffa97);
            Oval(28, 18, 3, 4, 0xfffa97);
            Line(28, 17, 30, 11, Gold);
            Oval(29, 22, 2, 4, 0xffffec);
            Line(29, 24, 28, 28, 0x951a14);
        }

        private void Order()
        {
            // Two broken halves of the seal on a slanted, unrolled order.
            for (int i = 0; i < 62; ++i)
            {
                int x = 45 + i, y = 39 - i / 8;
                int shade = Blend(0xffdf85, 0xcc7651, i);
                Line(x, y, x + 5, y + 33, 0x712433);
                Line(x, y, x + 4, y + 29, shade);
                Dot(x, y, Ivory);
                Dot(x, y + 2, 0xbc5239);
                Dot(x + 3, y + 26, 0xbe5d37);
                if (i % 9 == 0 && i < 54)
                    Line(x + 1, y + 3, x + 3, y + 24, Blend(shade, 0x9e4c47, 23));
            }
            for (int x = 44; x <= 105; x += 61)
            {
                for (int i = -3; i <= 3; i++)
                {
                    int y = x == 44 ? 36 : 29;
                    Line(x + i, y, x + i + 4, y + 34, i is -3 or 3 ? Ink : i == -1 ? Ivory : Brass);
                }
                Box(x - 2, x == 44 ? 34 : 27, x + 1, x == 44 ? 37 : 30, Ink);
                Dot(x - 1, x == 44 ? 34 : 27, Gold);
            }
            for (int i = 0; i < 13; ++i)
            {
                int x = 52 + i * 4, y = 44 - i / 2;
                int n = i * 13 % 7 + 6;
                Line(x, y, x + 1, y + n, 0xa64c36);
                Dot(x + 1, y + 1, 0x723043);
                Dot(x + 2, y + n - 4, 0x723043);
                Dot(x, y + n - 1, 0x773032);
            }
            Oval(77, 49, 10, 8, 0x832136);
            Oval(77, 47, 10, 8, 0xd82a2c);
            Oval(77, 47, 8, 6, 0xff6132);
            Oval(77, 47, 7, 5, 0xb6132d);
            Line(70, 42, 75, 40, Gold);
            Line(81, 44, 83, 47, 0xf77738);
            Line(75, 39, 78, 45, Ivory);
            Line(78, 45, 74, 49, Ivory);
            Line(74, 49, 79, 56, Ivory);
            Line(76, 39, 79, 45, 0x531a34);
            Line(79, 45, 75, 49, 0x531a34);
            Line(75, 49, 80, 56, 0x531a34);
            Light(50, 41, 29, 27, Gold, 34);
        }

        private void Bowl()
        {
            Oval(129, 62, 20, 4, Ink);
            Box(119, 56, 139, 61, 0x104552);
            Box(120, 61, 138, 61, 0x25978f);
            Oval(129, 50, 19, 10, Ink);
            Oval(129, 50, 18, 9, 0x0b384b);
            Oval(128, 50, 17, 8, 0x117783);
            Oval(124, 49, 13, 8, 0x29b29b);
            Line(113, 50, 117, 54, Ivory);
            Oval(129, 45, 19, 7, 0xa4ffcd);
            Oval(129, 45, 17, 6, 0x175c71);
            Oval(129, 46, 16, 5, 0xffcf66);
            Oval(128, 46, 15, 4, Ivory);
            for (int i = 0; i < 12; ++i)
            {
                int x = 116 + i * 2, y = 44 + i * 7 % 5;
                Box(x, y, x + 1, y, i % 3 == 0 ? 0x429565 : 0xe89841);
            }
            Line(134, 46, 146, 31, 0x6c3031);
            Line(135, 46, 147, 31, 0xa55037);
            Line(134, 45, 146, 30, Gold);
            Oval(132, 47, 4, 1, Brass);
        }

        private void Sack()
        {
            Oval(129, 62, 21, 4, Ink);
            Oval(129, 50, 19, 13, Ink);
            Oval(129, 50, 18, 12, 0x733337);
            Oval(126, 49, 15, 12, 0xc26b32);
            Oval(122, 49, 11, 11, 0xe99843);
            for (int i = 0; i < 7; ++i)
                Line(116 + i * 4, 43, 113 + i * 5, 51 + i % 4, i % 2 == 0 ? 0x984833 : Gold);
            Oval(129, 41, 16, 6, 0x53203a);
            Oval(129, 39, 17, 6, Brass);
            Oval(129, 38, 15, 5, 0x64283b);
            Oval(129, 38, 13, 4, Gold);
            Oval(128, 36, 10, 5, Ivory);
            for (int i = 0; i < 16; ++i)
            {
                int x = 118 + i * 11 % 21, y = 34 + i * 3 % 7;
                Line(x, y, x + 1, y, i % 2 == 0 ? 0xffd07c : 0xfffcdb);
            }
            Line(119, 46, 127, 58, 0x8d3527);
            Line(118, 46, 126, 58, 0xec4d2e);
            Line(121, 45, 118, 55, 0xc71f2a);
            for (int i = 0; i < 8; ++i)
                Line(108 + i * 2, 61 + i * 3 % 7, 109 + i * 2, 61 + i * 3 % 7, Ivory);
        }

        private void Chest()
        {
            Oval(130, 61, 22, 4, Ink);
            Box(111, 34, 148, 61, Ink);
            Box(113, 35, 146, 43, 0x5e6e92);
            Box(113, 44, 146, 59, 0x26213f);
            Box(113, 44, 140, 58, 0x453655);
            Box(113, 45, 146, 46, Ink);
            Box(113, 43, 146, 43, 0x879bb1);
            Box(113, 35, 146, 35, 0x90bbd4);
            for (int x = 116; x < 146; x += 23)
            {
                Box(x, 34, x + 3, 59, 0x9e642d);
                Box(x, 35, x + 2, 42, Gold);
                Box(x, 43, x + 1, 58, Brass);
                Dot(x + 1, 50, Ivory);
                Dot(x + 1, 56, Ivory);
            }
            Line(113, 36, 146, 42, 0xdb3924);
            Line(113, 42, 146, 36, 0xdd2b34);
            Box(128, 38, 130, 56, 0xc6212d);
            Oval(129, 46, 5, 4, 0xa40e32);
            Oval(128, 45, 4, 3, 0xf2552f);
            Line(127, 44, 129, 46, Gold);
            Line(127, 46, 129, 44, Gold);
        }

        private void Tally(int offset, bool tied)
        {
            // Five wooden badges fan out from the foot of the scroll. A turquoise
            // knot replaces each vermilion dot as the town fills another place.
            int x = 77 + 16 * offset, y = 60 - offset * offset;
            int lean = offset * 2;
            for (int i = 0; i <= 28; ++i)
            {
                int u = x + lean * (i - 14) / 28;
                int w = i < 3 ? 3 + i : 5;
                Box(u - w, y + i, u + w + 2, y + i + 3, Ink);
                Box(u - w, y + i, u + w + 1, y + i + 1, 0x864124);
                Box(u - w, y + i, u + w, y + i, Blend(0xffdf87, 0xc55e38, i * 3));
                Dot(u - w, y + i, Ivory);
                Dot(u + 3, y + i, 0xca7032);
            }
            Box(x - lean / 2 - 3, y, x - lean / 2 + 3, y, Ivory);
            Oval(x - lean / 3, y + 5, 1, 1, 0x663129);
            if (tied)
            {
                Box(x - 6, y + 12, x + 6, y + 16, 0x0e3745);
                Box(x - 6, y + 12, x + 6, y + 14, 0x0bb090);
                Line(x - 4, y + 10, x + 3, y + 19, 0x126268);
                Line(x + 4, y + 10, x - 3, y + 19, 0x126268);
                Oval(x, y + 14, 3, 3, 0x155868);
                Oval(x - 1, y + 13, 2, 2, 0x33d2af);
                Dot(x - 1, y + 12, Ivory);
            }
            else
            {
                Oval(x, y + 14, 3, 4, 0x9f1731);
                Oval(x, y + 13, 3, 3, 0xed2c21);
                Dot(x - 1, y + 12, 0xffb556);
            }
            Line(x - 2 + lean / 3, y + 24, x + 2 + lean / 3, y + 24, 0x913736);
        }

        private void Border()
        {
            for (int x = 0; x < Width; ++x)
            {
                for (int y = 0; y < Height; ++y)
                {
                    int u = Math.Min(x, Width - x - 1);
                    int v = Math.Min(y, Height - y - 1);
                    if (u * v == 0) Dot(x, y, Ink);
                    else if (u == 1 || v == 1) Dot(x, y, u + v < 11 ? Brass : 0x865657);
                    else if (u + v == 6) Dot(x, y, Gold);
                }
            }
        }
    }
}
