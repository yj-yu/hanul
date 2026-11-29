using Godot;
using Hanul.Sim.Content;

namespace Hanul.Client;

/// <summary>
/// The portraits under assets/portraits: one general per culture and one face per people, at 128 and 64 pixels,
/// loaded once and kept. A culture or people without a portrait gets null so panels can leave the frame empty.
/// </summary>
public static class PortraitArt
{
    private const string Root = "res://assets/portraits/";

    private static readonly Dictionary<string, ImageTexture?> Cache = new();

    /// <summary>The portrait of a culture's general at 128 or 64 pixels a side, or null when none is bundled.</summary>
    public static ImageTexture? General(ContentId culture, int size) => Load($"{culture.Name}_general_{size}");

    /// <summary>The portrait of one of the peoples (맥겨레) at 128 or 64 pixels a side, or null when none is bundled.</summary>
    public static ImageTexture? People(ContentId people, int size) => Load($"people_{people.Name}_{size}");

    private static ImageTexture? Load(string key)
    {
        if (Cache.TryGetValue(key, out ImageTexture? cached))
        {
            return cached;
        }

        ImageTexture? texture = null;
        string path = Root + key + ".png";
        if (Godot.FileAccess.FileExists(path))
        {
            var image = new Image();
            Error error = image.LoadPngFromBuffer(Godot.FileAccess.GetFileAsBytes(path));
            if (error == Error.Ok)
            {
                texture = ImageTexture.CreateFromImage(image);
            }
            else
            {
                GD.PushError($"Could not decode portrait {path}: {error}");
            }
        }

        Cache[key] = texture;
        return texture;
    }

    /// <summary>A framed portrait control: the picture with a two-pixel border in the given colour.</summary>
    /// <summary>The height a picture shown <paramref name="size"/> wide takes: taller than wide for a half-body bust.</summary>
    public static int HeightFor(Texture2D? picture, int size) =>
        picture is null || picture.GetHeight() <= picture.GetWidth() ? size : size * picture.GetHeight() / picture.GetWidth();

    public static Control Framed(Texture2D? portrait, int size, Color border, Vector2 position)
    {
        int high = HeightFor(portrait, size);
        var frame = new Panel { Position = position, Size = new Vector2(size + 4, high + 4) };
        // A rounded frame in the UI kit's ink with the side's colour as trim and a soft drop shadow.
        var style = new StyleBoxFlat
        {
            BgColor = new Color("#141120"),
            BorderColor = border,
            AntiAliasing = false,
            ShadowColor = new Color(0f, 0f, 0f, 0.45f),
            ShadowSize = 1,
            ShadowOffset = new Vector2(0, 2),
        };
        style.SetBorderWidthAll(2);
        style.SetCornerRadiusAll(3);
        frame.AddThemeStyleboxOverride("panel", style);
        if (portrait is not null)
        {
            frame.AddChild(new TextureRect
            {
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                Texture = portrait,
                Position = new Vector2(2, 2),
                Size = new Vector2(size, high),
                StretchMode = TextureRect.StretchModeEnum.Scale,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            });
        }

        return frame;
    }
}
