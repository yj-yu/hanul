using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign.People;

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
    private const float Height = 250;
    private const float Inset = 14;
    private const float FilterWidth = 104;
    private const float ContentTop = 56;
    private const float FooterTop = Height - 31;

    private static readonly string[] TabNames = { "전체", "우리 일", "전쟁", "조정과 외교", "내정", "인물" };

    private readonly VBoxContainer _rows = new();
    private readonly Dictionary<ChronicleEntry, Control> _entryRows = new();
    private HBoxContainer? _tabs;
    private LineEdit? _filter;
    private Button? _routineButton;
    private Button? _searchAllTopics;
    private Button? _sender;
    private Button? _carer;
    internal Func<(Character Sender, Character Carer)?>? FruitNames { get; set; }
    private readonly record struct LogName(string Korean, string English)
    {
        public string Display => Loc.IsEnglish ? English : Korean;
        public static LogName Of(Character person) => new(person.Name, NameRoman.Person(person));
    }
    private LogName[] _fruitNames = [];
    private Label? _searchCount;
    private ScrollContainer? _scroll;
    private ChronicleBook? _book;
    private Func<int, string>? _dayOf;
    private Func<int, string?>? _regionName;
    private Func<int, string?>? _personName;
    private int _tab;
    private bool _showRoutine;
    private int _drawn = -1;

    /// <summary>Raised when the player asks to see an event's region on the map.</summary>
    public event Action<int>? MapRequested;

    /// <summary>Raised when the player asks to see a named person's relations.</summary>
    public event Action<int, Action>? PersonRequested;

    /// <summary>Builds the panel, hidden.</summary>
    public void Build(float centerX, Func<int, string?> regionName, Func<int, string?> personName)
    {
        _regionName = regionName;
        _personName = personName;
        Position = new Vector2(centerX - Width / 2, 40);
        Size = new Vector2(Width, Height);
        Widgets.Skin(this, "campaign_plate");
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;
        Label title = Widgets.Text(Loc.T("연대기"), TextStyle.Heading, new Vector2(Inset, 7), color: UiPalette.Cream);
        title.AddThemeFontSizeOverride("font_size", UiTheme.CampaignHeadingSize);
        AddChild(title);
        _sender = NameSearch("FindFruitSender", 100, 0);
        _carer = NameSearch("FindFruitCarer", 233, 1);
        var names = new List<string>(TabNames.Length);
        foreach (string name in TabNames)
        {
            names.Add(Loc.T(name));
        }

        _tabs = PanelChrome.TabStrip(names, 0, 28, SelectTopic);
        _tabs.Position = new Vector2(Inset, _tabs.Position.Y);
        AddChild(_tabs);
        PanelChrome.PaintTabs(_tabs, _tab);
        AddChild(PanelChrome.CloseButton(Width, "Z / Esc", () => Close()));

        _filter = PanelChrome.FilterField(new Vector2(Width - Inset - FilterWidth, 29), FilterWidth, RefreshFromTop);
        _filter.ClearButtonEnabled = true;
        _filter.TooltipText = Loc.T("사건 내용, 인물, 장소로 찾기");
        AddChild(_filter);
        AddChild(Divider(ContentTop - 4));

        _scroll = new ScrollContainer
        {
            Position = new Vector2(Inset, ContentTop),
            Size = new Vector2(Width - 2 * Inset, FooterTop - ContentTop - 4),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        _rows.AddThemeConstantOverride("separation", 2);
        _rows.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _scroll.AddChild(_rows);
        AddChild(_scroll);
        Widgets.StyleVerticalScroll(_scroll);
        AddChild(Divider(FooterTop));

        _routineButton = Widgets.Button(string.Empty, new Vector2(Inset, FooterTop + 6), new Vector2(150, 16), small: true, padding: 3);
        _routineButton.Pressed += () =>
        {
            _showRoutine = !_showRoutine;
            Redraw();
        };
        AddChild(_routineButton);
        _searchAllTopics = Widgets.Button(Loc.T("전체에서 찾기"), new Vector2(Inset, FooterTop + 6), new Vector2(150, 16), small: true, padding: 3);
        _searchAllTopics.Pressed += () => SelectTopic(0);
        AddChild(_searchAllTopics);
        _searchCount = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(Width - Inset - 116, FooterTop + 8),
            new Vector2(116, 12), UiPalette.Muted);
        _searchCount.HorizontalAlignment = HorizontalAlignment.Right;
        AddChild(_searchCount);

        PanelChrome.MakeDraggable(this, "chronicle");
    }

    // Only search the chronicle the player has already received. No access to off-screen events or private memories.
    private Button NameSearch(string key, float x, int index)
    {
        var button = Widgets.Button(string.Empty, new Vector2(x, 6), new Vector2(129, 18), small: true, padding: 3);
        button.Name = key;
        button.Visible = false;
        button.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        button.Pressed += () =>
        {
            if (_filter is null || index >= _fruitNames.Length)
                return;
            var name = _fruitNames[index].Display;
            _filter.Text = _filter.Text == name ? string.Empty : name;
            _filter.ReleaseFocus();
            SelectTopic(0);
        };
        AddChild(button);
        return button;
    }

    private void RefreshFruitNames()
    {
        var people = FruitNames?.Invoke();
        if (people == null && _fruitNames.Length == 0)
            return;
        LogName sender = people.HasValue ? LogName.Of(people.Value.Sender) : default;
        LogName carer = people.HasValue ? LogName.Of(people.Value.Carer) : default;
        if (_fruitNames.Length == 2 && _fruitNames[0] == sender && _fruitNames[1] == carer)
            return;
        if (_filter != null && Array.Exists(_fruitNames, name => name.Display == _filter.Text))
            _filter.Text = string.Empty;
        _fruitNames = people.HasValue ? [sender, carer] : [];
        _sender!.Visible = _carer!.Visible = people.HasValue;
        if (people.HasValue)
        {
            _sender.Text = _sender.TooltipText = Loc.F("옛 길벗  {0}", sender.Display);
            _carer.Text = _carer.TooltipText = Loc.F("간병인  {0}", carer.Display);
        }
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

    public bool ClearFocusedSearch()
    {
        if (!Visible || _filter is not { } field || !field.HasFocus())
        {
            return false;
        }

        field.Text = string.Empty;
        field.ReleaseFocus();
        RefreshFromTop();
        return true;
    }

    private void SelectTopic(int tab)
    {
        _tab = tab;
        RefreshFromTop();
    }

    private void RefreshFromTop()
    {
        if (_scroll is { } scroll)
        {
            scroll.ScrollVertical = 0;
        }

        Redraw();
    }

    private void Redraw()
    {
        if (_book is null || _dayOf is null || _tabs is null)
        {
            return;
        }

        PanelChrome.PaintTabs(_tabs, _tab);
        RefreshFruitNames();
        _drawn = _book.Version;
        _entryRows.Clear();
        foreach (Node child in _rows.GetChildren())
        {
            _rows.RemoveChild(child);
            child.QueueFree();
        }

        var query = new PanelRowFilter(_filter?.Text);
        bool searching = !query.IsEmpty;
        var searchFields = new List<string>(6);
        string day = "\u0001";
        int foldable = 0;
        int shown = 0;
        bool hasResultsInOtherTopics = false;
        IReadOnlyList<ChronicleEntry> entries = _book.Entries;
        for (int i = entries.Count - 1; i >= 0; i--)
        {
            ChronicleEntry entry = entries[i];
            bool matchesSearch = !searching || MatchesSearch(query, searchFields, entry);
            ChronicleRowKind kind = ChronicleRowFilter.Classify(_tab, (int)entry.Topic, entry.Ours, entry.Headline, matchesSearch, searching);
            if (kind == ChronicleRowKind.Excluded)
            {
                hasResultsInOtherTopics |= searching && matchesSearch;
                continue;
            }

            if (kind == ChronicleRowKind.Foldable)
            {
                foldable += entry.Count;
                if (!_showRoutine)
                {
                    continue;
                }
            }

            string today = entry.Tick < 0 ? Loc.T("지난 기록") : _dayOf(entry.Tick);
            if (today != day)
            {
                day = today;
                _rows.AddChild(DayHeading(today));
            }

            Control row = Row(entry);
            _entryRows.Add(entry, row);
            _rows.AddChild(row);
            shown++;
        }

        if (shown == 0 && foldable == 0)
        {
            string empty = hasResultsInOtherTopics ? Loc.T("이 탭에는 일치하는 기록이 없습니다.")
                : searching ? Loc.T("검색어와 일치하는 기록이 없습니다.")
                : Loc.T("아직 적힌 일이 없다");
            _rows.AddChild(Widgets.Text(empty, TextStyle.Small, Vector2.Zero, color: UiPalette.Muted));
        }

        _routineButton!.Text = _showRoutine ? Loc.T("일상 소식 접기") : Loc.F("일상 소식 {0}건 펼치기", foldable);
        _routineButton.Visible = foldable > 0;
        _searchAllTopics!.Visible = shown == 0 && hasResultsInOtherTopics;
        _searchCount!.Visible = searching;
        _searchCount.Text = searching ? Loc.F("검색 결과 {0}건", shown) : string.Empty;
    }

    private bool MatchesSearch(PanelRowFilter query, List<string> fields, ChronicleEntry entry)
    {
        fields.Clear();
        fields.Add(entry.Shown);
        // Saved lines keep their original language, without person ids. Search both spellings.
        if (entry.Tick < 0 && !query.IsEmpty)
        {
            foreach (var name in _fruitNames)
            {
                if ((name.Korean.Length > 0 && entry.Shown.Contains(name.Korean, StringComparison.Ordinal))
                    || (name.English.Length > 0 && entry.Shown.Contains(name.English, StringComparison.OrdinalIgnoreCase)))
                {
                    fields.Add(name.Korean);
                    fields.Add(name.English);
                }
            }
        }
        if (_regionName?.Invoke(entry.Region) is { } region)
        {
            fields.Add(region);
        }

        foreach (int person in entry.NamedPeople)
        {
            if (_personName?.Invoke(person) is { } name)
            {
                fields.Add(name);
            }
        }

        return query.Matches(fields);
    }

    private static ColorRect Divider(float y) => new()
    {
        Position = new Vector2(Inset, y),
        Size = new Vector2(Width - 2 * Inset, 1),
        Color = UiTheme.CampaignDivider,
        MouseFilter = MouseFilterEnum.Ignore,
    };

    private static Control DayHeading(string day)
    {
        var heading = new HBoxContainer
        {
            CustomMinimumSize = new Vector2(0, 17),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        heading.AddThemeConstantOverride("separation", 8);
        Label date = Widgets.Text(day, TextStyle.Small, Vector2.Zero, color: UiPalette.GoldHi);
        date.AddThemeFontOverride("font", PixelFont.Bold);
        heading.AddChild(date);
        heading.AddChild(new ColorRect
        {
            CustomMinimumSize = new Vector2(0, 1),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            Color = UiTheme.CampaignDivider,
            MouseFilter = MouseFilterEnum.Ignore,
        });
        return heading;
    }

    private Control Row(ChronicleEntry entry)
    {
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 8);
        Label hour = Widgets.Text(entry.Tick < 0 ? string.Empty : CampaignRun.HourOf(entry.Tick), TextStyle.Small, Vector2.Zero, color: UiPalette.Muted);
        hour.CustomMinimumSize = new Vector2(24, 0);
        hour.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        row.AddChild(hour);
        Color colour = entry.Weight switch
        {
            ChronicleWeight.Major => UiPalette.GoldHi,
            ChronicleWeight.Routine => UiPalette.Muted,
            _ => entry.Ours ? UiPalette.Cream : UiPalette.CreamLo,
        };
        Label text = Widgets.Text(entry.Shown, TextStyle.Small, Vector2.Zero, color: colour);
        text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        text.AddThemeFontSizeOverride("font_size", UiTheme.CampaignReadingSize);
        var account = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        account.AddThemeConstantOverride("separation", 2);
        account.AddChild(text);
        row.AddChild(account);
        if (PeopleActions(entry, row) is { } people)
        {
            account.AddChild(people);
        }

        int region = entry.Region;
        if (_regionName?.Invoke(region) is { } destination)
        {
            Button map = Widgets.Button(Loc.T("지도"), Vector2.Zero, new Vector2(34, 18), small: true, padding: 3);
            map.CustomMinimumSize = new Vector2(34, 18);
            map.SizeFlagsVertical = SizeFlags.ShrinkBegin;
            map.MouseDefaultCursorShape = CursorShape.PointingHand;
            map.TooltipText = Loc.T("지도에서 보기") + "\n" + destination;
            map.Pressed += () => MapRequested?.Invoke(region);
            row.AddChild(map);
            // The overlay scrollbar consumes the trailing edge of the row.
            row.AddChild(new Control { CustomMinimumSize = new Vector2(4, 0), MouseFilter = MouseFilterEnum.Ignore });
        }
        return row;
    }

    private HFlowContainer? PeopleActions(ChronicleEntry entry, Control row)
    {
        HFlowContainer? actions = null;
        foreach (int person in entry.NamedPeople)
        {
            if (_personName?.Invoke(person) is not { } name)
            {
                continue;
            }

            actions ??= new HFlowContainer { MouseFilter = MouseFilterEnum.Ignore };
            Button link = Widgets.Button(name, Vector2.Zero, Vector2.Zero, small: true, padding: 3);
            link.CustomMinimumSize = new Vector2(Mathf.Min(link.GetMinimumSize().X, 112f), 17);
            link.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            link.MouseDefaultCursorShape = CursorShape.PointingHand;
            link.TooltipText = Loc.T("관계도") + "\n" + name;
            link.Pressed += () =>
            {
                int previousScroll = _scroll!.ScrollVertical;
                float rowOffset = row.Position.Y - previousScroll;
                PersonRequested?.Invoke(person, () => ReturnToEntry(entry, previousScroll, rowOffset));
            };
            actions.AddChild(link);
        }

        return actions;
    }

    private void ReturnToEntry(ChronicleEntry entry, int previousScroll, float rowOffset)
    {
        if (_book is null || _dayOf is null)
        {
            return;
        }

        Open(_book, _dayOf);
        _ = RestoreReadingPosition(entry, previousScroll, rowOffset);
    }

    private async Task RestoreReadingPosition(ChronicleEntry entry, int previousScroll, float rowOffset)
    {
        // Let Godot lay out the rebuilt rows and update the scrollbar before restoring the position.
        var tree = GetTree();
        await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        if (IsInstanceValid(this) && IsOpen && _scroll is { } scroll)
        {
            scroll.ScrollVertical = _entryRows.TryGetValue(entry, out Control? row)
                ? Mathf.RoundToInt(row.Position.Y - rowOffset)
                : previousScroll;
        }
    }
}
