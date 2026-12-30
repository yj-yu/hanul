using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client;

public partial class TitleScene
{
    // One row per state, followed by the entry emblems in enum order. The existing
    // buttons still own keyboard navigation, pointer targets, sound and hover motion.
    private sealed class MenuPaint(Texture2D sheet)
    {
        private readonly StyleBoxTexture _ink = Band(sheet, 0);
        private readonly StyleBoxTexture _paper = Band(sheet, 1);
        private readonly StyleBoxTexture _pressed = Band(sheet, 2);

        private static StyleBoxTexture Band(Texture2D page, int row) => new()
        {
            Texture = page, RegionRect = new Rect2(1, 1 + row * 24, 150, 22),
            TextureMarginLeft = 24, TextureMarginRight = 24, TextureMarginTop = 4, TextureMarginBottom = 4,
            ContentMarginLeft = 5, ContentMarginRight = 18, ContentMarginTop = 2, ContentMarginBottom = 2,
        };

        internal void Dress(Button button, Entry entry)
        {
            using var mark = new AtlasTexture
            {
                Atlas = sheet, Region = new Rect2(1 + 16 * (int)entry, 74, 14, 14), FilterClip = true,
            };
            button.TextureFilter = TextureFilterEnum.Nearest;
            button.Icon = mark;
            button.AddThemeConstantOverride("h_separation", 9);
            button.AddThemeStyleboxOverride("pressed", _pressed);
            button.AddThemeStyleboxOverride("hover_pressed", _pressed);
            button.AddThemeColorOverride("font_pressed_color", UiPalette.OnGold);
            button.AddThemeColorOverride("font_hover_pressed_color", UiPalette.OnGold);
        }

        internal void Highlight(Button button, bool selected)
        {
            StyleBoxTexture band = selected ? _paper : _ink;
            Color label = selected ? UiPalette.OnGold : UiPalette.Cream;
            // A resting mouse can be over another button while the keyboard moves the selection.
            button.AddThemeStyleboxOverride("normal", band);
            button.AddThemeStyleboxOverride("hover", band);
            button.AddThemeColorOverride("font_color", label);
            button.AddThemeColorOverride("font_hover_color", label);
            button.AddThemeColorOverride("font_focus_color", label);
        }
    }

    private MenuPaint? _menuPaint;
}
