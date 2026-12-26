using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client;

/// <summary>Five wooden tallies and the road to the white peaks.</summary>
internal partial class WitnessFolio : Control
{
    private const int Width = 156, Height = 94;
    private static readonly ImageTexture?[] Pages = new ImageTexture?[SaveSlots.TestimonyCount];
    private int _meal;
    private double _time;

    public int Meal
    {
        get => _meal;
        set
        {
            if (_meal == value) return;
            _meal = value;
            QueueRedraw();
            Motion();
        }
    }

    public override void _Ready()
    {
        Size = CustomMinimumSize = new Vector2(Width, Height);
        TextureFilter = TextureFilterEnum.Nearest;
        MouseFilter = MouseFilterEnum.Ignore;
        GameOptions.GraphicsQualityChanged += Motion;
        Motion();
    }

    public override void _ExitTree() => GameOptions.GraphicsQualityChanged -= Motion;

    private void Motion()
    {
        SetProcess(_meal == 0 && !UiFx.Still && !GameOptions.LowGraphics);
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree() || UiFx.Still || GameOptions.LowGraphics) return;
        int last = (int)(_time * 8);
        _time += delta;
        if ((int)(_time * 8) != last) QueueRedraw();
    }

    public override void _Draw()
    {
        ref var page = ref Pages[_meal];
        if (page == null)
        {
            using var image = Image.CreateFromData(Width, Height, false, Image.Format.Rgb8, new Woodcut().Paint(_meal));
            page = ImageTexture.CreateFromImage(image);
        }
        DrawTexture(page, Vector2.Zero);
        if (_meal != 0 || UiFx.Still || GameOptions.LowGraphics) return;
        for (int i = 0; i < 3; i++)
        {
            for (int k = 0; k < 18; k++)
            {
                float t = ((int)(_time * 8) + i * 9 + k) % 30 / 30f;
                int x = 32 + i * 10 + (int)(3 * Mathf.Sin(8 * t - (float)_time + i));
                int y = 46 - (int)(t * 30);
                float fade = Mathf.Sin(t * Mathf.Pi) * Mathf.Sin(k * Mathf.Pi / 18);
                DrawRect(new Rect2(x, y, 2, 1), new Color(1f, 0.93f, .78f, .55f * fade));
            }
        }
    }

    private sealed class Woodcut
    {
        private const int Ink = 0x17172d, Plum = 0x4a273d, Gold = 0xf6ae53, Cream = 0xffedb2;
        private readonly byte[] _data = new byte[Width * Height * 3];

        public byte[] Paint(int meal)
        {
            if (meal >= 3) Road(meal == 3);
            else Guardroom(meal);
            Frame();
            return _data;
        }

        private void Guardroom(int meal)
        {
            // Town lights framed by the lattice of the old guardroom.
            for (int y = 0; y < 43; ++y)
                Bar(0, y, Width, 1, Mix(0x132245, 0x62869c, y / 43f));
            Oval(48, 16, 14, 14, 0x648fad);
            Oval(48, 16, 11, 11, 0xf9e4b2);
            for (int i = 0; i < 70; ++i)
            {
                int x = i * 53 % Width;
                if (Math.Abs(x - 48) > 13)
                    Bar(x, i * 7 % 32, 1, 1, i % 3 == 1 ? Cream : 0x7d9cbc);
            }
            for (int x = 0; x < Width; ++x)
            {
                int crest = 13 + Math.Abs(x % 62 - 28) / 2 + x % 3;
                Bar(x, crest, 1, 42 - crest, 0x244367);
                int eaves = 26 + Math.Min(8, Math.Abs(x % 45 - 21) / 2);
                Bar(x, eaves, 1, 42 - eaves, 0x192945);
                Bar(x, eaves, 1, 1, 0x477489);
                if (x % 13 is 2 or 3 or 5) Bar(x, 36, 1, 3, x % 5 == 0 ? Gold : 0xcc6a46);
            }
            foreach (int x in new[] { 3, 19, 72, 80, 136, 150 })
            {
                Bar(x, 0, 4, 41, Ink);
                Bar(x, 0, 1, 41, 0x5f4760);
            }
            Bar(0, 5, Width, 3, Ink);
            Bar(0, 39, Width, 4, Ink);
            // Long boards. Warm lamplight comes from outside the frame at the right.
            for (int y = 43; y < Height; y++)
            {
                int corner = y - 43;
                for (int x = 0; x < Width; ++x)
                {
                    float light = 1 - (Math.Abs(x - 104) + 2 * Math.Abs(y - 62)) / 125f;
                    int color = Mix(0x321f36, 0xd87342, Math.Max(0, light));
                    if (corner % 16 == 1) color = Ink;
                    else if (corner % 16 == 2) color = Mix(color, Gold, .4f);
                    else if ((x / (6 + y % 7) + y * 7) % 15 < 2) color = Mix(color, Plum, .24f);
                    Bar(x, y, 1, 1, color);
                }
            }
            for (int n = 0; n < 5; ++n) Token(78 + n * 14, 43 + n * 3, n);
            Oval(38, 75, 31, 7, 0x291b32);
            if (meal == 0) Porridge();
            else Sack(meal == 1);
        }

        private void Frame()
        {
            for (int i = 0; i < Width; ++i)
            {
                Bar(i, 0, 1, 1, Ink);
                Bar(i, Height - 1, 1, 1, Ink);
                int edge = Math.Min(i, Width - 1 - i) < 10 ? Gold : 0x865657;
                Bar(i, 1, 1, 1, edge);
                Bar(i, Height - 2, 1, 1, edge);
            }
            foreach (int x in new[] { 0, Width - 1 })
            {
                int inner = x == 0 ? 1 : Width - 2;
                Bar(x, 0, 1, Height, Ink);
                Bar(inner, 1, 1, Height - 2, 0x865657);
                Bar(inner, 1, 1, 8, Gold);
                Bar(inner, Height - 9, 1, 8, Gold);
            }
        }

        private void Road(bool lead)
        {
            for (int y = 0; y < 43; ++y)
                Bar(0, y, Width, 1, Mix(0x243367, 0xf4a06a, y / 42f));
            Oval(36, 20, 10, 10, Cream);
            for (int x = 0; x < Width; x++)
            {
                int d = Math.Abs(x - 85);
                int crest = Math.Min(9 + d * 3 / 4, 20 + Math.Abs(x % 49 - 23) / 2) + x % 3;
                Bar(x, crest, 1, 43 - crest, x < 85 ? 0x80618a : 0x40477b);
                if (crest < 25)
                    Bar(x, crest, 1, 3 + (x / 3) % 5, x < 85 ? 0xffe9c5 : 0xacbddd);
                int hill = 32 + x % 4 + Math.Abs(x % 36 - 18) / 4;
                Bar(x, hill, 1, 43 - hill, 0x254963);
            }
            for (int y = 43; y < Height; y++)
            {
                int t = y - 43, r = 2 + t * t / 72;
                int x = 80 + (int)(10 * Math.Sin(t / 6.0));
                Bar(0, y, Width, 1, Mix(0x396766, Ink, t / 51f));
                Bar(x - r, y, r * 2, 1, Mix(Cream, 0x995354, t / 51f));
                Bar(x - r, y, 2, 1, Gold);
                Bar(x + r, y, 2, 1, Plum);
                if (t % 3 == 0) Bar(x - r / 2 + t % r, y, 2, 1, 0xc16f51);
            }
            for (int i = 0; i < 16; i++)
            {
                int r = 4 + i / 2, y = 44 + i * 3;
                int margin = r + (i * 19 % (56 - i * 3));
                foreach (int x in new[] { margin, Width - margin - 1 })
                {
                    Bar(x - 1, y - r, 3, r + 2, Ink);
                    for (int j = 0; j < 3 * r; j++)
                    {
                        int w = j / 4 + j % r / 3;
                        Bar(x - w, y - 3 * r + j, 2 * w + 1, 1, Ink);
                        Bar(x - w, y - 3 * r + j, w, 1, i < 7 ? 0x367679 : 0x215064);
                    }
                }
            }
            Banner(89, 57, 16, lead);
            Banner(64, 81, 24, !lead);
        }

        private void Banner(int x, int y, int size, bool ours)
        {
            int hue = ours ? 0x22c8d2 : 0xff5038;
            Oval(x, y, size / 2, 2, Plum);
            Bar(x - 1, y - size - 7, 3, size + 8, Ink);
            Bar(x, y - size - 7, 1, size + 7, Gold);
            Oval(x, y - size - 8, 2, 2, Cream);
            for (int i = 1; i <= size; i++)
            {
                int top = y - size - 6 + (int)(2 * Math.Sin(i * 6.0 / size));
                int h = size / 2 + 3;
                Bar(x + i, top, 1, h, Ink);
                Bar(x + i, top + 1, 1, h - 2, Mix(hue, Plum, i / 3 % 3 * .16f));
                Bar(x + i, top + 1, 1, 1, Gold);
                int mark = 3 - Math.Abs(i - size / 2);
                if (mark >= 0) Bar(x + i, top + h / 2 - mark, 1, 2 * mark + 1, Cream);
            }
        }

        private void Token(int x, int y, int n)
        {
            // Wooden slips rest at an angle. Each has a different notch and a red cord.
            for (int i = 0; i < 29; i++)
            {
                int left = x - i / 4;
                int cut = i == 0 || i == 28 ? 2 : 0;
                Bar(left - 3 + cut, y + i + 3, 14 - cut * 2, 1, 0x412136);
                Bar(left + cut, y + i, 12 - cut * 2, 1, Ink);
                Bar(left + cut + 1, y + i, 10 - cut * 2, 1, i == 28 ? 0x9d4f33 : 0xf1ac56);
                Bar(left + cut + 3, y + i, 6 - cut * 2, 1, Mix(0xf7c276, Cream, i / 30f));
                if (i is >= 10 and < 22)
                {
                    Bar(left + 5, y + i, 1, 1, Plum);
                    if (i == 11 + n || i == 19 - n / 2) Bar(left + 3, y + i, 5, 1, Plum);
                }
                if (i == 24) Bar(left + 1, y + i, 3 + n, 1, 0xdd4835);
            }
            Oval(x + 5, y + 5, 2, 2, Ink);
            for (int j = 0; j < 10; j++)
                Bar(x + 5 + j / 2, y + 5 - j, 2, 1, 0xe34337);
            Oval(x + 9, y - 5, 4, 2, 0x80213b);
            Oval(x + 9, y - 6, 3, 1, 0xf4503a);
        }

        private void Porridge()
        {
            Oval(42, 74, 14, 5, Ink);
            Oval(42, 73, 13, 4, 0x367282);
            for (int y = 0; y <= 24; ++y)
            {
                int r = 29 - y * y / 36;
                Bar(42 - r, 49 + y, r * 2 + 1, 1, Ink);
                Bar(44 - r, 49 + y, r * 2 - 3, 1, Mix(0x488b8d, 0x1b2847, y / 25f));
                Bar(42 + r / 3, 49 + y, r * 2 / 3 - 2, 1, Mix(0xb7ecd0, 0x2a6a75, y / 25f));
                if (y is > 11 and < 16) Bar(42 - r / 2, 49 + y, 3, 1, Gold);
            }
            Oval(42, 50, 29, 12, Ink);
            Oval(42, 49, 28, 11, 0xc8f4da);
            Oval(42, 49, 26, 9, 0x276978);
            Oval(42, 50, 24, 7, 0xf0b762);
            Oval(41, 50, 22, 6, Cream);
            for (int i = 0; i < 18; i++)
                Bar(25 + i * 11 % 32, 47 + i * 5 % 7, 2, 1, (i % 5) switch { 0 => 0x6a8f45, 1 => 0xce5a38, _ => 0xfff9de });
            for (int i = 0; i <= 21; i++)
            {
                Bar(50 + i, 50 - i, 4, 1, Plum);
                Bar(52 + i, 50 - i, 1, 1, Gold);
            }
        }

        private void Sack(bool open)
        {
            for (int i = 0; i < 43; i++)
            {
                int radius = (int)(Math.Sqrt(1 - Math.Pow((i - 26) / 29.0, 2)) * 27);
                int y = 32 + i;
                Bar(41 - radius, y, 2 * radius + 1, 1, Ink);
                for (int j = -radius + 2; j < radius - 1; j++)
                {
                    float light = (j + radius) / (2f * radius);
                    if ((i + j) % 6 == 0 || (i - j) % 6 == 0) light *= .72f;
                    Bar(41 + j, y, 1, 1, Mix(0x7d3b33, 0xffce72, light));
                }
            }
            Oval(41, 34, 17, 5, Ink);
            Oval(41, 34, 16, 4, Gold);
            if (open)
            {
                Oval(41, 34, 14, 3, Plum);
                Oval(41, 33, 12, 3, Cream);
                Oval(41, 31, 7, 2, 0xfffadc);
                for (int i = 0; i < 9; i++)
                    Bar(59 + i * 13 % 23, 74 + i * 7 % 12, 2, 1, Cream);
            }
            else
            {
                for (int i = 0; i < 15; i++)
                {
                    Bar(27 + i / 2, 19 + i, 28 - i, 1, Ink);
                    Bar(29 + i / 2, 19 + i, 24 - i, 1, Mix(Gold, Plum, i / 19f));
                    Bar(46 + i / 3, 19 + i, 2, 1, Cream);
                    Bar(28 - i / 2, 33 + i, 3, 1, 0xcf382e);
                }
                Bar(26, 31, 30, 4, 0x852033);
                Bar(27, 31, 29, 2, 0xf7533a);
                Oval(30, 33, 6, 4, 0xe44232);
                Oval(33, 31, 2, 1, Gold);
            }
        }

        private static int Mix(int a, int b, float t)
        {
            int Channel(int shift) => (int)(((a >> shift) & 255) * (1 - t) + ((b >> shift) & 255) * t);
            return (Channel(16) << 16) | (Channel(8) << 8) | Channel(0);
        }

        private void Bar(int x, int y, int width, int height, int color)
        {
            for (int row = y; row < y + height; row++)
                for (int col = x; col < x + width; col++)
                {
                    int i = 3 * (Width * row + col);
                    _data[i] = (byte)(color >> 16);
                    _data[i + 1] = (byte)(color >> 8);
                    _data[i + 2] = (byte)color;
                }
        }

        private void Oval(int cx, int cy, int rx, int ry, int color)
        {
            for (int dy = -ry; dy <= ry; dy++)
            {
                int extent = (int)(rx * Math.Sqrt(1 - (double)(dy * dy) / (ry * ry)));
                Bar(cx - extent, cy + dy, 2 * extent + 1, 1, color);
            }
        }
    }
}
