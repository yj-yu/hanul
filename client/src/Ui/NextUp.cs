using Godot;
using Hanul.Shared.Presentation;

namespace Hanul.Client.Ui;

/// <summary>
/// The always-visible "다음 할 일" button of the map (ui-principles 2 and 3): a gold button in the same corner with a
/// count of what waits, which opens a list of those things grouped by kind, each one line with its name, and a press
/// on a line goes there. It takes the place of hunting through menus for idle armies, waiting affairs or empty seats.
/// </summary>
public sealed partial class NextUp : Control
{
    private const int Width = 92;
    private const int Height = 18;
    private const int ListWidth = 236;
    private const int MaxListHeight = 240;

    private readonly NextUpQueue _items = new();
    private Button? _button;
    private Label? _badge;
    private PanelContainer? _flyout;
    private ScrollContainer? _scroll;
    private Label? _navHelp;
    private VBoxContainer? _rows;
    private readonly List<Button> _taskButtons = new();
    private StyleBox? _keyboardHighlight;
    private StyleBox? _rowStyleBeforeHighlight;
    private int _keyboardRow = -1;
    private Control? _catcher;

    /// <summary>True while the list is open.</summary>
    public bool IsOpen => _flyout is { Visible: true };

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Size = new Vector2(Width, Height);
        _button = Widgets.Button(Loc.T("다음 할 일"), Vector2.Zero, new Vector2(Width, Height), primary: true, icon: "scroll", small: true);
        _button.TooltipText = Loc.T("놓친 일을 모아 보고, 누르면 그곳으로 간다") + "  [.]";
        _button.Pressed += Toggle;
        AddChild(_button);

        // The kit's button pads for a full-size label; this one sits in the top bar beside the chips, so trim it.
        foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed" })
        {
            if (_button.GetThemeStylebox(state)?.Duplicate() is StyleBox box)
            {
                box.ContentMarginTop = 1;
                box.ContentMarginBottom = 1;
                _button.AddThemeStyleboxOverride(state, box);
            }
        }

        _button.Size = new Vector2(Width, Height);
        var badge = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, Position = new Vector2(Width - 9, -4), Visible = false };
        badge.AddThemeStyleboxOverride("panel", UiTheme.Flat(UiPalette.Vermilion, new Color(0f, 0f, 0f, 0.4f), 6, content: new[] { 3, 0, 3, 0 }));
        _badge = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiPalette.Cream, align: HorizontalAlignment.Center);
        badge.AddChild(_badge);
        AddChild(badge);
    }

    /// <summary>Sets what waits; cheap to call every frame (the list is rebuilt only when it changes).</summary>
    public void Set(IReadOnlyList<NextUpItem> items)
    {
        int previousCount = _items.Count;
        NextUpItem? keyboardItem = _keyboardRow >= 0 && _keyboardRow < previousCount ? _items[_keyboardRow] : null;
        if (!_items.Refresh(items))
        {
            return;
        }

        bool grew = _items.Count > previousCount;
        if (_badge?.GetParent() is Control badge)
        {
            badge.Visible = items.Count > 0;
            _badge.Text = items.Count > 99 ? "99+" : items.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            badge.Size = badge.GetCombinedMinimumSize();
            badge.Position = new Vector2(Width - badge.Size.X + 4, -5);
            if (grew)
            {
                UiFx.Punch(badge, 0.25f);
            }
        }

        if (_button is not null)
        {
            // Nothing waiting: the button stays where it is (the eye knows the spot) but steps back.
            _button.Modulate = items.Count == 0 ? new Color(1f, 1f, 1f, 0.55f) : Colors.White;
        }

        if (IsOpen)
        {
            Rebuild(keepScroll: true, keyboardItem);
        }
    }

    /// <summary>Opens or closes the list.</summary>
    public void Toggle()
    {
        if (IsOpen)
        {
            Close();
        }
        else
        {
            Open();
        }
    }

    /// <summary>Closes the list; true when it was open, so Esc stops there.</summary>
    public bool Close()
    {
        if (!IsOpen)
        {
            return false;
        }

        _flyout!.Visible = false;
        if (_catcher is not null)
        {
            _catcher.Visible = false;
        }

        return true;
    }

    /// <summary>Opens the list under the button.</summary>
    public void Open()
    {
        EnsureFlyout();
        Rebuild(keepScroll: false);
        if (_taskButtons.Count > 0)
        {
            MarkKeyboardRow(0, reveal: false);
        }
        _catcher!.Visible = true;
        _flyout!.Visible = true;
        _flyout.Size = _flyout.GetCombinedMinimumSize();
        // Leave the clock and the region panel clear on the right.
        Vector2 at = Position + new Vector2(4 - ListWidth, (_button?.Size.Y ?? Height) + 3);
        at.X = Math.Clamp(at.X, 4, 640 - 4 - ListWidth);
        _flyout.Position = at - new Vector2(0, 6);
        _flyout.Modulate = new Color(1f, 1f, 1f, 0f);
        Tween tween = _flyout.CreateTween().SetParallel();
        tween.TweenProperty(_flyout, "position:y", at.Y, UiTheme.Normal).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(_flyout, "modulate:a", 1f, UiTheme.Quick);
        GameAudio.Play("tick_001", -12f, 40);
    }

    internal bool HandleKey(InputEventKey key)
    {
        if (!IsOpen || key.CtrlPressed || key.AltPressed || key.MetaPressed)
        {
            return false;
        }

        int last = _taskButtons.Count - 1;
        int current = Math.Max(0, _keyboardRow);
        if (key.Keycode is Key.Enter or Key.KpEnter)
        {
            if (!key.Echo && _keyboardRow >= 0)
            {
                Close();
                _items.GoAt(_keyboardRow);
            }
            return true;
        }

        int next = key.Keycode switch
        {
            Key.Up => Math.Max(0, current - 1),
            Key.Down => Math.Min(last, _keyboardRow + 1),
            Key.Pageup => Math.Max(0, current - 10),
            Key.Pagedown => Math.Min(last, current + 10),
            Key.Home => 0,
            Key.End => last,
            _ => -2,
        };
        if (next == -2)
        {
            return false;
        }
        if (last < 0)
        {
            return true;
        }

        MarkKeyboardRow(next);
        return true;
    }

    private void MarkKeyboardRow(int index, bool reveal = true)
    {
        if (_keyboardRow >= 0)
        {
            _taskButtons[_keyboardRow].AddThemeStyleboxOverride("normal", _rowStyleBeforeHighlight!);
        }

        _keyboardRow = index;
        Button row = _taskButtons[index];
        _rowStyleBeforeHighlight = row.GetThemeStylebox("normal");
        row.AddThemeStyleboxOverride("normal", _keyboardHighlight!);
        if (!reveal)
        {
            return;
        }

        Callable.From(() =>
        {
            if (!IsOpen || _keyboardRow < 0)
            {
                return;
            }
            if (_keyboardRow == 0)
            {
                _scroll!.ScrollVertical = 0;
            }
            else
            {
                _scroll!.EnsureControlVisible(_taskButtons[_keyboardRow]);
            }
        }).CallDeferred();
    }

    private void EnsureFlyout()
    {
        if (_flyout is not null)
        {
            return;
        }

        Control parent = GetParent<Control>();
        _catcher = new Control { Position = Vector2.Zero, Size = new Vector2(640, 360), MouseFilter = MouseFilterEnum.Stop, Visible = false };
        _catcher.GuiInput += input =>
        {
            if (input is InputEventMouseButton { Pressed: true })
            {
                Close();
                _catcher.AcceptEvent();
            }
        };
        parent.AddChild(_catcher);

        _flyout = new PanelContainer { Visible = false, MouseFilter = MouseFilterEnum.Stop, CustomMinimumSize = new Vector2(ListWidth, 0) };
        _flyout.AddThemeStyleboxOverride("panel", UiTheme.Flat(UiTheme.SurfaceRaised, UiTheme.HairlineStrong, UiTheme.RadiusCard, shadow: 10, content: new[] { 5, 4, 5, 5 }));
        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", 2);
        var header = new HBoxContainer();
        Label title = Widgets.Text(Loc.T("다음 할 일"), TextStyle.Heading, Vector2.Zero, color: UiPalette.GoldHi);
        title.CustomMinimumSize = new Vector2(0, 14);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        header.AddChild(title);
        _navHelp = Widgets.Text(Loc.T("↑↓ 이동 / Enter 열기"), TextStyle.Muted, Vector2.Zero, color: UiPalette.Muted);
        _navHelp.VerticalAlignment = VerticalAlignment.Center;
        header.AddChild(_navHelp);
        body.AddChild(header);
        _scroll = new ScrollContainer
        {
            Name = "TaskList",
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
        };
        Widgets.StyleVerticalScroll(_scroll);
        _rows = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _rows.AddThemeConstantOverride("separation", 1);
        _scroll.AddChild(_rows);
        body.AddChild(_scroll);
        _flyout.AddChild(body);
        _keyboardHighlight = UiTheme.Flat(UiTheme.AccentSoft, UiTheme.JourneyBrass, UiTheme.RadiusSmall,
            content: new[] { 5, 1, 5, 3 });
        parent.AddChild(_flyout);
    }

    private void Rebuild(bool keepScroll, NextUpItem? keyboardItem = null)
    {
        if (_rows is null || _scroll is null)
        {
            return;
        }

        int previousScroll = keepScroll ? _scroll.ScrollVertical : 0;
        _keyboardRow = -1;
        _rowStyleBeforeHighlight = null;
        _taskButtons.Clear();
        _navHelp!.Visible = _items.Count > 0;

        foreach (Node child in _rows.GetChildren())
        {
            _rows.RemoveChild(child);
            child.QueueFree();
        }

        if (_items.Count == 0)
        {
            Label none = Widgets.Text(Loc.T("아직 처리할 일이 없다."), TextStyle.Small, Vector2.Zero, color: UiPalette.CreamLo);
            none.CustomMinimumSize = new Vector2(0, 13);
            _rows.AddChild(none);
        }

        string group = string.Empty;
        int matchingIndex = -1;
        int matches = 0;
        for (int index = 0; index < _items.Count; index++)
        {
            NextUpItem item = _items[index];
            if (keyboardItem is not null && (item.Identity is { } identity
                ? identity == keyboardItem.Identity
                : keyboardItem.Identity is null && item.Group == keyboardItem.Group && item.Icon == keyboardItem.Icon && item.Text == keyboardItem.Text))
            {
                matchingIndex = index;
                matches++;
            }
            if (item.Group != group)
            {
                group = item.Group;
                Label heading = Widgets.Text(group, TextStyle.Muted, Vector2.Zero, color: UiPalette.Gold);
                heading.CustomMinimumSize = new Vector2(0, 12);
                _rows.AddChild(heading);
            }

            Button row = HotkeyButtons.Make(item.Text, item.Icon);
            row.Alignment = HorizontalAlignment.Left;
            row.ClipText = true;
            row.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            row.CustomMinimumSize = new Vector2(0, 16);
            row.TooltipText = item.Text;
            if (item.Urgent)
            {
                row.AddThemeColorOverride("font_color", UiPalette.GoldHi);
            }

            int rowIndex = index;
            long revision = _items.Revision;
            row.Pressed += () =>
            {
                // A refreshed list can move another task into this row's slot.
                if (!IsOpen || !row.IsInsideTree() || revision != _items.Revision)
                {
                    return;
                }

                Close();
                _items.GoAt(rowIndex, revision);
            };
            _rows.AddChild(row);
            _taskButtons.Add(row);
        }

        _scroll.CustomMinimumSize = new Vector2(ListWidth - 10, Math.Min(MaxListHeight, _rows.GetCombinedMinimumSize().Y));
        _scroll.SetDeferred(ScrollContainer.PropertyName.ScrollVertical, previousScroll);
        _flyout!.Size = _flyout.GetCombinedMinimumSize();
        if (matches == 1)
        {
            MarkKeyboardRow(matchingIndex, reveal: false);
        }
    }
}
