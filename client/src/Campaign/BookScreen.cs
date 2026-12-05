using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// The hero's books (서책, Shift+U): every book read, opened a page at a time with who wrote it and why; the riddles
/// the sets pose, how many of their books are found, and what answering them woke. The keys 1 to 5 visit the shelves
/// of the town's temple, school or library, market, shop and palace. Every action is a command through
/// <see cref="CampaignRun"/>.
/// </summary>
public partial class BookScreen : Panel
{
    private const int W = 612;
    private const int H = 318;
    private const int Top = 46;
    private const int Bottom = H - 34;
    private const int ListW = 206;

    private static string[] PageNames => new[] { Loc.T("서책"), Loc.T("수수께끼") };

    private static readonly (string Structure, string Key)[] Shelves =
    {
        ("core:structure/temple", "1"),
        ("core:structure/library", "2"),
        ("core:structure/school", "2"),
        ("core:structure/market", "3"),
        ("core:structure/shop", "4"),
        ("core:structure/palace", "5"),
    };

    private CampaignRun? _run;
    private double _shelfRefreshLeft;
    private bool _browsing;
    private int _browseTick;
    private int _tab;
    private int _pick;
    private int _page;
    private string _built = string.Empty;
    private Label? _title;
    private Label? _count;
    private Label? _notice;
    private double _noticeLeft;
    private HBoxContainer? _tabs;
    private HFlowContainer? _actions;
    private string _actionsFor = string.Empty;
    private Control? _body;
    private Tween? _tween;
    private readonly List<int> _rows = new();
    private int _rowHero = -1;
    private int _pendingBook = -1;
    private int _pendingBookDay;
    private int _pendingBookCount;

    /// <summary>Raised with a lore index when the player asks to read a codex entry a book taught.</summary>
    public event Action<int>? LoreWanted;

    public override void _Ready()
    {
        Position = new Vector2((640 - W) / 2f, (360 - H) / 2f - 10);
        Size = new Vector2(W, H);
        Widgets.Skin(this, "panel_title");
        Visible = false;
        _title = Widgets.Text(string.Empty, TextStyle.Heading, new Vector2(10, 6), new Vector2(300, 14), UiPalette.GoldHi);
        _title.ClipText = true;
        AddChild(_title);
        _tabs = new HBoxContainer { Position = new Vector2(W - 34 - PageNames.Length * 66, 5), MouseFilter = MouseFilterEnum.Ignore };
        _tabs.AddThemeConstantOverride("separation", 3);
        AddChild(_tabs);
        foreach (string name in PageNames)
        {
            var tab = new Label { Text = name, CustomMinimumSize = new Vector2(58, 12), HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
            Widgets.Style(tab, TextStyle.Small);
            var box = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
            box.AddThemeStyleboxOverride("panel", UiKit.Box("tab", 1));
            box.AddChild(tab);
            int index = _tabs.GetChildCount();
            PanelChrome.ClickableTab(box, () =>
            {
                Turn(index);
                GameAudio.Play("bookFlip1", -10f, 60);
                Refresh();
            });
            _tabs.AddChild(box);
        }

        AddChild(Widgets.Panel("well", new Vector2(8, 24), new Vector2(W - 16, 18)));
        _count = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(14, 27), new Vector2(W - 28, 12), UiPalette.Cream);
        _count.ClipText = true;
        AddChild(_count);
        _body = new Control { Position = Vector2.Zero, Size = Size, MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_body);
        _actions = PanelChrome.ActionBar(W, H, 0);
        AddChild(_actions);
        PanelChrome.MakeDraggable(this, "books");
        AddChild(PanelChrome.CloseButton(W, "Shift+U / Esc", () =>
        {
            Close();
            GameAudio.Play("bookClose", -8f, 100);
        }));
        _notice = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(W - 330, 44), new Vector2(320, 12), UiPalette.Gold, HorizontalAlignment.Right);
        AddChild(_notice);
    }

    public override void _Process(double delta)
    {
        if (_noticeLeft > 0)
        {
            _noticeLeft -= delta;
            if (_noticeLeft <= 0 && _notice is not null)
            {
                _notice.Text = string.Empty;
            }
        }

        _shelfRefreshLeft -= delta;
        Refresh();
    }

    /// <summary>Shows the hero's books, turned to the newest one.</summary>
    public void Open(CampaignRun run)
    {
        bool sameRun = ReferenceEquals(_run, run);
        _run = run ?? throw new ArgumentNullException(nameof(run));
        bool wasOpen = Visible && _tween is null;
        Visible = true;
        _built = string.Empty;
        if (!wasOpen || !sameRun)
        {
            _pendingBook = -1;
            _browsing = false;
            _rows.Clear();
            _pick = 0;
            _page = 0;
            if (!UiFx.Still)
            {
                _tween?.Kill();
                PivotOffset = Size / 2;
                Modulate = new Color(1f, 1f, 1f, 0f);
                Scale = new Vector2(0.94f, 0.94f);
                _tween = CreateTween().SetParallel();
                _tween.TweenProperty(this, "modulate:a", 1f, UiTheme.Quick);
                _tween.TweenProperty(this, "scale", Vector2.One, UiTheme.Normal).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
                _tween.Chain().TweenCallback(Callable.From(() => _tween = null));
            }
        }

        Refresh();
    }

    internal void OpenBook(CampaignRun run, int book)
    {
        Open(run);
        Turn(0);
        _pendingBook = book;
        Refresh();
    }

    public void Close()
    {
        if (!Visible)
        {
            return;
        }

        _tween?.Kill();
        PivotOffset = Size / 2;
        _tween = CreateTween().SetParallel();
        _tween.TweenProperty(this, "modulate:a", 0f, 0.10);
        _tween.TweenProperty(this, "scale", new Vector2(0.96f, 0.96f), 0.10);
        _tween.Chain().TweenCallback(Callable.From(() =>
        {
            Visible = false;
            Modulate = Colors.White;
            Scale = Vector2.One;
            _tween = null;
        }));
    }

    private void Turn(int tab)
    {
        _tab = tab;
        _pendingBook = -1;
        _rows.Clear();
        _pick = 0;
        _page = 0;
        _built = string.Empty;
    }

    // ---------------------------------------------------------------- keys

    /// <summary>Keys while the screen is open; returns true when the key was the screen's.</summary>
    public bool HandleKey(InputEventKey key)
    {
        if (_run is null || !Visible)
        {
            return false;
        }

        if (key.Keycode == Key.Escape || (key.Keycode == Key.U && key.ShiftPressed))
        {
            Close();
            GameAudio.Play("bookClose", -8f, 100);
            return true;
        }

        if (key.Keycode is Key.Up or Key.Down)
        {
            _pendingBook = -1;
        }

        switch (key.Keycode)
        {
            case Key.Tab:
                Turn((_tab + 1) % PageNames.Length);
                GameAudio.Play("bookFlip1", -10f, 60);
                break;
            case Key.Up:
                _pick = (_pick + Math.Max(1, _rows.Count) - 1) % Math.Max(1, _rows.Count);
                _page = 0;
                break;
            case Key.Down:
                _pick = (_pick + 1) % Math.Max(1, _rows.Count);
                _page = 0;
                break;
            case Key.Left:
                if (!TurnPage(back: true)) return true;
                break;
            case Key.Right:
                if (!TurnPage(back: false)) return true;
                break;
            case Key.Key1:
                Browse("1");
                break;
            case Key.Key2:
                Browse("2");
                break;
            case Key.Key3:
                Browse("3");
                break;
            case Key.Key4:
                Browse("4");
                break;
            case Key.Key5:
                Browse("5");
                break;
            case Key.L:
                ReadLore();
                break;
            default:
                return true;
        }

        _built = string.Empty;
        Refresh();
        return true;
    }

    /// <summary>Visits the first shelf the key names that this town has and that has something unread.</summary>
    private void Browse(string key)
    {
        CampaignWorld world = _run!.World;
        if (_browsing && _browseTick == world.Tick) return;
        if (_run.InFields?.Invoke() == true || _run.Hero is not { } hero || _run.StationaryTownOf(hero) < 0)
        {
            Notice(Loc.T("고을에 머물 때 서가를 둘러볼 수 있다."));
            return;
        }

        string? why = null;
        foreach ((string structure, string k) in Shelves)
        {
            if (k != key)
            {
                continue;
            }

            ContentId id = ContentId.Parse(structure);
            why = world.BrowseObstacle(hero, id);
            if (why is null)
            {
                (int book, bool buy) = world.BookOnShelf(hero, id);
                _browseTick = world.Tick;
                _browsing = true;
                _run.BrowseBooks(id);
                Notice(buy
                    ? Loc.F("『{0}』 산다 (은 {1})", world.BookList[book].Names.Local(), world.BookList[book].Price)
                    : Loc.F("『{0}』 펼쳐 읽는다", world.BookList[book].Names.Local()));
                GameAudio.Play("bookOpen", -6f, 80);
                Turn(0);
                // The command is queued; the newly read book may arrive on a later tick.
                _pendingBook = book;
                _pendingBookDay = world.Day;
                _pendingBookCount = world.BooksOf(hero.Id).Count;
                if (!_run.Time.Running)
                {
                    _run.StepOnce(wait: false);
                }
                return;
            }
        }

        Notice(why switch
        {
            "browsed" => Loc.T("오늘은 이미 서가를 둘러보았다"),
            "none" => Loc.T("이 고을에는 그런 서가가 없거나, 읽지 않은 책이 남지 않았다"),
            "silver" => Loc.T("은이 모자란다"),
            "keeper" => Loc.T("영웅만 책을 찾아 읽는다"),
            null => Loc.T("이 고을에는 그런 서가가 없다"),
            _ => Loc.T("지금은 책을 볼 수 없다"),
        });
    }

    private string ShelfActions(CampaignWorld world)
    {
        var actions = new List<string>();
        int book = Picked();
        if (_tab == 0 && book >= 0 && world.BookList[book].Teaches.Any(id => world.LoreIndex(id) >= 0))
        {
            actions.Add("L " + Loc.T("도감에서 보기"));
        }

        if (!_browsing && _run!.InFields?.Invoke() != true && _run.Hero is { } hero && _run.StationaryTownOf(hero) >= 0)
        {
            var keys = new HashSet<string>();
            foreach ((string structure, string key) in Shelves)
            {
                ContentId id = ContentId.Parse(structure);
                if (keys.Contains(key) || world.BrowseObstacle(hero, id) is not null) continue;

                var (offered, buy) = world.BookOnShelf(hero, id);
                string shelf = structure[(structure.LastIndexOf('/') + 1)..];
                string name = shelf switch
                {
                    "temple" => Loc.T("사원 서고"),
                    "library" or "school" => Loc.T("서당과 장서각"),
                    "market" => Loc.T("장터 책장수"),
                    "shop" => Loc.T("책방"),
                    _ => Loc.T("궁궐 서고"),
                };
                actions.Add(key + " " + (buy ? Loc.F("{0} 은 {1}", name, world.BookList[offered].Price) : name));
                keys.Add(key);
            }
        }

        return string.Join(PanelChrome.ActionSeparator, actions);
    }

    private void ReadLore()
    {
        CampaignWorld world = _run!.World;
        if (_tab != 0 || Picked() is not (>= 0 and var book))
        {
            return;
        }

        foreach (ContentId id in world.BookList[book].Teaches)
        {
            int lore = world.LoreIndex(id);
            if (lore >= 0)
            {
                LoreWanted?.Invoke(lore);
                return;
            }
        }
    }

    private int Picked() => _rows.Count == 0 ? -1 : _rows[Math.Clamp(_pick, 0, _rows.Count - 1)];

    private void Notice(string text)
    {
        if (_notice is not null)
        {
            _notice.Text = text;
            _noticeLeft = 2.6;
        }
    }

    // ---------------------------------------------------------------- words

    public static string GenreName(string genre) => genre switch
    {
        "chronicle" => Loc.T("실록"),
        "scripture" => Loc.T("경전"),
        "hymn" => Loc.T("찬가"),
        "travel" => Loc.T("여정기"),
        "treatise" => Loc.T("논고"),
        "letter" => Loc.T("편지"),
        "log" => Loc.T("일지"),
        "verse" => Loc.T("노래"),
        "tale" => Loc.T("이야기"),
        "ledger" => Loc.T("장부"),
        "manual" => Loc.T("교본"),
        _ => Loc.T("수수께끼"),
    };

    private static string AbilityName(string key) => key switch
    {
        "valour" => Loc.T("무용"),
        "wisdom" => Loc.T("지략"),
        "command" => Loc.T("통솔"),
        "governance" => Loc.T("정치"),
        _ => Loc.T("매력"),
    };

    /// <summary>What answering a set gives, in one line.</summary>
    public static string Gift(CampaignWorld world, BookSetDef set)
    {
        var bits = set.Abilities.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => Loc.F("{0} +{1}", AbilityName(kv.Key), kv.Value)).ToList();
        if (set.Skill is { } skill && world.SkillIndex(skill) is var index and >= 0)
        {
            bits.Add(Loc.F("{0} 개화 +{1}단계", world.SkillList[index].Names.Local(), set.Levels));
        }

        if (set.Fame > 0)
        {
            bits.Add(Loc.F("명성 +{0}", set.Fame));
        }

        return string.Join(", ", bits);
    }

    // ---------------------------------------------------------------- drawing

    /// <summary>Redraws when the day, the tab, the pick or the page changed.</summary>
    public void Refresh()
    {
        if (!Visible || _run is null || _body is null)
        {
            return;
        }

        CampaignWorld world = _run.World;
        int hero = _run.HeroId;
        if (_rowHero != hero)
        {
            _rowHero = hero;
            _pendingBook = -1;
            _rows.Clear();
            _pick = 0;
            _page = 0;
            _built = string.Empty;
        }

        IReadOnlyList<int> read = world.BooksOf(hero);
        string Key() => $"{_tab}|{_pick}|{_page}|{read.Count}|{world.Day}|{Loc.IsEnglish}";
        string key = Key();
        if (key == _built)
        {
            RefreshActions(world);
            return;
        }

        PaintTabs();
        foreach (Node child in _body.GetChildren())
        {
            _body.RemoveChild(child);
            child.QueueFree();
        }

        int answered = Enumerable.Range(0, world.BookSetList.Count).Count(s => world.SetAnswered(hero, s));
        _title!.Text = Loc.T("서책과 수수께끼");
        _count!.Text = Loc.F("읽은 책 {0}/{1}, 푼 수수께끼 {2}/{3}. 사원이나 서당, 장서각에서 빌릴 수 있고 장터와 책방에서는 살 수 있다. 유적과 무덤에서도 발견된다.",
            read.Count, world.BookList.Count, answered, world.BookSetList.Count);
        if (_tab == 0)
        {
            DrawBooks(world, hero, read);
        }
        else
        {
            DrawRiddles(world, hero);
        }


        // Drawing can move the selected row or clamp its page. Cache the actual displayed state.
        _built = Key();
        RefreshActions(world, force: true);
    }

    private void RefreshActions(CampaignWorld world, bool force = false)
    {
        if (!force && _shelfRefreshLeft > 0) return;
        _shelfRefreshLeft = 0.3;
        if (_browsing && _browseTick != world.Tick)
        {
            _browsing = false;
        }
        string footer = ShelfActions(world);
        if (_actions is not null && _actionsFor != footer)
        {
            _actionsFor = footer;
            PanelChrome.FillActions(_actions, footer, "Tab");
        }
    }

    private void PaintTabs()
    {
        if (_tabs is null)
        {
            return;
        }

        for (int i = 0; i < _tabs.GetChildCount(); i++)
        {
            if (_tabs.GetChild(i) is PanelContainer box)
            {
                bool on = i == _tab;
                box.AddThemeStyleboxOverride("panel", UiKit.Box(on ? "tab_active" : "tab", 1));
                if (box.GetChild(0) is Label label)
                {
                    label.AddThemeColorOverride("font_color", on ? UiPalette.OnGold : UiPalette.Cream);
                }
            }
        }
    }

    private Label Text(string text, TextStyle style, Vector2 at, Vector2 size, Color? color = null, HorizontalAlignment align = HorizontalAlignment.Left, Control? parent = null)
    {
        Label label = Widgets.Text(text, style, at, null, color, align);
        label.ClipText = true;
        label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        (parent ?? _body!).AddChild(label);
        label.Size = size;
        return label;
    }

    private Label Wrapped(string text, TextStyle style, Vector2 at, Vector2 size, Color? color = null)
    {
        Label label = Widgets.Text(text, style, at, null, color);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _body!.AddChild(label);
        label.Size = size;
        return label;
    }

    private void Clickable(Control control, Action action)
    {
        control.MouseFilter = MouseFilterEnum.Stop;
        control.MouseDefaultCursorShape = CursorShape.PointingHand;
        control.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                _pendingBook = -1;
                action();
                _built = string.Empty;
                Refresh();
            }
            else if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown })
            {
                _pendingBook = -1;
                _pick = Math.Min(_rows.Count - 1, _pick + 1);
                _page = 0;
                _built = string.Empty;
                Refresh();
            }
            else if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp })
            {
                _pendingBook = -1;
                _pick = Math.Max(0, _pick - 1);
                _page = 0;
                _built = string.Empty;
                Refresh();
            }
        };
    }

    /// <summary>The list of rows on the left; returns the first row shown.</summary>
    private void DrawList(IReadOnlyList<(string Name, string Tag, Color Ink)> items)
    {
        const int rowH = 16;
        int fit = (Bottom - Top - 4) / rowH;
        _pick = Math.Clamp(_pick, 0, Math.Max(0, items.Count - 1));
        int first = Math.Clamp(_pick - fit + 2, 0, Math.Max(0, items.Count - fit));
        for (int i = first; i < items.Count && i < first + fit; i++)
        {
            float y = Top + 2 + (i - first) * rowH;
            Panel row = Widgets.Panel(i == _pick ? "card_selected" : "card", new Vector2(10, y), new Vector2(ListW, rowH - 2), i == _pick ? 1f : 0.6f);
            _body!.AddChild(row);
            int index = i;
            Clickable(row, () =>
            {
                _pick = index;
                _page = 0;
            });
            Text(items[i].Name, TextStyle.Small, new Vector2(6, 1), new Vector2(ListW - 58, 11), items[i].Ink, parent: row);
            Text(items[i].Tag, TextStyle.Muted, new Vector2(ListW - 54, 2), new Vector2(50, 10), UiPalette.Muted, HorizontalAlignment.Right, row);
        }
    }

    private void DrawBooks(CampaignWorld world, int hero, IReadOnlyList<int> read)
    {
        int selected = Picked();
        _rows.Clear();
        for (int i = read.Count - 1; i >= 0; i--)
        {
            _rows.Add(read[i]);
        }

        if (_pendingBook >= 0)
        {
            if (_rows.Contains(_pendingBook))
            {
                selected = _pendingBook;
                _page = 0;
                _pendingBook = -1;
            }
            else if (world.Day != _pendingBookDay || read.Count != _pendingBookCount)
            {
                _pendingBook = -1;
            }
        }

        (_pick, _page) = BookRowSelection.Restore(_rows, selected, _pick, _page);
        if (_rows.Count == 0)
        {
            Wrapped(Loc.T("아직 읽은 책이 없다. 고을에서 책을 빌리거나 살 수 있고, 유적과 무덤을 탐색하다 발견할 수도 있다."),
                TextStyle.Body, new Vector2(24, Top + 20), new Vector2(W - 48, 120), UiPalette.CreamLo);
            return;
        }

        DrawList(_rows.Select(b => (world.BookList[b].Names.Local(), GenreName(world.BookList[b].Genre), world.BookSetOf(b) >= 0 ? UiPalette.GoldHi : UiPalette.Cream)).ToList());
        int book = Picked();
        BookDef def = world.BookList[book];
        const float x = ListW + 22;
        float w = W - x - 12;
        _page = Math.Clamp(_page, 0, def.Pages.Count - 1);
        Text(def.Names.Local(), TextStyle.Heading, new Vector2(x, Top), new Vector2(w, 14), UiPalette.GoldHi);
        Wrapped(Loc.F("쓴 이: {0}", def.Author.Local()), TextStyle.Muted, new Vector2(x, Top + 16), new Vector2(w, 22), UiPalette.Sky);

        // The page: parchment well, the text, and the page count.
        Panel sheet = Widgets.Panel("well", new Vector2(x - 2, Top + 42), new Vector2(w + 4, Bottom - Top - 70));
        _body!.AddChild(sheet);
        Label text = Wrapped(def.Pages[_page].Local().Replace("\n\n", "\n\n", StringComparison.Ordinal), TextStyle.Body, new Vector2(x + 6, Top + 48), new Vector2(w - 12, Bottom - Top - 82), UiPalette.Cream);
        text.ClipText = true;
        Text(Loc.F("{0} / {1} 쪽", _page + 1, def.Pages.Count), TextStyle.Muted, new Vector2(x, Bottom - 25), new Vector2(w - 28, 10), UiPalette.Muted, HorizontalAlignment.Center);
        if (_page > 0) AddPageButton("‹", x, -1, Loc.T("이전 쪽"));
        if (_page < def.Pages.Count - 1) AddPageButton("›", x + w - 28, 1, Loc.T("다음 쪽"));

        // What the book belongs to and what it taught.
        var notes = new List<string>();
        if (world.BookSetOf(book) is var set and >= 0)
        {
            notes.Add(Loc.F("「{0}」 {1}/{2}", world.BookSetList[set].Names.Local(), world.SetProgress(hero, set), world.BookSetList[set].Books.Count));
        }

        string taught = string.Join(", ", def.Teaches.Select(world.LoreIndex).Where(l => l >= 0).Select(l => world.LoreDefs[l].Names.Local()));
        if (taught.Length > 0)
        {
            notes.Add(Loc.F("도감: {0}", taught));
        }

        Text(string.Join(", ", notes), TextStyle.Muted, new Vector2(x, Bottom - 14), new Vector2(w, 10), UiPalette.Jade);
    }

    private bool TurnPage(bool back)
    {
        if (_run is null || _rowHero != _run.HeroId || _tab != 0)
        {
            return false;
        }

        int book = Picked();
        if (book < 0 || book >= _run.World.BookList.Count)
        {
            return false;
        }

        int next = BookRowSelection.StepPage(_page, _run.World.BookList[book].Pages.Count, back);
        if (next < 0)
        {
            return false;
        }

        _pendingBook = -1;
        _page = next;
        GameAudio.Play(back ? "bookFlip1" : "bookFlip2", -12f, 60);
        return true;
    }

    private void AddPageButton(string arrow, float x, int direction, string tooltip)
    {
        Button button = Widgets.Button(arrow, new Vector2(x, Bottom - 29), new Vector2(25, 15), small: true, padding: 2);
        button.TooltipText = tooltip;
        button.Pressed += () =>
        {
            if (TurnPage(back: direction < 0))
            {
                Refresh();
            }
        };
        _body!.AddChild(button);
    }

    private void DrawRiddles(CampaignWorld world, int hero)
    {
        int selected = Picked();
        _rows.Clear();
        _rows.AddRange(Enumerable.Range(0, world.BookSetList.Count)
            .OrderBy(s => world.SetAnswered(hero, s) ? 1 : 0)
            .ThenByDescending(s => world.SetProgress(hero, s))
            .ThenBy(s => s));
        (_pick, _page) = BookRowSelection.Restore(_rows, selected, _pick, _page);
        DrawList(_rows.Select(s => (world.BookSetList[s].Names.Local(),
            Loc.F("{0}/{1}", world.SetProgress(hero, s), world.BookSetList[s].Books.Count),
            world.SetAnswered(hero, s) ? UiPalette.Jade : world.SetProgress(hero, s) > 0 ? UiPalette.Cream : UiPalette.CreamLo)).ToList());
        int pick = Picked();
        if (pick < 0)
        {
            return;
        }

        BookSetDef set = world.BookSetList[pick];
        bool done = world.SetAnswered(hero, pick);
        const float x = ListW + 22;
        float w = W - x - 12;
        Text(set.Names.Local(), TextStyle.Heading, new Vector2(x, Top), new Vector2(w, 14), done ? UiPalette.Jade : UiPalette.GoldHi);
        Wrapped(set.Riddle.Local(), TextStyle.Body, new Vector2(x, Top + 18), new Vector2(w, 40), UiPalette.Cream);
        float y = Top + 62;
        foreach (ContentId id in set.Books)
        {
            int b = world.BookIndex(id);
            bool has = world.HasRead(hero, b);
            Text((has ? "✓ " : ", ") + (has ? world.BookList[b].Names.Local() : Loc.T("? ? ? (아직 찾지 못한 책)")), TextStyle.Small, new Vector2(x + 4, y), new Vector2(w - 8, 11),
                has ? UiPalette.Cream : UiPalette.Muted);
            y += 13;
        }

        y += 4;
        if (done)
        {
            Wrapped(set.Answer.Local(), TextStyle.Body, new Vector2(x, y), new Vector2(w, Bottom - y - 16), UiPalette.Jade);
        }

        Text(Loc.F("풀면: {0}", Gift(world, set)), TextStyle.Small, new Vector2(x, Bottom - 14), new Vector2(w, 11), done ? UiPalette.Jade : UiPalette.Gold);
    }
}
