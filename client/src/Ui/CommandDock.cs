using Godot;
using Hanul.Client.KeyMap;

namespace Hanul.Client.Ui;

/// <summary>
/// The map's bottom dock: a few big menus (교류, 생계, 군사, 내정, 여행, 생활, 시스템) that
/// each open into a column of their commands, so the screen shows seven doors instead of twenty buttons. Every
/// command still presses its own key, so the mouse and the keyboard never drift apart; while one menu is open,
/// moving over another opens that one, and a click outside or Esc closes it.
/// </summary>
public sealed partial class CommandDock : HBoxContainer
{
    private readonly Dictionary<MenuGroup, Button> _doors = new();
    private readonly Dictionary<MenuGroup, VBoxContainer> _lists = new();
    private readonly Dictionary<MenuGroup, PanelContainer> _flyouts = new();
    private readonly Dictionary<Button, string> _ids = new();
    private Control? _catcher;
    private StyleBox? _dockSurface;
    private Tween? _flyoutMotion;
    private double _refreshLeft;

    /// <summary>
    /// Whether a table command applies right now (ui-principles 4: show what can be done, not everything). Commands
    /// for which it says no are hidden from their menu, and a menu with nothing left hides its door. Null shows all.
    /// </summary>
    public Func<string, bool>? Applies { get; set; }
    private MenuGroup _open = MenuGroup.None;

    /// <summary>The menu now open, or <see cref="MenuGroup.None"/>.</summary>
    public MenuGroup Open => _open;

    /// <summary>The Korean words of a menu (a translation key), for its door and its title.</summary>
    public static string Title(MenuGroup group) => group switch
    {
        MenuGroup.Talk => "교류",
        MenuGroup.Work => "생계",
        MenuGroup.War => "군사",
        MenuGroup.Realm => "내정",
        MenuGroup.Travel => "여행",
        MenuGroup.Life => "생활",
        MenuGroup.System => "시스템",
        _ => string.Empty,
    };

    /// <summary>The kit icon on a menu's door.</summary>
    public static string IconOf(MenuGroup group) => group switch
    {
        MenuGroup.Talk => "handshake",
        MenuGroup.Work => "hammer",
        MenuGroup.War => "sword",
        MenuGroup.Realm => "crown",
        MenuGroup.Travel => "map",
        MenuGroup.Life => "lamp",
        _ => "clock",
    };

    /// <summary>Builds the doors and menus for these scopes' commands from the key table.</summary>
    public void Build(params HotkeyScope[] scopes)
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", 2);
        _dockSurface = UiKit.Box("map_card");
        MinimumSizeChanged += QueueRedraw;
        foreach ((MenuGroup group, IReadOnlyList<(string Id, string Key, string Words)> items) in Hotkeys.Dock(scopes))
        {
            foreach ((string id, string key, string words) in items)
            {
                Key code = HotkeyButtons.Parse(key, out bool shift);
                if (code != Key.None)
                {
                    _ids[Add(group, words, key, () => HotkeyButtons.Send(code, shift))] = id;
                }
            }
        }
    }

    /// <summary>
    /// Puts a command into a menu (making the menu's door if it has none yet). Other features (the codex, the saga)
    /// use this to sit under the right menu without editing the dock.
    /// </summary>
    public Button Add(MenuGroup group, string words, string? key, Action onPress, string? tooltip = null)
    {
        ArgumentNullException.ThrowIfNull(onPress);
        VBoxContainer list = ListOf(group);
        Button item = HotkeyButtons.Make(words, null, key);
        ApplyRowSkin(item);
        item.Alignment = HorizontalAlignment.Left;
        item.CustomMinimumSize = new Vector2(Math.Max(item.CustomMinimumSize.X, 96), 15);
        item.TooltipText = tooltip ?? (key is null ? words : $"{words}  [{key}]");
        item.Pressed += () =>
        {
            Close();
            onPress();
        };
        list.AddChild(item);
        return item;
    }

    public override void _Process(double delta)
    {
        _refreshLeft -= delta;
        if (_refreshLeft <= 0)
        {
            _refreshLeft = 0.4;
            Refresh();
        }
    }

    public override void _Draw()
    {
        Vector2 content = GetCombinedMinimumSize();
        if (_dockSurface is not null && content.X > 0f)
        {
            DrawStyleBox(_dockSurface, new Rect2(-2f, -1f, content.X + 4f, Size.Y + 2f));
        }
    }

    /// <summary>Hides the commands that do not apply now and the menus left empty.</summary>
    public void Refresh()
    {
        if (Applies is null)
        {
            return;
        }

        foreach ((MenuGroup group, VBoxContainer list) in _lists)
        {
            bool any = false;
            foreach (Node child in list.GetChildren())
            {
                if (child is Button item)
                {
                    item.Visible = !_ids.TryGetValue(item, out string? id) || Applies(id);
                    any |= item.Visible;
                }
            }

            _doors[group].Visible = any;
            if (!any && _open == group)
            {
                Close();
            }
            else if (_open == group && _flyouts[group] is { } flyout)
            {
                flyout.Size = flyout.GetCombinedMinimumSize();
            }
        }
    }

    /// <summary>Closes the open menu; true when one was open (so Esc can stop there).</summary>
    public bool Close()
    {
        if (_open == MenuGroup.None)
        {
            return false;
        }

        _flyouts[_open].Visible = false;
        _flyoutMotion?.Kill();
        Style(_doors[_open], false);
        _open = MenuGroup.None;
        if (_catcher is not null)
        {
            _catcher.Visible = false;
        }

        return true;
    }

    /// <summary>Opens one menu (closing any other) above its door.</summary>
    public void Show(MenuGroup group)
    {
        if (!_flyouts.TryGetValue(group, out PanelContainer? flyout))
        {
            return;
        }

        if (_open != MenuGroup.None && _open != group)
        {
            _flyouts[_open].Visible = false;
            Style(_doors[_open], false);
        }

        _open = group;
        _flyoutMotion?.Kill();
        Style(_doors[group], true);
        EnsureCatcher();
        _catcher!.Visible = true;
        flyout.Visible = true;
        flyout.Size = flyout.GetCombinedMinimumSize();
        Button door = _doors[group];
        Vector2 at = door.GlobalPosition - GetParent<Control>().GlobalPosition;
        float x = Math.Clamp(at.X, 4, 640 - 4 - flyout.Size.X);
        float y = at.Y - flyout.Size.Y - 3;
        flyout.Position = new Vector2(x, y);
        flyout.Modulate = Colors.White;
        if (!UiFx.Still)
        {
            flyout.Position += new Vector2(0, 3);
            flyout.Modulate = new Color(1f, 1f, 1f, 0f);
            _flyoutMotion = flyout.CreateTween().SetParallel();
            _flyoutMotion.TweenProperty(flyout, "position:y", y, UiTheme.Quick).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            _flyoutMotion.TweenProperty(flyout, "modulate:a", 1f, UiTheme.Quick);
        }
    }

    private VBoxContainer ListOf(MenuGroup group)
    {
        if (_lists.TryGetValue(group, out VBoxContainer? list))
        {
            return list;
        }

        Button door = HotkeyButtons.Make(Loc.T(Title(group)), IconOf(group));
        ApplyRowSkin(door);
        door.TooltipText = Loc.T(Title(group));
        door.ToggleMode = true;
        door.Pressed += () =>
        {
            if (_open == group)
            {
                Close();
            }
            else
            {
                Show(group);
            }
        };
        door.MouseEntered += () =>
        {
            if (_open != MenuGroup.None && _open != group)
            {
                Show(group);
            }
        };
        _doors[group] = door;

        // Doors keep menu order whatever order commands arrive in.
        int index = 0;
        foreach (MenuGroup other in _doors.Keys)
        {
            if (other < group && other != group)
            {
                index++;
            }
        }

        AddChild(door);
        MoveChild(door, index);

        var flyout = new PanelContainer { Visible = false, MouseFilter = MouseFilterEnum.Stop };
        flyout.AddThemeStyleboxOverride("panel", UiTheme.Flat(UiTheme.SurfaceRaised, UiTheme.Hairline, UiTheme.RadiusCard,
            shadow: 3, content: new[] { 6, 5, 6, 5 }));
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 2);
        Label heading = Widgets.Text(Loc.T(Title(group)), TextStyle.Heading, Vector2.Zero, color: UiPalette.GoldHi);
        heading.CustomMinimumSize = new Vector2(0, 15);
        heading.VerticalAlignment = VerticalAlignment.Center;
        column.AddChild(heading);
        list = new VBoxContainer();
        list.AddThemeConstantOverride("separation", 1);
        column.AddChild(list);
        flyout.AddChild(column);
        // The flyouts live beside the dock in the HUD, not inside the row, so they can rise above it.
        CallDeferred(MethodName.Attach, flyout);
        _flyouts[group] = flyout;
        _lists[group] = list;
        return list;
    }

    private void Attach(PanelContainer flyout) => GetParent().AddChild(flyout);

    private void EnsureCatcher()
    {
        if (_catcher is not null)
        {
            return;
        }

        // A clear sheet behind the open menu: a click anywhere else closes the menu instead of reaching the map.
        _catcher = new Control { Position = Vector2.Zero, Size = new Vector2(640, 360), MouseFilter = MouseFilterEnum.Stop, Visible = false };
        _catcher.GuiInput += input =>
        {
            if (input is InputEventMouseButton { Pressed: true })
            {
                Close();
                _catcher.AcceptEvent();
            }
        };
        Control parent = GetParent<Control>();
        parent.AddChild(_catcher);
        // Just under the dock: the doors and their menus (added after the dock) stay above the sheet and keep answering.
        parent.MoveChild(_catcher, GetIndex());
    }

    private static void Style(Button door, bool open)
    {
        door.SetPressedNoSignal(open);
    }

    private static void ApplyRowSkin(Button button)
    {
        StyleBox old = button.GetThemeStylebox("normal");
        int[] margins = { (int)old.ContentMarginLeft, (int)old.ContentMarginTop,
            (int)old.ContentMarginRight, (int)old.ContentMarginBottom };
        Add("normal", Colors.Transparent);
        Add("hover", UiTheme.TintHover);
        Add("pressed", UiTheme.AccentSoft);
        Add("hover_pressed", UiTheme.AccentSoft);
        button.AddThemeColorOverride("font_pressed_color", UiPalette.GoldHi);
        button.AddThemeColorOverride("font_hover_pressed_color", UiPalette.GoldHi);

        void Add(string state, Color fill) =>
            button.AddThemeStyleboxOverride(state,
                UiTheme.Flat(fill, Colors.Transparent, UiTheme.RadiusSmall, borderWidth: 0, content: margins));
    }
}
