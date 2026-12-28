using Godot;

namespace Hanul.Client.Campaign;

/// <summary>
/// The town in autumn: the grass of the open ground turns gold and russet, and fallen leaves lie scattered over the
/// streets and yards. The composed ground picture is recoloured once when the town is laid out (winter snow and summer
/// puddles are drawn over it by <c>TownView.Seasons</c>). Presentation only.
/// </summary>
public sealed partial class TownView
{
    private static readonly Color[] Leaves = { new("#c8642a"), new("#e09a32"), new("#a8402a"), new("#d8b048") };

    /// <summary>The ground recoloured for autumn, or the ground as it is in any other season.</summary>
    private static ImageTexture? Autumnal(ImageTexture? ground, ulong seed, string? season)
    {
        if (ground is null || season?.EndsWith("autumn", StringComparison.Ordinal) != true)
        {
            return ground;
        }

        using Image image = ground.GetImage();
        if (image.GetFormat() != Image.Format.Rgba8)
        {
            image.Convert(Image.Format.Rgba8);
        }

        int w = image.GetWidth();
        int h = image.GetHeight();
        image.ClearMipmaps();
        byte[] data = image.GetData();
        AutumnPigment(data, w, h, seed, Vector2I.Zero);
        image.SetData(w, h, false, Image.Format.Rgba8, data);
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }

    // A cropped first street keeps the same leaves at the same town pixels.
    internal static void AutumnPigment(byte[] data, int w, int h, ulong seed, Vector2I origin)
    {
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                float r = data[i] / 255f;
                float g = data[i + 1] / 255f;
                float b = data[i + 2] / 255f;
                float light = (r + g + b) / 3f;
                if (g > r * 1.04f && g > b * 1.02f)
                {
                    // Patches turn at their own pace: some still green-gold, some deep russet.
                    float turn = 0.4f + 0.25f * (TownGround.Hash((x + origin.X) / 24, (y + origin.Y) / 24, seed) % 100) / 100f;
                    r += (light * 1.5f + 0.08f - r) * turn;
                    g += (light * 1.05f - g) * turn;
                    b += (light * 0.45f - b) * turn;
                }

                // A fallen leaf here and there, two pixels wide.
                uint roll = TownGround.Hash((x + origin.X) / 2, (y + origin.Y) / 2, seed ^ 0x1eafUL);
                if (roll % 140 == 0)
                {
                    Color leaf = Leaves[(int)(roll / 140 % (uint)Leaves.Length)];
                    r = leaf.R;
                    g = leaf.G;
                    b = leaf.B;
                }

                data[i] = (byte)Math.Clamp((int)(r * 255f), 0, 255);
                data[i + 1] = (byte)Math.Clamp((int)(g * 255f), 0, 255);
                data[i + 2] = (byte)Math.Clamp((int)(b * 255f), 0, 255);
            }
        }
    }
}
