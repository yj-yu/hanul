using Godot;

namespace Hanul.Client.Ui;

/// <summary>
/// Small bar buttons that press a hotkey for the player, so every keyboard command also has a mouse target and the
/// two can never drift apart.
/// </summary>
public static class HotkeyButtons
{
    /// <summary>
    /// A compact bar button with the kit's skin and tight margins. A <paramref name="keyCaption"/> ("H", "F5") is
    /// printed small and dim after the words, so the bar teaches the keyboard as it is clicked.
    /// </summary>
    public static Button Make(string label, string? icon = null, string? keyCaption = null, bool commandRow = false)
    {
        Button button = Widgets.Button(label, Vector2.Zero, Vector2.Zero, small: true, icon: icon);
        button.CustomMinimumSize = new Vector2(0, 17);
        float captionWidth = 0;
        if (!string.IsNullOrEmpty(keyCaption))
        {
            int size = commandRow ? PixelFont.SmallSize : PixelFont.SmallSize - 1;
            Color color = commandRow ? UiTheme.JourneySecondary : new Color(UiPalette.Muted, 0.9f);
            TextStyle style = commandRow ? TextStyle.Small : TextStyle.Overlay;
            Label caption = Widgets.Text(ShortCaption(keyCaption), style, Vector2.Zero, color: color);
            caption.AddThemeFontSizeOverride("font_size", size);
            caption.RemoveThemeConstantOverride("outline_size");
            caption.HorizontalAlignment = HorizontalAlignment.Right;
            caption.VerticalAlignment = VerticalAlignment.Center;
            caption.SetAnchorsPreset(Control.LayoutPreset.RightWide);
            caption.OffsetLeft = -40;
            caption.OffsetRight = commandRow ? -7 : -4;
            caption.OffsetTop = commandRow ? 0 : -1;
            caption.OffsetBottom = caption.OffsetTop;
            caption.MouseFilter = Control.MouseFilterEnum.Ignore;
            button.AddChild(caption);
            captionWidth = PixelFont.Small.GetStringSize(caption.Text, fontSize: size).X + 4;
            caption.OffsetLeft = commandRow ? caption.OffsetRight - captionWidth : -captionWidth - 3;
        }

        foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" })
        {
            // Widgets.Button installs a fresh UiKit box for each state.
            // Adjust those directly, leaving inherited theme resources alone.
            if (button.HasThemeStyleboxOverride(state) && button.GetThemeStylebox(state) is StyleBox box)
            {
                box.ContentMarginLeft = 5;
                box.ContentMarginRight = 5 + captionWidth;
                box.ContentMarginTop = 1;
                box.ContentMarginBottom = 3;
            }
        }

        button.Alignment = HorizontalAlignment.Left;
        return button;
    }

    /// <summary>A bar button for a command in <see cref="KeyMap.HotkeyTable"/>: its words, its key, and a press of it.</summary>
    public static Button ForId(string id)
    {
        KeyMap.HotkeyDef def = KeyMap.HotkeyTable.Find(id) ?? throw new ArgumentException($"no hotkey '{id}'", nameof(id));
        return ForKey(KeyMap.Hotkeys.Caption(id), Loc.T(def.Label));
    }

    /// <summary>Key names as the bar prints them: short and in capitals ("Esc", "Spc", "⇧O").</summary>
    private static string ShortCaption(string key) => key switch
    {
        "Space" => "Spc",
        "Enter/KpEnter" or "Enter" => "Ent",
        _ when key.StartsWith("Shift+", StringComparison.Ordinal) => "⇧" + key["Shift+".Length..],
        _ => key,
    };

    /// <summary>A bar button that presses <paramref name="key"/> ("H", "Shift+O", "Tab" …) when clicked.</summary>
    public static Button ForKey(string key, string words, string? icon = null)
    {
        Key code = KeyMap.Hotkeys.ParseChord(key, out bool shift, out bool ctrl);
        Button button = Make(words, icon, code == Key.None ? null : key);
        button.TooltipText = $"{words}  [{key}]";
        button.Pressed += () => Send(code, shift, ctrl);
        return button;
    }

    /// <summary>Feeds one press and release of a key to the game, as if typed.</summary>
    public static void Send(Key code, bool shift = false, bool ctrl = false)
    {
        Input.ParseInputEvent(new InputEventKey { Keycode = code, PhysicalKeycode = code, Pressed = true, ShiftPressed = shift, CtrlPressed = ctrl });
        Input.ParseInputEvent(new InputEventKey { Keycode = code, PhysicalKeycode = code, Pressed = false, ShiftPressed = shift, CtrlPressed = ctrl });
    }

    /// <summary>Presses the first key of a command in <see cref="KeyMap.HotkeyTable"/>, as if typed.</summary>
    public static void Press(string id)
    {
        KeyMap.HotkeyDef def = KeyMap.HotkeyTable.Find(id) ?? throw new ArgumentException($"no hotkey '{id}'", nameof(id));
        Key code = KeyMap.Hotkeys.ParseChord(KeyMap.HotkeyTable.KeysOf(def)[0], out bool shift, out bool ctrl);
        Send(code, shift, ctrl);
    }

    /// <summary>Reads a key name from a hint spec; mouse words and unknown names give <see cref="Key.None"/>.</summary>
    public static Key Parse(string key, out bool shift) => KeyMap.Hotkeys.Parse(key, out shift);
}
