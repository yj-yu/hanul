using Godot;

namespace Hanul.Client.Campaign;

internal sealed partial class TownSpatialView
{
    // An even number of courses brings the half-stone offset back into phase.
    // Each 16 x 12 texel face spans one lane stride and half the crossing.
    private const int PavingColumns = 16, PavingRows = 20;
    private static readonly Vector2 PavingPeriod = new(
        PavingColumns * LaneStride, PavingRows * (StreetEnd - StreetStart) * .5f);
    private static ImageTexture? _roomPaving;

    private static ImageTexture RoomPavingTexture()
    {
        if (_roomPaving is { } ready) return ready;

        const int width = PavingColumns * 16, height = PavingRows * 12;
        var pixels = new byte[width * height * 4];
        const int cols = width / 16, rows = height / 15;
        Span<float> corners = stackalloc float[rows * cols];
        for (int z = 0; z < rows; z++)
        for (int x = 0; x < cols; x++)
            corners[z * cols + x] = (int)(TownGround.Hash(x, z, 8815) % 97) - 48;

        Span<uint> course = stackalloc uint[PavingColumns];
        Span<uint> fibres = stackalloc uint[width / 4];
        // R is a continuous field of worn earth, G the shorter fibres and
        // glints, B the relief of the flags and A the loose chips. All four
        // are linear data, including the fourth channel.
        for (int y = 0; y < height; y++)
        {
            int row = y / 12, v = y % 12;
            if (v == 0)
                for (int i = 0; i < course.Length; i++) course[i] = TownGround.Hash(i, row, 8812);
            if (y % 2 == 0)
                for (int i = 0; i < fibres.Length; i++) fibres[i] = TownGround.Hash(i, y / 2, 8814);
            for (int x = 0; x < width; x++)
            {
                int shifted = (x + (row & 1) * 8) % width;
                int u = shifted % 16;
                uint stone = course[shifted / 16];
                uint grit = TownGround.Hash(x, y, 8813);
                int drift = (x + ((y / 2) & 3)) % width;
                uint tuft = fibres[drift / 4];
                int fleck = (int)(tuft & 31) - 15;
                int grain = (int)(grit & 15) - 7;
                int i = (y * width + x) * 4;
                int wear = Bank(corners, x, y) + fleck + grain;
                pixels[i] = (byte)(128 + wear);
                int fibre = 126 + 3 * fleck + 2 * grain;
                if ((tuft & 0x3e0) == 0 && y % 2 == 0 && drift % 4 != 3)
                    fibre = 232 + grain;
                pixels[i + 1] = (byte)fibre;

                // Fixed upper-left light. The darker lip and the opposite
                // narrow bevel meet on the mortar, even across the texture seam.
                int dx = Math.Min(u, 15 - u), dy = Math.Min(v, 11 - v);
                int inset = Math.Min(dx, dy);
                int light = 207 + (int)(stone & 31) - 15 + (grain + fleck - wear / 3) / 3;
                bool chip = dx + dy <= (int)(stone >> 5 & 3) || fleck < -11;
                if (u == 15 || v == 11) light -= 46 + (chip ? 12 : 0);
                else if (inset == 0) light -= chip ? 28 : 9;
                else if (inset == 1 && chip) light -= 17;
                else if (u == 1 || v == 1) light += 14;
                else if (inset == 1) light -= 8;
                pixels[i + 2] = (byte)light;

                int pebble = 96 + (int)(stone >> 8 & 63) + grain;
                if ((tuft >> 10 & 15) == 0 && drift % 4 is 1 or 2)
                    pebble = (y % 2 == 0 ? 239 : 46) + grain;
                pixels[i + 3] = (byte)pebble;
            }
        }
        using var image = Image.CreateFromData(width, height, false, Image.Format.Rgba8, pixels);
        image.GenerateMipmaps();
        return _roomPaving = ImageTexture.CreateFromImage(image);

        // Wrap the four corners of each patch, not its interpolated result.
        // Offset the lattice so the grass doesn't follow the mortar lines.
        static int Bank(ReadOnlySpan<float> lattice, int x, int y)
        {
            int sx = (x + 7) % width, sy = (y + 9) % height;
            int left = sx / 16, right = (left + 1) % cols;
            int top = sy / 15 * cols, bottom = (top + cols) % (rows * cols);
            float tx = Ease((sx % 16) / 16f), ty = Ease((sy % 15) / 15f);
            float a = lattice[top + left], b = lattice[bottom + left];
            a += (lattice[top + right] - a) * tx;
            b += (lattice[bottom + right] - b) * tx;
            return (int)(a + (b - a) * ty);
        }

        static float Ease(float t) => t * t * (3 - 2 * t);
    }
}
