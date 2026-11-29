using Godot;

namespace Hanul.Client;

/// <summary>
/// The game's typefaces. Reading text (body, tables, buttons) is Pretendard and titles are Song Myung, both drawn
/// at the window's full resolution with grey antialiasing so Korean stays thin and legible at any integer scale.
/// The Galmuri pixel faces stay for marks drawn on the map and the field, where text should sit on the pixel grid.
/// Sizes are in the 640x360 design units; the canvas scale renders them crisply at 2x, 3x or 4x.
/// </summary>
public static class PixelFont
{
    public const int LargeSize = 10;
    public const int SmallSize = 8;
    public const int TitleSize = 15;

    private static FontFile? _large;
    private static FontFile? _small;
    private static FontFile? _bold;
    private static FontFile? _title;
    private static FontFile? _pixel;

    /// <summary>Body text: Pretendard Regular, drawn at <see cref="LargeSize"/>.</summary>
    public static FontFile Large => _large ??= Load("res://assets/fonts/Pretendard-Regular.otf", smooth: true);

    /// <summary>Dense text: the same Pretendard Regular face, drawn at <see cref="SmallSize"/>.</summary>
    public static FontFile Small => _small ??= Large;

    /// <summary>Emphasis and buttons: Pretendard SemiBold, never heavier.</summary>
    public static FontFile Bold => _bold ??= Load("res://assets/fonts/Pretendard-SemiBold.otf", smooth: true);

    /// <summary>The display face for the logo, screen titles and panel headings: Song Myung.</summary>
    public static FontFile Title => _title ??= Load("res://assets/fonts/SongMyung-Regular.ttf", smooth: true);

    /// <summary>The Galmuri9 pixel face for labels painted into the map and the battlefield.</summary>
    public static FontFile Pixel => _pixel ??= Load("res://assets/fonts/Galmuri9.ttf", smooth: false);

    /// <summary>Applies the reading font with a soft drop shadow to a label.</summary>
    public static void Apply(Label label, bool small = false)
    {
        label.AddThemeFontOverride("font", small ? Small : Large);
        label.AddThemeFontSizeOverride("font_size", small ? SmallSize : LargeSize);
        label.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.6f));
        label.AddThemeConstantOverride("shadow_offset_x", 0);
        label.AddThemeConstantOverride("shadow_offset_y", 1);
        label.AddThemeConstantOverride("line_spacing", 1);
    }

    private static FontFile Load(string path, bool smooth)
    {
        var font = new FontFile();
        Error error = font.LoadDynamicFont(path);
        if (error != Error.Ok)
        {
            GD.PushError($"Could not load font {path}: {error}");
        }

        font.Antialiasing = smooth ? TextServer.FontAntialiasing.Gray : TextServer.FontAntialiasing.None;
        font.Hinting = smooth ? TextServer.Hinting.Light : TextServer.Hinting.None;
        font.SubpixelPositioning = TextServer.SubpixelPositioning.Disabled;
        font.GenerateMipmaps = false;
        font.ForceAutohinter = false;
        return font;
    }
}
