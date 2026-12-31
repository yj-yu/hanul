using Godot;
using Hanul.Client.KeyMap;
using Hanul.Shared.Presentation;

namespace Hanul.Client.Ui;

/// <summary>
/// The map's bottom dock: a few big menus (교류, 생계, 군사, 내정, 여행, 생활, 시스템) that
/// each open into a column of their commands, so the screen shows seven doors instead of twenty buttons. Every
/// command dispatches by id so a walking view cannot consume a different action on the same key. While one menu is open,
/// moving over another opens that one, and a click outside or Esc closes it.
/// </summary>
public sealed partial class CommandDock : HBoxContainer
{
    private const int ViewWidth = 640;
    private const int ScreenInset = 6;
    private const int FlyoutGap = 4;

    private readonly Dictionary<MenuGroup, Button> _doors = new();
    private readonly Dictionary<MenuGroup, VBoxContainer> _lists = new();
    private readonly Dictionary<MenuGroup, PanelContainer> _flyouts = new();

    private sealed record Command(string Words, string? Key, Action Invoke, string? Tooltip, Func<bool>? Available, string? Id)
    {
        public Button? Item { get; set; }
    }

    private readonly Dictionary<MenuGroup, List<Command>> _commands = new();
    private readonly HashSet<MenuGroup> _exposed = new();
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
    public void Build(Action<string> choose, params HotkeyScope[] scopes)
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", 2);
        _dockSurface = UiKit.Box("campaign_plate");
        MinimumSizeChanged += QueueRedraw;
        foreach ((MenuGroup group, IReadOnlyList<(string Id, string Key, string Words)> items) in Hotkeys.Dock(scopes))
        {
            foreach ((string id, string key, string words) in items)
            {
                Register(group, new Command(words, key, () => choose(id), null, null, id));
            }
        }
    }

    /// <summary>
    /// Puts a command into a menu (making the menu's door if it has none yet). Other features (the codex, the saga)
    /// use this to sit under the right menu without editing the dock.
    /// </summary>
    public Button Add(MenuGroup group, string words, string? key, Action onPress, string? tooltip = null, Func<bool>? available = null)
    {
        ArgumentNullException.ThrowIfNull(onPress);
        var command = new Command(words, key, onPress, tooltip, available, null);
        // Keep the public API for callers which style the returned button.
        _exposed.Add(group);
        command.Item = MakeRow(command);
        Register(group, command);
        return command.Item;
    }

    internal void RegisterAction(MenuGroup group, string words, Action onPress, string tooltip, Func<bool>? available) =>
        Register(group, new Command(words, null, onPress, tooltip, available, null));

    private void Register(MenuGroup group, Command command)
    {
        if (!_commands.TryGetValue(group, out var commands))
        {
            _commands.Add(group, commands = new());
            AddDoor(group);
        }
        commands.Add(command);
        if (command.Item is { } item)
            ListOf(group).AddChild(item);
        if (_open == group) Refresh();
    }

    private Button MakeRow(Command command)
    {
        Button item = HotkeyButtons.Make(command.Words, keyCaption: command.Key, commandRow: true);
        ApplyRowSkin(item, tab: false);
        item.CustomMinimumSize = new Vector2(112, UiTheme.CommandRowHeight);
        item.TooltipText = command.Tooltip ?? (command.Key is null ? command.Words : $"{command.Words}  [{command.Key}]");
        void InvokeCommand()
        {
            Close();
            command.Invoke();
        }

        item.Pressed += () =>
        {
            if (command.Available?.Invoke() == false || !CommandDockPolicy.TryInvoke(command.Id, Applies, InvokeCommand))
            {
                Refresh();
            }
        };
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
    public void Refresh() => RefreshMenus(_open);

    internal sealed record PhoneAction(MenuGroup Group, string Name, string? Id, Action Invoke);

    internal IEnumerable<PhoneAction> PhoneActions()
    {
        foreach (var (group, commands) in _commands)
        foreach (Command command in commands)
        {
            bool Attached() => !_exposed.Contains(group) || command.Item is not { } row
                || (IsInstanceValid(row) && !row.IsQueuedForDeletion() && row.GetParent() == _lists[group]);
            if (!Attached() || command.Available?.Invoke() == false || !CommandDockPolicy.IsAvailable(command.Id, Applies)) continue;
            yield return new PhoneAction(group, Loc.T(command.Words), command.Id, () =>
            {
                if (!Attached() || command.Available?.Invoke() == false) return;
                CommandDockPolicy.TryInvoke(command.Id, Applies, () => { Close(); command.Invoke(); });
            });
        }
    }

    private void RefreshMenus(MenuGroup requested)
    {
        if (Applies is null && requested == MenuGroup.None) return;

        bool layoutChanged = false;
        foreach ((MenuGroup group, List<Command> commands) in _commands)
        {
            bool any = false;
            bool exposed = _exposed.Contains(group);
            bool showing = group == requested || group == _open;
            int index = 0;
            foreach (var command in commands)
            {
                // Public callers can remove a button they received from Add.
                if (exposed && command.Item is { } row
                    && (!GodotObject.IsInstanceValid(row) || row.IsQueuedForDeletion() || row.GetParent() != _lists[group]))
                    continue;
                bool visible = command.Available?.Invoke() != false
                    && CommandDockPolicy.IsAvailable(command.Id, Applies);
                any |= visible;
                // A closed menu needs just one available command for its door.
                if (!showing && !exposed)
                {
                    if (any) break;
                    continue;
                }

                // Build only rows the player can use. If a command becomes
                // available later, insert it in table order, ahead of extras.
                if (showing && command.Item is null && visible)
                {
                    VBoxContainer list = ListOf(group);
                    command.Item = MakeRow(command);
                    list.AddChild(command.Item);
                    if (command.Item.GetIndex() != index) list.MoveChild(command.Item, index);
                    layoutChanged |= _open == group;
                }
                if (command.Item is not { } item) continue;
                index++;
                if (item.Visible != visible)
                {
                    item.Visible = visible;
                    layoutChanged |= _open == group;
                }
            }

            Button door = _doors[group];
            if (door.Visible != any)
            {
                door.Visible = any;
                layoutChanged = true;
            }

            if (!any && _open == group)
            {
                Close();
            }
        }

        if (layoutChanged && _open != MenuGroup.None)
        {
            CallDeferred(MethodName.LayoutOpenFlyout);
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
        RefreshMenus(group);
        if (!_flyouts.TryGetValue(group, out PanelContainer? flyout) || !_doors[group].Visible)
        {
            return;
        }

        if (_open != MenuGroup.None && _open != group)
        {
            _flyouts[_open].Visible = false;
            Style(_doors[_open], false);
        }

        _open = group;
        Style(_doors[group], true);
        EnsureCatcher();
        _catcher!.Visible = true;
        flyout.Visible = true;
        LayoutOpenFlyout();
        float y = flyout.Position.Y;
        if (!UiFx.Still)
        {
            flyout.Position += new Vector2(0, 3);
            flyout.Modulate = new Color(1f, 1f, 1f, 0f);
            _flyoutMotion = flyout.CreateTween().SetParallel();
            _flyoutMotion.TweenProperty(flyout, "position:y", y, UiTheme.Quick).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            _flyoutMotion.TweenProperty(flyout, "modulate:a", 1f, UiTheme.Quick);
        }
    }

    private void LayoutOpenFlyout()
    {
        if (_open == MenuGroup.None)
        {
            return;
        }

        _flyoutMotion?.Kill();
        PanelContainer flyout = _flyouts[_open];
        flyout.Modulate = Colors.White;
        VBoxContainer list = _lists[_open];
        ScrollContainer scroll = list.GetParent<ScrollContainer>();
        Vector2 at = _doors[_open].GlobalPosition - GetParent<Control>().GlobalPosition;
        Vector2 listSize = list.GetCombinedMinimumSize();
        float frameHeight = flyout.GetCombinedMinimumSize().Y - scroll.GetCombinedMinimumSize().Y;
        float room = Math.Max(UiTheme.CommandRowHeight, at.Y - frameHeight - FlyoutGap - ScreenInset);
        float scrollWidth = listSize.X + (listSize.Y > room ? Widgets.VerticalScrollbarWidth + UiTheme.Space2 : 0);
        scroll.CustomMinimumSize = new Vector2(scrollWidth, Math.Min(listSize.Y, room));
        // Keep each menu's right-aligned keys in place when the scroll bar
        // settles or a shorter set of commands replaces the previous one.
        Vector2 minimum = flyout.GetCombinedMinimumSize();
        flyout.Size = new Vector2(Mathf.Max(flyout.Size.X, minimum.X), minimum.Y);
        float x = Math.Clamp(at.X, ScreenInset, Math.Max(ScreenInset, ViewWidth - ScreenInset - flyout.Size.X));
        flyout.Position = new Vector2(x, at.Y - flyout.Size.Y - FlyoutGap);
    }

    private void AddDoor(MenuGroup group)
    {
        Button door = HotkeyButtons.Make(Loc.T(Title(group)), IconOf(group));
        ApplyRowSkin(door, tab: true);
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
        // Reserve the original drawing order and mouse layer even before
        // the scroll area is needed. Registering a menu never steals focus.
        CallDeferred(MethodName.Attach, flyout);
        _flyouts[group] = flyout;
    }

    private VBoxContainer ListOf(MenuGroup group)
    {
        if (_lists.TryGetValue(group, out VBoxContainer? list)) return list;
        var flyout = _flyouts[group];
        flyout.AddThemeStyleboxOverride("panel", UiTheme.Flat(UiTheme.JourneyInk, UiTheme.CampaignDivider, UiTheme.RadiusCard,
            shadow: UiTheme.Space2, content: new[] { UiTheme.Space3, UiTheme.Space3, UiTheme.Space3, UiTheme.Space2 }));
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", UiTheme.Space2);
        Label heading = Widgets.Text(Loc.T(Title(group)), TextStyle.Heading, Vector2.Zero, color: UiPalette.Cream);
        heading.AddThemeFontSizeOverride("font_size", UiTheme.CampaignHeadingSize);
        column.AddChild(heading);
        column.AddChild(new ColorRect
        {
            Color = UiTheme.CampaignDivider,
            CustomMinimumSize = new Vector2(0, 1),
            MouseFilter = MouseFilterEnum.Ignore,
        });
        var scroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
        };
        Widgets.StyleVerticalScroll(scroll);
        list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        list.AddThemeConstantOverride("separation", 1);
        scroll.AddChild(list);
        column.AddChild(scroll);
        flyout.AddChild(column);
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

    private static void ApplyRowSkin(Button button, bool tab)
    {
        StyleBox old = button.GetThemeStylebox("normal");
        // Leave room for First steps when all seven English tabs are visible.
        // Size the buttons themselves so their hit areas and menus follow the labels.
        int inset = tab && Loc.IsEnglish ? UiTheme.Space1 : 0;
        int[] margins = { UiTheme.Space3 - inset, 0, (int)old.ContentMarginRight + UiTheme.Space1 - inset, 0 };
        button.AddThemeFontOverride("font", tab ? PixelFont.Bold : PixelFont.Large);
        button.AddThemeFontSizeOverride("font_size", tab ? UiTheme.CommandTabSize : UiTheme.CommandTextSize);
        Add("normal", Colors.Transparent);
        Add("hover", UiTheme.CommandHover);
        Add("pressed", UiTheme.CommandSelected);
        Add("hover_pressed", UiTheme.CommandSelected);
        button.AddThemeColorOverride("font_pressed_color", UiPalette.GoldHi);
        button.AddThemeColorOverride("font_hover_pressed_color", UiPalette.GoldHi);

        void Add(string state, Color fill) =>
            button.AddThemeStyleboxOverride(state,
                UiTheme.Flat(fill, Colors.Transparent, UiTheme.RadiusSmall, borderWidth: 0, content: margins));
    }
}
