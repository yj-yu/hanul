using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public enum HearthLight { Lost, Occupied, Free, Lit }

/// <summary>One view across the ferry. The same gate and house remain visible as the road changes hands.</summary>
public partial class HearthMiniature : Control
{
    private const int Width = 156;
    private const int Height = 94;
    private static readonly ImageTexture?[] Plates = new ImageTexture?[4];
    private int _frame;
    private double _elapsed;
    private HearthLight _light;

    public HearthLight Light
    {
        get => _light;
        set
        {
            if (_light == value)
                return;
            _light = value;
            QueueRedraw();
        }
    }

    public override void _Ready()
    {
        Size = CustomMinimumSize = new Vector2(Width, Height);
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.Nearest;
        SetProcess(!GameOptions.LowGraphics && !UiFx.Still);
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree() || UiFx.Still || GameOptions.LowGraphics)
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
        DrawTexture(Plates[(int)Light] ??= new Landscape(Light).Paint(), Vector2.Zero);
        for (int i = 0; i < 6; i++)
        {
            float wave = Mathf.Sin((_frame + 7 * i) * Mathf.Tau / 24);
            DrawRect(new Rect2(26 + i % 3 * 4 + Mathf.Round(wave * 2), 42 + i * 2, 3, 1),
                new Color(1, 0.87f, 0.57f, 0.45f + wave * 0.35f));
        }
        if (Light == HearthLight.Lit)
        {
            for (int i = 0; i < 16; i++)
            {
                int age = (_frame + i * 3) % 48;
                float x = 125 + age * 0.24f + Mathf.Sin(age * 0.25f + _frame * Mathf.Tau / 48) * 1.6f;
                DrawRect(new Rect2(Mathf.Round(x), 16 - age / 4, 2 + age / 10, 2),
                    new Color(1, 0.93f, 0.8f, 0.42f - age * 0.008f));
            }
        }
    }

    // Rasterise the detailed layers once per state. No scene lights, particles or simulation draws.
    private sealed class Landscape(HearthLight light)
    {
        private const int Ink = 0x1c1b32;
        private readonly byte[] _pixels = new byte[Width * Height * 3];

        internal ImageTexture Paint()
        {
            Horizon();
            Shore();
            House();
            Yard();
            Frame();
            using Image image = Image.CreateFromData(Width, Height, false, Image.Format.Rgb8, _pixels);
            return ImageTexture.CreateFromImage(image);
        }

        private void Dot(int x, int y, int colour)
        {
            if ((uint)x >= Width || (uint)y >= Height)
                return;
            int i = (y * Width + x) * 3;
            _pixels[i] = (byte)(colour >> 16);
            _pixels[i + 1] = (byte)(colour >> 8);
            _pixels[i + 2] = (byte)colour;
        }

        private void Box(int x, int y, int w, int h, int colour)
        {
            for (int i = 0; i < h; i++)
                for (int j = 0; j < w; j++)
                    Dot(x + j, y + i, colour);
        }

        private void Stroke(int x, int y, int u, int v, int colour)
        {
            int n = Math.Max(1, Math.Max(Math.Abs(x - u), Math.Abs(y - v)));
            for (int i = 0; i <= n; i++)
                Dot(x + (u - x) * i / n, y + (v - y) * i / n, colour);
        }

        private static int Mix(int a, int b, int amount)
        {
            int r = ((a >> 16) * (100 - amount) + (b >> 16) * amount) / 100;
            int g = (((a >> 8) & 255) * (100 - amount) + ((b >> 8) & 255) * amount) / 100;
            int blue = ((a & 255) * (100 - amount) + (b & 255) * amount) / 100;
            return (r << 16) | (g << 8) | blue;
        }

        private static int Grain(int x, int y)
        {
            int value = unchecked((x * 7919 + y * 104729) * 37591);
            return unchecked((value ^ (value >> 11)) * 281 & 65535) % 100;
        }

        private void Glow(int x, int y, int radius, int colour, int strength)
        {
            for (int v = y - radius; v <= y + radius; v++)
            {
                for (int u = x - radius; u <= x + radius; u++)
                {
                    int d = (u - x) * (u - x) + (v - y) * (v - y);
                    if ((uint)u >= Width || (uint)v >= Height || d >= radius * radius)
                        continue;
                    int i = (v * Width + u) * 3;
                    int original = (_pixels[i] << 16) | (_pixels[i + 1] << 8) | _pixels[i + 2];
                    int fade = 100 - d * 100 / (radius * radius);
                    Dot(u, v, Mix(original, colour, strength * fade * fade / 10000));
                }
            }
        }

        private void Horizon()
        {
            for (int y = 0; y < 40; y++)
            {
                int sky = y < 17 ? Mix(0x49456e, 0xef8775, y * 100 / 17) : Mix(0xef8775, 0xffdb8c, (y - 17) * 4);
                Box(0, y, Width, 1, sky);
            }
            Glow(34, 21, 34, 0xffbf71, 78);
            for (int i = 0; i < 40; i++)
            {
                int x = Grain(i, 5) * 2 - 16;
                int y = 4 + Grain(i, 8) % 20;
                Box(x, y, 5 + Grain(i, 1) % 24, 1, Mix(0x8e5772, 0xffb47c, y * 4));
            }
            for (int y = -6; y <= 6; y++)
            {
                int radius = (int)Math.Sqrt(43 - y * y);
                Box(34 - radius, 21 + y, radius * 2 + 1, 1, 0xffefb0);
            }
            Box(19, 23, 21, 1, 0xffc080);
            for (int x = 0; x < Width; x++)
            {
                int distant = 24 + (int)(4 * Math.Sin(x * 0.15 + 3) + 2 * Math.Sin(x * 0.38)) + Grain(x, 9) % 2;
                int coast = 29 + (int)(4 * Math.Sin(x * 0.08 - 1) + 2 * Math.Sin(x * 0.29)) + Grain(x, 1) % 2;
                for (int y = distant; y < 40; y++)
                    Dot(x, y, Mix(0xa66374, 0xffb782, (y - distant) * 4));
                for (int y = coast; y < 40; y++)
                    Dot(x, y, Mix(0x564368, 0xbb7774, (y - coast) * 6));
                int hill = 36 + (int)(3 * Math.Sin(x * 0.14 - 3)) - Grain(x, 6) % 3;
                Box(x, hill, 1, 40 - hill, 0x393656);
            }
            // A watch pavilion on the far ridge.
            Box(53, 23, 6, 5, 0x53405b);
            Box(52, 21, 8, 2, 0x53405b);
            Box(54, 20, 4, 2, 0x53405b);
            Dot(55, 19, 0x53405b);
            Dot(51, 21, 0x53405b);
            Dot(60, 21, 0x53405b);
            Dot(54, 24, 0xffb46e);
            Dot(56, 24, 0xffb46e);
            Stroke(53, 26, 45, 31, 0x53405b);
            for (int i = 0; i < 4; i++)
            {
                int x = 41 + i * 5;
                int y = 9 + (i - 2) * (i - 2) + i % 2;
                Stroke(x, y, x + 1, y + 1, 0x603e58);
                Stroke(x + 1, y + 1, x + 3, y, 0x603e58);
            }
        }

        private void Shore()
        {
            for (int y = 40; y < Height; y++)
            {
                int coast = Math.Max(2, 68 - (y - 40) * 2 - Grain(y, 4) % 4);
                int water = Mix(0xcf7b77, 0x303754, Math.Min(100, (y - 40) * 5));
                Box(0, y, coast, 1, water);
                for (int x = 0; x < coast; x += 4)
                {
                    int noise = Grain(x, y);
                    if (noise > 46)
                        Box(x, y, noise % 5 + 1, 1, Mix(water, Math.Abs(x - 32) < 7 ? 0xffce73 : 0xff9680, noise / 2));
                }
                for (int x = coast; x < Width; x++)
                {
                    int grass = Math.Min(100, (y - 40) * 2 + Grain(x / 3, y) / 4);
                    int colour = Mix(0xb98150, 0x232739, grass);
                    int road = 83 - (y - 64) / 2 + (int)(4 * Math.Sin(y / 4.0));
                    if (y > 53 && Math.Abs(x - road) < 6 + (y - 53) / 4)
                        colour = Mix(0xe4a763, 0x643f47, grass);
                    if ((x - 90) * (x - 90) + 11 * (y - 59) * (y - 59) < 1800)
                        colour = Mix(0x9e654d, 0x3f3044, grass);
                    Dot(x, y, colour);
                }
            }
            // Slipway and a low skiff, silhouetted against the open water.
            Box(7, 52, 23, 2, Ink);
            Box(10, 54, 17, 1, Ink);
            Box(6, 51, 4, 1, Ink);
            Box(28, 51, 4, 1, Ink);
            Stroke(16, 51, 16, 39, Ink);
            for (int i = 0; i < 9; i++)
                Box(17, 41 + i, 2 + i / 2, 1, 0xffc686);
            for (int x = 9; x < 45; x++)
            {
                int y = 59 + x / 4;
                Box(x, y, 1, 9, Ink);
                Box(x, y, 1, 6, x % 4 == 0 ? 0x814646 : 0xb76b48);
                Dot(x, y, 0xffbb6c);
            }
            Box(10, 57, 2, 16, Ink);
            Box(20, 67, 2, 9, Ink);
            Box(10, 57, 2, 1, 0xffc585);
            Box(20, 67, 2, 1, 0xffc585);
            if (light == HearthLight.Lost)
                Walker(28, 67, 0xd64e38);
        }

        private void House()
        {
            bool lit = light == HearthLight.Lit;
            Tree(156, 58, 0x46243b, 0x8e3d42, 0xc96140);
            Box(123, 17, 6, 23, 0x40293e);
            Box(123, 18, 2, 22, 0xbd704e);
            Box(121, 16, 9, 2, 0x342439);
            // Two projected walls meet under the nearest upturned corner.
            for (int x = 58; x < 133; x++)
            {
                int offset = x - 58;
                bool face = x <= 109;
                int y = face ? 39 + offset / 7 : 46 - (x - 109) / 2;
                int wood = offset % 12;
                int plaster = face ? 0xdc9860 : 0x765055;
                int post = face ? 0x68313a : 0x402139;
                Box(x, y, 1, 23, Ink);
                Box(x, y + 3, 1, 15, wood < 3 ? post : plaster);
                Box(x, y + 18, 1, 1, 0x9c5543);
                Box(x, y + 20, 1, 2, face ? 0x806064 : 0x392d44);
                if (face && wood == 0)
                    Box(x, y + 5, 1, 13, 0xf98347);
                if (wood is >= 4 and <= 10)
                {
                    bool door = offset is >= 24 and < 36;
                    Box(x, y + 4, 1, door ? 14 : 11, Ink);
                    if (wood != 4 && wood != 7 && wood != 10)
                    {
                        int pane = lit ? 0xffb73e : face ? 0x664356 : 0x433654;
                        Box(x, y + 5, 1, 8, pane);
                        Dot(x, y + 8, face ? 0x7b443b : 0x382740);
                        if (lit)
                            Box(x, y + 10, 1, 2, 0xffef8a);
                    }
                }
            }
            // Successive rows of blue-grey tile fan from the ridge towards the eaves.
            for (int row = 0; row <= 16; row++)
            {
                int left = 71 - 22 * row / 16;
                int corner = 120 - 8 * row / 16;
                int right = 120 + 20 * row / 16;
                int shade = row >= 15 ? Ink : row % 3 == 0 ? 0x32304b : 0x59516c;
                int y = 26 + 21 * row / 16;
                for (int x = left; x <= right; x++)
                {
                    bool front = x <= corner;
                    int edge = front ? Math.Min(x - left, corner - x) : Math.Min(x - corner, right - x);
                    int dip = Math.Max(0, 12 - edge);
                    int at = y - (front ? (corner - x) / 7 : (x - corner) / 2) - dip * dip / 36;
                    int colour = front ? shade : Mix(shade, Ink, 61);
                    if (front && row < 15 && (x + row) % 4 == 0)
                        colour = Mix(colour, 0xf8986c, 38);
                    Box(x, at, 1, 3, colour);
                    if (row == 16)
                    {
                        Dot(x, at, front ? 0xd3734a : 0x80464d);
                        if (x % 4 == 0)
                            Dot(x, at + 2, 0xf19a58);
                    }
                }
            }
            for (int x = 68; x <= 122; x++)
            {
                int edge = Math.Min(x - 68, 122 - x);
                int curve = Math.Max(0, 11 - edge);
                int y = 18 + (x - 68) / 7 - curve * curve / 28;
                Box(x, y, 1, 3, Ink);
                Dot(x, y, x % 5 == 0 ? 0x996061 : 0xffb373);
            }
            Box(68, 13, 2, 2, Ink);
            Box(121, 20, 2, 2, Ink);
            for (int i = 0; i < 3; i++)
            {
                Stroke(80 - i * 2, 63 + i * 2, 93 - i, 65 + i * 2, 0xc3845d);
                Stroke(80 - i * 2, 64 + i * 2, 93 - i, 66 + i * 2, Ink);
            }
            if (lit)
            {
                Glow(82, 54, 26, 0xff8736, 31);
                Glow(86, 64, 13, 0xffac42, 50);
                Box(85, 50, 5, 11, 0xffcb56);
                Box(86, 54, 3, 8, 0xffed90);
                Box(78, 47, 1, 4, Ink);
                Box(77, 49, 3, 4, 0xff6534);
                Box(78, 49, 1, 3, 0xffed99);
            }
        }

        private void Walker(int x, int y, int cloak)
        {
            Stroke(x - 2, y, x + 7, y + 2, 0x4e3041);
            Stroke(x - 1, y, x + 8, y + 1, 0x4e3041);
            Box(x - 2, y - 2, 6, 3, Ink);
            Box(x - 3, y - 7, 6, 6, Ink);
            Box(x - 2, y - 7, 4, 5, cloak);
            Box(x - 3, y - 4, 2, 3, cloak);
            Box(x - 2, y - 11, 4, 4, Ink);
            Box(x - 1, y - 12, 2, 2, Ink);
            Dot(x - 2, y - 9, 0xfca35a);
            Stroke(x - 2, y - 7, x + 1, y - 4, 0xffc070);
        }

        private void Tree(int x, int y, int dark, int mid, int gold)
        {
            Box(x, y - 22, 4, 22, Ink);
            Stroke(x + 2, y - 5, x - 7, y - 18, Ink);
            Stroke(x + 2, y - 5, x + 11, y - 23, Ink);
            for (int layer = 0; layer < 3; layer++)
            {
                for (int i = 0; i < 74; i++)
                {
                    int dx = Grain(i, x) % 33 - 16;
                    int dy = Grain(i, y) % 15 - 7;
                    if (dx * dx + dy * dy * 4 > 245)
                        continue;
                    int colour = layer == 0 ? dark : layer == 1 ? mid : gold;
                    int left = x + dx - layer * 2;
                    int top = y - 18 + dy - layer * 3;
                    Box(left, top, 3 + Grain(i, 0) % 5 - layer, 4 - layer, colour);
                    Dot(left - 1, top - 1, colour);
                }
            }
        }

        private void Yard()
        {
            Tree(5, 96, 0x16172a, 0x34253e, 0x743949);
            Tree(144, 77, 0x331e32, 0x9d3e3d, 0xf07035);
            for (int x = 31; x < 151; x++)
            {
                if (x > 66 && x < 90)
                    continue;
                int y = x <= 66 ? 63 + (x - 31) / 4 : 77 - (x - 90) / 5;
                Box(x, y, 1, 10, Ink);
                Box(x, y + 2, 1, 2, x % 6 == 0 ? 0x36273c : 0x835457);
                Box(x, y + 5, 1, 2, (x + 3) % 6 == 0 ? 0x332842 : 0x604052);
                Dot(x, y, x % 5 == 0 ? 0x694654 : 0xde8650);
                if (Grain(x, y) > 75)
                    Stroke(x, y + 9, x - 1, y + 6, 0x976343);
            }
            // On the open road the tiles of the path catch the last slant of sun.
            for (int i = 0; i < 24; i++)
            {
                int x = 62 + Grain(i, 73) % 24;
                int y = 70 + Grain(i, 71) % 22;
                Box(x, y, 2 + i % 3, 1, 0xca8255);
            }
            for (int i = 0; i < 3; i++)
            {
                int x = 103 + i * 7;
                int y = 70 - i * 2;
                Box(x, y - 7, 5, 8, Ink);
                Box(x - 1, y - 5, 7, 5, Ink);
                Box(x, y - 4, 4, 4, 0x60383e);
                Box(x, y - 5, 2, 3, 0xb25d37);
                Box(x, y - 7, 4, 1, 0xdd8753);
                Dot(x, y - 4, 0xffb765);
            }

            for (int i = 0; i < 18; i++)
            {
                int x = 33 + Grain(i, 15) % 26;
                int y = 79 + Grain(i, 42) % 10;
                Stroke(x, y, x - 1, y - 3, 0x80413c);
                Dot(x - 1, y - 4, 0xbb663e);
            }

            if (light != HearthLight.Lost)
            {
                bool enemy = light == HearthLight.Occupied;
                Box(46, 28, 2, 41, Ink);
                Box(46, 27, 1, 40, 0xeb9351);
                Box(45, 25, 3, 3, 0xf7bd5f);
                for (int x = 0; x < 17; x++)
                {
                    int y = 30 + (int)(Math.Sin(x * 0.35) * 2);
                    int length = 15 - Math.Max(0, x - 12) * 2;
                    Box(45 - x, y, 1, length, enemy ? 0x942437 : 0x184349);
                    Box(45 - x, y, 1, length - 3, enemy ? 0xe84228 : 0x279483);
                    Dot(45 - x, y, 0xffb268);
                }
                Stroke(38, 33, 34, 36, 0xffdfa4);
                Stroke(34, 36, 38, 39, 0xffdfa4);
                Stroke(38, 39, 41, 36, 0xffdfa4);
                Stroke(41, 36, 38, 33, 0xffdfa4);
                if (enemy)
                {
                    Box(67, 65, 3, 16, Ink);
                    Box(88, 69, 3, 16, Ink);
                    for (int i = 0; i < 4; i++)
                    {
                        int colour = i == 0 ? 0xf3a757 : i == 3 ? Ink : 0xad3831;
                        Stroke(64, 66 + i, 93, 78 + i, colour);
                        Stroke(64, 76 + i, 93, 68 + i, colour);
                    }
                }
                else
                {
                    Walker(74, 74, 0x417b73);
                    if (light == HearthLight.Lit)
                        Walker(85, 77, 0xbd4438);
                }
            }
            Tree(131, 111, 0x21182e, 0x413046, 0x79434c);
            Tree(31, 112, 0x171b31, 0x302a42, 0x70404b);
        }

        private void Frame()
        {
            for (int i = 0; i < 2; i++)
            {
                int trim = i == 0 ? Ink : 0x805951;
                Box(i, i, Width - 2 * i, 1, trim);
                Box(i, Height - 1 - i, Width - 2 * i, 1, trim);
                Box(i, i, 1, Height - 2 * i, trim);
                Box(Width - 1 - i, i, 1, Height - 2 * i, trim);
            }
            foreach (int x in new[] { 1, Width - 2 })
            {
                foreach (int y in new[] { 1, Height - 2 })
                {
                    Box(x > 1 ? x - 8 : x, y, 9, 1, 0xeab06d);
                    Box(x, y > 1 ? y - 6 : y, 1, 7, 0xeab06d);
                }
            }
        }
    }
}
