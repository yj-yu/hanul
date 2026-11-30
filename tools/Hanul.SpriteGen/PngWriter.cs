using System.Buffers.Binary;
using System.IO.Hashing;

namespace Hanul.SpriteGen;

/// <summary>
/// Writes 8-bit RGBA PNG files with stored (uncompressed) deflate blocks, so the bytes are identical on
/// every machine and .NET version. Sprite sheets are tiny, so the missing compression costs nothing.
/// </summary>
public static class PngWriter
{
    private static readonly byte[] Signature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    public static byte[] Encode(Rgba[,] pixels)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        int height = pixels.GetLength(0);
        int width = pixels.GetLength(1);

        var raw = new byte[height * (1 + width * 4)];
        int at = 0;
        for (int y = 0; y < height; y++)
        {
            raw[at++] = 0; // filter: none
            for (int x = 0; x < width; x++)
            {
                Rgba p = pixels[y, x];
                raw[at++] = p.R;
                raw[at++] = p.G;
                raw[at++] = p.B;
                raw[at++] = p.A;
            }
        }

        using var stream = new MemoryStream();
        stream.Write(Signature);

        Span<byte> header = stackalloc byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header[4..], height);
        header[8] = 8;  // bit depth
        header[9] = 6;  // colour type RGBA
        header[10] = 0; // compression
        header[11] = 0; // filter
        header[12] = 0; // interlace
        WriteChunk(stream, "IHDR", header);
        WriteChunk(stream, "IDAT", Zlib.Store(raw));
        WriteChunk(stream, "IEND", ReadOnlySpan<byte>.Empty);
        return stream.ToArray();
    }

    private static void WriteChunk(Stream stream, string type, ReadOnlySpan<byte> data)
    {
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        stream.Write(length);

        byte[] typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
        var crc = new Crc32();
        crc.Append(typeBytes);
        crc.Append(data);
        stream.Write(typeBytes);
        stream.Write(data);
        Span<byte> crcBytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crcBytes, crc.GetCurrentHashAsUInt32());
        stream.Write(crcBytes);
    }

    private static class Zlib
    {
        public static byte[] Store(byte[] data)
        {
            const int block = 65535;
            using var stream = new MemoryStream();
            stream.WriteByte(0x78); // CM=8, CINFO=7
            stream.WriteByte(0x01); // no preset dictionary, fastest level
            int offset = 0;
            Span<byte> lengths = stackalloc byte[4];
            do
            {
                int length = Math.Min(block, data.Length - offset);
                bool final = offset + length >= data.Length;
                stream.WriteByte((byte)(final ? 1 : 0));
                BinaryPrimitives.WriteUInt16LittleEndian(lengths, (ushort)length);
                BinaryPrimitives.WriteUInt16LittleEndian(lengths[2..], (ushort)~length);
                stream.Write(lengths);
                stream.Write(data, offset, length);
                offset += length;
            }
            while (offset < data.Length);

            Span<byte> adler = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(adler, Adler32(data));
            stream.Write(adler);
            return stream.ToArray();
        }

        private static uint Adler32(ReadOnlySpan<byte> data)
        {
            uint a = 1;
            uint b = 0;
            foreach (byte value in data)
            {
                a = (a + value) % 65521;
                b = (b + a) % 65521;
            }

            return (b << 16) | a;
        }
    }
}

/// <summary>One 8-bit RGBA pixel.</summary>
public readonly record struct Rgba(byte R, byte G, byte B, byte A)
{
    public static readonly Rgba Transparent = new(0, 0, 0, 0);

    /// <summary>The colour as #RRGGBB, for atlases the client reads.</summary>
    public string Hex => $"#{R:X2}{G:X2}{B:X2}";

    public static Rgba FromHex(string hex)
    {
        ArgumentNullException.ThrowIfNull(hex);
        string h = hex.TrimStart('#');
        if (h.Length != 6)
        {
            throw new FormatException($"Colour '{hex}' must be #RRGGBB.");
        }

        return new Rgba(Convert.ToByte(h[..2], 16), Convert.ToByte(h[2..4], 16), Convert.ToByte(h[4..6], 16), 255);
    }

    /// <summary>Moves the colour towards black (negative amount) or white (positive), amount in -1..1.</summary>
    public Rgba Shade(double amount)
    {
        byte Mix(byte channel)
        {
            double target = amount < 0 ? 0 : 255;
            double t = Math.Abs(amount);
            return (byte)Math.Clamp(Math.Round(channel + (target - channel) * t), 0, 255);
        }

        return new Rgba(Mix(R), Mix(G), Mix(B), A);
    }

    /// <summary>
    /// A step along a hue-shifted ramp, the way pixel artists build shading: darker steps (negative amount) turn
    /// towards blue-violet and gain a little saturation, lighter steps (positive) turn towards warm yellow and lose
    /// some, instead of only mixing in black or white. Amount in -1..1.
    /// </summary>
    public Rgba Ramp(double amount)
    {
        double r = R / 255.0, g = G / 255.0, b = B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
        double v = max, delta = max - min;
        double sat = max <= 0 ? 0 : delta / max;
        double hue = 0;
        if (delta > 1e-9)
        {
            hue = max == r ? 60 * (((g - b) / delta) % 6) : max == g ? 60 * (((b - r) / delta) + 2) : 60 * (((r - g) / delta) + 4);
        }

        hue = (hue + 360) % 360;
        double t = Math.Abs(amount);
        double target = amount < 0 ? 245 : 50;
        double turn = (amount < 0 ? 28 : 18) * t * Math.Min(1, sat * 3);
        double diff = ((target - hue + 540) % 360) - 180;
        hue = (hue + Math.Clamp(diff, -turn, turn) + 360) % 360;
        if (amount < 0)
        {
            v *= 1 - t;
            sat = Math.Min(1, sat + 0.12 * t);
        }
        else
        {
            v += (1 - v) * t;
            sat *= 1 - 0.45 * t;
        }

        double c = v * sat, x = c * (1 - Math.Abs((hue / 60) % 2 - 1)), m = v - c;
        (double r1, double g1, double b1) = hue switch
        {
            < 60 => (c, x, 0.0),
            < 120 => (x, c, 0.0),
            < 180 => (0.0, c, x),
            < 240 => (0.0, x, c),
            < 300 => (x, 0.0, c),
            _ => (c, 0.0, x),
        };
        byte To(double channel) => (byte)Math.Clamp(Math.Round((channel + m) * 255), 0, 255);
        return new Rgba(To(r1), To(g1), To(b1), A);
    }

    /// <summary>Blends two colours: t 0 gives <paramref name="a"/>, 1 gives <paramref name="b"/>.</summary>
    public static Rgba Mix(Rgba a, Rgba b, double t)
    {
        byte Lerp(byte x, byte y) => (byte)Math.Clamp(Math.Round(x + (y - x) * t), 0, 255);
        return new Rgba(Lerp(a.R, b.R), Lerp(a.G, b.G), Lerp(a.B, b.B), Lerp(a.A, b.A));
    }
}
