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

    private static readonly Dictionary<string, Vector2> Placed = new();

    /// <summary>
    /// Lets the player drag <paramref name="panel"/> by its header strip (the top <paramref name="gripHeight"/> pixels).
    /// The panel stays on screen, remembers where it was left for the rest of the session (one place per
    /// <paramref name="key"/>), and a double click on the strip puts it back in the middle. Call after the panel has
    /// its size and centred position; children added later sit above the grip, so tabs and buttons keep their clicks.
    /// </summary>
    public static void MakeDraggable(Control panel, string key, float gripHeight = 20f)
    {
        ArgumentNullException.ThrowIfNull(panel);
        Vector2 home = panel.Position;
        if (Placed.TryGetValue(key, out Vector2 kept))
        {
            panel.Position = Clamp(panel, kept);
        }

        var grip = new Control
        {
            Name = "TitleDragHandle",
            Position = Vector2.Zero,
            Size = new Vector2(panel.Size.X, gripHeight),
            MouseFilter = Control.MouseFilterEnum.Stop,
            MouseDefaultCursorShape = Control.CursorShape.Move,
            TooltipText = Loc.T("끌어서 옮기기, 두 번 눌러 가운데로"),
        };
        // A small handle bar at the top centre says the panel can be moved.
        grip.AddChild(new ColorRect
        {
            Position = new Vector2((panel.Size.X - 26) / 2f, 2),
            Size = new Vector2(26, 2),
            Color = UiTheme.HairlineStrong,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        });
        bool dragging = false;
        grip.GuiInput += input =>
        {
            switch (input)
            {
                case InputEventMouseButton { ButtonIndex: MouseButton.Left, DoubleClick: true }:
                    dragging = false;
                    panel.Position = Clamp(panel, home);
                    Placed.Remove(key);
                    grip.AcceptEvent();
                    break;
                case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                    dragging = button.Pressed;
                    grip.AcceptEvent();
                    break;
                case InputEventMouseMotion motion when dragging:
                    panel.Position = Clamp(panel, panel.Position + motion.Relative);
                    Placed[key] = panel.Position;
                    grip.AcceptEvent();
                    break;
            }
        };
        panel.AddChild(grip);
        panel.MoveChild(grip, 0);
    }

    private static Vector2 Clamp(Control panel, Vector2 at)
    {
        Vector2 room = panel.GetViewportRect().Size - panel.Size;
        return new Vector2(
            Math.Clamp(at.X, 0f, Math.Max(0f, room.X)),
            Math.Clamp(at.Y, 0f, Math.Max(0f, room.Y)));
    }

    /// <summary>
    /// A search field for a panel's list: typing narrows the rows to those whose text holds every word typed
    /// (case does not matter). <paramref name="changed"/> runs on every edit so the panel can rebuild its rows.
    /// </summary>
    public const float FilterWidth = 96f;

    /// <summary>The filter field in its usual place: the bottom-right corner, beside the action bar.</summary>
    public static LineEdit FilterField(float panelWidth, float panelHeight, Action changed) =>
        FilterField(new Vector2(panelWidth - 8 - FilterWidth, panelHeight - 24), FilterWidth, changed);

    public static LineEdit FilterField(Vector2 position, float width, Action changed)
    {
        var field = new LineEdit
        {
            Position = position,
            Size = new Vector2(width, 13),
            CustomMinimumSize = new Vector2(width, 13),
            PlaceholderText = "⌕ " + Loc.T("찾기") + "  Ctrl+F",
            SelectAllOnFocus = true,
            CaretBlink = true,
            FocusMode = Control.FocusModeEnum.Click,
        };
        field.AddThemeFontOverride("font", PixelFont.Small);
        field.AddThemeFontSizeOverride("font_size", PixelFont.SmallSize);
        field.AddThemeColorOverride("font_color", UiPalette.Cream);
        field.AddThemeColorOverride("font_placeholder_color", UiPalette.CreamLo with { A = 0.6f });
        field.AddThemeStyleboxOverride("normal", UiTheme.Flat(UiTheme.Sunk, UiTheme.Hairline, UiTheme.RadiusPill, content: new[] { 6, 0, 6, 0 }));
        field.AddThemeStyleboxOverride("focus", UiTheme.Flat(new Color(0f, 0f, 0f, 0f), new Color(UiTheme.Accent, 0.8f), UiTheme.RadiusPill, content: new[] { 6, 0, 6, 0 }));
        field.TextChanged += _ => changed();
        // Something in the first layout pass stretches the field; pin it to its own height once it is in the tree.
        field.Ready += () => field.Size = new Vector2(width, field.GetCombinedMinimumSize().Y);
        // Esc in the field clears it and hands the keys back to the panel instead of closing it.
        field.GuiInput += input =>
        {
            if (input is InputEventKey { Pressed: true, Keycode: Key.Escape or Key.Enter or Key.KpEnter })
            {
                if (((InputEventKey)input).Keycode == Key.Escape)
                {
                    field.Text = string.Empty;
                    changed();
                }

                field.ReleaseFocus();
                field.AcceptEvent();
            }
        };
        return field;
    }

    /// <summary>Ctrl+F puts the caret in the panel's filter field; true when it did.</summary>
    public static bool FocusFilter(InputEventKey key, LineEdit? field)
    {
        if (field is null || !(key.Keycode == Key.F && key.CtrlPressed))
        {
            return false;
        }

        field.GrabFocus();
        return true;
    }

    /// <summary>
    /// Filters a built list in place: each direct child of <paramref name="rows"/> stays visible when the text of its
    /// labels and buttons holds every word of <paramref name="filter"/>. For panels that build rows of many shapes,
    /// so the search works without each row knowing its cells. Returns how many rows are shown.
    /// </summary>
    public static int FilterRows(Container rows, string? filter)
    {
        ArgumentNullException.ThrowIfNull(rows);
        int shown = 0;
        var cells = new List<string>();
        foreach (Node child in rows.GetChildren())
        {
            if (child is not Control row || row.IsQueuedForDeletion())
            {
                continue;
            }

            cells.Clear();
            Collect(row, cells);
            row.Visible = Matches(filter, cells);
            shown += row.Visible ? 1 : 0;
        }

        return shown;
    }

    private static void Collect(Node node, List<string> cells)
    {
        switch (node)
        {
            case Label label:
                cells.Add(label.Text);
                break;
            case Button button:
                cells.Add(button.Text);
                break;
            case RichTextLabel rich:
                cells.Add(rich.GetParsedText());
                break;
        }

        foreach (Node child in node.GetChildren())
        {
            Collect(child, cells);
        }
    }

    /// <summary>True when every space-separated word of <paramref name="filter"/> appears in one of the cells.</summary>
    public static bool Matches(string? filter, IReadOnlyList<string> cells)
    {
        if (string.IsNullOrWhiteSpace(filter))
        {
            return true;
        }

        foreach (string word in filter.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            bool found = false;
            foreach (string cell in cells)
            {
                if (cell.Contains(word, StringComparison.OrdinalIgnoreCase))
                {
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// A right-click menu at <paramref name="at"/> (in <paramref name="host"/>'s space) listing the buttons now on
    /// <paramref name="bar"/>, so a row's actions are one click away from the row itself. Any click outside closes it.
    /// </summary>
    public static void QuickMenu(Control host, HFlowContainer? bar, Vector2 at)
    {
        ArgumentNullException.ThrowIfNull(host);
        host.GetNodeOrNull("QuickMenu")?.Free();
        var actions = new List<Button>();
        if (bar is not null)
        {
            foreach (Node child in bar.GetChildren())
            {
                if (child is Button { Visible: true, Disabled: false } button && button.Text != "?")
                {
                    actions.Add(button);
                }
            }
        }

        if (actions.Count == 0)
        {
            return;
        }

        var layer = new Control { Name = "QuickMenu", Position = Vector2.Zero, Size = host.Size, MouseFilter = Control.MouseFilterEnum.Stop };
        layer.GuiInput += input =>
        {
            if (input is InputEventMouseButton { Pressed: true })
            {
                layer.QueueFree();
                layer.AcceptEvent();
            }
        };
        var menu = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        menu.AddThemeStyleboxOverride("panel", UiTheme.Flat(UiTheme.SurfaceRaised, UiTheme.HairlineStrong, UiTheme.RadiusCard, shadow: 8, content: new[] { 3, 3, 3, 3 }));
        var list = new VBoxContainer();
        list.AddThemeConstantOverride("separation", 1);
        menu.AddChild(list);
        foreach (Button action in actions)
        {
            Button item = Widgets.Button(action.Text, Vector2.Zero, Vector2.Zero, small: true);
            item.CustomMinimumSize = new Vector2(84, 13);
            item.Alignment = HorizontalAlignment.Left;
            item.TooltipText = action.TooltipText;
            item.Flat = true;
            item.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
            Button target = action;
            item.Pressed += () =>
            {
                layer.QueueFree();
                if (GodotObject.IsInstanceValid(target))
                {
                    target.EmitSignal(BaseButton.SignalName.Pressed);
                }
            };
            list.AddChild(item);
        }

        layer.AddChild(menu);
        host.AddChild(layer);
        Vector2 size = menu.GetCombinedMinimumSize();
        menu.Position = new Vector2(Math.Clamp(at.X + 2, 0, Math.Max(0, host.Size.X - size.X)), Math.Clamp(at.Y + 2, 0, Math.Max(0, host.Size.Y - size.Y)));
        menu.Modulate = new Color(1f, 1f, 1f, 0f);
        menu.CreateTween().TweenProperty(menu, "modulate:a", 1f, UiTheme.Quick);
    }

    /// <summary>
    /// A row of pill tabs (the look every panel shares), each answering clicks with its index. Light the current one
    /// with <see cref="PaintTabs"/>. Place it with its right edge at <paramref name="right"/>.
    /// </summary>
    public static HBoxContainer TabStrip(IReadOnlyList<string> names, float right, float y, Action<int> onPick)
    {
        ArgumentNullException.ThrowIfNull(names);
        var strip = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        strip.AddThemeConstantOverride("separation", 2);
        for (int i = 0; i < names.Count; i++)
        {
            var label = new Label { Text = Capitalized(names[i]), HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
            Widgets.Style(label, TextStyle.Small);
            label.CustomMinimumSize = new Vector2(Math.Max(28, PixelFont.Small.GetStringSize(label.Text, HorizontalAlignment.Left, -1, PixelFont.SmallSize).X + 6), 12);
            var box = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            box.AddThemeStyleboxOverride("panel", UiKit.Box("tab", 1));
            box.AddChild(label);
            int index = i;
            ClickableTab(box, () => onPick(index));
            strip.AddChild(box);
        }

        strip.Size = strip.GetCombinedMinimumSize();
        strip.Position = new Vector2(right - strip.Size.X, y);
        return strip;
    }

    /// <summary>Lights tab <paramref name="active"/> of a <see cref="TabStrip"/> and dims the rest.</summary>
    public static void PaintTabs(HBoxContainer strip, int active)
    {
        ArgumentNullException.ThrowIfNull(strip);
        for (int i = 0; i < strip.GetChildCount(); i++)
        {
            var box = strip.GetChild<PanelContainer>(i);
            bool on = i == active;
            box.AddThemeStyleboxOverride("panel", UiKit.Box(on ? "tab_active" : "tab", 1));
            box.GetChild<Label>(0).AddThemeColorOverride("font_color", on ? UiPalette.OnGold : UiPalette.Muted);
        }
    }

    /// <summary>The ✕ on a panel's top-right corner.</summary>
    public static Button CloseButton(float panelWidth, string keys, Action onClose)
    {
        var size = new Vector2(22, 18);
        Button close = Widgets.Button("×", new Vector2(panelWidth - size.X - 6, 4), size, small: true);
        close.Name = "ClosePanel";
        close.SetDeferred(Control.PropertyName.Size, size);
        close.TooltipText = Loc.T("닫기") + $"  [{keys}]";
        close.Pressed += onClose;
        return close;
    }

    internal const string ActionSeparator = "  /  ";

    /// <summary>
    /// Rebuilds <paramref name="bar"/> from a key line like "↑↓ 고르기  /  Enter 짓기  /  H 서두르기  /  Tab 다음 쪽": every
    /// entry led by a pressable key becomes a small button that presses it; the rest wait behind a "?" tooltip.
    /// Keys in <paramref name="skip"/> (tabs and closing, which have their own controls) are left out.
    /// </summary>
    public static void FillActions(HFlowContainer bar, string footer, params string[] skip) =>
        FillActions(bar, footer, onAction: null, skip);

    public static void FillActions(HFlowContainer bar, string footer, Action<Key, bool>? onAction, params string[] skip)
    {
        ArgumentNullException.ThrowIfNull(bar);
        ArgumentNullException.ThrowIfNull(footer);
        foreach (Node child in bar.GetChildren())
        {
            child.QueueFree();
        }

        var notes = new List<string>();
        foreach (string raw in footer.Split(ActionSeparator, StringSplitOptions.RemoveEmptyEntries))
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
                bar.AddChild(Small("◀", $"{words}  [←]", Key.Left, false, onAction));
                bar.AddChild(Small("▶", $"{words}  [→]", Key.Right, false, onAction));
                continue;
            }

            if (key.Length == 3 && char.IsAsciiDigit(key[0]) && key[1] == '~' && char.IsAsciiDigit(key[2]) && words.Length > 0)
            {
                // "1~4 답하기": one numbered button per answer.
                for (char digit = key[0]; digit <= key[2]; digit++)
                {
                    bar.AddChild(Small(digit.ToString(), $"{words}  [{digit}]", Key.Key0 + (digit - '0'), false, onAction));
                }

                continue;
            }

            Key code = HotkeyButtons.Parse(key, out bool shift);
            // A long run of words is a rule, not a command, even when its first word looks like a key ("A class…").
            int open = words.IndexOf('(', StringComparison.Ordinal);
            string head = open > 0 ? words[..open] : words;
            if (code == Key.None || words.Length == 0 || head.Length > 28 || head.Contains(',', StringComparison.Ordinal))
            {
                notes.Add(entry);
                continue;
            }

            words = Capitalized(words);

            int paren = words.IndexOf('(', StringComparison.Ordinal);
            string label = paren > 0 ? words[..paren].Trim() : words;
            bar.AddChild(Small(label, $"{entry}  [{key}]", code, shift, onAction));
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

    /// <summary>Starts English labels with a capital ("send silver" → "Send silver"); Korean passes through.</summary>
    public static string Capitalized(string words)
    {
        for (int i = 0; i < words.Length; i++)
        {
            if (char.IsLetter(words[i]))
            {
                return char.IsAsciiLetterLower(words[i]) ? words[..i] + char.ToUpperInvariant(words[i]) + words[(i + 1)..] : words;
            }
        }

        return words;
    }

    private static Button Small(string label, string tooltip, Key code, bool shift, Action<Key, bool>? onAction)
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
        button.Pressed += () =>
        {
            if (onAction is null)
            {
                HotkeyButtons.Send(code, shift);
            }
            else
            {
                onAction(code, shift);
            }
        };
        return button;
    }

    /// <summary>A command bar along a panel's bottom edge.</summary>
    public static HFlowContainer ActionBar(float panelWidth, float panelHeight, float reserveRight = FilterWidth + 4)
    {
        // Grows upward when the buttons wrap, so a long bar never spills past the panel's bottom edge.
        var bar = new HFlowContainer { Position = new Vector2(8, panelHeight - 27), Size = new Vector2(panelWidth - 16 - reserveRight, 26), MouseFilter = Control.MouseFilterEnum.Ignore, GrowVertical = Control.GrowDirection.Begin };
        bar.AddThemeConstantOverride("h_separation", 3);
        bar.AddThemeConstantOverride("v_separation", 2);
        return bar;
    }
}
