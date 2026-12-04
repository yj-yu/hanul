using Godot;

namespace Hanul.Client.Ui;

/// <summary>One thing the player has left undone: the group it sits under, its line, and where pressing it goes.</summary>
public sealed record NextUpItem(string Group, string Icon, string Text, Action Go, bool Urgent = false);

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
    private const int MaxRows = 12;

    private readonly List<NextUpItem> _items = new();
    private Button? _button;
    private Label? _badge;
    private PanelContainer? _flyout;
    private VBoxContainer? _rows;
    private Control? _catcher;
    private string _signature = string.Empty;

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
        ArgumentNullException.ThrowIfNull(items);
        string signature = string.Join('\n', items.Select(i => i.Group + '|' + i.Text));
        _items.Clear();
        _items.AddRange(items);
        if (signature == _signature)
        {
            return;
        }

        bool grew = items.Count > CountOf(_signature);
        _signature = signature;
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
            Rebuild();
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
        Rebuild();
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

    /// <summary>Goes to the first thing on the list (the "." key pressed twice, or Enter while it is open).</summary>
    public bool GoFirst()
    {
        if (_items.Count == 0)
        {
            return false;
        }

        Close();
        _items[0].Go();
        return true;
    }

    private static int CountOf(string signature) => signature.Length == 0 ? 0 : signature.Count(c => c == '\n') + 1;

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
        _rows = new VBoxContainer();
        _rows.AddThemeConstantOverride("separation", 1);
        _flyout.AddChild(_rows);
        parent.AddChild(_flyout);
    }

    private void Rebuild()
    {
        if (_rows is null)
        {
            return;
        }

        foreach (Node child in _rows.GetChildren())
        {
            _rows.RemoveChild(child);
            child.QueueFree();
        }

        Label title = Widgets.Text(Loc.T("다음 할 일"), TextStyle.Heading, Vector2.Zero, color: UiPalette.GoldHi);
        title.CustomMinimumSize = new Vector2(0, 14);
        _rows.AddChild(title);
        if (_items.Count == 0)
        {
            Label none = Widgets.Text(Loc.T("지금은 급한 일이 없다, 시간을 흘려보내도 된다"), TextStyle.Small, Vector2.Zero, color: UiPalette.CreamLo);
            none.CustomMinimumSize = new Vector2(0, 13);
            _rows.AddChild(none);
            return;
        }

        string group = string.Empty;
        int shown = 0;
        foreach (NextUpItem item in _items)
        {
            if (shown == MaxRows)
            {
                Label more = Widgets.Text(Loc.F("외 {0}가지", _items.Count - shown), TextStyle.Muted, Vector2.Zero);
                more.CustomMinimumSize = new Vector2(0, 11);
                _rows.AddChild(more);
                break;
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
            row.CustomMinimumSize = new Vector2(ListWidth - 10, 15);
            row.TooltipText = item.Text;
            if (item.Urgent)
            {
                row.AddThemeColorOverride("font_color", UiPalette.GoldHi);
            }

            NextUpItem go = item;
            row.Pressed += () =>
            {
                Close();
                go.Go();
            };
            _rows.AddChild(row);
            shown++;
        }

        _flyout!.Size = _flyout.GetCombinedMinimumSize();
    }
}
