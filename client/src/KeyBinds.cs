using Godot;
using Hanul.Client.KeyMap;

namespace Hanul.Client;

/// <summary>The general's controls on the battlefield that a player may move to other keys.</summary>
public enum GeneralKey
{
    Up,
    Left,
    Down,
    Right,
    Attack,
    Dash,
    Rally,
    Skill1,
    Skill2,
    Duel,
}

/// <summary>
/// Key bindings for the general's own controls (the part of the battle played like an action game), kept in
/// user://settings.cfg under [keys]. Giving a control a key another control holds swaps the two, so no key ever
/// does two things. Keys the squad orders, menus and saves use are not offered.
/// </summary>
public static class KeyBinds
{
    private const string SettingsPath = "user://settings.cfg";

    /// <summary>The defaults come from the key table (its "general.*" rows), in <see cref="GeneralKey"/> order.</summary>
    private static readonly Key[] Defaults =
    {
        Hotkeys.KeyOf("general.up"), Hotkeys.KeyOf("general.left"), Hotkeys.KeyOf("general.down"), Hotkeys.KeyOf("general.right"),
        Hotkeys.KeyOf("general.attack"), Hotkeys.KeyOf("general.dash"), Hotkeys.KeyOf("general.rally"),
        Hotkeys.KeyOf("general.skill1"), Hotkeys.KeyOf("general.skill2"), Hotkeys.KeyOf("general.duel"),
    };

    /// <summary>
    /// Keys the squad orders hold (every "battle.*" row of the key table: squads, Tab, orders, formations, fire,
    /// Esc, Ctrl) plus Enter and the quick save keys, so a general's key can never shadow an order.
    /// </summary>
    private static readonly HashSet<Key> Reserved = new(Hotkeys.KeysIn(HotkeyScope.Battle).Concat(new[] { Key.Enter, Key.KpEnter, Key.F5, Key.F9, Key.Key0 }));

    private static readonly Key[] Current = (Key[])Defaults.Clone();
    private static bool _loaded;

    public static IReadOnlyList<GeneralKey> All { get; } = Enum.GetValues<GeneralKey>();

    public static Key Of(GeneralKey control)
    {
        Load();
        return Current[(int)control];
    }

    /// <summary>True while the control's key is held (the battle polls the general's keys every tick).</summary>
    public static bool Held(GeneralKey control) => Input.IsKeyPressed(Of(control));

    public static string Name(GeneralKey control) => control switch
    {
        GeneralKey.Up => Loc.T("위로"),
        GeneralKey.Left => Loc.T("왼쪽으로"),
        GeneralKey.Down => Loc.T("아래로"),
        GeneralKey.Right => Loc.T("오른쪽으로"),
        GeneralKey.Attack => Loc.T("공격 (좌클릭도)"),
        GeneralKey.Dash => Loc.T("돌진"),
        GeneralKey.Rally => Loc.T("집결"),
        GeneralKey.Skill1 => Loc.T("장수 기술 1"),
        GeneralKey.Skill2 => Loc.T("장수 기술 2"),
        _ => Loc.T("일기토"),
    };

    /// <summary>A key as the hints print it.</summary>
    public static string Label(Key key) => key switch
    {
        Key.Space => "Space",
        Key.Shift => "Shift",
        Key.Alt => "Alt",
        _ => OS.GetKeycodeString(key),
    };

    /// <summary>The four movement keys as one hint ("WASD"), or slash-separated when they are not single letters.</summary>
    public static string MoveLabel()
    {
        string[] keys = { Label(Of(GeneralKey.Up)), Label(Of(GeneralKey.Left)), Label(Of(GeneralKey.Down)), Label(Of(GeneralKey.Right)) };
        return keys.All(k => k.Length == 1) ? string.Concat(keys) : string.Join("/", keys);
    }

    /// <summary>Gives <paramref name="control"/> the key; returns why not, or null when it was bound and saved.</summary>
    public static string? Assign(GeneralKey control, Key key)
    {
        Load();
        if (key == Key.None || Reserved.Contains(key))
        {
            return Loc.T("그 키는 부대 명령이나 메뉴에 쓰인다");
        }

        int index = (int)control;
        int holder = Array.IndexOf(Current, key);
        if (holder >= 0 && holder != index)
        {
            Current[holder] = Current[index];
        }

        Current[index] = key;
        Save();
        return null;
    }

    public static void Reset()
    {
        Load();
        Array.Copy(Defaults, Current, Defaults.Length);
        Save();
    }

    public static void Load()
    {
        if (_loaded)
        {
            return;
        }

        _loaded = true;
        var file = new ConfigFile();
        if (file.Load(SettingsPath) != Error.Ok)
        {
            return;
        }

        var seen = new HashSet<Key>();
        var read = new Key[Defaults.Length];
        foreach (GeneralKey control in All)
        {
            var key = (Key)(long)file.GetValue("keys", control.ToString(), (long)Defaults[(int)control]);
            if (key == Key.None || Reserved.Contains(key) || !seen.Add(key))
            {
                // A damaged or doubled file falls back to the defaults as a whole rather than leave a control without a key.
                return;
            }

            read[(int)control] = key;
        }

        Array.Copy(read, Current, read.Length);
    }

    private static void Save()
    {
        var file = new ConfigFile();
        file.Load(SettingsPath);
        foreach (GeneralKey control in All)
        {
            file.SetValue("keys", control.ToString(), (long)Current[(int)control]);
        }

        Error saved = file.Save(SettingsPath);
        if (saved != Error.Ok)
        {
            GD.PushWarning($"Could not save {SettingsPath}: {saved}");
        }
    }
}
