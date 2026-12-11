using System.Linq;
using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// The traveller's book: the journal of the road (newest first), the feats of exploration with their progress, the
/// codex of the world's great landmarks (unknown ones kept as riddles), the map-seller's charts, and the marks the
/// hero puts on their own map. It also holds the arrival card that rises the first time the hero sets foot in a
/// region: the landscape in the season, a dish of its table, a custom of its people and how they greet a stranger.
/// The book also keeps the views the traveller records along the way. Number keys turn pages, W/S scroll, Esc closes.
/// </summary>
public partial class ExplorePanel : Control
{
    private const int PanelWidth = 560;
    private const int PanelHeight = 300;
    private const int ArrivalNoticeRight = 627;
    private const int ArrivalNoticeTop = 300;
    private const int ArrivalNoticeHeight = 22;
    private const int ArrivalNoticeMinWidth = 86;
    private const int ArrivalNoticeMaxWidth = 214;

    private static readonly MapMark[] Marks = { MapMark.Star, MapMark.Treasure, MapMark.Danger, MapMark.Question, MapMark.Home, MapMark.Flag };

    private HBoxContainer? _tabs;
    private CampaignRun? _run;
    private Panel? _book;
    private Label? _title;
    private Label? _summary;
    private ScrollContainer? _scroll;
    private VBoxContainer? _rows;
    private LineEdit? _filter;
    private Label? _notice;
    private Panel? _arrival;
    private Button? _arrivalNotice;
    private (CampaignRun Run, JournalEntry Entry)? _activeArrival;
    private TextureRect? _arrivalVista;
    private readonly Dictionary<Terrain, Texture2D?> _vistas = new();
    private Label? _arrivalTitle;
    private Label? _arrivalBody;
    private double _arrivalLeft;
    private double _noticeLeft;
    private int _page;
    private int _builtTick = -1;
    private Explorer? _builtExplorer;
    private long _builtJournalRevision;
    private int _buildVersion;
    private readonly Dictionary<Control, JournalRowKey> _journalRows = new();

    private readonly record struct JournalRowKey(long Revision, int Part);

    public override void _Ready()
    {
        Size = new Vector2(640, 360);
        MouseFilter = MouseFilterEnum.Ignore;
        _book = Widgets.Panel("panel_title", new Vector2((640 - PanelWidth) / 2f, (360 - PanelHeight) / 2f - 8), new Vector2(PanelWidth, PanelHeight));
        _book.MouseFilter = MouseFilterEnum.Stop;
        AddChild(_book);
        _title = Widgets.Text(Loc.T("여행 일지"), TextStyle.Heading, new Vector2(12, 7), new Vector2(200, 16), UiPalette.GoldHi);
        _book.AddChild(_title);
        _summary = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(12, 38), new Vector2(PanelWidth - 24, 12), UiPalette.CreamLo);
        _book.AddChild(_summary);
        string[] names = { Loc.T("일지"), Loc.T("업적"), Loc.T("명소"), Loc.T("지도 사기"), Loc.T("표시"), Loc.T("엽서") };
        _tabs = PanelChrome.TabStrip(names.Select((n, i) => $"{i + 1} {n}").ToArray(), PanelWidth - 30, 8, Turn);
        _book.AddChild(_tabs);

        _scroll = new ScrollContainer { Position = new Vector2(10, 54), Size = new Vector2(PanelWidth - 20, PanelHeight - 90), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _book.AddChild(_scroll);
        _rows = new VBoxContainer { CustomMinimumSize = new Vector2(PanelWidth - 32, 0) };
        _rows.AddThemeConstantOverride("separation", 2);
        _scroll.AddChild(_rows);
        _notice = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(12, PanelHeight - 30), new Vector2(PanelWidth - 120, 12), UiPalette.Gold);
        _book.AddChild(_notice);
        _filter = PanelChrome.FilterField(PanelWidth, PanelHeight, UpdateExploreFilter);
        _book.AddChild(_filter);
        _book.AddChild(PanelChrome.CloseButton(PanelWidth, "U / Esc", () =>
        {
            Close();
            GameAudio.Play("bookClose", -8f, 100);
        }));
        PanelChrome.MakeDraggable(_book, "journal");
        _book.Visible = false;

        _arrival = Widgets.Panel("panel_title", new Vector2(170, 52), new Vector2(300, 92), 0.96f);
        _arrival.MouseFilter = MouseFilterEnum.Stop;
        _arrivalVista = new TextureRect
        {
            Position = new Vector2(6, 26),
            Size = new Vector2(288, 102),
            TextureFilter = TextureFilterEnum.Linear,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
        };
        _arrival.AddChild(_arrivalVista);
        _arrivalTitle = Widgets.Text(string.Empty, TextStyle.Heading, new Vector2(12, 7), new Vector2(276, 16), UiPalette.GoldHi, HorizontalAlignment.Center);
        _arrival.AddChild(_arrivalTitle);
        _arrivalBody = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(12, 27), new Vector2(276, 60), UiPalette.Cream);
        _arrivalBody.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _arrival.AddChild(_arrivalBody);
        _arrival.GuiInput += input =>
        {
            if (input is InputEventMouseButton { Pressed: true })
            {
                DismissArrival();
            }
        };
        _arrival.Visible = false;
        AddChild(_arrival);

        _arrivalNotice = Widgets.Button(string.Empty, new Vector2(ArrivalNoticeRight - ArrivalNoticeMinWidth, ArrivalNoticeTop),
            new Vector2(ArrivalNoticeMinWidth, ArrivalNoticeHeight), icon: "map", small: true);
        _arrivalNotice.Name = "ArrivalNotice";
        _arrivalNotice.Alignment = HorizontalAlignment.Left;
        _arrivalNotice.ClipText = true;
        _arrivalNotice.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _arrivalNotice.AddThemeFontSizeOverride("font_size", UiTheme.CampaignReadingSize);
        _arrivalNotice.Visible = false;
        _arrivalNotice.Pressed += () =>
        {
            if (_activeArrival is { } item)
            {
                ShowArrival(item.Run, item.Entry);
            }
        };
        AddChild(_arrivalNotice);
        Visible = true;
    }

    /// <summary>True while the book is open (the arrival card alone does not take keys).</summary>
    public bool BookOpen => _book is { Visible: true };

    public void Open(CampaignRun run)
    {
        _run = run ?? throw new ArgumentNullException(nameof(run));
        DismissArrival();
        _book!.Visible = true;
        if (_tabs is not null)
        {
            // The pills only know their width once the theme has laid them out.
            _tabs.Size = _tabs.GetCombinedMinimumSize();
            _tabs.Position = new Vector2(PanelWidth - 30 - _tabs.Size.X, 8);
        }

        UiFx.PopIn(_book);
        Rebuild();
    }

    public void Close()
    {
        _run?.CloseEscortPayment();
        _book!.Visible = false;
    }

    /// <summary>Keys while the book is open; returns true when the key was the book's.</summary>
    public bool HandleKey(InputEventKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (!BookOpen)
        {
            return false;
        }

        if (PanelChrome.FocusFilter(key, _filter))
        {
            return true;
        }

        switch (key.Keycode)
        {
            case Key.Escape or Key.U:
                Close();
                return true;
            case >= Key.Key1 and <= Key.Key6:
                Turn((int)(key.Keycode - Key.Key1));
                return true;
            case Key.W or Key.Up:
                _scroll!.ScrollVertical -= 24;
                return true;
            case Key.S or Key.Down:
                _scroll!.ScrollVertical += 24;
                return true;
            default:
                return true;
        }
    }

    /// <summary>Raises the arrival card for a journal line of a first step into a region (or onto a new land).</summary>
    public void ShowArrival(CampaignRun run, JournalEntry entry, bool compact = false)
    {
        ArgumentNullException.ThrowIfNull(run);
        if (!CanPresentArrival(run, entry))
        {
            UpdateArrivalContext(run);
            return;
        }

        DismissArrival();
        if (BookOpen)
        {
            return;
        }

        CampaignWorld world = run.World;
        string place = run.RegionName(entry.Region);
        string title = entry.Kind == JournalKind.Landfall
            ? Loc.F("새 땅, {0}, {1}", ExploreText.ContinentName(world, entry.Value), place)
            : place;
        _activeArrival = (run, entry);
        if (compact)
        {
            Button notice = _arrivalNotice!;
            notice.Text = Loc.F("도착, {0}", place);
            notice.TooltipText = Loc.F("{0} 도착 엽서 펼치기", title);
            float labelWidth = PixelFont.Bold.GetStringSize(notice.Text, fontSize: UiTheme.CampaignReadingSize).X;
            float iconWidth = notice.Icon is { } icon ? icon.GetWidth() + notice.GetThemeConstant("h_separation") : 0f;
            float padding = notice.GetThemeStylebox("normal").GetMinimumSize().X;
            float width = Mathf.Clamp(Mathf.Ceil(labelWidth + iconWidth + padding), ArrivalNoticeMinWidth, ArrivalNoticeMaxWidth);
            notice.Size = new Vector2(width, ArrivalNoticeHeight);
            notice.Position = new Vector2(ArrivalNoticeRight - width, ArrivalNoticeTop);
            notice.PivotOffset = notice.Size * 0.5f;
            notice.Show();
            _arrivalLeft = 9;
            return;
        }

        (string landscape, string dish, string custom, string greeting) = ExploreText.Arrival(world, entry.Region, entry.Day * 31 + entry.Region * 7);
        var lines = new List<string>();
        if (landscape.Length > 0)
        {
            lines.Add(landscape);
        }

        if (dish.Length > 0)
        {
            lines.Add(Loc.F("이 고을의 상: {0}", dish));
        }

        if (custom.Length > 0)
        {
            lines.Add(Loc.F("풍습: {0}", custom));
        }

        if (greeting.Length > 0)
        {
            lines.Add(Loc.F("인사: \"{0}\"", greeting));
        }

        _arrivalTitle!.Text = title;
        _arrivalBody!.Text = string.Join("\n", lines);
        _arrivalVista!.Texture = VistaFor(world.RegionData(entry.Region).Terrain);
        _arrivalVista.Visible = _arrivalVista.Texture is not null;
        float artHeight = _arrivalVista.Visible ? _arrivalVista.Size.Y + 6f : 0f;
        _arrivalBody.Position = new Vector2(12f, 27f + artHeight);
        float textHeight = Mathf.Clamp(_arrivalBody.GetLineCount() * 12f + 8f, 24f, 112f);
        _arrival!.Size = new Vector2(300, 27f + artHeight + textHeight);
        _arrival.Visible = true;
        UiFx.PopIn(_arrival);
        _arrivalLeft = 9;
        GameAudio.Play(entry.Kind == JournalKind.Landfall ? "jingles_NES00" : "bookFlip2", -10f, 200);
    }

    internal void UpdateArrivalContext(CampaignRun? run)
    {
        if (_activeArrival is { } active && (!ReferenceEquals(run, active.Run) || !CanPresentArrival(active.Run, active.Entry)))
        {
            DismissArrival();
        }
    }

    private static bool CanPresentArrival(CampaignRun run, JournalEntry entry)
    {
        CampaignWorld world = run.World;
        if (entry.Region < 0 || world.IsSea(entry.Region) || run.AwaitingBattle is not null
            || run.Hero is not { IsAlive: true } hero
            || world.LocationOf(hero) != entry.Region)
        {
            return false;
        }

        var leader = world.CharacterById(hero.Follows) ?? hero;
        return leader.TravelTo < 0 && world.ArmyById(leader.Army) is not { State: ArmyState.Marching };
    }

    internal void DismissArrival()
    {
        _arrivalLeft = 0;
        _activeArrival = null;
        if (_arrivalNotice is { } notice)
        {
            notice.Hide();
            notice.Text = string.Empty;
            notice.TooltipText = string.Empty;
        }
        if (_arrival is not null)
        {
            _arrival.Visible = false;
        }
    }

    private Texture2D? VistaFor(Terrain terrain)
    {
        if (GameOptions.LowGraphics)
        {
            return null;
        }
        string? name = terrain switch
        {
            Terrain.Mountain => "mountain",
            Terrain.River => "regional/river-valley",
            Terrain.Coast => "regional/shore-isles",
            Terrain.Forest => "regional/woodland",
            Terrain.Hills => "regional/karst-foothills",
            Terrain.Plain => "regional/field-basin",
            Terrain.Jungle => "regional/jungle",
            Terrain.Desert => "regional/desert",
            Terrain.Steppe => "regional/steppe",
            _ => null,
        };
        if (name is null)
        {
            return null;
        }
        if (_vistas.TryGetValue(terrain, out Texture2D? cached))
        {
            return cached;
        }

        string path = $"res://assets/travel-vistas/{name}.jpg";
        Texture2D? texture = null;
        if (Godot.FileAccess.FileExists(path))
        {
            using var image = new Image();
            if (image.LoadJpgFromBuffer(Godot.FileAccess.GetFileAsBytes(path)) == Error.Ok)
            {
                texture = ImageTexture.CreateFromImage(image);
            }
        }
        texture ??= ResourceLoader.Exists(path) ? ResourceLoader.Load<Texture2D>(path) : null;
        _vistas[terrain] = texture;
        return texture;
    }

    public override void _Process(double delta)
    {
        if (_arrivalLeft > 0 && (_arrivalLeft -= delta) <= 0)
        {
            DismissArrival();
        }

        if (_noticeLeft > 0 && (_noticeLeft -= delta) <= 0)
        {
            _notice!.Text = string.Empty;
        }

        if (BookOpen && _page != PostcardsPage && _run is { } run)
        {
            Explorer? explorer = run.Explorer;
            bool journalChanged = !ReferenceEquals(explorer, _builtExplorer)
                || (explorer?.JournalRevision ?? 0) != _builtJournalRevision;
            if (journalChanged || run.World.Tick / CampaignWorld.TicksPerHour != _builtTick / CampaignWorld.TicksPerHour)
            {
                RebuildWhileReading();
            }
        }
    }

    private void Turn(int page)
    {
        int next = CodexNavigation.SelectPage(_page, page, PostcardsPage + 1);
        if (next < 0)
        {
            return;
        }

        _page = next;
        _scroll!.ScrollVertical = 0;
        Rebuild();
    }

    private void Notice(string text)
    {
        _notice!.Text = text;
        _noticeLeft = 4;
    }

    private void RebuildWhileReading()
    {
        int scroll = _scroll!.ScrollVertical;
        JournalRowKey? reading = null;
        float offset = 0f;
        if (_page == 0 && scroll > 0)
        {
            foreach (Control row in _rows!.GetChildren().OfType<Control>())
            {
                if (!row.Visible || row.Position.Y + row.Size.Y <= scroll)
                {
                    continue;
                }
                if (_journalRows.TryGetValue(row, out JournalRowKey key))
                {
                    reading = key;
                    offset = scroll - row.Position.Y;
                }
                break;
            }
        }

        Rebuild();
        int version = _buildVersion;
        Callable.From(() =>
        {
            if (version != _buildVersion || !BookOpen)
            {
                return;
            }

            if (reading is { } key)
            {
                foreach ((Control row, JournalRowKey rowKey) in _journalRows)
                {
                    if (rowKey == key && row.Visible)
                    {
                        _scroll.ScrollVertical = Mathf.RoundToInt(row.Position.Y + offset);
                        return;
                    }
                }
            }

            _scroll.ScrollVertical = scroll;
        }).CallDeferred();
    }

    private void UpdateExploreFilter()
    {
        bool filtering = !string.IsNullOrWhiteSpace(_filter?.Text);
        bool expandShelters = filtering != _filteringJournal && _page == 0;
        _filteringJournal = filtering;
        if (expandShelters)
            Rebuild();
        else
            PanelChrome.FilterRows(_rows!, _filter?.Text);
    }

    private void Rebuild()
    {
        BuildRows();
        if (_rows is not null && _page != PostcardsPage)
        {
            PanelChrome.FilterRows(_rows, _filter?.Text);
        }
    }

    private void BuildRows()
    {
        if (_run is null || _rows is null)
        {
            return;
        }

        _buildVersion++;
        _builtTick = _run.World.Tick;
        _builtExplorer = _run.Explorer;
        _builtJournalRevision = _builtExplorer?.JournalRevision ?? 0;
        _journalRows.Clear();
        _journalFirstStops = null;
        _filter!.Visible = _page != PostcardsPage;
        foreach (Node child in _rows.GetChildren())
        {
            _rows.RemoveChild(child);
            child.QueueFree();
        }

        if (_tabs is not null)
        {
            PanelChrome.PaintTabs(_tabs, _page);
        }

        CampaignWorld world = _run.World;
        Explorer? explorer = _builtExplorer;
        if (explorer is null || _run.Hero is not { } hero)
        {
            // In hero mode the journal starts with the first step on the road; before that there is nothing to write.
            _rows.AddChild(Row(_run.HeroMode ? Loc.T("아직 길을 나서지 않았다. 첫걸음을 떼면 여기에 적힌다.") : Loc.T("영웅의 길에서만 여행 일지를 쓴다."), UiPalette.Muted));
            return;
        }

        int visited = 0;
        int known = 0;
        for (int r = 0; r < explorer.Regions.Length; r++)
        {
            if (explorer.Regions[r] == RegionKnowledge.Visited)
            {
                visited++;
            }

            if (explorer.Regions[r] >= RegionKnowledge.Known)
            {
                known++;
            }
        }

        int found = 0;
        foreach (SiteKnowledge site in explorer.Sites)
        {
            if (site >= SiteKnowledge.Found)
            {
                found++;
            }
        }

        _summary!.Text = Loc.F("다녀간 고을 {0}, 아는 고을 {1}/{2}, 밟은 땅 {3}, 찾은 장소 {4}/{5}, 탐색 {6}, 뱃길 {7}, 업적 {8}/{9}",
            visited, known, world.RegionCount, explorer.Continents.Count, found, world.Sites.Count, explorer.Delves, explorer.Voyages, explorer.Feats.Count, world.FeatList.Count);
        switch (_page)
        {
            case 0:
                BuildJournal(world, explorer, hero);
                break;
            case 1:
                BuildFeats(world, explorer);
                break;
            case 2:
                BuildCodex(world, explorer);
                break;
            case 3:
                BuildCharts(world, hero);
                break;
            case PostcardsPage:
                BuildPostcards();
                break;
            default:
                BuildMarks(world, hero, explorer);
                break;
        }
    }

    private void BuildJournal(CampaignWorld world, Explorer explorer, Character hero)
    {
        bool hasVisits = BuildPromisedVisits(world);
        bool hasEscorts = BuildEscortEntries(world, hero);
        bool hasLetters = BuildJournalPilgrimLetters(world, hero);
        bool hasPilgrims = BuildJournalPilgrims(world, hero);
        if (explorer.Journal.Count == 0)
        {
            if (!hasVisits && !hasEscorts && !hasPilgrims && !hasLetters)
            {
                _rows!.AddChild(Row(Loc.T("아직 적은 것이 없다."), UiPalette.Muted));
            }
            return;
        }

        int shown = 0;
        var cleared = new HashSet<int>();
        var latestRoadNews = new HashSet<int>();
        var travellers = new HashSet<int>();
        var complaints = new HashSet<int>();
        var markets = new HashSet<int>();
        BuildJournalGuideReunions(world, hero);
        BuildJournalRoadRestStops(world, hero);
        var directions = BuildJournalDirections(world, explorer, hero);
        for (int i = explorer.Journal.Count - 1; i >= 0 && shown < 160; i--, shown++)
        {
            JournalEntry entry = explorer.Journal[i];
            int first = _rows!.GetChildCount();
            BuildJournalEntry(world, explorer, entry, cleared, latestRoadNews, travellers, markets, complaints, directions);
            long revision = explorer.JournalRevision - (explorer.Journal.Count - 1 - i);
            for (int child = first; child < _rows.GetChildCount(); child++)
            {
                _journalRows.Add(_rows.GetChild<Control>(child), new JournalRowKey(revision, child - first));
            }
        }
    }

    private void BuildJournalEntry(CampaignWorld world, Explorer explorer, JournalEntry entry,
        HashSet<int> cleared, HashSet<int> latestRoadNews, HashSet<int> travellers, HashSet<int> markets,
        HashSet<int> complaints, HashSet<int> directions)
    {
        if (entry.Kind == JournalKind.BanditCampCleared)
        {
            cleared.Add(entry.Value);
            latestRoadNews.Add(entry.Value);
            _rows!.AddChild(Row(Loc.F("{0}  직접 산적 소굴을 흩뜨렸다, {1}", _run!.DayOf(entry.Day * CampaignWorld.TicksPerDay),
                _run.WayName(entry.Value)), UiPalette.Jade, wrap: true));
            return;
        }
        if (entry.Kind == JournalKind.BanditRoadCargoNewsPending)
            return;
        if (entry.Kind == JournalKind.BanditRoadCargoNewsHeard)
        {
            CampaignRun run = _run!;
            string news = run.BanditRoadCargoNewsLine(entry.Region, entry.Value, entry.Site);
            _rows!.AddChild(Row($"{run.DayOf(entry.Day * CampaignWorld.TicksPerDay)}  {news}", UiPalette.Jade, wrap: true));
            return;
        }
        if (entry.Kind == JournalKind.BanditRoadNoticePosted)
        {
            CampaignRun run = _run!;
            string text = Loc.F("{0}에서 떠나는 길손에게 알렸다. {1}에 산적이 있다.", run.RegionName(entry.Region), run.WayName(entry.Value));
            bool active = world.BanditRoadNoticeUntil(entry.Value, entry.Region) is int until
                && (until - CampaignWorld.BanditRoadNoticeDays * CampaignWorld.TicksPerDay) / CampaignWorld.TicksPerDay == entry.Day;
            if (active)
                text += " " + Loc.T("아직 고을에 경고가 붙어 있다.");
            _rows!.AddChild(Row($"{run.DayOf(entry.Day * CampaignWorld.TicksPerDay)}  {text}",
                active ? UiPalette.Jade : UiPalette.Muted, wrap: true));
            return;
        }
        if (entry.Kind == JournalKind.BanditComplaint)
        {
            _rows!.AddChild(Row(Loc.F("{0}  {1}에 알렸다. {2} 산적 현상금 은 {3}",
                _run!.DayOf(entry.Day * CampaignWorld.TicksPerDay), _run.RegionName(entry.Region),
                _run.WayName(entry.Value), entry.Site), UiPalette.Jade, wrap: true));
            return;
        }
        if (entry.Kind == JournalKind.BanditClearanceHeard)
        {
            cleared.Add(entry.Value);
            BuildBanditReport(entry, !latestRoadNews.Add(entry.Value), complaints);
            return;
        }
        if (entry.IsBanditReport || entry.Kind == JournalKind.BanditReportRetreat)
        {
            if (entry.IsBanditReport)
                latestRoadNews.Add(entry.Value);
            BuildBanditReport(entry, cleared.Contains(entry.Value), complaints);
            return;
        }

        if (entry.Kind == JournalKind.RoadFoodDirections)
        {
            BuildRoadJournalEntry(explorer, entry, directions.Add(entry.Region));
            return;
        }
        if (entry.Kind == JournalKind.NamedRoadGreeting)
        {
            BuildRoadJournalEntry(explorer, entry, travellers.Add(entry.Site));
            return;
        }
        if (entry.IsMarketReport)
        {
            BuildRoadJournalEntry(explorer, entry, markets.Add(entry.Region));
            return;
        }

        Color color = entry.Kind switch
        {
            JournalKind.Feat or JournalKind.Landfall => UiPalette.GoldHi,
            JournalKind.Found or JournalKind.Cleared => UiPalette.Jade,
            JournalKind.Fled => UiPalette.Vermilion,
            JournalKind.Rumour => UiPalette.Sky,
            _ => UiPalette.Cream,
        };
        _rows!.AddChild(Row($"{_run!.DayOf(entry.Day * CampaignWorld.TicksPerDay)}  {ExploreText.Journal(world, entry, _run.RegionName)}", color));
    }

    private bool BuildPromisedVisits(CampaignWorld world)
    {
        CampaignRun run = _run!;
        IReadOnlyList<SagaVisit> visits = run.StoryVisits();
        foreach (var group in visits.GroupBy(visit => visit.SourceEntry))
        {
            SagaEntry source = world.SagaLog[group.Key];
            var row = new VBoxContainer();
            _rows!.AddChild(row);
            row.AddChild(Row(world.SagaBeats[source.Beat].Names.Local(), UiPalette.GoldHi, wrap: true));
            foreach (SagaVisit visit in group)
            {
                AddVisit(row, visit);
            }

            Button story = HotkeyButtons.Make(Loc.T("연대기에서 읽기"), "book");
            story.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            story.Pressed += () =>
            {
                Close();
                JournalStoryRequested?.Invoke(group.Key);
            };
            row.AddChild(story);
        }

        return visits.Count > 0;

        void AddVisit(VBoxContainer row, SagaVisit visit)
        {
            row.AddChild(Row(run.SagaVisitText(visit), UiPalette.Cream, wrap: true));
            if (world.CanWrestleSagaVisit(run.HeroId, visit))
            {
                Button wrestle = HotkeyButtons.Make(Loc.T("지금 씨름하기"), "map");
                wrestle.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
                wrestle.Pressed += () =>
                {
                    if (world.CanWrestleSagaVisit(run.HeroId, visit))
                    {
                        run.Wrestle();
                        if (run.Time.PlayerPaused)
                        {
                            run.StepOnce();
                        }
                        Close();
                    }
                };
                row.AddChild(wrestle);
            }

            if (world.CanSurveySagaVisit(run.HeroId, visit))
            {
                Button survey = HotkeyButtons.Make(Loc.T("지금 해안 탐색"), "map");
                survey.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
                survey.Pressed += () =>
                {
                    if (world.CanSurveySagaVisit(run.HeroId, visit))
                    {
                        run.SearchRegion();
                        Close();
                    }
                };
                row.AddChild(survey);
            }

            if (world.CanVisitSagaLandmark(run.HeroId, visit))
            {
                Button landmark = HotkeyButtons.Make(Loc.T("지금 명소 방문"), "map");
                landmark.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
                landmark.Pressed += () =>
                {
                    if (world.CanVisitSagaLandmark(run.HeroId, visit))
                    {
                        run.ExploreSite(visit.Site, press: true);
                        Close();
                    }
                };
                row.AddChild(landmark);
            }

            if (visit.Activity is { } activity && world.CanPerformSagaActivity(run.HeroId, visit))
            {
                Button work = HotkeyButtons.Make(Loc.T("지금 작업하기"), "map");
                work.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
                work.Pressed += () =>
                {
                    if (world.CanPerformSagaActivity(run.HeroId, visit))
                    {
                        run.DoActivity(activity);
                        if (run.Time.PlayerPaused)
                        {
                            run.StepOnce();
                        }
                        Close();
                    }
                };
                row.AddChild(work);
            }

            if (PromisedDeparture(visit) is { } quote)
            {
                int hours = (quote.TravelTicks + CampaignWorld.TicksPerHour - 1) / CampaignWorld.TicksPerHour;
                Button depart = HotkeyButtons.Make(Loc.F("약속한 길로 출발 (약 {0}시간)", hours), "map");
                depart.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
                depart.TooltipText = LifeText.FirstLegExpenses(quote);
                depart.Pressed += () =>
                {
                    if (run.StoryVisits().Contains(visit) && PromisedDeparture(visit) is not null)
                    {
                        run.RequestTravel(visit.Region, afterSubmit: () =>
                        {
                            if (run.Time.PlayerPaused)
                                run.StepOnce();
                            Close();
                        });
                    }
                };
                row.AddChild(depart);
            }

            int mapRegion = visit.FromRegion >= 0 ? visit.FromRegion : visit.Region;
            row.AddChild(DestinationActions(run, mapRegion));
        }

        RoadDepartureQuote? PromisedDeparture(SagaVisit visit) =>
            visit.FromRegion >= 0 && visit.ViaRegion < 0 && visit.EarliestDay <= world.Day
                && (!visit.DepartAtNight || world.IsNight)
                && run.Hero is { TravelTo: < 0 } hero && hero.Region == visit.FromRegion
                ? world.QuoteRoadDeparture(hero, visit.Region)
                : null;
    }

    private void BuildFeats(CampaignWorld world, Explorer explorer)
    {
        for (int f = 0; f < world.FeatList.Count; f++)
        {
            FeatDef feat = world.FeatList[f];
            bool earned = explorer.Feats.Contains(f);
            int progress = Math.Min(feat.Count, world.FeatProgress(explorer, feat));
            string mark = earned ? "✓" : $"{progress}/{feat.Count}";
            _rows!.AddChild(Row($"{mark}  {feat.Names.Local()} — {feat.Text.Local()}  (+{feat.Fame})", earned ? UiPalette.GoldHi : progress > 0 ? UiPalette.Cream : UiPalette.Muted));
        }
    }

    private void BuildCodex(CampaignWorld world, Explorer explorer)
    {
        foreach (Site site in world.Sites)
        {
            if (world.LandmarkOf(site) is not { } landmark)
            {
                continue;
            }

            SiteKnowledge known = explorer.Sites[site.Id];
            string continent = world.RegionData(site.Region).Continent is { } c ? ContinentNameOf(world, c) : string.Empty;
            if (known < SiteKnowledge.Rumoured)
            {
                _rows!.AddChild(Row(Loc.F("???, {0} 어딘가, {1}", continent, ExploreText.Category(world.KindOf(site).Category)), UiPalette.Muted));
                continue;
            }

            string where = _run!.RegionName(site.Region);
            string head = $"{ExploreText.Glyph(world.KindOf(site).Category)} {landmark.Names.Local()}, {where}{(landmark.Shard ? Loc.T(", 별 조각") : string.Empty)}";
            var entry = new VBoxContainer();
            _rows!.AddChild(entry);
            entry.AddChild(Row(head, known == SiteKnowledge.Visited ? UiPalette.GoldHi : known == SiteKnowledge.Found ? UiPalette.Jade : UiPalette.Sky));
            string text = known == SiteKnowledge.Rumoured ? Loc.T("소문만 들었다.") : landmark.Text.Local();
            if (known == SiteKnowledge.Visited && landmark.Lore is { } lore)
            {
                text += " " + lore.Local();
            }

            entry.AddChild(Row("    " + text, UiPalette.CreamLo, wrap: true));
            if (explorer.Regions[site.Region] != RegionKnowledge.Unknown)
            {
                entry.AddChild(DestinationActions(_run, site.Region));
            }
        }
    }

    private void BuildCharts(CampaignWorld world, Character hero)
    {
        bool any = false;
        foreach (ItemDef chart in world.ChartsForSale(hero))
        {
            any = true;
            string? why = world.ChartObstacle(hero, chart.Id);
            var line = new HBoxContainer();
            line.AddThemeConstantOverride("separation", 6);
            Label label = Widgets.Text($"{chart.Names.Local()}, {Loc.F("은 {0}", chart.Value)}", TextStyle.Small, Vector2.Zero, new Vector2(PanelWidth - 140, 12), why == "owned" ? UiPalette.Muted : UiPalette.Cream);
            label.TooltipText = chart.Description?.Local() ?? string.Empty;
            label.MouseFilter = MouseFilterEnum.Pass;
            line.AddChild(label);
            Button buy = Widgets.Button(why == "owned" ? Loc.T("가졌다") : Loc.T("산다"), Vector2.Zero, new Vector2(70, 16), primary: why is null, small: true);
            buy.Disabled = why is not null;
            ContentId id = chart.Id;
            string name = chart.Names.Local();
            buy.Pressed += () =>
            {
                _run!.BuyChart(id);
                Notice(Loc.F("{0}을(를) 샀다, 펼쳐 보면 소문이 지도에 오른다", name));
                GameAudio.Play("handleCoins1", -8f, 100);
            };
            line.AddChild(buy);
            _rows!.AddChild(line);
            if (chart.Description is { } description)
            {
                _rows.AddChild(Row("    " + description.Local(), UiPalette.CreamLo, wrap: true));
            }
        }

        if (!any)
        {
            int where = world.LocationOf(hero);
            _rows!.AddChild(Row(where >= 0 && world.RealmOf(where).Development < 2 ? Loc.T("이 고을에는 지도 장수가 없다. 더 큰 고을이나 항구로 가자.") : Loc.T("여기서 파는 지도가 없다."), UiPalette.Muted, wrap: true));
        }
    }

    private void BuildMarks(CampaignWorld world, Character hero, Explorer explorer)
    {
        int here = world.LocationOf(hero);
        if (here >= 0)
        {
            _rows!.AddChild(Row(Loc.F("{0}에 표시를 남긴다:", _run!.RegionName(here)), UiPalette.GoldHi));
            var line = new HBoxContainer();
            line.AddThemeConstantOverride("separation", 4);
            foreach (MapMark mark in Marks)
            {
                MapMark m = mark;
                Button button = Widgets.Button($"{MarkGlyph(m)} {MarkName(m)}", Vector2.Zero, new Vector2(74, 18), small: true);
                button.Pressed += () =>
                {
                    _run!.MarkMap(here, m, MarkName(m));
                    Notice(Loc.F("{0}에 '{1}' 표시를 남겼다", _run.RegionName(here), MarkName(m)));
                };
                line.AddChild(button);
            }

            Button clear = Widgets.Button(Loc.T("지우기"), Vector2.Zero, new Vector2(50, 18), small: true);
            clear.Pressed += () => _run!.MarkMap(here, MapMark.None);
            line.AddChild(clear);
            _rows.AddChild(line);
        }

        if (explorer.Notes.Count == 0)
        {
            _rows!.AddChild(Row(Loc.T("아직 지도에 남긴 표시가 없다."), UiPalette.Muted));
            return;
        }

        foreach (MapNote note in explorer.Notes)
        {
            _rows!.AddChild(Row($"{MarkGlyph(note.Mark)}  {_run!.RegionName(note.Region)}, {note.Note}", UiPalette.Cream));
        }
    }

    /// <summary>The glyph a mark is drawn with on the map.</summary>
    public static string MarkGlyph(MapMark mark) => mark switch
    {
        MapMark.Star => "★",
        MapMark.Danger => "⚠",
        MapMark.Treasure => "◆",
        MapMark.Question => "?",
        MapMark.Home => "⌂",
        MapMark.Flag => "⚑",
        _ => string.Empty,
    };

    public static string MarkName(MapMark mark) => mark switch
    {
        MapMark.Star => Loc.T("눈여겨볼 곳"),
        MapMark.Danger => Loc.T("위험"),
        MapMark.Treasure => Loc.T("보물"),
        MapMark.Question => Loc.T("알아볼 것"),
        MapMark.Home => Loc.T("머물 곳"),
        MapMark.Flag => Loc.T("목표"),
        _ => string.Empty,
    };

    private static string ContinentNameOf(CampaignWorld world, ContentId id)
    {
        for (int i = 0; i < world.ContinentDefs.Count; i++)
        {
            if (world.ContinentDefs[i].Id == id)
            {
                return world.ContinentDefs[i].Names.Local();
            }
        }

        return "?";
    }

    private static Label Row(string text, Color color, bool wrap = false)
    {
        Label label = Widgets.Text(text, TextStyle.Small, Vector2.Zero, new Vector2(PanelWidth - 36, 12), color);
        label.CustomMinimumSize = new Vector2(PanelWidth - 36, 12);
        if (wrap)
        {
            label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        }
        else
        {
            label.ClipText = true;
        }

        return label;
    }
}
