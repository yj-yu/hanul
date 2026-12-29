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

    // A row or an entire scene can disappear under an open tooltip. Keep the hint in the same
    // canvas and out of the pointer path, avoiding embedded window teardown (Godot #89657).
    internal static void Inline(Control row, Control surface, string text, Label? summary = null)
    {
        if (text.Length == 0) return;
        row.AccessibilityDescription = text;
        // These buttons opt out of the automatic native tooltip before entering the tree.
        if (row is Button) row.SetMeta(AutoMeta, string.Empty);

        Tween? delay = null;
        Label? hint = null;
        void Clear()
        {
            delay?.Kill();
            delay = null;
            if (hint is { } active && GodotObject.IsInstanceValid(active))
            {
                active.Hide();
                active.QueueFree();
            }
            hint = null;
        }

        void Show()
        {
            delay = null;
            if (!row.IsVisibleInTree()) return;
            // A complete line already under the pointer needs no second copy.
            // Preserve different explanations, including prices and conditions.
            if (row is Button chip && chip.Text == text && !Clipped(chip)) return;
            if (summary != null && summary.Text.Contains(text, System.StringComparison.Ordinal)
                && summary.GetThemeFont("font").GetStringSize(summary.Text,
                    fontSize: summary.GetThemeFontSize("font_size")).X <= summary.Size.X) return;
            hint = Widgets.Text(text, TextStyle.Body, Vector2.Zero);
            hint.AddThemeStyleboxOverride("normal", UiKit.Box("panel", 5));
            surface.AddChild(hint);
            float width = Mathf.Min(surface.Size.X * 0.5f, hint.GetCombinedMinimumSize().X);
            hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            hint.Size = new Vector2(width, 0);
            hint.Size = new Vector2(width, hint.GetCombinedMinimumSize().Y);

            Vector2 at = row.GlobalPosition - surface.GlobalPosition;
            float x = Mathf.Clamp(at.X, 4, surface.Size.X - width - 4);
            float y = at.Y - hint.Size.Y - 4;
            if (y < 4) y = at.Y + row.Size.Y + 4;
            hint.Position = new Vector2(x, Mathf.Max(4, y)).Round();
        }

        row.MouseEntered += () =>
        {
            Clear();
            delay = row.CreateTween().SetIgnoreTimeScale(true);
            delay.TweenInterval(ProjectSettings.GetSetting("gui/timers/tooltip_delay_sec").AsDouble());
            delay.TweenCallback(Callable.From(Show));
        };
        row.MouseExited += Clear;
        row.VisibilityChanged += Clear;
        row.TreeExiting += Clear;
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
