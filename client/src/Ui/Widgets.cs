using System;
using Godot;

namespace Hanul.Client.Ui;

/// <summary>The kinds of text in the UI kit, from the screen title down to the faint hint.</summary>
public enum TextStyle
{
    /// <summary>Screen titles and banners in Song Myung.</summary>
    Title,

    /// <summary>Panel headings in Song Myung.</summary>
    Heading,

    /// <summary>Normal reading text in Pretendard.</summary>
    Body,

    /// <summary>Dense tables and secondary lines in Pretendard.</summary>
    Small,

    /// <summary>Labels and hints with a muted colour.</summary>
    Muted,

    /// <summary>Text floating on the map or the battlefield with a dark outline.</summary>
    Overlay,
}

/// <summary>
/// Builds the controls every screen shares, so the title, the map, the court and the battle speak one visual
/// language: themed labels, panels, buttons with hover and press feedback, icon rows, key hints and bars.
/// </summary>
public static class Widgets
{
    /// <summary>
    /// Gives the root window a theme so anything not styled by hand still reads well: the reading font by
    /// default, and tooltips as small kit panels with cream text.
    /// </summary>
    public static void InstallTheme(Window root)
    {
        ArgumentNullException.ThrowIfNull(root);
        var theme = new Theme { DefaultFont = PixelFont.Large, DefaultFontSize = PixelFont.LargeSize };
        using StyleBox tooltip = UiKit.Box("panel", 5);
        theme.SetStylebox("panel", "TooltipPanel", tooltip);
        theme.SetFont("font", "TooltipLabel", PixelFont.Large);
        theme.SetFontSize("font_size", "TooltipLabel", PixelFont.SmallSize + 1);
        theme.SetColor("font_color", "TooltipLabel", UiPalette.Cream);
        theme.SetColor("font_shadow_color", "TooltipLabel", new Color(0f, 0f, 0f, 0f));
        root.Theme = theme;
    }

    /// <summary>Styles a label for one of the text kinds.</summary>
    public static Label Style(Label label, TextStyle style, Color? color = null)
    {
        ArgumentNullException.ThrowIfNull(label);
        (FontFile font, int size, Color tint) = style switch
        {
            TextStyle.Title => (PixelFont.Title, PixelFont.TitleSize, UiPalette.Cream),
            TextStyle.Heading => (PixelFont.Title, PixelFont.LargeSize + 2, UiPalette.Cream),
            TextStyle.Body => (PixelFont.Large, PixelFont.LargeSize, UiPalette.Cream),
            TextStyle.Small => (PixelFont.Small, PixelFont.SmallSize, UiPalette.Cream),
            TextStyle.Muted => (PixelFont.Small, PixelFont.SmallSize, UiPalette.Muted),
            _ => (PixelFont.Small, PixelFont.SmallSize, UiPalette.Cream),
        };
        label.AddThemeFontOverride("font", font);
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color ?? tint);
        label.AddThemeConstantOverride("line_spacing", style == TextStyle.Small || style == TextStyle.Muted || style == TextStyle.Overlay ? 1 : 2);
        if (style == TextStyle.Overlay || style == TextStyle.Title)
        {
            // A thin dark rim, not a thick one: the letters must stay open at small sizes.
            label.AddThemeColorOverride("font_outline_color", UiPalette.Shadow);
            label.AddThemeConstantOverride("outline_size", style == TextStyle.Title ? 2 : 1);
        }
        else
        {
            label.AddThemeColorOverride("font_shadow_color", new Color(0f, 0f, 0f, 0.4f));
            label.AddThemeConstantOverride("shadow_offset_x", 0);
            label.AddThemeConstantOverride("shadow_offset_y", 1);
        }

        return label;
    }

    /// <summary>A new styled label.</summary>
    public static Label Text(string text, TextStyle style, Vector2 position, Vector2? size = null, Color? color = null, HorizontalAlignment align = HorizontalAlignment.Left)
    {
        var label = new Label
        {
            Position = position,
            HorizontalAlignment = align,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };

        // New labels only need one layout pass for the complete font,
        // outline and spacing. Live restyling may be batched by its caller.
        label.BeginBulkThemeOverride();
        Style(label, style, color);
        label.EndBulkThemeOverride();
        label.Text = text;
        if (size is Vector2 s) label.Size = s;
        return label;
    }

    // Only for newly created boxes. Control retains a native reference, so these wrappers
    // need not outlive a menu or race shutdown on the .NET finalizer thread.
    private static void SetOwnedStyle(Control control, StringName slot, StyleBox style)
    {
        using (style)
        {
            control.AddThemeStyleboxOverride(slot, style);
        }
    }

    public const int VerticalScrollbarWidth = 8;

    /// <summary>Gives a vertical scroll area a narrow track and the same hover feedback as other controls.</summary>
    public static void StyleVerticalScroll(ScrollContainer scroll)
    {
        VScrollBar bar = scroll.GetVScrollBar();
        bar.CustomMinimumSize = new Vector2(VerticalScrollbarWidth, 0);
        SetOwnedStyle(bar, "scroll", UiTheme.Flat(UiTheme.Glass, UiTheme.Hairline, UiTheme.RadiusSmall));
        SetOwnedStyle(bar, "grabber", UiTheme.Flat(UiPalette.CreamLo, UiTheme.Hairline, UiTheme.RadiusSmall));
        SetOwnedStyle(bar, "grabber_highlight", UiTheme.Flat(UiPalette.GoldHi, UiTheme.Accent, UiTheme.RadiusSmall));
        SetOwnedStyle(bar, "grabber_pressed", UiTheme.Flat(UiTheme.Accent, UiPalette.GoldHi, UiTheme.RadiusSmall));
    }

    /// <summary>A panel in one of the kit's pieces.</summary>
    public static Panel Panel(string piece, Vector2 position, Vector2 size, float alpha = 1f)
    {
        var panel = new Panel { Position = position, Size = size, MouseFilter = Control.MouseFilterEnum.Ignore };
        SetOwnedStyle(panel, "panel", UiKit.Box(piece, alpha: alpha));
        return panel;
    }

    /// <summary>Dresses an existing panel in a piece.</summary>
    public static void Skin(Panel panel, string piece, float alpha = 1f)
    {
        ArgumentNullException.ThrowIfNull(panel);
        SetOwnedStyle(panel, "panel", UiKit.Box(piece, alpha: alpha));
    }

    /// <summary>
    /// A kit button: a chunky lip that lights gold under the mouse, lifts a little, clicks and sinks when pressed.
    /// <paramref name="primary"/> paints it gold for the main action of a screen.
    /// </summary>
    public static Button Button(string text, Vector2 position, Vector2 size, bool primary = false, string? icon = null, bool small = false,
        int? padding = null)
    {
        string baseName = primary ? "button_primary" : "button";
        var button = new Button
        {
            Position = position,
            PivotOffset = size / 2f,
            FocusMode = Control.FocusModeEnum.None,
            Alignment = HorizontalAlignment.Center,
        };
        button.BeginBulkThemeOverride();
        SetOwnedStyle(button, "normal", UiKit.Box(baseName, padding));
        SetOwnedStyle(button, "hover", UiKit.Box(baseName + "_hover", padding));
        SetOwnedStyle(button, "pressed", UiKit.Box(baseName + "_pressed", padding));
        SetOwnedStyle(button, "hover_pressed", UiKit.Box(baseName + "_pressed", padding));
        SetOwnedStyle(button, "disabled", UiKit.Box("button_disabled", padding));
        SetOwnedStyle(button, "focus", new StyleBoxEmpty());
        Color ink = primary ? UiPalette.OnGold : UiPalette.Cream;
        button.AddThemeColorOverride("font_color", ink);
        button.AddThemeColorOverride("font_hover_color", primary ? UiPalette.OnGold : UiPalette.GoldHi);
        button.AddThemeColorOverride("font_pressed_color", ink);
        button.AddThemeColorOverride("font_hover_pressed_color", ink);
        button.AddThemeColorOverride("font_focus_color", ink);
        button.AddThemeColorOverride("font_disabled_color", UiPalette.Muted);
        button.AddThemeFontOverride("font", PixelFont.Bold);
        button.AddThemeFontSizeOverride("font_size", small ? PixelFont.SmallSize : PixelFont.LargeSize);
        if (icon is not null && UiKit.Icon(icon) is { } texture)
        {
            button.Icon = texture;
            button.AddThemeConstantOverride("h_separation", 4);
        }

        button.EndBulkThemeOverride();
        // Setting Size asks for the minimum width immediately. Shape once
        // with the game font, including on buttons built outside the tree.
        button.Text = text;
        button.Size = size;
        if (padding.HasValue)
        {
            button.SetDeferred(Control.PropertyName.Size, size);
        }
        UiFx.Juicy(button);
        return button;
    }

    /// <summary>A row of an icon and a label, such as the silver or the food in a top bar.</summary>
    public static HBoxContainer IconText(string icon, string text, TextStyle style = TextStyle.Small, Color? color = null)
    {
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 3);
        var picture = new TextureRect
        {
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        UiKit.SetIcon(picture, icon);
        row.AddChild(picture);
        var label = new Label { Text = text, MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        Style(label, style, color);
        row.AddChild(label);
        return row;
    }

    /// <summary>A pill (chip) holding a row of controls; the top bars are made of these.</summary>
    public static PanelContainer Chip(string piece = "chip")
    {
        var chip = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        SetOwnedStyle(chip, "panel", UiKit.Box(piece));
        return chip;
    }

    /// <summary>
    /// A strip of key hints: "Q:집결|E:신명" becomes key caps with their words. Entries are separated by '|' and a
    /// key from its words by the first ':'.
    /// </summary>
    public static HBoxContainer KeyHints(string hints, int separation = 6)
    {
        ArgumentNullException.ThrowIfNull(hints);
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", separation);
        foreach (string entry in hints.Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            int colon = entry.IndexOf(':', StringComparison.Ordinal);
            string key = colon > 0 ? entry[..colon] : entry;
            string words = colon > 0 ? entry[(colon + 1)..] : string.Empty;
            var pair = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            pair.AddThemeConstantOverride("separation", 2);
            pair.AddChild(KeyCap(key));
            if (words.Length > 0)
            {
                var label = new Label { Text = words, MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
                Style(label, TextStyle.Overlay, UiPalette.CreamLo);
                pair.AddChild(label);
            }

            row.AddChild(pair);
        }

        return row;
    }

    /// <summary>A single cream key cap with dark letters.</summary>
    public static PanelContainer KeyCap(string key)
    {
        var cap = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        SetOwnedStyle(cap, "panel", UiKit.Box("keycap"));
        var label = new Label { Text = key, MouseFilter = Control.MouseFilterEnum.Ignore, HorizontalAlignment = HorizontalAlignment.Center };
        label.AddThemeFontOverride("font", PixelFont.Small);
        label.AddThemeFontSizeOverride("font_size", PixelFont.SmallSize);
        label.AddThemeColorOverride("font_color", UiPalette.OnGold);
        cap.AddChild(label);
        return cap;
    }

    /// <summary>A bar: a dark rounded track and a fill rectangle the caller sizes each frame.</summary>
    public static (Panel Track, ColorRect Fill) Bar(Vector2 position, Vector2 size, Color color)
    {
        var track = Panel("bar", position, size);
        var fill = new ColorRect
        {
            Position = new Vector2(1, 1),
            Size = new Vector2(size.X - 2, size.Y - 2),
            Color = color,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        track.AddChild(fill);
        // A one-pixel light line on top of the fill gives it a glossy, modern look.
        var gloss = new ColorRect { Position = Vector2.Zero, Size = new Vector2(size.X - 2, 1), Color = new Color(1f, 1f, 1f, 0.28f), MouseFilter = Control.MouseFilterEnum.Ignore };
        fill.AddChild(gloss);
        fill.Resized += () => gloss.Size = new Vector2(fill.Size.X, 1);
        return (track, fill);
    }

    /// <summary>A portrait in a rounded kit frame with a coloured inner trim.</summary>
    public static Control Portrait(Texture2D? picture, int size, Color trim, Vector2 position, int? maxHeight = null, bool animate = true)
    {
        // a tall picture (a grown person's half-body bust) keeps its shape: the frame grows downwards
        int high = Math.Min(PortraitArt.HeightFor(picture, size), maxHeight ?? int.MaxValue);
        var frame = Panel("card", position, new Vector2(size + 6, high + 6));
        var trimRect = new ColorRect { Position = new Vector2(2, 2), Size = new Vector2(size + 2, high + 2), Color = trim, MouseFilter = Control.MouseFilterEnum.Ignore };
        frame.AddChild(trimRect);
        frame.AddChild(new ColorRect { Position = new Vector2(3, 3), Size = new Vector2(size, high), Color = UiPalette.Well, MouseFilter = Control.MouseFilterEnum.Ignore });
        if (picture is not null)
        {
            var shown = new TextureRect
            {
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                Texture = picture,
                Position = new Vector2(3, 3),
                Size = new Vector2(size, high),
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            frame.AddChild(shown);
            PortraitLife.Attach(shown, picture, animate: animate);
        }

        return frame;
    }
}
