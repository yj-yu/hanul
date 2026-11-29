using Godot;

namespace Hanul.Client.Ui;

/// <summary>
/// Small bar buttons that press a hotkey for the player, so every keyboard command also has a mouse target and the
/// two can never drift apart.
/// </summary>
public static class HotkeyButtons
{
    /// <summary>A compact bar button with the kit's skin and tight margins.</summary>
    public static Button Make(string label, string? icon = null)
    {
        Button button = Widgets.Button(label, Vector2.Zero, Vector2.Zero, small: true, icon: icon);
        button.CustomMinimumSize = new Vector2(0, 17);
        foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" })
        {
            if (button.GetThemeStylebox(state) is StyleBox box)
            {
                StyleBox copy = (StyleBox)box.Duplicate();
                copy.ContentMarginLeft = 5;
                copy.ContentMarginRight = 5;
                copy.ContentMarginTop = 1;
                copy.ContentMarginBottom = 3;
                button.AddThemeStyleboxOverride(state, copy);
            }
        }

        return button;
    }

    /// <summary>A bar button that presses <paramref name="key"/> ("H", "Shift+O", "Tab" …) when clicked.</summary>
    public static Button ForKey(string key, string words, string? icon = null)
    {
        Key code = Parse(key, out bool shift);
        Button button = Make(words, icon);
        button.TooltipText = $"{words}  [{key}]";
        button.Pressed += () => Send(code, shift);
        return button;
    }

    /// <summary>Feeds one press and release of a key to the game, as if typed.</summary>
    public static void Send(Key code, bool shift = false)
    {
        Input.ParseInputEvent(new InputEventKey { Keycode = code, PhysicalKeycode = code, Pressed = true, ShiftPressed = shift });
        Input.ParseInputEvent(new InputEventKey { Keycode = code, PhysicalKeycode = code, Pressed = false, ShiftPressed = shift });
    }

    /// <summary>Reads a key name from a hint spec; mouse words and unknown names give <see cref="Key.None"/>.</summary>
    public static Key Parse(string key, out bool shift)
    {
        shift = key.StartsWith("Shift+", StringComparison.Ordinal);
        string name = shift ? key["Shift+".Length..] : key;
        if (name.Length == 1 && char.IsAsciiLetterOrDigit(name[0]))
        {
            return name[0] >= '0' && name[0] <= '9' ? Key.Key0 + (name[0] - '0') : Key.A + (char.ToUpperInvariant(name[0]) - 'A');
        }

        return name switch
        {
            "Space" => Key.Space,
            "Tab" => Key.Tab,
            "Enter" => Key.Enter,
            "Esc" => Key.Escape,
            "F1" => Key.F1,
            "F5" => Key.F5,
            "F9" => Key.F9,
            "Home" => Key.Home,
            _ => Key.None,
        };
    }
}
