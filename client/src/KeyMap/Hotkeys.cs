using Godot;

namespace Hanul.Client.KeyMap;

/// <summary>
/// Reads <see cref="HotkeyTable"/> with engine keys: which command a key press means in a scope, the bar spec for a
/// scope, and the keys a scope holds (so rebinding cannot take them).
/// </summary>
public static class Hotkeys
{
    /// <summary>
    /// The id of the command <paramref name="key"/> gives in these scopes, or null. A binding without "Shift+" also
    /// answers with Shift held unless the scope has its own Shift binding for that key (handlers read Shift as a
    /// modifier, as recruiting thirty with Shift+B does).
    /// </summary>
    public static string? Match(InputEventKey key, params HotkeyScope[] scopes)
    {
        ArgumentNullException.ThrowIfNull(key);
        string? loose = null;
        foreach (HotkeyDef def in HotkeyTable.In(scopes))
        {
            foreach (string name in HotkeyTable.KeysOf(def))
            {
                Key code = ParseChord(name, out bool shift, out bool ctrl);
                if (code == Key.None || code != key.Keycode || (ctrl && !key.CtrlPressed))
                {
                    continue;
                }

                if (shift == key.ShiftPressed)
                {
                    return def.Id;
                }

                if (!shift && key.ShiftPressed)
                {
                    loose ??= def.Id;
                }
            }
        }

        return loose;
    }

    internal static bool IsCampaignShiftCommand(InputEventKey key) =>
        key.ShiftPressed && Match(key, HotkeyScope.Map, HotkeyScope.HeroMap) is { } id
        && Caption(id).StartsWith("Shift+", StringComparison.Ordinal);

    /// <summary>The "key:words|…" spec of a scope's bar buttons, in table order, with the words translated.</summary>
    public static string BarSpec(params HotkeyScope[] scopes) =>
        string.Join("|", HotkeyTable.In(scopes).Where(d => d.OnBar).Select(d => $"{Caption(d)}:{Loc.T(d.Label)}"));

    /// <summary>
    /// The map's command dock: each big menu that has commands in these scopes, in menu order, with its commands as
    /// (first key, translated words) in table order.
    /// </summary>
    public static IReadOnlyList<(MenuGroup Group, IReadOnlyList<(string Id, string Key, string Words)> Items)> Dock(params HotkeyScope[] scopes) =>
        HotkeyTable.In(scopes)
            .Where(d => d.OnBar && d.Group != MenuGroup.None)
            .GroupBy(d => d.Group)
            .OrderBy(g => g.Key)
            .Select(g => (g.Key, (IReadOnlyList<(string, string, string)>)g.Select(d => (d.Id, Caption(d), Loc.T(d.Label))).ToList()))
            .ToList();

    /// <summary>The first key of a binding as hints print it ("Shift+O", "Enter", "H").</summary>
    public static string Caption(string id) => HotkeyTable.Find(id) is { } def ? Caption(def) : string.Empty;

    /// <summary>Every engine key a scope holds.</summary>
    public static IEnumerable<Key> KeysIn(params HotkeyScope[] scopes) =>
        HotkeyTable.In(scopes).SelectMany(HotkeyTable.KeysOf).Select(name => Parse(name, out _)).Where(k => k != Key.None);

    /// <summary>The engine key of a single-key binding (the battle's rebindable defaults).</summary>
    public static Key KeyOf(string id) => HotkeyTable.Find(id) is { } def ? Parse(HotkeyTable.KeysOf(def)[0], out _) : Key.None;

    private static string Caption(HotkeyDef def) => HotkeyTable.KeysOf(def)[0];

    /// <summary>A key name from the table to an engine key; unknown names give <see cref="Key.None"/>.</summary>
    public static Key Parse(string name, out bool shift) => ParseChord(name, out shift, out _);

    internal static Key ParseChord(string name, out bool shift, out bool ctrl)
    {
        ctrl = name.StartsWith("Ctrl+", StringComparison.Ordinal);
        if (ctrl)
        {
            name = name["Ctrl+".Length..];
        }
        shift = name.StartsWith("Shift+", StringComparison.Ordinal);
        string bare = shift ? name["Shift+".Length..] : name;
        if (bare.Length == 1 && char.IsAsciiLetterOrDigit(bare[0]))
        {
            return char.IsAsciiDigit(bare[0]) ? Key.Key0 + (bare[0] - '0') : Key.A + (char.ToUpperInvariant(bare[0]) - 'A');
        }

        return bare switch
        {
            "Esc" => Key.Escape,
            "Enter" => Key.Enter,
            "KpEnter" => Key.KpEnter,
            "Space" => Key.Space,
            "Tab" => Key.Tab,
            "Shift" => Key.Shift,
            "Ctrl" => Key.Ctrl,
            "Home" => Key.Home,
            "Backspace" => Key.Backspace,
            "Equal" => Key.Equal,
            "Minus" => Key.Minus,
            "[" => Key.Bracketleft,
            "]" => Key.Bracketright,
            "KpAdd" => Key.KpAdd,
            "KpSubtract" => Key.KpSubtract,
            "Left" => Key.Left,
            "Right" => Key.Right,
            "Up" => Key.Up,
            "Down" => Key.Down,
            "Slash" => Key.Slash,
            "Period" => Key.Period,
            "`" => Key.Quoteleft,
            _ when bare.Length >= 2 && bare[0] == 'F' && int.TryParse(bare[1..], out int f) && f is >= 1 and <= 12 => Key.F1 + (f - 1),
            _ => Key.None,
        };
    }
}
