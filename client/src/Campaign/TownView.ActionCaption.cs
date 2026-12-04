using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

public partial class TownView
{
    private Panel? _townActionCaption;
    private PanelContainer? _townActionKey;
    private Label? _townActionText;
    private (string Text, bool Keyed, bool StripKey)? _townActionLayout;

    private void BuildTownActionCaption()
    {
        _townActionCaption = Widgets.Panel("journey_header", Vector2.Zero, Vector2.Zero);
        _townActionCaption.Name = "TownAction";
        _townActionCaption.Hide();
        AddChild(_townActionCaption);

        _townActionKey = Widgets.KeyCap("E");
        _townActionCaption.AddChild(_townActionKey);
        _townActionText = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiPalette.Cream);
        _townActionText.AddThemeFontOverride("font", PixelFont.Bold);
        _townActionText.AddThemeFontSizeOverride("font_size", UiTheme.JourneyDetailSize);
        _townActionText.AddThemeColorOverride("font_shadow_color", Colors.Transparent);
        _townActionText.ClipText = true;
        _townActionText.VerticalAlignment = VerticalAlignment.Center;
        _townActionText.TextureFilter = TextureFilterEnum.Linear;
        _townActionCaption.AddChild(_townActionText);
    }

    private void ShowTownAction(string text, Vector2 anchor, bool below = false)
    {
        bool keyed = text.StartsWith("E ", StringComparison.Ordinal);
        PlaceTownAction(text, anchor, keyed, below, stripKey: keyed);
    }

    private void PlaceTownAction(string text, Vector2 anchor, bool keyed, bool below, bool stripKey = false)
    {
        Panel panel = _townActionCaption!;
        if (_townActionLayout != (text, keyed, stripKey))
        {
            _townActionLayout = (text, keyed, stripKey);
            string caption = stripKey ? text[2..] : text;
            const float inset = UiTheme.Space3;
            const int fontSize = UiTheme.JourneyDetailSize;
            PanelContainer key = _townActionKey!;
            key.Visible = keyed;
            if (keyed)
            {
                key.Size = key.GetCombinedMinimumSize();
            }
            float keyRoom = keyed ? key.Size.X + UiTheme.Space2 : 0f;
            float measured = Mathf.Ceil(PixelFont.Bold.GetStringSize(caption, fontSize: fontSize).X) + 2f;
            float textWidth = Mathf.Min(measured, 218f - keyRoom);
            bool wraps = textWidth < measured || caption.Contains('\n');
            float textHeight = Mathf.Ceil(PixelFont.Bold.GetHeight(fontSize)) + 1f;
            Label label = _townActionText!;
            label.Position = new Vector2(inset + keyRoom, 3f);
            // Set the new width before wrapping so the previous caption cannot inflate the new minimum height.
            label.AutowrapMode = TextServer.AutowrapMode.Off;
            label.Size = new Vector2(textWidth, textHeight);
            label.Text = caption;
            label.AutowrapMode = wraps ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off;
            if (wraps)
            {
                int lines = label.GetLineCount();
                textHeight = 1f + Math.Max(0, lines - 1) * label.GetThemeConstant("line_spacing");
                for (int i = 0; i < lines; i++)
                {
                    textHeight += label.GetLineHeight(i);
                }
            }

            float rowHeight = Mathf.Max(textHeight, keyed ? key.Size.Y : 0f);
            key.Position = new Vector2(inset, Mathf.Round((rowHeight - key.Size.Y) * 0.5f) + 3f);
            label.Size = new Vector2(textWidth, rowHeight);
            panel.Size = new Vector2(inset * 2f + keyRoom + textWidth, rowHeight + 6f);
        }

        panel.Scale = Vector2.One / Scale;
        Vector2 size = panel.Size * panel.Scale;
        float x = Mathf.Clamp(anchor.X - size.X * 0.5f, 3f, Width - size.X - 3f);
        float top = x + size.X > _headerRight ? TimeBar.BarHeight + UiTheme.Space2 : HeaderHeight + UiTheme.Space1;
        float y = Mathf.Clamp(below ? anchor.Y : anchor.Y - size.Y, top / Scale.Y, Height - size.Y - 15f);
        panel.Position = (new Vector2(x, y) * Scale).Round() / Scale;
        panel.Show();
    }

    private Rect2? TownActionBounds() => _townActionCaption is { Visible: true } panel
        ? new Rect2(panel.Position, panel.Size * panel.Scale).Grow(3f)
        : null;
}
