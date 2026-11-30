using Godot;

namespace Hanul.Client.Ui;

/// <summary>
/// Gives every button whose words do not fit (a long English label in a slot sized for Korean, a squad name in a
/// narrow card) a tooltip with the whole text, so no screen has to remember to, and no meaning is lost to "…".
/// A tooltip a screen set itself is left alone.
/// </summary>
public static class ClipTips
{
    private const string AutoMeta = "clip_tip";
    private static bool _installed;

    /// <summary>Watches every button that enters the tree from now on.</summary>
    public static void Install(SceneTree tree)
    {
        ArgumentNullException.ThrowIfNull(tree);
        if (_installed)
        {
            return;
        }

        _installed = true;
        tree.NodeAdded += node =>
        {
            if (node is Button button && !button.HasMeta(AutoMeta))
            {
                button.SetMeta(AutoMeta, string.Empty);
                button.Draw += () => Check(button);
            }
        };
    }

    private static void Check(Button button)
    {
        string auto = button.GetMeta(AutoMeta).AsString();
        if (button.TooltipText.Length > 0 && button.TooltipText != auto)
        {
            return;
        }

        string tip = Clipped(button) ? button.Text : string.Empty;
        if (tip != auto)
        {
            button.SetMeta(AutoMeta, tip);
            button.TooltipText = tip;
        }
    }

    private static bool Clipped(Button button)
    {
        if (button.Text.Length == 0 || (!button.ClipText && button.TextOverrunBehavior == TextServer.OverrunBehavior.NoTrimming))
        {
            return false;
        }

        Font font = button.GetThemeFont("font");
        int size = button.GetThemeFontSize("font_size");
        float text = font.GetStringSize(button.Text, HorizontalAlignment.Left, -1, size).X;
        StyleBox box = button.GetThemeStylebox("normal");
        float room = button.Size.X - box.GetMargin(Side.Left) - box.GetMargin(Side.Right);
        if (button.Icon is { } icon && !button.ExpandIcon)
        {
            room -= icon.GetWidth() + button.GetThemeConstant("h_separation");
        }

        return text > room + 0.5f;
    }
}
