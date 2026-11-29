using System;
using System.Collections.Generic;
using Godot;

namespace Hanul.Client;

/// <summary>
/// Panel and button skins cut from Kenney's CC0 pixel UI pack (client/assets/ui/kenney_pixel_ui): nine-slice
/// pieces whose 16-pixel corners stay crisp while the middle stretches. Falls back to the old flat boxes when a
/// picture is missing so a broken asset never hides a panel. Superseded by the painted kit in client/src/Ui
/// (Widgets, UiKit); kept for code that still names the Kenney pieces.
/// </summary>
public static class UiSkin
{
    /// <summary>Dark ink for text on the tan and white pieces.</summary>
    public static readonly Color Ink = new("#2b2117");

    /// <summary>Cream text for the brown and grey pieces.</summary>
    public static readonly Color Cream = new("#f2e8d2");

    private const string Root = "res://assets/ui/kenney_pixel_ui/9-slice/";
    private const int CornerPixels = 16;
    private static readonly Dictionary<string, ImageTexture?> Pieces = new(StringComparer.Ordinal);

    /// <summary>
    /// A style box of the named piece: "brown", "grey", "tan", "white", each also as "_pressed" and "_inlay",
    /// plus "list" and "space". <paramref name="alpha"/> lets a panel show the map through it.
    /// </summary>
    public static StyleBox Box(string piece, int contentMargin = 8, float alpha = 1f)
    {
        ImageTexture? texture = Piece(piece);
        if (texture is null)
        {
            return Flat();
        }

        var box = new StyleBoxTexture { Texture = texture, ModulateColor = new Color(1, 1, 1, alpha) };
        box.SetTextureMarginAll(CornerPixels);
        box.SetContentMarginAll(contentMargin);
        return box;
    }

    /// <summary>Dresses an existing panel in the named piece.</summary>
    public static void Skin(Panel panel, string piece, int contentMargin = 8, float alpha = 1f)
    {
        ArgumentNullException.ThrowIfNull(panel);
        panel.AddThemeStyleboxOverride("panel", Box(piece, contentMargin, alpha));
    }

    /// <summary>A new panel in the named piece at a position and size.</summary>
    public static Panel MakePanel(string piece, Vector2 position, Vector2 size, float alpha = 1f)
    {
        var panel = new Panel { Position = position, Size = size };
        Skin(panel, piece, alpha: alpha);
        return panel;
    }

    /// <summary>A pixel-font button on the tan piece that lightens under the mouse and sinks when pressed.</summary>
    public static Button MakeButton(string text, Vector2 position, Vector2 size, bool small = true)
    {
        var button = new Button { Text = text, Position = position, Size = size };
        button.AddThemeStyleboxOverride("normal", Box("tan", 4));
        button.AddThemeStyleboxOverride("hover", Box("white", 4));
        button.AddThemeStyleboxOverride("pressed", Box("tan_pressed", 4));
        button.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        button.AddThemeColorOverride("font_color", Ink);
        button.AddThemeColorOverride("font_hover_color", Ink);
        button.AddThemeColorOverride("font_pressed_color", Ink);
        button.AddThemeColorOverride("font_focus_color", Ink);
        button.AddThemeFontOverride("font", small ? PixelFont.Small : PixelFont.Large);
        button.AddThemeFontSizeOverride("font_size", small ? PixelFont.SmallSize : PixelFont.LargeSize);
        return button;
    }

    private static StyleBoxFlat Flat()
    {
        var style = new StyleBoxFlat { BgColor = new Color("#1b1b24"), BorderColor = new Color("#efe6d0") };
        style.SetBorderWidthAll(2);
        return style;
    }

    private static ImageTexture? Piece(string name)
    {
        if (Pieces.TryGetValue(name, out ImageTexture? cached))
        {
            return cached;
        }

        ImageTexture? texture = null;
        byte[] bytes = Godot.FileAccess.GetFileAsBytes(Root + name + ".png");
        if (bytes.Length > 0)
        {
            var image = new Image();
            Error error = image.LoadPngFromBuffer(bytes);
            if (error == Error.Ok)
            {
                texture = ImageTexture.CreateFromImage(image);
            }
            else
            {
                GD.PushError($"Could not decode UI piece {name}: {error}");
            }
        }
        else
        {
            GD.PushError($"Missing UI piece {name} under {Root}");
        }

        Pieces[name] = texture;
        return texture;
    }
}
