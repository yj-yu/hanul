using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hanul.Client.Campaign;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Story;

/// <summary>
/// The codex of 천추: the world's lore shelved by category down the left, the entries of a shelf, and a reading pane.
/// In a war it unlocks as the player's court holds lands and their hero walks them, and keeps the saga so far; from the
/// title it opens on its own as the world section, with every entry the player has found in any game. Everything is a
/// click; the keys only help.
/// </summary>
public partial class CodexPanel : Panel
{
    private const int PanelWidth = 600;
    private const int PanelHeight = 332;
    private const int ChronicleShelf = -1;
    private const int TalesShelf = -2;
    private const int ShelfWidth = 104;
    private const int ListWidth = 172;
    private const int Top = 26;

    private CampaignRun? _run;
    private ContentDatabase? _content;
    private LoreDef[] _defs = Array.Empty<LoreDef>();
    private SagaChainDef[] _chains = Array.Empty<SagaChainDef>();
    private Func<int, bool> _knows = _ => false;
    private HashSet<int> _read = new();
    private int _shelf = (int)LoreCategory.World;
    private readonly List<Button> _shelves = new();
    private readonly List<int> _shelfKeys = new();
    private readonly List<Button> _entries = new();
    private readonly List<int> _entryKeys = new();
    private int _selected = -1;
    private readonly Stack<(int Entry, string Filter)> _choiceTrail = new();
    private ScrollContainer? _shelfScroll;
    private VBoxContainer? _shelfColumn;
    private VBoxContainer? _list;
    private ScrollContainer? _listScroll;
    private ScrollContainer? _readScroll;
    private LineEdit? _filter;
    private Label? _count;
    private Label? _title;
    private Label? _sub;
    private Label? _body;
    private Label? _source;
    private VBoxContainer? _accounts;
    private VBoxContainer? _visitBox;
    private ILookup<int, SagaVisit>? _visits;
    private Label? _hint;
    private TextureRect? _picture;
    private Control? _pictureFrame;

    /// <summary>Raised when the codex closes.</summary>
    public event Action? Closed;

    /// <summary>Raised when the reader wants to find the destination of a promised visit.</summary>
    public event Action<int>? VisitLocated;

    public event Action<int>? AnswerRequested;

    public override void _Ready()
    {
        Position = new Vector2((640 - PanelWidth) / 2f, 14);
        Size = new Vector2(PanelWidth, PanelHeight);
        MouseFilter = MouseFilterEnum.Stop;
        Widgets.Skin(this, "panel_title");
        Visible = false;
        PanelChrome.MakeDraggable(this, "codex");
        AddChild(PanelChrome.CloseButton(PanelWidth, "G / Esc", Close));

        AddChild(new TextureRect { Texture = UiKit.Icon("book"), Position = new Vector2(12, 9), MouseFilter = MouseFilterEnum.Ignore });
        AddChild(Widgets.Text(Loc.T("천추 도감"), TextStyle.Heading, new Vector2(25, 6), color: UiPalette.GoldHi));
        _count = Widgets.Text(string.Empty, TextStyle.Muted, new Vector2(200, 8), new Vector2(PanelWidth - 238, 12), align: HorizontalAlignment.Right);
        AddChild(_count);


        // The shelves: one button per category, down the left.
        AddChild(Widgets.Panel("well", new Vector2(8, Top), new Vector2(ShelfWidth, PanelHeight - Top - 8)));
        _shelfScroll = new ScrollContainer
        {
            Position = new Vector2(11, Top + 3),
            Size = new Vector2(ShelfWidth - 6, PanelHeight - Top - 14),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        AddChild(_shelfScroll);
        Widgets.StyleVerticalScroll(_shelfScroll);
        _shelfColumn = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _shelfColumn.AddThemeConstantOverride("separation", 2);
        _shelfScroll.AddChild(_shelfColumn);

        float listX = 8 + ShelfWidth + 4;
        AddChild(Widgets.Panel("well", new Vector2(listX, Top), new Vector2(ListWidth, PanelHeight - Top - 8)));
        _filter = PanelChrome.FilterField(new Vector2(listX + 4, Top + 4), ListWidth - 8, () =>
        {
            _choiceTrail.Clear();
            ShowShelf(_shelf);
        });
        AddChild(_filter);
        _listScroll = new ScrollContainer
        {
            Position = new Vector2(listX + 2, Top + 22),
            Size = new Vector2(ListWidth - 4, PanelHeight - Top - 32),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        AddChild(_listScroll);
        Widgets.StyleVerticalScroll(_listScroll);
        _list = new VBoxContainer { CustomMinimumSize = new Vector2(ListWidth - 14, 0) };
        _list.AddThemeConstantOverride("separation", 1);
        _listScroll.AddChild(_list);

        float readX = listX + ListWidth + 6;
        float readWidth = PanelWidth - readX - 8;
        AddChild(Widgets.Panel("card", new Vector2(readX, Top), new Vector2(readWidth, PanelHeight - Top - 8)));
        _title = Widgets.Text(string.Empty, TextStyle.Heading, new Vector2(readX + 10, Top + 5), new Vector2(readWidth - 20, 14), UiPalette.GoldHi);
        _title.ClipText = true;
        AddChild(_title);
        _sub = Widgets.Text(string.Empty, TextStyle.Muted, new Vector2(readX + 10, Top + 21), new Vector2(readWidth - 20, 24));
        _sub.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        AddChild(_sub);
        AddChild(new ColorRect { Position = new Vector2(readX + 8, Top + 47), Size = new Vector2(readWidth - 16, 1), Color = new Color(UiPalette.Line, 0.8f), MouseFilter = MouseFilterEnum.Ignore });
        _readScroll = new ScrollContainer
        {
            Position = new Vector2(readX + 8, Top + 51),
            Size = new Vector2(readWidth - 14, PanelHeight - Top - 82),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        AddChild(_readScroll);
        Widgets.StyleVerticalScroll(_readScroll);
        var column = new VBoxContainer { CustomMinimumSize = new Vector2(readWidth - 28, 0) };
        column.AddThemeConstantOverride("separation", 6);
        _readScroll.AddChild(column);
        _visitBox = new VBoxContainer { Visible = false };
        _visitBox.AddThemeConstantOverride("separation", 3);
        column.AddChild(_visitBox);
        // The entry's painted vignette, in a gilt frame over the text.
        var centre = new CenterContainer { CustomMinimumSize = new Vector2(readWidth - 28, 104) };
        _pictureFrame = new Control { CustomMinimumSize = new Vector2(132, 100), MouseFilter = MouseFilterEnum.Ignore };
        _pictureFrame.AddChild(new ColorRect { Size = new Vector2(132, 100), Color = UiPalette.Gold, MouseFilter = MouseFilterEnum.Ignore });
        _pictureFrame.AddChild(new ColorRect { Position = new Vector2(1, 1), Size = new Vector2(130, 98), Color = new Color("#1a1420"), MouseFilter = MouseFilterEnum.Ignore });
        _picture = new TextureRect { Position = new Vector2(2, 2), Size = new Vector2(128, 96), TextureFilter = TextureFilterEnum.Nearest, MouseFilter = MouseFilterEnum.Ignore };
        _pictureFrame.AddChild(_picture);
        centre.AddChild(_pictureFrame);
        column.AddChild(centre);
        _body = Widgets.Text(string.Empty, TextStyle.Body, Vector2.Zero);
        _body.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _body.CustomMinimumSize = new Vector2(readWidth - 28, 0);
        column.AddChild(_body);
        _source = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiPalette.Gold);
        _source.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _source.CustomMinimumSize = new Vector2(readWidth - 28, 0);
        column.AddChild(_source);
        _accounts = new VBoxContainer();
        _accounts.AddThemeConstantOverride("separation", 2);
        column.AddChild(_accounts);
        _hint = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiPalette.Jade);
        _hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _hint.CustomMinimumSize = new Vector2(readWidth - 28, 0);
        column.AddChild(_hint);

        HBoxContainer hints = Widgets.KeyHints(Loc.T("↑/↓:항목|←/→:분류|Ctrl+F:찾기|Esc:닫기"), 5);
        hints.Position = new Vector2(readX + 10, PanelHeight - 25);
        AddChild(hints);
    }

    /// <summary>Opens the codex in a war, on the chronicle or on a lore entry when one is named.</summary>
    public void Open(CampaignRun run, int lore = -1, bool chronicle = false) =>
        OpenAt(run, lore, chronicle, -1);

    private void OpenAt(CampaignRun run, int lore, bool chronicle, int logIndex)
    {
        _choiceTrail.Clear();
        _run = run ?? throw new ArgumentNullException(nameof(run));
        _content = run.World.Content;
        _defs = run.World.LoreDefs.ToArray();
        _chains = run.World.SagaChains.ToArray();
        _knows = run.KnowsLore;
        _read = run.ReadLore;
        CodexMemory.Remember(Enumerable.Range(0, _defs.Length).Where(run.KnowsLore).Select(i => _defs[i]));
        BuildShelves(withChronicle: true);
        Appear();
        if (chronicle)
        {
            ShowShelf(ChronicleShelf, logIndex);
        }
        else if (lore >= 0 && lore < _defs.Length)
        {
            ShowShelf((int)_defs[lore].Category, lore);
        }
        else
        {
            ShowShelf(_shelf == TalesShelf ? (int)LoreCategory.World : _shelf);
        }
    }

    /// <summary>Opens the codex from the title: the world section, with everything found in any game so far.</summary>
    public void Browse(ContentDatabase content)
    {
        _run = null;
        _content = content ?? throw new ArgumentNullException(nameof(content));
        _defs = content.Lore.ToArray();
        _chains = content.SagaChains.ToArray();
        _knows = i => CodexMemory.Shows(_defs[i]);
        _read = new HashSet<int>(Enumerable.Range(0, _defs.Length));
        BuildShelves(withChronicle: false);
        Appear();
        ShowShelf(_shelf == ChronicleShelf ? (int)LoreCategory.World : _shelf);
    }

    /// <summary>Turns to a shelf by its name ("legend", "era", "tales", "chronicle") or to one lore entry by id, for screenshot tooling.</summary>
    public void ShowCategory(string name)
    {
        if (name == "tales")
        {
            ShowShelf(TalesShelf);
        }
        else if (name == "chronicle" && _run is not null)
        {
            ShowShelf(ChronicleShelf);
        }
        else if (Enum.TryParse(name, ignoreCase: true, out LoreCategory category))
        {
            ShowShelf((int)category);
        }
        else if (Array.FindIndex(_defs, d => d.Id.ToString() == name) is var lore and >= 0)
        {
            // A lore id opens that entry scrolled to its end, where its source and the other accounts are.
            ShowShelf((int)_defs[lore].Category, lore);
            GetTree().CreateTimer(0.4).Timeout += () => _readScroll!.ScrollVertical = (int)_readScroll.GetVScrollBar().MaxValue;
        }
    }

    /// <summary>Opens the chronicle on one beat of the saga log.</summary>
    public void OpenBeat(CampaignRun run, int logIndex)
    {
        _filter!.Text = string.Empty;
        OpenAt(run, -1, true, logIndex);
    }

    /// <summary>Closes the codex.</summary>
    public void Close()
    {
        if (!Visible)
        {
            return;
        }

        Visible = false;
        _filter?.ReleaseFocus();
        GameAudio.Play("bookClose", -8f, 100);
        Closed?.Invoke();
    }

    private void Appear()
    {
        bool opening = !Visible;
        Visible = true;
        if (opening)
        {
            GameAudio.Play("bookOpen", -8f, 100);
            UiFx.PopIn(this);
        }
    }

    private void BuildShelves(bool withChronicle)
    {
        foreach (Button old in _shelves)
        {
            _shelfColumn!.RemoveChild(old);
            old.QueueFree();
        }

        _shelves.Clear();
        _shelfKeys.Clear();
        var keys = SagaText.Categories.Select(c => (int)c).ToList();
        keys.Add(TalesShelf);
        if (withChronicle)
        {
            keys.Insert(0, ChronicleShelf);
        }

        foreach (int key in keys)
        {
            string label = key switch
            {
                ChronicleShelf => Loc.T("연대기"),
                TalesShelf => Loc.T("이야기 사슬"),
                _ => SagaText.Category((LoreCategory)key),
            };
            string icon = key switch
            {
                ChronicleShelf => "scroll",
                TalesShelf => "handshake",
                _ => SagaText.Icon((LoreCategory)key),
            };
            Button shelf = ShelfButton(label, icon);
            shelf.Pressed += () =>
            {
                if (key != _shelf)
                {
                    GameAudio.Play("bookFlip1", -12f, 80);
                    ShowShelf(key);
                }
            };
            _shelfColumn!.AddChild(shelf);
            _shelves.Add(shelf);
            _shelfKeys.Add(key);
        }
    }

    private static Button ShelfButton(string text, string icon)
    {
        var button = new Button
        {
            Text = text,
            Icon = UiKit.Icon(icon),
            CustomMinimumSize = new Vector2(ShelfWidth - 14, 20),
            FocusMode = FocusModeEnum.None,
            Alignment = HorizontalAlignment.Left,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseDefaultCursorShape = CursorShape.PointingHand,
        };
        button.AddThemeFontOverride("font", PixelFont.Small);
        button.AddThemeFontSizeOverride("font_size", PixelFont.SmallSize);
        button.AddThemeConstantOverride("h_separation", 4);
        button.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        UiFx.Juicy(button);
        return button;
    }

    private static void Dress(Button button, bool active, bool fresh)
    {
        StyleBox idle = new StyleBoxEmpty { ContentMarginLeft = 5 };
        button.AddThemeStyleboxOverride("normal", active ? UiKit.Box("tab_active") : idle);
        button.AddThemeStyleboxOverride("hover", UiKit.Box(active ? "tab_active" : "card"));
        button.AddThemeStyleboxOverride("pressed", UiKit.Box("tab_active"));
        button.AddThemeStyleboxOverride("hover_pressed", UiKit.Box("tab_active"));
        Color ink = active ? UiPalette.OnGold : fresh ? UiPalette.Gold : UiPalette.Cream;
        button.AddThemeColorOverride("font_color", ink);
        button.AddThemeColorOverride("font_hover_color", active ? UiPalette.OnGold : UiPalette.GoldHi);
        button.AddThemeColorOverride("font_pressed_color", UiPalette.OnGold);
        button.AddThemeColorOverride("font_hover_pressed_color", UiPalette.OnGold);
        button.Text = button.Text.TrimStart('•', ' ');
        if (fresh && !active)
        {
            button.Text = "• " + button.Text;
        }
    }

    private void ShowShelf(int shelf, int select = -1)
    {
        if (shelf != ChronicleShelf)
        {
            _choiceTrail.Clear();
        }

        _shelf = shelf;
        foreach (Node child in _list!.GetChildren())
        {
            _list.RemoveChild(child);
            child.QueueFree();
        }

        _entries.Clear();
        _entryKeys.Clear();
        // Explicit links take precedence over a previous search. Ordinary shelf browsing keeps it.
        string filter = CodexShelfSelection.FilterFor(_filter?.Text, select);
        if (_filter is { } field && field.Text != filter)
        {
            field.Text = filter;
        }
        _visits = shelf == ChronicleShelf && _run is { HeroMode: true } story
            ? story.StoryVisits().ToLookup(visit => visit.SourceEntry) : null;
        if (shelf == ChronicleShelf && _run is { } run)
        {
            CampaignWorld world = run.World;
            IEnumerable<int> ordered = Enumerable.Range(0, world.SagaLog.Count).Reverse()
                .OrderByDescending(run.CanAnswer)
                .ThenByDescending(index => _visits?.Contains(index) == true)
                .ThenBy(index => _visits is not null && _visits.Contains(index) ? _visits[index].First().EarliestDay : int.MaxValue);
            foreach (int i in ordered)
            {
                SagaEntry entry = world.SagaLog[i];
                if (!run.Concerns(entry))
                {
                    continue;
                }

                string name = world.SagaBeats[entry.Beat].Names.Local();
                bool promised = _visits?.Contains(i) == true;
                bool waiting = run.CanAnswer(i);
                if (filter.Length > 0)
                {
                    int chosen = world.SagaChosen(i);
                    string answer = chosen >= 0 ? SagaText.Option(run, entry, chosen).Name : string.Empty;
                    string place = entry.Region >= 0 ? run.RegionName(entry.Region) : string.Empty;
                    IEnumerable<string> stops = _visits?[i]
                        .SelectMany(visit => new[] { visit.Region, visit.FromRegion, visit.ViaRegion })
                        .Where(region => region >= 0).Select(run.RegionName) ?? Array.Empty<string>();
                    IEnumerable<string> landmarks = _visits?[i].Where(visit => visit.Site >= 0)
                        .Select(visit => ExploreText.SiteName(world, world.Sites[visit.Site])) ?? Array.Empty<string>();
                    if (!PanelChrome.Matches(filter, [name, answer, place, .. stops, .. landmarks]))
                    {
                        continue;
                    }
                }

                string label = promised || waiting ? name : $"{SagaText.Year(world, entry.Day)}, {name}";
                AddEntry(i, label, known: true, fresh: promised || waiting);
            }

            if (_entries.Count == 0)
            {
                AddEntry(-1, Loc.T("아직 아무 일도 없었다"), known: false, fresh: false);
            }
        }
        else if (shelf == TalesShelf)
        {
            for (int i = 0; i < _chains.Length; i++)
            {
                string name = _chains[i].Names.Local();
                if (PanelChrome.Matches(filter, new[] { name, _chains[i].Summary.Local() }))
                {
                    AddEntry(i, name, known: true, fresh: false);
                }
            }
        }
        else
        {
            foreach (int lore in LoreOf((LoreCategory)shelf))
            {
                bool known = _knows(lore);
                string name = known ? _defs[lore].Names.Local() : "? ? ?";
                if (filter.Length > 0 && !(known && PanelChrome.Matches(filter, new[] { name, _defs[lore].Summary.Local() })))
                {
                    continue;
                }

                AddEntry(lore, name, known, known && !_read.Contains(lore));
            }
        }

        RefreshChrome();
        _listScroll!.ScrollVertical = 0;
        Select(CodexShelfSelection.FirstEntry(_entryKeys, select));
    }

    private IEnumerable<int> LoreOf(LoreCategory category) =>
        Enumerable.Range(0, _defs.Length).Where(i => _defs[i].Category == category)
            .OrderBy(i => _defs[i].Order).ThenBy(i => _defs[i].Id.ToString(), StringComparer.Ordinal);

    private void AddEntry(int key, string text, bool known, bool fresh)
    {
        var button = new Button
        {
            Text = fresh ? "• " + text : text,
            CustomMinimumSize = new Vector2(ListWidth - 14, 16),
            FocusMode = FocusModeEnum.None,
            Alignment = HorizontalAlignment.Left,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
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
        button.TooltipText = known ? text : string.Empty;
        button.Pressed += () =>
        {
            if (CodexNavigation.IsNewEntry(_selected, key))
            {
                GameAudio.Play("bookFlip2", -12f, 80);
                _choiceTrail.Clear();
                Select(key);
            }
        };
        _list!.AddChild(button);
        _entries.Add(button);
        _entryKeys.Add(key);
    }

    private void Select(int key)
    {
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
        _source!.Text = string.Empty;
        foreach (Node child in _accounts!.GetChildren())
        {
            _accounts.RemoveChild(child);
            child.QueueFree();
        }

        foreach (Node child in _visitBox!.GetChildren())
        {
            _visitBox.RemoveChild(child);
            child.QueueFree();
        }

        _visitBox.Hide();
        ShowPicture(key);
        if (key < 0)
        {
            _title!.Text = _shelf == ChronicleShelf ? Loc.T("연대기") : string.Empty;
            _sub!.Text = string.Empty;
            _body!.Text = _shelf == ChronicleShelf ? Loc.T("천추의 이야기는 아직 시작되지 않았다. 별의 조각이 움직이면 여기에 적힌다.") : string.Empty;
            return;
        }

        if (_shelf == ChronicleShelf && _run is { } run)
        {
            ShowBeat(run, key);
            ShowChoiceSources(run, key);
            ShowInheritedInscription(run.World, key);
            ShowPromisedVisits(run, key);
            return;
        }

        if (_shelf == TalesShelf)
        {
            ShowChain(_chains[key]);
            return;
        }

        LoreDef lore = _defs[key];
        if (_knows(key))
        {
            bool fresh = _read.Add(key);
            _title!.Text = lore.Names.Local();
            _sub!.Text = $"{SagaText.Category(lore.Category)}, {lore.Summary.Local()}";
            _body!.Text = lore.Text.Local();
            if (lore.Source is { } source)
            {
                _source.Text = Loc.F("출처: {0}", source.Local());
            }

            ShowAccounts(key);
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
            _hint.Text = LoreHint(lore);
            ShowAccounts(key, knownOnly: true);
        }
    }

    /// <summary>The vignette over an entry: its category's picture, dark as a shadow until the story is known.</summary>
    private void ShowPicture(int key)
    {
        Texture2D? picture = _shelf switch
        {
            ChronicleShelf => CodexArt.Shared.Of("chronicle", key),
            TalesShelf => CodexArt.Shared.Of("tales", key),
            _ when key >= 0 && key < _defs.Length => CodexArt.Shared.Of(_defs[key].Category, key),
            _ => null,
        };
        _picture!.Texture = picture;
        _pictureFrame!.GetParent<Control>().Visible = picture is not null;
        bool hidden = _shelf >= 0 && key >= 0 && key < _defs.Length && !_knows(key);
        _picture.Modulate = hidden ? new Color(0.18f, 0.16f, 0.22f) : Colors.White;
    }

    private string LoreHint(LoreDef lore) =>
        _run is { } run ? SagaText.Hint(run, lore) : SagaText.Hint(_content!, _content!.Saga, heroMode: true, lore);

    /// <summary>Lines up the other tellings of the same event under an entry, so the player can weigh them.</summary>
    private void ShowAccounts(int key, bool knownOnly = false)
    {
        LoreDef lore = _defs[key];
        string hub = (lore.AccountOf ?? lore.Id).ToString();
        List<int> told = Enumerable.Range(0, _defs.Length)
            .Where(i => i != key && (!knownOnly || _knows(i)) && (_defs[i].Id.ToString() == hub || _defs[i].AccountOf?.ToString() == hub))
            .OrderBy(i => _defs[i].AccountOf is null ? 0 : 1).ThenBy(i => _defs[i].Order).ToList();
        if (told.Count == 0)
        {
            return;
        }

        _accounts!.AddChild(Widgets.Text(lore.AccountOf is null ? Loc.T("이 일을 전하는 기록들") : Loc.T("같은 일, 다른 기록"), TextStyle.Small, Vector2.Zero, color: UiPalette.Jade));
        foreach (int other in told)
        {
            bool known = _knows(other);
            string name = known ? _defs[other].Names.Local() : Loc.T("? ? ? (아직 듣지 못한 기록)");
            var button = new Button
            {
                Text = name,
                FocusMode = FocusModeEnum.None,
                Alignment = HorizontalAlignment.Left,
                MouseDefaultCursorShape = CursorShape.PointingHand,
                TooltipText = known ? _defs[other].Summary.Local() : LoreHint(_defs[other]),
            };
            button.AddThemeFontOverride("font", PixelFont.Small);
            button.AddThemeFontSizeOverride("font_size", PixelFont.SmallSize);
            button.AddThemeColorOverride("font_color", known ? UiPalette.Cream : UiPalette.Muted);
            button.AddThemeColorOverride("font_hover_color", UiPalette.GoldHi);
            button.AddThemeStyleboxOverride("normal", new StyleBoxEmpty { ContentMarginLeft = 4 });
            button.AddThemeStyleboxOverride("hover", UiKit.Box("card", alpha: 0.9f));
            button.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            button.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            button.Pressed += () =>
            {
                GameAudio.Play("bookFlip2", -12f, 80);
                ShowShelf((int)_defs[other].Category, other);
            };
            _accounts.AddChild(button);
        }
    }

    private void ShowBeat(CampaignRun run, int logIndex)
    {
        CampaignWorld world = run.World;
        SagaEntry entry = world.SagaLog[logIndex];
        SagaBeatDef beat = world.SagaBeats[entry.Beat];
        _title!.Text = beat.Names.Local();
        string where = entry.Region >= 0 ? ", " + run.RegionName(entry.Region) : string.Empty;
        string chain = beat.Chain is { } c && world.Content.TryGetSagaChain(c, out SagaChainDef? def) && def is not null ? ", " + def.Names.Local() : string.Empty;
        _sub!.Text = $"{SagaText.Act(beat.Act)}, {SagaText.Year(world, entry.Day)}{where}{chain}";
        string text = run.SagaText(logIndex);
        int chosen = world.SagaChosen(logIndex);
        if (chosen >= 0)
        {
            (string name, string result) = SagaText.Option(run, entry, chosen);
            text += $"\n\n“{name}”\n{result}";
        }
        else if (world.SagaWaits(logIndex))
        {
            if (run.CanAnswer(logIndex))
            {
                Button answer = HotkeyButtons.Make(Loc.T("선택하기"), "scroll");
                answer.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
                answer.Pressed += () => AnswerRequested?.Invoke(logIndex);
                _visitBox!.AddChild(answer);
                _visitBox.Show();
            }
            else
            {
                text += "\n\n" + Loc.T("아직 답이 나오지 않았다.");
            }
        }

        _body!.Text = text;
        if (beat.Lore.Count > 0)
        {
            IEnumerable<string> names = beat.Lore.Select(id => world.LoreIndex(id)).Where(i => i >= 0).Select(i => world.LoreDefs[i].Names.Local());
            _hint!.Text = Loc.F("도감에 적힌 이야기: {0}", string.Join(", ", names));
        }
    }

    private void ShowChoiceSources(CampaignRun run, int logIndex)
    {
        CampaignWorld world = run.World;
        if (_choiceTrail.TryPeek(out var previous))
        {
            Button back = HotkeyButtons.Make(Loc.T("읽던 기록으로 돌아가기"), "book");
            back.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            back.TooltipText = world.SagaBeats[world.SagaLog[previous.Entry].Beat].Names.Local();
            back.Pressed += () =>
            {
                var origin = _choiceTrail.Pop();
                OpenChoiceRecord(origin.Entry, origin.Filter);
            };
            _visitBox!.AddChild(back);
            _visitBox.Show();
        }

        int[] sources = world.SagaChoiceSources(logIndex).Where(index => run.Concerns(world.SagaLog[index])).ToArray();
        if (sources.Length == 0)
        {
            return;
        }

        _visitBox!.AddChild(Widgets.Text(Loc.T("앞서 내린 선택"), TextStyle.Small, Vector2.Zero, color: UiPalette.GoldHi));
        foreach (int index in sources)
        {
            SagaEntry source = world.SagaLog[index];
            string name = world.SagaBeats[source.Beat].Names.Local();
            string chosen = SagaText.Option(run, source, world.SagaChosen(index)).Name;
            Button link = HotkeyButtons.Make(name, "scroll");
            link.Alignment = HorizontalAlignment.Left;
            link.ClipText = true;
            link.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            link.TooltipText = $"{name}\n{chosen}";
            link.Pressed += () =>
            {
                _choiceTrail.Push((logIndex, _filter!.Text));
                string filter = _entryKeys.Contains(index) ? _filter.Text : string.Empty;
                OpenChoiceRecord(index, filter);
            };
            _visitBox.AddChild(link);

            Label choice = Widgets.Text(chosen, TextStyle.Small, Vector2.Zero, color: UiPalette.CreamLo);
            choice.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            choice.CustomMinimumSize = new Vector2(_body!.CustomMinimumSize.X, 0);
            _visitBox.AddChild(choice);
        }
        _visitBox.Show();
    }

    private void OpenChoiceRecord(int entry, string filter)
    {
        GameAudio.Play("bookFlip2", -12f, 80);
        if (_filter!.Text == filter && _entryKeys.Contains(entry))
        {
            Select(entry);
            return;
        }

        _filter.Text = filter;
        ShowShelf(ChronicleShelf, entry);
    }

    private void ShowInheritedInscription(CampaignWorld world, int logIndex)
    {
        if (world.SagaInscriptionSource(logIndex) is not { } source)
        {
            return;
        }

        string age = AgeText.AgeName(source.Age.Number);
        Button inscription = HotkeyButtons.Make(Loc.F("{0} 비문 읽기", age), "scroll");
        inscription.ToggleMode = true;
        inscription.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        Label record = Widgets.Text(AgeText.DecisionLine(source.Decision), TextStyle.Small, Vector2.Zero, color: UiPalette.Cream);
        record.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        record.CustomMinimumSize = new Vector2(_body!.CustomMinimumSize.X, 0);
        record.Hide();
        inscription.Toggled += expanded =>
        {
            record.Visible = expanded;
            inscription.Text = expanded ? Loc.F("{0} 비문 접기", age) : Loc.F("{0} 비문 읽기", age);
        };
        _visitBox!.AddChild(inscription);
        _visitBox.AddChild(record);
        _visitBox.Show();
    }

    private void ShowPromisedVisits(CampaignRun run, int logIndex)
    {
        if (_visits is null)
        {
            return;
        }

        foreach (SagaVisit visit in _visits[logIndex])
        {
            int mapRegion = visit.FromRegion >= 0 ? visit.FromRegion : visit.Region;
            Label note = Widgets.Text(run.SagaVisitText(visit), TextStyle.Small, Vector2.Zero, color: UiPalette.GoldHi);
            note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            note.CustomMinimumSize = new Vector2(_body!.CustomMinimumSize.X, 0);
            _visitBox!.AddChild(note);
            Button map = HotkeyButtons.Make(Loc.F("지도에서 {0} 찾기", run.RegionName(mapRegion)), "map");
            map.Pressed += () =>
            {
                Close();
                VisitLocated?.Invoke(mapRegion);
            };
            map.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            _visitBox.AddChild(map);
            _visitBox.Show();
        }
    }

    private void ShowChain(SagaChainDef chain)
    {
        ContentDatabase content = _content!;
        int scenes = content.Saga.Count(b => b.Chain == chain.Id);
        _title!.Text = chain.Names.Local();
        _sub!.Text = $"{SagaText.ChainKind(chain)}, {Loc.F("장면 {0}개", scenes)}";
        string state = _run is { } run
            ? run.World.ChainPlays(chain.Id) ? Loc.T("이번 판에서 펼쳐지는 이야기다.") : Loc.T("이번 판에서는 잠들어 있다.")
            : chain.Default ? Loc.T("새 게임의 '세계 설정'에서 끄거나 켤 수 있다.") : Loc.T("기본으로 꺼져 있다. '세계 설정'에서 켤 수 있다.");
        _body!.Text = chain.Summary.Local() + "\n\n" + Loc.T("고르는 답에 따라 다음 장면이 달라진다. 같은 이야기도 판마다 다르게 끝난다.");
        _hint!.Text = state;
    }

    private void RefreshChrome()
    {
        int known = 0;
        var freshShelves = new HashSet<int>();
        for (int i = 0; i < _defs.Length; i++)
        {
            if (_knows(i))
            {
                known++;
                if (!_read.Contains(i))
                {
                    freshShelves.Add((int)_defs[i].Category);
                }
            }
        }

        if ((_visits?.Count ?? 0) > 0
            || (_run is { } run && Enumerable.Range(0, run.World.SagaLog.Count).Any(run.CanAnswer)))
        {
            freshShelves.Add(ChronicleShelf);
        }

        _count!.Text = Loc.F("알게 된 이야기 {0} / {1}", known, _defs.Length);
        for (int i = 0; i < _shelves.Count; i++)
        {
            bool active = _shelfKeys[i] == _shelf;
            Dress(_shelves[i], active, freshShelves.Contains(_shelfKeys[i]));
            if (active)
            {
                _shelfScroll!.EnsureControlVisible(_shelves[i]);
            }
        }
    }

    /// <summary>Keys while the codex is open; returns true when the key was the codex's.</summary>
    public bool HandleKey(InputEventKey key)
    {
        if (!Visible)
        {
            return false;
        }

        if (PanelChrome.FocusFilter(key, _filter))
        {
            return true;
        }

        if (_filter is { } field && field.HasFocus())
        {
            return true;
        }

        switch (key.Keycode)
        {
            case Key.Escape or Key.G:
                Close();
                return true;
            case Key.Left or Key.Right or Key.Tab:
            {
                int at = _shelfKeys.IndexOf(_shelf);
                bool back = key.Keycode == Key.Left || (key.Keycode == Key.Tab && key.ShiftPressed);
                int next = CodexNavigation.Step(at, _shelfKeys.Count, back, wrap: true);
                if (next >= 0)
                {
                    GameAudio.Play("bookFlip1", -12f, 80);
                    ShowShelf(_shelfKeys[next]);
                }
                return true;
            }

            case Key.Up or Key.Down:
            {
                int at = _entryKeys.IndexOf(_selected);
                int next = CodexNavigation.Step(at, _entryKeys.Count, key.Keycode == Key.Up, wrap: false);
                if (next >= 0 && CodexNavigation.IsNewEntry(_selected, _entryKeys[next]))
                {
                    _choiceTrail.Clear();
                    Select(_entryKeys[next]);
                }
                return true;
            }
        }

        // Other keys reach the map so the war can still be paused and sped.
        return _run is null || key.Keycode is not (Key.Space or Key.Key1 or Key.Key2 or Key.Key3);
    }
}
