using Godot;

namespace Hanul.Client.Campaign;

// Bake both scales from the full training lot. Clipping an edge at a
// river or gate must not recenter the practice circle or the foot marks.
internal sealed class TrainingCourt
{
    internal static readonly Color Sash = new("#e45f3a");
    internal static readonly Color Straw = new("#dca959");
    private ImageTexture? _dust;
    private Vector2 _size;

    internal static float Radius(Vector2 size) => Mathf.Min(size.X, size.Y) * .26f;

    internal StandardMaterial3D Ground(Vector2 size, Rect2 patch)
    {
        // A street can rebuild its gate several times. Only the crop changes.
        if (_dust == null || _size != size)
        {
            const int density = 2;
            int width = Mathf.Max(1, Mathf.CeilToInt(size.X * density));
            int height = Mathf.Max(1, Mathf.CeilToInt(size.Y * density));
            using var floor = Image.CreateEmpty(width, height, false, Image.Format.Rgba8);
            Paint(floor, size, apron: false);
            floor.GenerateMipmaps();
            _dust = ImageTexture.CreateFromImage(floor);
            _size = size;
        }
        Vector2 scale = patch.Size / size;
        Vector2 offset = patch.Position / size + .5f * Vector2.One;
        return new StandardMaterial3D
        {
            ResourceName = nameof(TrainingCourt),
            Uv1Scale = new Vector3(scale.X, scale.Y, 1f),
            Uv1Offset = new Vector3(offset.X, offset.Y, 0f),
            AlbedoTexture = _dust,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.NearestWithMipmaps,
            TextureRepeat = false,
            SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
        };
    }

    // In the close view keep the venue's own tiles under the racks and
    // along the wall. The open middle is packed loam with a swept run-in.
    internal static void Paint(Image floor, Vector2 size, bool apron)
    {
        int width = floor.GetWidth(), height = floor.GetHeight();
        byte[] ink = apron ? floor.GetData() : new byte[width * height * 4];
        float r = Radius(size);
        Vector2 step = size / new Vector2(width, height);
        Vector2 first = .5f * (step - size);
        for (int row = 0; row < height; row++)
        {
            float y = first.Y + row * step.Y;
            float dy = Mathf.Abs(y);
            for (int col = 0; col < width; col++)
            {
                float x = first.X + col * step.X;
                float dx = Mathf.Abs(x);
                float u = x / r, v = y / r;
                float distance = MathF.Sqrt(u * u + v * v);
                // Use lot coordinates for the broad scuffs and sub-tile
                // coordinates for the broken grains that catch the light.
                int gx = Mathf.FloorToInt(u * 32f), gy = Mathf.FloorToInt(v * 32f);
                uint bits = TownGround.Hash(gx, gy, 164);
                float grit = (bits & 255) / 255f;
                float drag = TownGround.Noise(u * 6f, v * 12f, 811);
                float rim = Mathf.Min(size.X * .5f - dx, size.Y * .5f - dy) / r;
                // A narrow stone lip separates the yard from the entrance.
                float coverage = apron ? Mathf.SmoothStep(.32f, .54f, rim + (drag + grit - 1f) * .13f) : 1f;
                if (coverage <= 0f) continue;
                float sweep = 1f - Mathf.SmoothStep(.04f, .36f, Mathf.Abs(distance - .84f));
                float shade = .78f + .17f * grit + .21f * drag + .12f * sweep
                    + .13f * (1f - Mathf.SmoothStep(.7f, 1.6f, distance));
                // Opposing toe lines within the ring and four cuts in the
                // outer chalk. Nothing is anchored to the screen or camera.
                float line = Mathf.Abs(distance - 1f);
                if (dy < r * .22f) line = Mathf.Min(line, Mathf.Abs(dx / r - .42f));
                if (Mathf.Max(dx, dy) < r * 1.22f && Mathf.Max(dx, dy) > r * 1.09f)
                    line = Mathf.Min(line, Mathf.Min(dx, dy) / r);
                float chalk = (1f - Mathf.SmoothStep(.016f, .055f, line)) *
                    Mathf.SmoothStep(.06f, .54f, grit + .3f * drag) * .84f;
                int i = (row * width + col) * 4;
                ink[i] = PaintByte(ink[i], 161, 239, shade, chalk, coverage);
                ink[i + 1] = PaintByte(ink[i + 1], 118, 210, shade, chalk, coverage);
                ink[i + 2] = PaintByte(ink[i + 2], 81, 164, shade, chalk, coverage);
                ink[i + 3] = 255;
            }
        }
        floor.SetData(width, height, false, Image.Format.Rgba8, ink);
    }

    private static byte PaintByte(byte old, int soil, int line, float shade, float chalk, float coverage) =>
        (byte)Mathf.Lerp(old, Mathf.Lerp(soil * shade, line, chalk), coverage);
}
