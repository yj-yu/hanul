using Godot;

namespace Hanul.Client;

/// <summary>
/// Loads the bundled Galmuri pixel fonts once, with every smoothing option off so glyphs land on the
/// 640x360 pixel grid exactly. Sizes are the fonts' native pixel heights (11 and 9).
/// </summary>
public static class PixelFont
{
    public const int LargeSize = 11;
    public const int SmallSize = 9;
    public const int TitleSize = 15;

    private static FontFile? _large;
    private static FontFile? _small;
    private static FontFile? _bold;
    private static FontFile? _title;

    public static FontFile Large => _large ??= Load("res://assets/fonts/Galmuri11.ttf");

    public static FontFile Small => _small ??= Load("res://assets/fonts/Galmuri9.ttf");

    /// <summary>The heading weight, drawn at <see cref="LargeSize"/>.</summary>
    public static FontFile Bold => _bold ??= Load("res://assets/fonts/Galmuri11-Bold.ttf");

    /// <summary>The big face for screen titles and banners, drawn at <see cref="TitleSize"/>.</summary>
    public static FontFile Title => _title ??= Load("res://assets/fonts/Galmuri14.ttf");

    /// <summary>Applies the pixel font with a one-pixel drop shadow to a label.</summary>
    public static void Apply(Label label, bool small = false)
    {
        label.AddThemeFontOverride("font", small ? Small : Large);
        label.AddThemeFontSizeOverride("font_size", small ? SmallSize : LargeSize);
        label.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.85f));
        label.AddThemeConstantOverride("shadow_offset_x", 1);
        label.AddThemeConstantOverride("shadow_offset_y", 1);
        label.AddThemeConstantOverride("line_spacing", 1);
    }

    private static FontFile Load(string path)
    {
        var font = new FontFile();
        Error error = font.LoadDynamicFont(path);
        if (error != Error.Ok)
        {
            GD.PushError($"Could not load font {path}: {error}");
        }

        font.Antialiasing = TextServer.FontAntialiasing.None;
        font.Hinting = TextServer.Hinting.None;
        font.SubpixelPositioning = TextServer.SubpixelPositioning.Disabled;
        font.GenerateMipmaps = false;
        font.ForceAutohinter = false;
        return font;
    }
}
