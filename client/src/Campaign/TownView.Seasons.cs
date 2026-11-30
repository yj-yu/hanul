using Godot;

namespace Hanul.Client.Campaign;

/// <summary>
/// The town in its season: in winter snow lies on the open ground and caps every roof, wall and tree, the streets keep
/// a trodden dusting; in autumn the grass turns gold and russet. The ground picture is recoloured once when the town
/// is laid out, and each picture's snow cap is cut once from its own outline. Presentation only.
/// </summary>
public sealed partial class TownView
{
    private static readonly Dictionary<(ulong Sheet, Rect2 Source), ImageTexture?> SnowCaps = new();
    private static readonly Dictionary<ulong, Image> SheetImages = new();

    private string? _season;

    /// <summary>Screenshot tooling (--town-season=): the season towns are drawn in, whatever the calendar says.</summary>
    public static string? SeasonOverride { get; set; }

    private bool Wintry => _season == "winter";

    /// <summary>Recolours the composed ground for the season: snow over the green, gold over the grass in autumn.</summary>
    private static ImageTexture? Seasoned(ImageTexture? ground, string? season)
    {
        if (ground is null || season is not ("winter" or "autumn"))
        {
            return ground;
        }

        Image image = ground.GetImage();
        if (image.GetFormat() != Image.Format.Rgba8)
        {
            image.Convert(Image.Format.Rgba8);
        }

        byte[] data = image.GetData();
        bool winter = season == "winter";
        for (int i = 0; i + 3 < data.Length; i += 4)
        {
            float r = data[i] / 255f;
            float g = data[i + 1] / 255f;
            float b = data[i + 2] / 255f;
            float light = (r + g + b) / 3f;
            bool green = g > r * 1.04f && g > b * 1.02f;
            if (winter)
            {
                // Snow keeps a little of the ground's grain so it does not read as a flat sheet.
                float amount = green ? 0.82f : 0.32f;
                float snow = 0.78f + light * 0.3f;
                r += (snow * 0.95f - r) * amount;
                g += (snow * 0.97f - g) * amount;
                b += (Math.Min(1f, snow * 1.05f) - b) * amount;
            }
            else if (green)
            {
                float amount = 0.5f;
                r += (light * 1.45f + 0.08f - r) * amount;
                g += (light * 1.05f - g) * amount;
                b += (light * 0.5f - b) * amount;
            }

            data[i] = (byte)Math.Clamp((int)(r * 255f), 0, 255);
            data[i + 1] = (byte)Math.Clamp((int)(g * 255f), 0, 255);
            data[i + 2] = (byte)Math.Clamp((int)(b * 255f), 0, 255);
        }

        return ImageTexture.CreateFromImage(Image.CreateFromData(image.GetWidth(), image.GetHeight(), false, Image.Format.Rgba8, data));
    }

    /// <summary>Snow lying along the top edge of a picture, two pixels deep, on its upper parts only.</summary>
    private static ImageTexture? SnowCap(TownSprite sprite)
    {
        var key = (sprite.Sheet.GetRid().Id, sprite.Source);
        if (SnowCaps.TryGetValue(key, out ImageTexture? cached))
        {
            return cached;
        }

        if (!SheetImages.TryGetValue(key.Id, out Image? sheet))
        {
            sheet = sprite.Sheet.GetImage();
            if (sheet.IsCompressed())
            {
                sheet.Decompress();
            }

            SheetImages[key.Id] = sheet;
        }

        int w = (int)sprite.Source.Size.X;
        int h = (int)sprite.Source.Size.Y;
        int x0 = (int)sprite.Source.Position.X;
        int y0 = (int)sprite.Source.Position.Y;
        var cap = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        bool any = false;
        for (int x = 0; x < w; x++)
        {
            bool above = false;
            for (int y = 0; y < h * 7 / 10; y++)
            {
                bool solid = sheet.GetPixel(x0 + x, y0 + y).A > 0.5f;
                if (solid && !above)
                {
                    // Every top edge in the upper part: the ridge, the eaves of a lower roof, a branch.
                    cap.SetPixel(x, y, new Color(0.96f, 0.98f, 1f, 0.95f));
                    if (y + 1 < h)
                    {
                        cap.SetPixel(x, y + 1, new Color(0.86f, 0.9f, 0.98f, 0.85f));
                    }

                    any = true;
                }

                above = solid;
            }
        }

        ImageTexture? texture = any ? ImageTexture.CreateFromImage(cap) : null;
        SnowCaps[key] = texture;
        return texture;
    }

    /// <summary>Draws the picture's snow cap over it in winter.</summary>
    private void DrawSnowCap(Node2D canvas, Placed placed)
    {
        if (!Wintry || placed.Flat || SnowCap(placed.Sprite) is not { } cap)
        {
            return;
        }

        Vector2 size = placed.Sprite.Source.Size;
        var src = new Rect2(Vector2.Zero, size);
        if (placed.Sprite.Mirrored)
        {
            src = new Rect2(size.X, 0, -size.X, size.Y);
        }

        canvas.DrawTextureRectRegion(cap, new Rect2(placed.Position, size), src);
    }
}
