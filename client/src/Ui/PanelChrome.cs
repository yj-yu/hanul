using Godot;

namespace Hanul.Client.Ui;

/// <summary>
/// The mouse furniture every modal panel shares: clickable tabs, a close button on the corner, and a command bar
/// built from the panel's own key line, so each panel stays reachable by mouse without its own button code.
/// </summary>
public static class PanelChrome
{
    /// <summary>Makes a tab box answer clicks.</summary>
    public static void ClickableTab(PanelContainer box, Action onClick)
    {
        ArgumentNullException.ThrowIfNull(box);
        box.MouseFilter = Control.MouseFilterEnum.Stop;
        box.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
        box.GuiInput += input =>
        {
            if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                onClick();
                box.AcceptEvent();
            }
        };
    }

    /// <summary>The ✕ on a panel's top-right corner.</summary>
    public static Button CloseButton(float panelWidth, string keys, Action onClose)
    {
        Button close = Widgets.Button("✕", new Vector2(panelWidth - 12, -6), new Vector2(18, 17), small: true);
        close.TooltipText = Loc.T("닫기") + $"  [{keys}]";
        close.Pressed += onClose;
        return close;
    }

    /// <summary>
    /// Rebuilds <paramref name="bar"/> from a key line like "↑↓ 고르기 · Enter 짓기 · H 서두르기 · Tab 다음 쪽": every
    /// entry led by a pressable key becomes a small button that presses it; the rest wait behind a "?" tooltip.
    /// Keys in <paramref name="skip"/> (tabs and closing, which have their own controls) are left out.
    /// </summary>
    public static void FillActions(HFlowContainer bar, string footer, params string[] skip)
    {
        ArgumentNullException.ThrowIfNull(bar);
        ArgumentNullException.ThrowIfNull(footer);
        foreach (Node child in bar.GetChildren())
        {
            child.QueueFree();
        }

        var notes = new List<string>();
        foreach (string raw in footer.Split(" · ", StringSplitOptions.RemoveEmptyEntries))
        {
            string entry = raw.Trim();
            int space = entry.IndexOf(' ', StringComparison.Ordinal);
            string key = space > 0 ? entry[..space] : entry;
            string words = space > 0 ? entry[(space + 1)..] : string.Empty;
            if (Array.IndexOf(skip, key) >= 0)
            {
                continue;
            }

            if (key == "↑↓")
            {
                // Rows answer clicks and the wheel; the arrows need no buttons.
                continue;
            }

            if (key == "←→" && words.Length > 0)
            {
                bar.AddChild(Small("◀", $"{words}  [←]", Key.Left, false));
                bar.AddChild(Small("▶", $"{words}  [→]", Key.Right, false));
                continue;
            }

            if (key.Length == 3 && char.IsAsciiDigit(key[0]) && key[1] == '~' && char.IsAsciiDigit(key[2]) && words.Length > 0)
            {
                // "1~4 답하기": one numbered button per answer.
                for (char digit = key[0]; digit <= key[2]; digit++)
                {
                    bar.AddChild(Small(digit.ToString(), $"{words}  [{digit}]", Key.Key0 + (digit - '0'), false));
                }

                continue;
            }

            Key code = HotkeyButtons.Parse(key, out bool shift);
            if (code == Key.None || words.Length == 0)
            {
                notes.Add(entry);
                continue;
            }

            int paren = words.IndexOf('(', StringComparison.Ordinal);
            string label = paren > 0 ? words[..paren].Trim() : words;
            bar.AddChild(Small(label, $"{entry}  [{key}]", code, shift));
        }

        if (notes.Count > 0)
        {
            // The longer rules of the page wait behind a "?" so the bar stays short.
            Button help = Widgets.Button("?", Vector2.Zero, new Vector2(14, 12), small: true);
            help.CustomMinimumSize = new Vector2(14, 12);
            help.TooltipText = string.Join("\n", notes);
            bar.AddChild(help);
        }
    }

    private static Button Small(string label, string tooltip, Key code, bool shift)
    {
        Button button = Widgets.Button(label, Vector2.Zero, Vector2.Zero, small: true);
        button.CustomMinimumSize = new Vector2(label.Length == 1 ? 14 : 0, 12);
        foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed" })
        {
            if (button.GetThemeStylebox(state)?.Duplicate() is StyleBox box)
            {
                box.ContentMarginLeft = 4;
                box.ContentMarginRight = 4;
                box.ContentMarginTop = 0;
                box.ContentMarginBottom = 2;
                button.AddThemeStyleboxOverride(state, box);
            }
        }

        button.TooltipText = tooltip;
        button.Pressed += () => HotkeyButtons.Send(code, shift);
        return button;
    }

    /// <summary>A command bar along a panel's bottom edge.</summary>
    public static HFlowContainer ActionBar(float panelWidth, float panelHeight)
    {
        var bar = new HFlowContainer { Position = new Vector2(8, panelHeight - 27), Size = new Vector2(panelWidth - 16, 26), MouseFilter = Control.MouseFilterEnum.Ignore };
        bar.AddThemeConstantOverride("h_separation", 3);
        bar.AddThemeConstantOverride("v_separation", 2);
        return bar;
    }
}
