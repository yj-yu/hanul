using Godot;

namespace Hanul.Client.Ui;

/// <summary>
/// The design tokens of the modern look: surfaces (glass and flat), radii, spacing, borders, shadows and motion
/// timings. <see cref="UiKit.Box"/> draws every piece from these, so one change here restyles all screens; screens
/// and other threads should take sizes and colours from here rather than inventing their own.
/// </summary>
public static class UiTheme
{
    /// <summary>True draws pieces as smooth glass and flat shapes; false falls back to the painted pixel kit.</summary>
    public static bool Modern { get; set; } = true;

    // Surfaces: a deep ink base, translucent so the map and field glow through, lifted by a hairline of light.
    public static readonly Color Surface = new(0.065f, 0.082f, 0.115f, 0.94f);
    public static readonly Color SurfaceRaised = new(0.092f, 0.112f, 0.149f, 0.98f);
    public static readonly Color Glass = new(0.055f, 0.071f, 0.102f, 0.85f);
    public static readonly Color Tint = new(1f, 1f, 1f, 0.045f);
    public static readonly Color TintHover = new(1f, 1f, 1f, 0.09f);
    public static readonly Color TintPressed = new(1f, 1f, 1f, 0.025f);
    public static readonly Color Hairline = new(UiPalette.Cream, 0.14f);
    public static readonly Color HairlineStrong = new(UiPalette.Cream, 0.25f);
    public static readonly Color Sunk = new(0f, 0f, 0f, 0.30f);
    public static readonly Color Accent = UiPalette.Gold;
    public static readonly Color AccentSoft = new(UiPalette.Gold, 0.16f);
    public static readonly Color ShadowColor = new(0f, 0f, 0f, 0.38f);
    public static readonly Color JourneyInk = new(0.063f, 0.082f, 0.091f, 0.93f);
    public static readonly Color JourneyBrass = new(0.82f, 0.70f, 0.47f, 0.50f);
    public static readonly Color JourneySecondary = new("#d4ccbb");
    public static readonly Color CampaignDivider = new(JourneyBrass, 0.28f);
    public static readonly Color CommandHover = new(UiPalette.Cream, 0.08f);
    public static readonly Color CommandSelected = new(JourneyBrass, 0.20f);
    public const int CommandTabSize = 9;
    public const int CommandTextSize = 10;
    public const int CommandRowHeight = 19;
    public const int CommandDockHeight = 19;
    public const int CampaignHeadingSize = 14;
    public const int CampaignReadingSize = 9;
    public const int JourneyPlaceSize = 13;
    public const int JourneyDisplaySize = 15;
    public const int JourneyPlaceCompactSize = 12;
    public const int JourneyDetailSize = 9;
    public const int JourneyInset = 11;
    public const string JourneyFactSeparator = "  /  ";

    // Radii in design pixels (the window draws them at 2x or more, so they stay round).
    public const int RadiusPanel = 8;
    public const int RadiusCard = 5;
    public const int RadiusControl = 5;
    public const int RadiusPill = 20;
    public const int RadiusSmall = 3;

    // Spacing scale.
    public const int Space1 = 2;
    public const int Space2 = 4;
    public const int Space3 = 6;
    public const int Space4 = 8;
    public const int Space5 = 12;

    // Trail signs.
    public const int JourneyWaymarkSize = 12;
    public const int JourneyLandmarkSize = 10;
    public const int JourneyTagTextWidth = 184;

    // Motion, in seconds.
    public const double Quick = 0.12;
    public const double Normal = 0.20;
    public const double Slow = 0.35;

    /// <summary>A rounded flat box with a hairline border and an optional soft shadow.</summary>
    public static StyleBoxFlat Flat(Color fill, Color border, int radius, int borderWidth = 1, int shadow = 0, int[]? content = null)
    {
        var box = new StyleBoxFlat
        {
            BgColor = fill,
            BorderColor = border,
            AntiAliasing = true,
            AntiAliasingSize = 0.6f,
            CornerDetail = 6,
        };
        box.SetBorderWidthAll(borderWidth);
        box.SetCornerRadiusAll(radius);
        if (shadow > 0)
        {
            box.ShadowColor = ShadowColor;
            box.ShadowSize = shadow;
            box.ShadowOffset = new Vector2(0, shadow / 2f);
        }

        if (content is { Length: 4 })
        {
            box.ContentMarginLeft = content[0];
            box.ContentMarginTop = content[1];
            box.ContentMarginRight = content[2];
            box.ContentMarginBottom = content[3];
        }

        return box;
    }

    /// <summary>The modern drawing of a kit piece, or null for a piece name it does not know.</summary>
    public static StyleBoxFlat? Piece(string piece, float alpha)
    {
        Color Fade(Color c) => new(c, c.A * alpha);
        StyleBoxFlat? box = piece switch
        {
            "panel" => Flat(Fade(Surface), Hairline, RadiusPanel, shadow: 6, content: new[] { 8, 8, 8, 8 }),
            "panel_title" => Flat(Fade(SurfaceRaised), HairlineStrong, RadiusPanel, shadow: 10, content: new[] { 10, 10, 10, 8 }),
            "panel_glass" => Flat(Fade(Glass), Hairline, RadiusPanel - 2, shadow: 4, content: new[] { 6, 5, 6, 5 }),
            "card" => Flat(Fade(Tint), Hairline, RadiusCard, content: new[] { 4, 3, 4, 3 }),
            "card_selected" => Flat(Fade(AccentSoft), new Color(Accent, 0.75f), RadiusCard, content: new[] { 4, 3, 4, 3 }),
            "map_card" => Flat(Fade(Glass), Hairline, RadiusCard),
            "journey_masthead" => Flat(Fade(JourneyInk), CampaignDivider, RadiusCard, shadow: 4),
            "journey_header" => Flat(Fade(JourneyInk), Hairline, RadiusCard, shadow: 3),
            "campaign_plate" => Flat(Fade(JourneyInk), CampaignDivider, RadiusCard, shadow: 4),
            "campaign_note" => Flat(Fade(JourneyInk), Hairline, RadiusCard, shadow: 3),
            "map_card_selected" => Flat(Fade(SurfaceRaised.Lerp(Accent, 0.15f)), Accent, RadiusCard),
            "well" => Flat(Fade(Sunk), new Color(0f, 0f, 0f, 0f), RadiusSmall + 1, 0, content: new[] { 4, 3, 4, 3 }),
            "button" => Flat(Fade(SurfaceRaised), HairlineStrong, RadiusControl, content: new[] { 8, 3, 8, 4 }),
            "button_hover" => Flat(Fade(SurfaceRaised.Lightened(0.09f)), new Color(Accent, 0.7f), RadiusControl, content: new[] { 8, 3, 8, 4 }),
            "button_selected" => Flat(Fade(SurfaceRaised.Lerp(Accent, 0.12f)), Accent, RadiusControl, content: new[] { 8, 3, 8, 4 }),
            "button_pressed" => Flat(Fade(Glass), HairlineStrong, RadiusControl, content: new[] { 8, 4, 8, 3 }),
            "button_disabled" => Flat(Fade(new Color(1f, 1f, 1f, 0.03f)), Hairline, RadiusControl, content: new[] { 8, 3, 8, 4 }),
            "button_primary" => Flat(Fade(Accent), new Color(UiPalette.GoldHi, 0.9f), RadiusControl, shadow: 3, content: new[] { 8, 3, 8, 4 }),
            "button_primary_hover" => Flat(Fade(UiPalette.GoldHi), UiPalette.GoldHi, RadiusControl, shadow: 4, content: new[] { 8, 3, 8, 4 }),
            "button_primary_pressed" => Flat(Fade(UiPalette.GoldLo.Lightened(0.2f)), UiPalette.Gold, RadiusControl, content: new[] { 8, 4, 8, 3 }),
            "chip" => Flat(Fade(Glass), Hairline, RadiusPill, content: new[] { 7, 1, 7, 1 }),
            "chip_gold" => Flat(Fade(Accent), new Color(0f, 0f, 0f, 0f), RadiusPill, 0, content: new[] { 7, 1, 7, 1 }),
            "chip_red" => Flat(Fade(UiPalette.Vermilion.Darkened(0.1f)), new Color(0f, 0f, 0f, 0f), RadiusPill, 0, content: new[] { 7, 1, 7, 1 }),
            "chip_jade" => Flat(Fade(UiPalette.Jade.Darkened(0.15f)), new Color(0f, 0f, 0f, 0f), RadiusPill, 0, content: new[] { 7, 1, 7, 1 }),
            "keycap" => Flat(Fade(new Color(UiPalette.Cream, 0.88f)), new Color(0f, 0f, 0f, 0.35f), RadiusSmall, content: new[] { 3, 0, 3, 1 }),
            "bar" => Flat(Fade(Sunk), new Color(0f, 0f, 0f, 0f), 2, 0, content: new[] { 1, 1, 1, 1 }),
            "tab" => Flat(Fade(new Color(1f, 1f, 1f, 0.03f)), Hairline, RadiusPill, content: new[] { 7, 1, 7, 1 }),
            "tab_active" => Flat(Fade(Accent), new Color(0f, 0f, 0f, 0f), RadiusPill, 0, content: new[] { 7, 1, 7, 1 }),
            _ => null,
        };
        return box;
    }
}
