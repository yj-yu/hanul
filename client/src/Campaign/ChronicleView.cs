using System;
using System.Collections.Generic;
using Godot;
using Hanul.Client.Ui;

namespace Hanul.Client.Campaign;

/// <summary>
/// The full chronicle (Z, or a click on the map's short log): the folded lines of <see cref="ChronicleBook"/>, newest
/// first, under one heading per day, with topic tabs, a search field and routine news folded away until asked for.
/// Repeats show once with "×N"; news that changed the world is gold. ui-principles 1 and 3: the map's log keeps
/// only headlines, the rest waits here.
/// </summary>
public sealed partial class ChronicleView : Panel
{
    private const float Width = 430;
    private const float Height = 262;
    private const int TabAll = 0;
    private const int TabOurs = 1;

    private static readonly string[] TabNames = { "전체", "우리 일", "전쟁", "조정과 외교", "내정", "인물" };

    private readonly VBoxContainer _rows = new();
    private HBoxContainer? _tabs;
    private LineEdit? _filter;
    private Button? _routineButton;
    private ScrollContainer? _scroll;
    private ChronicleBook? _book;
    private Func<int, string>? _dayOf;
    private int _tab;
    private bool _showRoutine;
    private int _drawn = -1;

    /// <summary>Raised with a region when the player clicks a line that happened somewhere (ui-principles 3: take me there).</summary>
    public event Action<int>? Goto;

    /// <summary>Builds the panel, hidden.</summary>
    public void Build()
    {
        Position = new Vector2((640 - Width) / 2, 40);
        Size = new Vector2(Width, Height);
        Widgets.Skin(this, "panel_title");
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;
        AddChild(new TextureRect { Texture = UiKit.Icon("scroll"), Position = new Vector2(10, 7), MouseFilter = MouseFilterEnum.Ignore });
        AddChild(Widgets.Text(Loc.T("연대기"), TextStyle.Heading, new Vector2(24, 5), color: UiPalette.GoldHi));
        var names = new List<string>(TabNames.Length);
        foreach (string name in TabNames)
        {
            names.Add(Loc.T(name));
        }

        _tabs = PanelChrome.TabStrip(names, Width - 26, 8, pick =>
        {
            _tab = pick;
            Redraw();
        });
        AddChild(_tabs);
        PanelChrome.PaintTabs(_tabs, _tab);
        AddChild(PanelChrome.CloseButton(Width, "Z / Esc", () => Close()));

        _scroll = new ScrollContainer
        {
            Position = new Vector2(10, 26),
            Size = new Vector2(Width - 20, Height - 54),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        _rows.AddThemeConstantOverride("separation", 1);
        _rows.CustomMinimumSize = new Vector2(Width - 32, 0);
        _scroll.AddChild(_rows);
        AddChild(_scroll);

        _routineButton = Widgets.Button(string.Empty, new Vector2(10, Height - 24), new Vector2(150, 15), small: true);
        _routineButton.Pressed += () =>
        {
            _showRoutine = !_showRoutine;
            Redraw();
        };
        AddChild(_routineButton);
        _filter = PanelChrome.FilterField(Width, Height, Redraw);
        AddChild(_filter);
        PanelChrome.MakeDraggable(this, "chronicle");
    }

    /// <summary>Whether the panel is open.</summary>
    public bool IsOpen => Visible;

    /// <summary>Opens the panel on this chronicle.</summary>
    public void Open(ChronicleBook book, Func<int, string> dayOf)
    {
        _book = book;
        _dayOf = dayOf;
        Visible = true;
        MoveToFront();
        _drawn = -1;
        Redraw();
        UiFx.PopIn(this);
    }

    /// <summary>Closes the panel; true when it was open.</summary>
    public bool Close()
    {
        if (!Visible)
        {
            return false;
        }

        Visible = false;
        _filter?.ReleaseFocus();
        return true;
    }

    /// <summary>Redraws when the chronicle has changed since the last look.</summary>
    public void Feed(ChronicleBook book)
    {
        if (Visible && book.Version != _drawn)
        {
            _book = book;
            Redraw();
        }
    }

    /// <summary>Ctrl+F puts the caret in the search field; true when the key was taken.</summary>
    public bool HandleKey(InputEventKey key) => Visible && PanelChrome.FocusFilter(key, _filter);

    private bool Shows(ChronicleEntry entry, string? filter)
    {
        bool topical = _tab switch
        {
            TabAll => true,
            TabOurs => entry.Ours,
            _ => (int)entry.Topic == _tab - 2,
        };
        if (!topical || (!_showRoutine && !entry.Headline && _tab != TabOurs))
        {
            return false;
        }

        return PanelChrome.Matches(filter, new[] { entry.Shown });
    }

    private void Redraw()
    {
        if (_book is null || _dayOf is null || _tabs is null)
        {
            return;
        }

        PanelChrome.PaintTabs(_tabs, _tab);
        _drawn = _book.Version;
        foreach (Node child in _rows.GetChildren())
        {
            _rows.RemoveChild(child);
            child.QueueFree();
        }

        string? filter = _filter?.Text;
        string day = "\u0001";
        int folded = 0;
        int shown = 0;
        IReadOnlyList<ChronicleEntry> entries = _book.Entries;
        for (int i = entries.Count - 1; i >= 0; i--)
        {
            ChronicleEntry entry = entries[i];
            if (!Shows(entry, filter))
            {
                if (!entry.Headline)
                {
                    folded += entry.Count;
                }

                continue;
            }

            string today = entry.Tick < 0 ? Loc.T("지난 기록") : _dayOf(entry.Tick);
            if (today != day)
            {
                day = today;
                Label heading = Widgets.Text(today, TextStyle.Muted, Vector2.Zero, color: UiPalette.Gold);
                heading.CustomMinimumSize = new Vector2(0, 13);
                _rows.AddChild(heading);
            }

            _rows.AddChild(Row(entry));
            shown++;
        }

        if (shown == 0)
        {
            _rows.AddChild(Widgets.Text(Loc.T("아직 적힌 일이 없다"), TextStyle.Small, Vector2.Zero, color: UiPalette.Muted));
        }

        _routineButton!.Text = _showRoutine ? Loc.T("일상 소식 접기") : Loc.F("일상 소식 {0}건 펼치기", folded);
        _routineButton.Visible = _showRoutine || folded > 0;
    }

    private Control Row(ChronicleEntry entry)
    {
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 6);
        Label hour = Widgets.Text(entry.Tick < 0 ? string.Empty : CampaignRun.HourOf(entry.Tick), TextStyle.Small, Vector2.Zero, color: UiPalette.Muted);
        hour.CustomMinimumSize = new Vector2(28, 0);
        row.AddChild(hour);
        Color colour = entry.Weight switch
        {
            ChronicleWeight.Major => UiPalette.GoldHi,
            ChronicleWeight.Routine => UiPalette.Muted,
            _ => entry.Ours ? UiPalette.Cream : UiPalette.CreamLo,
        };
        Label text = Widgets.Text(entry.Shown, TextStyle.Small, Vector2.Zero, color: colour);
        text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        text.CustomMinimumSize = new Vector2(Width - 32 - 34, 0);
        text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(text);
        if (entry.Region < 0)
        {
            return row;
        }

        // A line that happened somewhere is a link: it lights under the mouse and a click looks there.
        int region = entry.Region;
        row.MouseFilter = MouseFilterEnum.Stop;
        row.MouseDefaultCursorShape = CursorShape.PointingHand;
        row.TooltipText = Loc.T("눌러서 그곳을 지도에서 본다");
        row.MouseEntered += () => text.AddThemeColorOverride("font_color", UiPalette.GoldHi);
        row.MouseExited += () => text.AddThemeColorOverride("font_color", colour);
        row.GuiInput += input =>
        {
            if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                row.AcceptEvent();
                GameAudio.Play("tick_001", -10f, 40);
                Goto?.Invoke(region);
            }
        };
        return row;
    }
}
