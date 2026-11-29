using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hanul.Client.Campaign;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Story;

/// <summary>
/// The codex of 천추: the world's lore by category, unlocked as the player's court holds lands and their hero walks
/// them, and the saga so far. Everything is a click: tabs, entries, the close button; the keys only help.
/// </summary>
public partial class CodexPanel : Panel
{
    private const int PanelWidth = 600;
    private const int PanelHeight = 332;
    private const int ChronicleTab = -1;
    private const int ListWidth = 196;

    private CampaignRun? _run;
    private int _tab = (int)LoreCategory.World;
    private readonly List<Button> _tabs = new();
    private readonly List<int> _tabKeys = new();
    private readonly List<Button> _entries = new();
    private readonly List<int> _entryKeys = new();
    private int _selected = -1;
    private float _tabWidth;
    private VBoxContainer? _list;
    private ScrollContainer? _listScroll;
    private ScrollContainer? _readScroll;
    private Label? _count;
    private Label? _title;
    private Label? _sub;
    private Label? _body;
    private Label? _hint;

    /// <summary>Raised when the codex closes.</summary>
    public event Action? Closed;

    public override void _Ready()
    {
        Position = new Vector2((640 - PanelWidth) / 2f, 14);
        Size = new Vector2(PanelWidth, PanelHeight);
        MouseFilter = MouseFilterEnum.Stop;
        Widgets.Skin(this, "panel_title");
        Visible = false;

        AddChild(new TextureRect { Texture = UiKit.Icon("book"), Position = new Vector2(12, 9), MouseFilter = MouseFilterEnum.Ignore });
        AddChild(Widgets.Text(Loc.T("천추 도감"), TextStyle.Heading, new Vector2(25, 6), color: UiPalette.GoldHi));
        _count = Widgets.Text(string.Empty, TextStyle.Muted, new Vector2(300, 8), new Vector2(262, 12), align: HorizontalAlignment.Right);
        AddChild(_count);
        Button close = Widgets.Button("X", new Vector2(PanelWidth - 30, 5), new Vector2(22, 18), small: true);
        close.TooltipText = Loc.T("닫기 (Esc)");
        close.Pressed += Close;
        AddChild(close);

        var keys = new List<int>();
        foreach (LoreCategory category in SagaText.Categories)
        {
            keys.Add((int)category);
        }

        keys.Add(ChronicleTab);
        _tabWidth = (PanelWidth - 16 - (keys.Count - 1) * 2) / (float)keys.Count;
        for (int i = 0; i < keys.Count; i++)
        {
            int key = keys[i];
            string label = key == ChronicleTab ? Loc.T("연대기") : SagaText.Category((LoreCategory)key);
            Button tab = TabButton(label, new Vector2(8 + i * (_tabWidth + 2), 25), new Vector2(_tabWidth, 20));
            tab.TooltipText = label;
            tab.Pressed += () => ShowTab(key);
            AddChild(tab);
            _tabs.Add(tab);
            _tabKeys.Add(key);
        }

        AddChild(Widgets.Panel("well", new Vector2(8, 54), new Vector2(ListWidth, PanelHeight - 62)));
        _listScroll = new ScrollContainer
        {
            Position = new Vector2(10, 57),
            Size = new Vector2(ListWidth - 4, PanelHeight - 66),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        AddChild(_listScroll);
        _list = new VBoxContainer { CustomMinimumSize = new Vector2(ListWidth - 14, 0) };
        _list.AddThemeConstantOverride("separation", 1);
        _listScroll.AddChild(_list);

        float readX = 8 + ListWidth + 6;
        float readWidth = PanelWidth - readX - 8;
        AddChild(Widgets.Panel("card", new Vector2(readX, 54), new Vector2(readWidth, PanelHeight - 62)));
        _title = Widgets.Text(string.Empty, TextStyle.Heading, new Vector2(readX + 10, 59), new Vector2(readWidth - 20, 14), UiPalette.GoldHi);
        _title.ClipText = true;
        AddChild(_title);
        _sub = Widgets.Text(string.Empty, TextStyle.Muted, new Vector2(readX + 10, 75), new Vector2(readWidth - 20, 24));
        _sub.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        AddChild(_sub);
        AddChild(new ColorRect { Position = new Vector2(readX + 8, 100), Size = new Vector2(readWidth - 16, 1), Color = new Color(UiPalette.Line, 0.8f), MouseFilter = MouseFilterEnum.Ignore });
        _readScroll = new ScrollContainer
        {
            Position = new Vector2(readX + 8, 104),
            Size = new Vector2(readWidth - 14, PanelHeight - 134),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        AddChild(_readScroll);
        var column = new VBoxContainer { CustomMinimumSize = new Vector2(readWidth - 28, 0) };
        column.AddThemeConstantOverride("separation", 6);
        _readScroll.AddChild(column);
        _body = Widgets.Text(string.Empty, TextStyle.Body, Vector2.Zero);
        _body.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _body.CustomMinimumSize = new Vector2(readWidth - 28, 0);
        column.AddChild(_body);
        _hint = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiPalette.Jade);
        _hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _hint.CustomMinimumSize = new Vector2(readWidth - 28, 0);
        column.AddChild(_hint);

        HBoxContainer hints = Widgets.KeyHints(Loc.T("←/→:분류|↑/↓:항목|Esc:닫기"), 5);
        hints.Position = new Vector2(readX + 10, PanelHeight - 22);
        AddChild(hints);
    }

    private static Button TabButton(string text, Vector2 position, Vector2 size)
    {
        var button = new Button
        {
            Text = text,
            Position = position,
            Size = size,
            FocusMode = FocusModeEnum.None,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
        };
        button.AddThemeFontOverride("font", PixelFont.Small);
        button.AddThemeFontSizeOverride("font_size", PixelFont.SmallSize);
        button.AddThemeConstantOverride("h_separation", 2);
        button.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        UiFx.Juicy(button);
        return button;
    }

    private static void Dress(Button button, bool active, bool fresh)
    {
        string piece = active ? "tab_active" : "tab";
        button.AddThemeStyleboxOverride("normal", UiKit.Box(piece));
        button.AddThemeStyleboxOverride("hover", UiKit.Box("tab_active"));
        button.AddThemeStyleboxOverride("pressed", UiKit.Box("tab_active"));
        button.AddThemeStyleboxOverride("hover_pressed", UiKit.Box("tab_active"));
        Color ink = active ? UiPalette.OnGold : fresh ? UiPalette.Gold : UiPalette.CreamLo;
        button.AddThemeColorOverride("font_color", ink);
        button.AddThemeColorOverride("font_hover_color", UiPalette.OnGold);
        button.AddThemeColorOverride("font_pressed_color", UiPalette.OnGold);
        button.AddThemeColorOverride("font_hover_pressed_color", UiPalette.OnGold);
    }

    /// <summary>Opens the codex, on the chronicle or on a lore entry when one is named.</summary>
    public void Open(CampaignRun run, int lore = -1, bool chronicle = false)
    {
        _run = run ?? throw new ArgumentNullException(nameof(run));
        bool opening = !Visible;
        Visible = true;
        if (opening)
        {
            GameAudio.Play("bookOpen", -8f, 100);
            UiFx.PopIn(this);
        }

        if (chronicle)
        {
            ShowTab(ChronicleTab);
        }
        else if (lore >= 0 && lore < run.World.LoreDefs.Count)
        {
            ShowTab((int)run.World.LoreDefs[lore].Category, lore);
        }
        else
        {
            ShowTab(_tab);
        }
    }

    /// <summary>Opens the chronicle on one beat of the saga log.</summary>
    public void OpenBeat(CampaignRun run, int logIndex)
    {
        Open(run, chronicle: true);
        Select(logIndex);
    }

    /// <summary>Closes the codex.</summary>
    public void Close()
    {
        if (!Visible)
        {
            return;
        }

        Visible = false;
        GameAudio.Play("bookClose", -8f, 100);
        Closed?.Invoke();
    }

    private void ShowTab(int tab, int select = -1)
    {
        CampaignRun run = _run!;
        CampaignWorld world = run.World;
        _tab = tab;
        foreach (Node child in _list!.GetChildren())
        {
            _list.RemoveChild(child);
            child.QueueFree();
        }

        _entries.Clear();
        _entryKeys.Clear();
        if (tab == ChronicleTab)
        {
            // Newest first, so the latest turn of the story is on top.
            for (int i = world.SagaLog.Count - 1; i >= 0; i--)
            {
                SagaEntry entry = world.SagaLog[i];
                if (!run.Concerns(entry))
                {
                    continue;
                }

                SagaBeatDef beat = world.SagaBeats[entry.Beat];
                AddEntry(i, $"{SagaText.Year(world, entry.Day)} · {beat.Names.Local()}", known: true, fresh: false);
            }

            if (_entries.Count == 0)
            {
                AddEntry(-1, Loc.T("아직 아무 일도 없었다"), known: false, fresh: false);
            }
        }
        else
        {
            foreach (int lore in LoreOf((LoreCategory)tab))
            {
                bool known = run.KnowsLore(lore);
                AddEntry(lore, known ? world.LoreDefs[lore].Names.Local() : "? ? ?", known, known && !run.ReadLore.Contains(lore));
            }
        }

        RefreshChrome();
        _listScroll!.ScrollVertical = 0;
        int first = select >= 0 && _entryKeys.Contains(select) ? select : _entryKeys.Count > 0 ? _entryKeys[0] : -1;
        Select(first);
    }

    private IEnumerable<int> LoreOf(LoreCategory category)
    {
        IReadOnlyList<LoreDef> defs = _run!.World.LoreDefs;
        return Enumerable.Range(0, defs.Count).Where(i => defs[i].Category == category)
            .OrderBy(i => defs[i].Order).ThenBy(i => defs[i].Id.ToString(), StringComparer.Ordinal);
    }

    private void AddEntry(int key, string text, bool known, bool fresh)
    {
        var button = new Button
        {
            Text = fresh ? "• " + text : text,
            CustomMinimumSize = new Vector2(ListWidth - 14, 16),
            FocusMode = FocusModeEnum.None,
            Alignment = HorizontalAlignment.Left,
            ClipText = true,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        button.AddThemeFontOverride("font", PixelFont.Small);
        button.AddThemeFontSizeOverride("font_size", PixelFont.SmallSize);
        button.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        button.AddThemeColorOverride("font_color", fresh ? UiPalette.Gold : known ? UiPalette.Cream : UiPalette.Muted);
        button.AddThemeColorOverride("font_hover_color", UiPalette.GoldHi);
        button.AddThemeColorOverride("font_pressed_color", UiPalette.GoldHi);
        button.AddThemeColorOverride("font_hover_pressed_color", UiPalette.GoldHi);
        button.AddThemeStyleboxOverride("normal", new StyleBoxEmpty { ContentMarginLeft = 4 });
        button.AddThemeStyleboxOverride("hover", UiKit.Box("card", alpha: 0.9f));
        button.AddThemeStyleboxOverride("pressed", UiKit.Box("card_selected"));
        button.AddThemeStyleboxOverride("hover_pressed", UiKit.Box("card_selected"));
        button.Pressed += () =>
        {
            GameAudio.Play("bookFlip2", -12f, 80);
            Select(key);
        };
        _list!.AddChild(button);
        _entries.Add(button);
        _entryKeys.Add(key);
    }

    private void Select(int key)
    {
        CampaignRun run = _run!;
        CampaignWorld world = run.World;
        _selected = key;
        for (int i = 0; i < _entries.Count; i++)
        {
            bool on = _entryKeys[i] == key;
            _entries[i].AddThemeStyleboxOverride("normal", on ? UiKit.Box("card_selected") : new StyleBoxEmpty { ContentMarginLeft = 4 });
            if (on)
            {
                _listScroll!.EnsureControlVisible(_entries[i]);
            }
        }

        _readScroll!.ScrollVertical = 0;
        _hint!.Text = string.Empty;
        if (key < 0)
        {
            _title!.Text = _tab == ChronicleTab ? Loc.T("연대기") : string.Empty;
            _sub!.Text = string.Empty;
            _body!.Text = _tab == ChronicleTab ? Loc.T("천추의 이야기는 아직 시작되지 않았다. 별의 조각이 움직이면 여기에 적힌다.") : string.Empty;
            return;
        }

        if (_tab == ChronicleTab)
        {
            SagaEntry entry = world.SagaLog[key];
            SagaBeatDef beat = world.SagaBeats[entry.Beat];
            _title!.Text = beat.Names.Local();
            string where = entry.Region >= 0 ? " · " + run.RegionName(entry.Region) : string.Empty;
            _sub!.Text = $"{SagaText.Act(beat.Act)} · {SagaText.Year(world, entry.Day)}{where}";
            _body!.Text = run.SagaText(key);
            if (beat.Lore.Count > 0)
            {
                IEnumerable<string> names = beat.Lore.Select(id => world.LoreIndex(id)).Where(i => i >= 0).Select(i => world.LoreDefs[i].Names.Local());
                _hint.Text = Loc.F("도감에 적힌 이야기: {0}", string.Join(", ", names));
            }

            return;
        }

        LoreDef lore = world.LoreDefs[key];
        if (run.KnowsLore(key))
        {
            bool fresh = run.ReadLore.Add(key);
            _title!.Text = lore.Names.Local();
            _sub!.Text = $"{SagaText.Category(lore.Category)} · {lore.Summary.Local()}";
            _body!.Text = lore.Text.Local();
            if (fresh)
            {
                int index = _entryKeys.IndexOf(key);
                _entries[index].Text = lore.Names.Local();
                _entries[index].AddThemeColorOverride("font_color", UiPalette.Cream);
                RefreshChrome();
            }
        }
        else
        {
            _title!.Text = "? ? ?";
            _sub!.Text = SagaText.Category(lore.Category);
            _body!.Text = Loc.T("아직 알려지지 않은 이야기다.");
            _hint.Text = SagaText.Hint(run, lore);
        }
    }

    private void RefreshChrome()
    {
        CampaignRun run = _run!;
        IReadOnlyList<LoreDef> defs = run.World.LoreDefs;
        int known = 0;
        var freshTabs = new HashSet<int>();
        for (int i = 0; i < defs.Count; i++)
        {
            if (run.KnowsLore(i))
            {
                known++;
                if (!run.ReadLore.Contains(i))
                {
                    freshTabs.Add((int)defs[i].Category);
                }
            }
        }

        _count!.Text = Loc.F("알게 된 이야기 {0} / {1}", known, defs.Count);
        for (int i = 0; i < _tabs.Count; i++)
        {
            Dress(_tabs[i], _tabKeys[i] == _tab, freshTabs.Contains(_tabKeys[i]));
            _tabs[i].Size = new Vector2(_tabWidth, 20);
        }
    }

    /// <summary>Keys while the codex is open; returns true when the key was the codex's.</summary>
    public bool HandleKey(InputEventKey key)
    {
        if (!Visible || _run is null)
        {
            return false;
        }

        switch (key.Keycode)
        {
            case Key.Escape or Key.G:
                Close();
                return true;
            case Key.Left or Key.Right:
            {
                int at = _tabKeys.IndexOf(_tab);
                int next = (at + (key.Keycode == Key.Right ? 1 : -1) + _tabKeys.Count) % _tabKeys.Count;
                GameAudio.Play("bookFlip1", -12f, 80);
                ShowTab(_tabKeys[next]);
                return true;
            }

            case Key.Up or Key.Down:
            {
                if (_entryKeys.Count == 0)
                {
                    return true;
                }

                int at = Math.Max(0, _entryKeys.IndexOf(_selected));
                int next = Math.Clamp(at + (key.Keycode == Key.Down ? 1 : -1), 0, _entryKeys.Count - 1);
                Select(_entryKeys[next]);
                return true;
            }
        }

        // Other keys reach the map so the war can still be paused and sped.
        return key.Keycode is not (Key.Space or Key.Key1 or Key.Key2 or Key.Key3);
    }
}
