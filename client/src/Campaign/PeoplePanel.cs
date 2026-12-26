using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// The book of people and talk: the rumours going round where one stands, the conversations people have had lately,
/// the people in this place with what they are after and what they remember, and the relations of one person drawn as
/// a web (spouse, sworn kin, lovers, friends, rivals, nemeses) with the reasons behind every feeling. Clicking a name
/// turns the web to that person. 1–6 turn the pages, W/S scroll, Esc or I closes.
/// </summary>
public partial class PeoplePanel : Control
{
    private const int PanelWidth = 580;
    private const int PanelHeight = 312;
    private const int GraphSize = 190;
    private const int RelationsPage = 3;

    private HBoxContainer? _tabs;
    private CampaignRun? _run;
    private Panel? _book;
    private Label? _summary;
    private ScrollContainer? _scroll;
    private VBoxContainer? _rows;
    private LineEdit? _filter;
    private Button? _chronicleBack;
    private Action? _returnToChronicle;
    private RelationWeb? _web;
    private int _page;
    private int _focus = -1;
    private int _builtTick = -1;

    public override void _Ready()
    {
        Size = new Vector2(640, 360);
        MouseFilter = MouseFilterEnum.Ignore;
        _book = Widgets.Panel("panel_title", new Vector2((640 - PanelWidth) / 2f, (360 - PanelHeight) / 2f - 8), new Vector2(PanelWidth, PanelHeight));
        _book.MouseFilter = MouseFilterEnum.Stop;
        AddChild(_book);
        Label title = Widgets.Text(Loc.T("인연과 소문"), TextStyle.Heading, new Vector2(12, 7), new Vector2(200, 16), UiPalette.GoldHi);
        _book.AddChild(title);
        _summary = Widgets.Text(string.Empty, TextStyle.Small, new Vector2(12, 38), new Vector2(PanelWidth - 24, 12), UiPalette.CreamLo);
        _summary.ClipText = true;
        _book.AddChild(_summary);
        string[] names = { Loc.T("소문"), Loc.T("대화"), Loc.T("이곳 사람들"), Loc.T("관계도"), Loc.T("길잡이"), Loc.T("가족") };
        _tabs = PanelChrome.TabStrip(names.Select((n, i) => $"{i + 1} {n}").ToList(), PanelWidth - 26, 7, page =>
        {
            GameAudio.Play("bookFlip1", -10f, 60);
            Turn(page);
        });
        _tabs.Position = new Vector2(Math.Max(_tabs.Position.X, title.Position.X + title.GetMinimumSize().X + 8f), _tabs.Position.Y);
        _book.AddChild(_tabs);
        _book.AddChild(new ColorRect { Position = new Vector2(10, 30), Size = new Vector2(PanelWidth - 20, 1), Color = new Color(UiPalette.Line, 0.6f), MouseFilter = MouseFilterEnum.Ignore });

        _scroll = new ScrollContainer { Position = new Vector2(10, 54), Size = new Vector2(PanelWidth - 20, PanelHeight - 90), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _book.AddChild(_scroll);
        Widgets.StyleVerticalScroll(_scroll);
        _rows = new VBoxContainer { CustomMinimumSize = new Vector2(PanelWidth - 32, 0) };
        _rows.AddThemeConstantOverride("separation", 2);
        _scroll.AddChild(_rows);
        _web = new RelationWeb { Position = new Vector2(10, 54), Size = new Vector2(GraphSize, GraphSize), MouseFilter = MouseFilterEnum.Ignore };
        _web.Visible = false;
        _book.AddChild(_web);
        _filter = PanelChrome.FilterField(PanelWidth, PanelHeight, () => PanelChrome.FilterRows(_rows!, _filter?.Text));
        _book.AddChild(_filter);
        _chronicleBack = Widgets.Button(Loc.T("연대기로 돌아가기"), new Vector2(10, PanelHeight - 24), new Vector2(138, 18), small: true);
        _chronicleBack.Pressed += () =>
        {
            Action? returnToRecord = _returnToChronicle;
            Close();
            returnToRecord?.Invoke();
        };
        _book.AddChild(_chronicleBack);
        _book.AddChild(PanelChrome.CloseButton(PanelWidth, "I / Esc", Close));
        PanelChrome.MakeDraggable(_book, "people");
        _book.Visible = false;
    }

    public bool BookOpen => _book is { Visible: true };
    private int _focusedRumour = -1;

    public void Open(CampaignRun run) => Open(run, prepare: null);

    public bool OpenRelations(CampaignRun run, int person, Action? returnToRecord = null)
    {
        if (run.World.CharacterById(person) is null)
        {
            return false;
        }

        StopRoadAdvice();
        PauseRoadWaitOnLeave();
        Open(run, prepare: () =>
        {
            _page = RelationsPage;
            _focus = person;
            _returnToChronicle = returnToRecord;
            _filter!.Text = string.Empty;
        });
        _scroll!.SetDeferred(ScrollContainer.PropertyName.ScrollVertical, 0);
        return true;
    }

    private void Open(CampaignRun run, Action? prepare)
    {
        if (_run != run)
        {
            ResetActorView();
        }
        _run = run ?? throw new ArgumentNullException(nameof(run));
        if (_focus < 0 || run.World.CharacterById(_focus) is not { IsAlive: true })
        {
            _focus = Self(run)?.Id ?? -1;
        }

        _returnToChronicle = null;
        prepare?.Invoke();
        _chronicleBack!.Visible = _returnToChronicle is not null;
        _book!.Visible = true;
        UiFx.PopIn(_book);
        GameAudio.Play("bookFlip2", -12f, 150);
        Rebuild();
    }

    public void Close()
    {
        StopRoadAdvice();
        PauseRoadWaitOnLeave();
        _returnToChronicle = null;
        _focusedRumour = -1;
        _book!.Visible = false;
    }

    internal void ResetActorView()
    {
        _focus = -1;
        _focusedRumour = -1;
        _pinnedRoad = null;
        _queuedRoad = null;
        _queuedDestination = -1;
        _roadArrival = -1;
        _unreachableRoadStop = -1;
        _roadRestChoice = null;
        ClearMapRoadDestination();
        _builtPinnedFamilyVisit = null;
        _expandedRoad = null;
        _familyLessonTick = -1;
        _familyHistoryChild = -1;
        _rememberedChildrenOpen = false;
        _familySuccessorTick = -1;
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
            case Key.Escape or Key.I:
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

    public override void _Process(double delta)
    {
        UpdatePinnedRoad();
        UpdateRoadAdvice();
        if (!BookOpen || _run is not { } run)
        {
            return;
        }

        bool roadPage = _page == RoadPage;
        bool waitingForRoad = roadPage && (run.RoadEbbDestination is not null || run.SeasonalRoadDestination is not null);
        // Keep the active wait buttons in place while the countdown changes.
        bool hourChanged = _builtTick < 0 || run.World.Tick / CampaignWorld.TicksPerHour != _builtTick / CampaignWorld.TicksPerHour;
        bool familyVisitChanged = roadPage && (PinnedFamilyVisitChanged(run)
            || _mapRoadVisitPerson >= 0 && (FamilyVisitTown(run) != _builtFamilyVisitTown || Here(run) != _builtFamilyVisitOrigin));
        bool roadNewsChanged = roadPage && run.Hero is { IsAlive: true, TravelTo: >= 0 } traveler
            && run.World.ExplorerOf(traveler.Id) is { } explorer && explorer.JournalRevision != _builtRoadJournalRevision;
        bool roadWaitChanged = roadPage && (_builtEbbDestination != run.RoadEbbDestination
            || _builtReadyEbbDestination != run.ReadyRoadEbbDestination
            || _builtSeasonalDestination != run.SeasonalRoadDestination
            || _builtReadySeasonalDestination != run.ReadySeasonalRoadDestination
            || _builtRoadSleeping != run.Sleeping
            || waitingForRoad && _builtRoadWaitPaused != run.Time.PlayerPaused);
        bool familyActionSettled = _page == FamilyPage && (_familyLessonTick >= 0 && _familyLessonTick != run.World.Tick
            || _familySuccessorTick >= 0 && _familySuccessorTick != run.World.Tick);
        if (hourChanged && !waitingForRoad || roadWaitChanged || familyActionSettled || familyVisitChanged || roadNewsChanged)
        {
            Rebuild();
        }
        if (roadPage)
        {
            UpdateRoadWaitCountdown();
        }
    }

    /// <summary>Whose eyes the book looks through: the hero, or the ruler of the court one plays.</summary>
    private static Character? Self(CampaignRun run) =>
        run.Hero ?? (run.ViewFaction >= 0 ? run.World.RulerOf(run.ViewFaction) : null);

    /// <summary>Where one stands: the hero's place, or the court's seat.</summary>
    private static int Here(CampaignRun run)
    {
        if (run.Hero is { } hero)
        {
            return run.World.LocationOf(hero);
        }

        return run.ViewFaction >= 0 ? run.World.CapitalOf(run.ViewFaction) : -1;
    }

    private bool PageAvailable(int page) => page is not (0 or 2)
        || _run is { } run && (run.Hero is { } hero
            ? run.InFields?.Invoke() != true && run.StationaryTownOf(hero) >= 0 : Here(run) >= 0);

    private void Turn(int page)
    {
        if (!PageAvailable(page)) return;
        if (_page != page)
        {
            StopRoadAdvice();
            PauseRoadWaitOnLeave();
        }

        _page = Math.Clamp(page, 0, FamilyPage);
        _focusedRumour = -1;
        _scroll!.ScrollVertical = 0;
        Rebuild();
    }

    private void FocusOn(int person)
    {
        _focus = person;
        Turn(RelationsPage);
    }

    private void Rebuild()
    {
        int scroll = _scroll?.ScrollVertical ?? 0;
        BuildRows();
        if (_rows is not null)
        {
            PanelChrome.FilterRows(_rows, _filter?.Text);
        }
        _scroll?.SetDeferred(ScrollContainer.PropertyName.ScrollVertical, scroll);
    }

    private void BuildRows()
    {
        if (_run is null || _rows is null)
        {
            return;
        }

        _builtTick = _run.World.Tick;
        _builtEbbDestination = _run.RoadEbbDestination;
        _builtReadyEbbDestination = _run.ReadyRoadEbbDestination;
        _builtSeasonalDestination = _run.SeasonalRoadDestination;
        _builtReadySeasonalDestination = _run.ReadySeasonalRoadDestination;
        _builtRoadWaitPaused = _run.Time.PlayerPaused;
        _builtRoadSleeping = _run.Sleeping;
        _roadWaitCountdown = null;
        foreach (Node child in _rows.GetChildren())
        {
            _rows.RemoveChild(child);
            child.QueueFree();
        }

        for (int page = 0; page < _tabs!.GetChildCount(); page++)
        {
            _tabs.GetChild<Control>(page).Visible = PageAvailable(page);
        }
        if (!PageAvailable(_page)) _page = RelationsPage;
        PanelChrome.PaintTabs(_tabs, _page);

        CampaignWorld world = _run.World;
        int here = Here(_run);
        bool web = _page == RelationsPage;
        _web!.Visible = web;
        _scroll!.Position = new Vector2(web ? 14 + GraphSize : 10, 54);
        _scroll.Size = new Vector2(web ? PanelWidth - GraphSize - 24 : PanelWidth - 20, PanelHeight - 80);
        _rows.CustomMinimumSize = new Vector2(_scroll.Size.X - 12, 0);
        if (_page == FamilyPage)
        {
            BuildFamily(_run);
            return;
        }

        if (_page == RoadPage)
        {
            BuildRoadLeads(_run, here);
            return;
        }

        int roads = 0;
        int aims = 0;
        foreach (Character person in world.People)
        {
            if (person.IsAlive && world.AimOf(person) is { } aim)
            {
                aims++;
                if (aim.Kind is not (AimKind.Duty or AimKind.Rank))
                {
                    roads++;
                }
            }
        }

        _summary!.Text = Loc.F("{0}, 뜻을 품은 이 {1}, 길 위에 {2}, 떠도는 소문 {3}, 오간 대화 {4}",
            _run.RegionName(here), aims, roads, world.Rumours.Count, world.Talks.Count);
        switch (_page)
        {
            case 0:
                BuildRumours(world, here);
                break;
            case 1:
                BuildTalks(world, here);
                break;
            case 2:
                BuildPeople(world, here);
                break;
            default:
                BuildWeb(world);
                break;
        }
    }

    private void BuildRumours(CampaignWorld world, int here)
    {
        if (here < 0)
        {
            Add(Loc.T("들판 한가운데서는 소문이 들리지 않는다."), UiPalette.Muted);
            return;
        }

        CampaignRun run = _run!;
        List<Rumour> heard = world.RumoursHeardAt(here, 40);
        Character? hero = run.Hero;
        Rumour? focused = _focusedRumour < 0 || hero is null ? null
            : world.Rumours.FirstOrDefault(rumour => rumour.Id == _focusedRumour && run.CanReadRumour(rumour, hero, here));
        if (focused is not null)
        {
            heard = [focused];
            Button all = HotkeyButtons.Make(Loc.T("소문 목록으로"));
            all.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            all.Pressed += () => Turn(0);
            _rows!.AddChild(all);
        }
        if (focused is null && hero is not null)
            AddRumourNotebook(run, here, heard);

        if (heard.Count == 0 && run.RumourNotes.Count == 0)
        {
            Add(Loc.T("요즘 이 고을은 조용하다. 주막에 들러 귀를 기울여 보자."), UiPalette.Muted);
        }
        else if (hero is not null && focused is null && heard.Any(rumour => rumour.Region != here))
        {
            Add(Loc.T("소문이 처음 나온 고을에 가면 증언을 대조할 수 있다."), UiPalette.Muted);
        }

        var routes = hero is not null && heard.Any(rumour => world.HasTown(rumour.Region) && world.CanFollowRumour(hero, rumour, run.RumourNoteOf(rumour.Id)))
            ? world.KnownRoadTravelTicks(hero) : Array.Empty<int>();
        foreach (Rumour rumour in heard)
        {
            int account = run.RumourAccountRegion(rumour, here);
            int hops = world.Hops(rumour.Region, account);
            string from = hops <= 0 ? Loc.T("이 고을 일") : Loc.F("{0}에서 {1}고을 건너 온 말", _run!.RegionName(rumour.Region), hops);
            Color color = rumour.Kind switch
            {
                RumourKind.Victory or RumourKind.Conquest or RumourKind.Glory or RumourKind.Legend => UiPalette.GoldHi,
                RumourKind.Fell or RumourKind.Death or RumourKind.Feud or RumourKind.Duel => UiPalette.Vermilion,
                RumourKind.Wed or RumourKind.Sworn => UiPalette.Plum,
                RumourKind.Stranger or RumourKind.Landfall or RumourKind.Wandered => UiPalette.Sky,
                _ => UiPalette.Cream,
            };
            if (account != here)
                from = Loc.F("{0}에서 들은 말", run.RegionName(account));
            Add($"「{SoulText.RumourAt(run, rumour, account)}」", color, wrap: true);
            Add($"    {_run!.Clock(rumour.Day * CampaignWorld.TicksPerDay)}, {from}", UiPalette.Muted);
            if (hero is not null)
            {
                AddRumourInquiry(world, hero, rumour, here);
                if (world.HasTown(rumour.Region) && world.CanFollowRumour(hero, rumour, run.RumourNoteOf(rumour.Id))
                    && ((uint)rumour.Region < (uint)routes.Count && routes[rumour.Region] < int.MaxValue
                        || HasSeasonalDeparture(_run!, hero, rumour.Region)))
                    AddFollowRumourButton(world, hero, rumour);
                AddRumourNoteAction(run, hero, rumour);
            }
        }

        if (focused is null && hero is not null && world.SoulOf(hero.Id) is { } soul)
        {
            var active = heard.Select(r => r.Id).Concat(run.RumourNotes.Select(note => note.Rumour)).ToHashSet();
            Memory[] reports = soul.Memories.AsEnumerable().Reverse()
                .Where(m => CampaignWorld.IsRumourReport(m.Kind) && !active.Contains(m.Value))
                .DistinctBy(m => m.Value).Take(5).ToArray();
            if (reports.Length > 0)
            {
                Add(Loc.T("내 조사 기록"), UiPalette.GoldHi);
                foreach (Memory report in reports)
                {
                    Add(Loc.F("{0}, {1}", run.RegionName(report.Region), RumourFinding(report)), UiPalette.Cream, wrap: true);
                }
            }
        }
    }

    private void AddRumourNotebook(CampaignRun run, int here, List<Rumour> heard)
    {
        if (run.RumourNotes.Count == 0)
            return;

        Add(Loc.T("수첩에 적은 소문"), UiPalette.GoldHi);
        foreach (SavedRumourNote note in run.RumourNotes)
        {
            if (run.World.Rumours.FirstOrDefault(rumour => rumour.Id == note.Rumour) is not { } rumour)
                continue;

            int account = run.RumourAccountRegion(rumour, here);
            Add(SoulText.RumourAt(run, rumour, account), UiPalette.Cream, wrap: true);
            Button button = HotkeyButtons.Make(Loc.F("{0}에서 들은 기록 보기", run.RegionName(note.HeardAt)), "scroll");
            button.Name = $"OpenRumourNote{note.Rumour}";
            button.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            button.Pressed += () => OpenRumourDossier(run, note.Rumour);
            _rows!.AddChild(button);
            heard.Remove(rumour);
        }
    }

    private void AddRumourNoteAction(CampaignRun run, Character hero, Rumour rumour)
    {
        bool noted = run.RumourNoteOf(rumour.Id).HasValue;
        if (!noted && !new SavedRumourNote(rumour.Id, run.StationaryTownOf(hero)).Fits(run.World, hero, rumour))
            return;

        Button button = HotkeyButtons.Make(noted ? Loc.T("수첩에서 지우기") : Loc.T("수첩에 적기"));
        button.Name = $"NoteRumour{rumour.Id}";
        button.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        if (!noted && run.RumourNotes.Count >= SavedRumourNote.Limit)
        {
            button.Disabled = true;
            button.TooltipText = Loc.T("수첩이 가득 찼습니다. 적어 둔 소문을 하나 지우세요.");
        }
        button.Pressed += () =>
        {
            if (noted)
                run.RemoveRumourNote(rumour.Id);
            else
                run.NoteRumour(rumour);

            if (_focusedRumour == rumour.Id && !run.CanReadRumour(rumour, hero, run.StationaryTownOf(hero)))
                _focusedRumour = -1;
            Rebuild();
        };
        _rows!.AddChild(button);
    }

    private void AddFollowRumourButton(CampaignWorld world, Character hero, Rumour rumour)
    {
        CampaignRun run = _run!;
        var lead = CampaignWorld.RumourSourceLead(rumour);
        Button follow = HotkeyButtons.Make(Loc.F("{0}로 가는 길 찾기", run.RegionName(rumour.Region)), "map");
        follow.Name = $"FollowRumour{rumour.Id}";
        follow.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        follow.Pressed += () =>
        {
            if (_run != run || !BookOpen || _page != 0 || run.Hero != hero || !world.CanFollowRumour(hero, rumour, run.RumourNoteOf(rumour.Id))
                || !OpenRoadDestination(run, rumour.Region,
                    reason: Loc.F("소문 확인, {0}", SoulText.RumourAt(run, rumour, run.RumourAccountRegion(rumour, world.LocationOf(hero)))), rumour: lead))
                Rebuild();
        };
        _rows!.AddChild(follow);
    }

    internal bool OpenRumourDossier(CampaignRun run, int id)
    {
        if (run.Hero is not { IsAlive: true } hero || run.InFields?.Invoke() == true
            || run.World.Rumours.FirstOrDefault(rumour => rumour.Id == id) is not { } rumour)
            return false;

        int here = run.StationaryTownOf(hero);
        if (here < 0 || !run.CanReadRumour(rumour, hero, here))
            return false;

        Open(run, prepare: () =>
        {
            _page = 0;
            _focusedRumour = id;
            _filter!.Text = string.Empty;
        });
        _scroll!.SetDeferred(ScrollContainer.PropertyName.ScrollVertical, 0);
        return true;
    }

    private void AddRumourInquiry(CampaignWorld world, Character hero, Rumour rumour, int here)
    {
        if (rumour.Kind == RumourKind.SharedMemorial && rumour.Subject == hero.Id)
        {
            Add(Loc.T("내가 지낸 위령제다"), UiPalette.Muted);
            return;
        }

        Memory? report = world.RumourReportOf(hero.Id, rumour.Id);
        if (report is { } documented)
        {
            Add(RumourFinding(documented), UiPalette.Jade, wrap: true);
        }

        var row = new HBoxContainer();
        if (report is null && here == rumour.Region)
        {
            row.AddChild(InquiryButton(world, hero, rumour, RumourInquiryAction.Investigate,
                Loc.T("증언을 대조한다"), Loc.F("은 {0}, {1}시간", CampaignWorld.RumourInquiryFee, CampaignWorld.RumourInquiryHours)));
        }
        else if (report is { Kind: MemoryKind.RumourFabricated } proof && (here == rumour.Region || here == proof.Region))
        {
            row.AddChild(InquiryButton(world, hero, rumour, RumourInquiryAction.CorrectQuietly, Loc.T("조용히 정정한다"),
                Loc.T("증거를 공개해 소문의 확산을 막는다. 증언에 나온 이름은 숨긴다.")));
            if (proof.Other >= 0)
            {
                row.AddChild(InquiryButton(world, hero, rumour, RumourInquiryAction.NamePlanter, Loc.T("꾸민 이를 공개한다"),
                    Loc.T("소문을 정정하고 꾸민 이의 이름을 밝힌다. 그 사람과 조정의 반발을 살 수 있다.")));
            }
        }

        if (row.GetChildCount() > 0)
        {
            _rows!.AddChild(row);
        }
        else
        {
            row.Free();
        }

        if (world.CanSeekRumourWitness(hero, rumour))
            AddRumourWitnesses(world, hero, rumour, here);
    }

    private static string RumourWitnessOpenness(int trust) => trust switch
    {
        >= 4 => Loc.T("주민들이 말을 잘 해 줌"),
        < 0 => Loc.T("주민들이 말을 아낌"),
        _ => Loc.T("평판 보통"),
    };

    private void AddRumourWitnesses(CampaignWorld world, Character hero, Rumour rumour, int here)
    {
        CampaignRun run = _run!;
        int[] towns = rumour.Regions.Where(town => world.IsRumourWitnessTown(rumour, town)).ToArray();
        if (towns.Length == 0)
            return;

        var roads = world.KnownRoadTravelTicks(hero);
        var options = towns.Where(town => town == here
            || (uint)town < (uint)roads.Count && roads[town] != int.MaxValue
                && world.RoadDeadlineMargin(CampaignWorld.RumourWitnessLead(rumour, town), roads[town]) is > 0
            || world.TravelObstacle(hero, town) == "seasonal_crossing"
                && world.ForecastSeasonalDeparture(hero, town) is int departure
                && world.EstimateRoadLegTicks(hero, here, town, departure) is int crossing
                && world.RoadDeadlineMargin(CampaignWorld.RumourWitnessLead(rumour, town),
                    departure - world.Tick + crossing) is > 0)
            .OrderBy(town => town == here ? 0 : 1)
            .ThenByDescending(town => world.RumourWitnessTrust(hero, town))
            .ThenBy(town => (uint)town < (uint)roads.Count ? roads[town] : int.MaxValue)
            .ThenBy(town => town).ToArray();
        if (options.Length == 0)
            return;

        Add(Loc.T("다른 고을에도 말이 돌았다. 한 곳에서 따로 증언을 들을 수 있다."), UiPalette.CreamLo, wrap: true);
        foreach (int town in options)
        {
            int trust = world.RumourWitnessTrust(hero, town);
            string name = run.RegionName(town);
            string openness = RumourWitnessOpenness(trust);
            Button button;
            if (town == here)
            {
                button = InquiryButton(world, hero, rumour, RumourInquiryAction.CheckWitness,
                    Loc.T("이곳에서 따로 증언 듣기"), Loc.F("은 {0}, {1}시간", CampaignWorld.RumourInquiryFee, CampaignWorld.RumourInquiryHours),
                    town);
                button.Name = $"CheckRumourWitness{rumour.Id}";
            }
            else
            {
                button = HotkeyButtons.Make(Loc.F("{0}의 증언을 들으러 가기", name), "map");
                button.Name = $"FollowRumourWitness{rumour.Id}Town{town}";
                button.Pressed += () =>
                {
                    if (_run != run || !BookOpen || _page != 0 || run.Hero != hero
                        || !world.CanFollowRumourLead(hero, rumour, town)
                        || !OpenRoadDestination(run, town, reason: Loc.F("다른 증언 확인, {0}", name),
                            rumour: CampaignWorld.RumourWitnessLead(rumour, town)))
                        Rebuild();
                };
            }

            var option = new HBoxContainer();
            option.AddChild(button);
            option.AddChild(new Label { Text = openness, Modulate = UiPalette.CreamLo });
            _rows!.AddChild(option);
        }
    }

    private Button InquiryButton(CampaignWorld world, Character hero, Rumour rumour, RumourInquiryAction action, string label, string hint,
        int witnessRegion = -1)
    {
        string? obstacle = world.RumourInquiryObstacle(hero, rumour, action);
        var button = Widgets.Button(label, Vector2.Zero, new Vector2(138, 16), small: true);
        button.Disabled = obstacle is not null;
        button.TooltipText = obstacle switch
        {
            null => hint,
            "rumour_own" => Loc.T("내가 퍼뜨린 소문이다"),
            "rumour_time" => Loc.T("증언을 대조할 시간이 부족하다"),
            _ => HeroScreen.ObstacleText(obstacle),
        };
        button.Pressed += () =>
        {
            _run!.InquireRumour(rumour.Id, action, witnessRegion);
            _run.StepOnce();
            _builtTick = -1;
        };
        return button;
    }

    private string RumourFinding(Memory report) => report.Kind switch
    {
        MemoryKind.RumourCorroborated => Loc.T("현지 증언이 소문의 바탕이 된 일을 뒷받침한다."),
        MemoryKind.RumourFabricated when report.Other >= 0 => Loc.F("꾸며진 소문이다. 증거는 {0}의 이름을 가리킨다.", _run!.PersonName(report.Other)),
        MemoryKind.RumourFabricated => Loc.T("소문이 꾸며졌다는 증거를 찾았다."),
        MemoryKind.RumourCorrected => Loc.T("증거를 내어 소문을 조용히 정정했다."),
        MemoryKind.RumourNamed => Loc.F("꾸민 이로 {0}의 이름을 공개했다.", _run!.PersonName(report.Other)),
        _ => Loc.T("전언이 엇갈려 결론을 낼 증거가 부족하다."),
    };

    private void BuildTalks(CampaignWorld world, int here)
    {
        var shown = new List<Conversation>();
        if (_focus >= 0)
        {
            shown.AddRange(world.TalksOf(_focus, 6));
        }

        for (int i = world.Talks.Count - 1; i >= 0 && shown.Count < 24; i--)
        {
            Conversation talk = world.Talks[i];
            if (here >= 0 && world.Hops(talk.Region, here) is >= 0 and <= 2 && !shown.Contains(talk))
            {
                shown.Add(talk);
            }
        }

        var remarks = new List<Remark>();
        for (int i = world.Remarks.Count - 1; i >= 0 && remarks.Count < 8; i--)
        {
            Remark remark = world.Remarks[i];
            if (remark.Person == _focus || (here >= 0 && remark.Region >= 0 && world.Hops(remark.Region, here) is >= 0 and <= 2))
            {
                remarks.Add(remark);
            }
        }

        if (remarks.Count > 0)
        {
            Add(Loc.T("들려온 한마디"), UiPalette.GoldHi);
            foreach (Remark remark in remarks)
            {
                Add($"    {_run!.Clock(remark.Day * CampaignWorld.TicksPerDay)}  {SoulText.Remark(_run, remark)}", UiPalette.Cream, wrap: true);
            }
        }

        if (shown.Count == 0)
        {
            if (remarks.Count == 0)
            {
                Add(Loc.T("가까이서 오간 이야기가 아직 없다."), UiPalette.Muted);
            }

            return;
        }

        foreach (Conversation talk in shown)
        {
            TalkDef def = world.TalkList[talk.Talk];
            var head = new HBoxContainer();
            head.AddThemeConstantOverride("separation", 6);
            head.AddChild(Widgets.Text($"{_run!.Clock(talk.Day * CampaignWorld.TicksPerDay)}, {_run.RegionName(talk.Region)}, {SoulText.Tone(def.Tone)}", TextStyle.Small, Vector2.Zero, new Vector2(230, 12), ToneColor(def.Tone)));
            head.AddChild(NameButton(talk.A));
            head.AddChild(NameButton(talk.B));
            _rows!.AddChild(head);
            foreach (string line in SoulText.Talk(_run, talk))
            {
                Add("    " + line, UiPalette.Cream, wrap: true);
            }
        }
    }

    private void BuildPeople(CampaignWorld world, int here)
    {
        if (here < 0)
        {
            Add(Loc.T("곁에 아무도 없다."), UiPalette.Muted);
            return;
        }

        Character? self = Self(_run!);
        int count = 0;
        foreach (Character person in world.People)
        {
            if (!person.IsAlive || world.LocationOf(person) != here || !person.IsAdultAt(world.Day, world.DaysPerYear) || count >= 40)
            {
                continue;
            }

            count++;
            var head = new HBoxContainer();
            head.AddThemeConstantOverride("separation", 6);
            head.AddChild(NameButton(person.Id));
            string standing = $"{PeopleText.Post(person.Post)}, {PeopleText.Traits(person)}";
            string nature = SoulText.Nature(world, person);
            if (nature.Length > 0)
            {
                standing += $", {nature}";
            }

            if (self is not null && self.Id != person.Id)
            {
                BondKind bond = world.BondOf(self, person);
                int opinion = world.OpinionOf(self, person);
                standing += Loc.F(", 나의 호감 {0}", Signed(opinion));
                if (bond != BondKind.None)
                {
                    standing += $", {SoulText.Bond(bond)}";
                }
            }

            Army? mine = _run!.MyArmyAt(here);
            Army? riding = world.OfficerArmyOf(person);
            bool callable = mine is not null && world.OfficerObstacle(mine, person) is null;
            bool mineOfficer = mine is not null && riding?.Id == mine.Id;
            head.AddChild(Widgets.Text(standing, TextStyle.Small, Vector2.Zero, new Vector2(_rows!.CustomMinimumSize.X - (callable || mineOfficer ? 200 : 120), 12), UiPalette.CreamLo));
            if (callable || mineOfficer)
            {
                int armyId = mine!.Id;
                int personId = person.Id;
                Button call = Widgets.Button(mineOfficer ? Loc.T("돌려보내기") : Loc.T("부관으로 부르기"), Vector2.Zero, new Vector2(80, 16), primary: callable, small: true);
                call.Pressed += () =>
                {
                    _run.CallOfficer(armyId, personId, dismiss: mineOfficer);
                    GameAudio.Play(mineOfficer ? "bookFlip2" : "drawKnife1", -10f, 100);
                    _builtTick = -1;
                };
                head.AddChild(call);
            }

            _rows.AddChild(head);
            if (riding is not null)
            {
                Add("    " + Loc.F("부관: {0} 휘하에서 출전 중", _run.PersonName(riding.General)), UiPalette.Gold);
            }

            string aim = SoulText.Aim(_run!, person);
            if (aim.Length > 0)
            {
                Add("    " + aim, UiPalette.Jade);
            }

            if (_run.Hero is { } hero)
            {
                AddPilgrimSupport(world, hero, person);
                if (SoulText.PledgeGreeting(_run, person.Id, hero.Id) is { } pledge)
                    Add("    “" + pledge + "”", UiPalette.GoldHi, wrap: true);
                AddSiblingReunion(world, hero, person);
            }

            string habit = SoulText.Habit(world, person);
            if (habit.Length > 0)
            {
                Add("    " + habit, UiPalette.CreamLo, wrap: true);
            }

            if (VisibleMemories(world, person, self).Select(m => (Memory?)m).FirstOrDefault() is { } last)
            {
                Add("    " + Loc.F("기억: {0}", SoulText.Memory(_run!, last)), UiPalette.Muted);
            }
        }

        if (count == 0)
        {
            Add(Loc.T("이곳에는 이름난 이가 없다."), UiPalette.Muted);
        }
    }

    private void AddSiblingReunion(CampaignWorld world, Character hero, Character person)
    {
        if (world.SharedSiblingLesson(hero, person) is { Reunion: not SiblingReunionChoice.None } latest)
        {
            Add("    " + SoulText.SiblingReunionResult(latest.Reunion), UiPalette.Muted, wrap: true);
        }

        foreach (ChildhoodEpisode lesson in world.RevisitableSiblingLessons(hero, person))
            AddSiblingLessonActions(world, hero, person, lesson);
    }

    private void AddSiblingLessonActions(CampaignWorld world, Character hero, Character person, ChildhoodEpisode lesson)
    {
        Add("    " + SoulText.SiblingLessonGreeting(world, person, hero, lesson), UiPalette.CreamLo, wrap: true);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        if (lesson.Reunion == SiblingReunionChoice.None)
            AddChoice(Loc.T("그날 이야기 나누기"), SiblingReunionChoice.Remember,
                Loc.F("{0}시간, 서로의 관계 +{1}", CampaignWorld.SiblingReunionHours, 6));
        if (world.CanContinueSiblingWork(hero, person, lesson))
            AddChoice(SoulText.SiblingWorkAction(lesson.Example), SiblingReunionChoice.WorkTogether,
                SiblingWorkTooltip(world, lesson));
        if (world.CanSeekSiblingCounsel(hero, person, lesson))
            AddChoice(Loc.T("요즘 마음에 걸리는 일 말하기"), SiblingReunionChoice.SeekCounsel,
                Loc.F("{0}시간, 서로의 관계 +{1}\n스트레스가 {2} 이상인 사람은 {3} 감소", CampaignWorld.SiblingReunionHours,
                    CampaignWorld.SiblingCounselRegard, CampaignWorld.SiblingCounselStressThreshold, CampaignWorld.SiblingCounselStressRelief));
        _rows!.AddChild(row);

        void AddChoice(string text, SiblingReunionChoice choice, string tooltip)
        {
            Button button = HotkeyButtons.Make(text);
            button.Name = choice switch
            {
                SiblingReunionChoice.Remember => "RememberSiblingLesson",
                SiblingReunionChoice.SeekCounsel => "SeekSiblingCounsel",
                _ => "ContinueSiblingWork",
            };
            button.TooltipText = tooltip;
            button.Pressed += () =>
            {
                CampaignRun run = _run!;
                run.RevisitSiblingLesson(person.Id, lesson, choice);
                run.StepOnce();
                if (run.FamilyVisit is { } visit && visit.Hero == hero.Id && visit.Person == person.Id
                    && world.ChildhoodOf(lesson.Child).Contains(lesson with { Reunion = choice }))
                    run.FamilyVisit = null;
                _builtTick = -1;
            };
            row.AddChild(button);
        }
    }

    private string SiblingWorkTooltip(CampaignWorld world, ChildhoodEpisode lesson)
    {
        string cost = Loc.F("{0}시간, 서로의 관계 +{1}, 가문 명성 +1", CampaignWorld.SiblingReunionHours, 2);
        string name = _run!.PersonName(lesson.Child);
        int skill = world.ChildhoodPracticeSkill(lesson.Example);
        if (skill >= 0)
            return cost + "\n" + Loc.F("{0}: {1} 숙련 +{2}", name, world.SkillList[skill].Names.Local(), CampaignWorld.SiblingWorkPractice);
        if (lesson.Example == ChildhoodExample.Relief && world.CharacterById(lesson.Child) is { } learner
            && learner.Governance < Character.MaxAbility)
            return cost + "\n" + Loc.F("{0}: 정무 +{1}", name, CampaignWorld.SiblingWorkGovernance);
        return cost;
    }

    private void AddPilgrimSupport(CampaignWorld world, Character hero, Character person)
    {
        int shrine = world.PilgrimDestination(person);
        if (shrine < 0 || shrine == world.LocationOf(person))
        {
            return;
        }

        string? obstacle = world.SupportPilgrimObstacle(hero, person);
        string label = obstacle == "pilgrim_sponsored"
            ? Loc.T("순례 여비를 이미 받았다")
            : Loc.F("{0} 순례 여비 보태기, 은 {1}, {2}시간",
                _run!.RegionName(shrine), CampaignWorld.PilgrimSupportSilver, CampaignWorld.PilgrimSupportHours);
        Button support = HotkeyButtons.Make(label);
        support.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        support.Disabled = obstacle is not null;
        support.TooltipText = obstacle switch
        {
            null => Loc.T("순례를 마치면 이 도움을 기억한다. 조정에 이름을 보증하는 일은 순례자가 결정한다."),
            "pilgrim_refused" => Loc.T("지금은 당신의 도움을 받으려 하지 않는다."),
            "there" => Loc.T("길을 떠나기 전에 같은 고을에서 만나야 한다."),
            _ => LifeText.Obstacle(obstacle),
        };
        support.Pressed += () => _run!.SupportPilgrim(person.Id);
        _rows!.AddChild(support);
    }

    private void BuildWeb(CampaignWorld world)
    {
        if (world.CharacterById(_focus) is not { } focus)
        {
            _web!.SetWeb(null, Array.Empty<(Character, BondKind, int)>(), _run!);
            Add(Loc.T("볼 사람을 고르자. 다른 쪽에서 이름을 누르면 그 사람의 관계도가 열린다."), UiPalette.Muted, wrap: true);
            return;
        }

        List<(Character Other, BondKind Bond, int Opinion)> bonds = world.BondsOf(focus, 12);
        _web!.SetWeb(focus, bonds, _run!);
        Character? self = Self(_run!);
        var head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", 6);
        head.AddChild(Widgets.Text(Loc.F("{0}, {1}", focus.Shown(), PeopleText.Traits(focus)), TextStyle.Body, Vector2.Zero, new Vector2(240, 14), UiPalette.GoldHi));
        if (self is not null && self.Id != focus.Id)
        {
            Button back = Widgets.Button(Loc.T("나에게로"), Vector2.Zero, new Vector2(70, 16), small: true);
            back.Pressed += () => FocusOn(self.Id);
            head.AddChild(back);
        }

        _rows!.AddChild(head);
        if (self is not null && world.RememberedPledge(focus.Id, self.Id) is { } oath)
        {
            int days = CampaignWorld.PledgeDays - (world.Day - oath.Day);
            string place = _run!.RegionName(oath.Region);
            if (world.PledgeSurveyor(self.Id, oath.Region)?.Id == focus.Id)
                Add(Loc.F("{0}의 귀환병 약도 제공 가능, 최대 {1}일 남음", place, days), UiPalette.Jade, wrap: true);
            if (SoulText.PledgeGreeting(_run, focus.Id, self.Id) is { } words)
                Add($"“{words}”", UiPalette.GoldHi, wrap: true);
        }
        string aim = SoulText.Aim(_run!, focus);
        if (aim.Length > 0)
        {
            Add(aim, UiPalette.Jade);
        }

        Temperament(world, focus);
        if (self is not null && self.Id != focus.Id)
        {
            Add(Loc.F("나를 보는 마음 {0}, 내가 보는 마음 {1}", Signed(world.OpinionOf(focus, self)), Signed(world.OpinionOf(self, focus))), UiPalette.Cream);
            Reasons(world, focus, self, "    ");
            (List<string> meet, List<string> clash) = SoulText.Tastes(world, focus, self);
            if (meet.Count > 0)
            {
                Add("    " + Loc.F("취향이 통함: {0}", string.Join(", ", meet)), UiPalette.Jade, wrap: true);
            }

            if (clash.Count > 0)
            {
                Add("    " + Loc.F("취향이 어긋남: {0}", string.Join(", ", clash)), UiPalette.Vermilion, wrap: true);
            }
        }

        if (bonds.Count == 0)
        {
            Add(Loc.T("아직 깊은 인연이 없다."), UiPalette.Muted);
        }

        foreach ((Character other, BondKind bond, int opinion) in bonds)
        {
            var line = new HBoxContainer();
            line.AddThemeConstantOverride("separation", 6);
            line.AddChild(Widgets.Text(SoulText.Bond(bond), TextStyle.Small, Vector2.Zero, new Vector2(48, 12), BondColor(bond)));
            line.AddChild(NameButton(other.Id));
            line.AddChild(Widgets.Text(Loc.F("호감 {0}", Signed(opinion)), TextStyle.Small, Vector2.Zero, new Vector2(70, 12), opinion >= 0 ? UiPalette.Jade : UiPalette.Vermilion));
            _rows.AddChild(line);
            Reasons(world, focus, other, "    ");
        }

        Memory[] memories = VisibleMemories(world, focus, self).ToArray();
        if (memories.Length > 0)
        {
            Add(Loc.T("기억하는 일"), UiPalette.GoldHi);
            foreach (Memory memory in memories)
            {
                Add($"    {_run!.Clock(memory.Day * CampaignWorld.TicksPerDay)}  {SoulText.Memory(_run, memory)}", UiPalette.CreamLo, wrap: true);
            }
        }
    }

    private static IEnumerable<Memory> VisibleMemories(CampaignWorld world, Character person, Character? viewer)
    {
        if (world.SoulOf(person.Id) is not { } soul)
        {
            return Enumerable.Empty<Memory>();
        }

        return soul.Memories.AsEnumerable().Reverse().Where(m => m.Kind is not
            (MemoryKind.PilgrimHelpReceived or MemoryKind.PilgrimHelpGiven or MemoryKind.PilgrimLetterSent
            or MemoryKind.PilgrimLetterReceived or MemoryKind.PilgrimThanked or MemoryKind.PilgrimThanksReceived
            or MemoryKind.PilgrimAccountHeard or MemoryKind.PilgrimAccountShared
            or MemoryKind.ChildhoodHeard or MemoryKind.ChildhoodTrusted)
            || (viewer is not null && (viewer.Id == person.Id || viewer.Id == m.Other)));
    }

    /// <summary>The focus's temperament: what they are plainly like, every facet as a gauge, their quirks and their voice.</summary>
    private void Temperament(CampaignWorld world, Character person)
    {
        if (world.SoulOf(person.Id) is not { Tempered: true })
        {
            return;
        }

        string nature = SoulText.Nature(world, person);
        string voice = SoulText.Voice(world, person);
        Add(Loc.F("기질: {0}", nature.Length > 0 ? nature : Loc.T("무난함")) + (voice.Length > 0 ? Loc.F(", 말투: {0}", voice) : string.Empty), UiPalette.GoldHi, wrap: true);
        foreach (string line in SoulText.Facets(world, person))
        {
            Add("    " + line, UiPalette.CreamLo);
        }

        string judgement = SoulText.Judgement(world, person);
        if (judgement.Length > 0)
        {
            Add("    " + Loc.F("판단: {0}", judgement), UiPalette.Gold, wrap: true);
        }

        if (person.IsAdultAt(world.Day, world.DaysPerYear))
        {
            string stage = world.LifeStageOf(person) switch
            {
                LifeStage.Youth => Loc.T("젊은 날: 야망이 자라고 혈기가 끓는다"),
                LifeStage.Prime => Loc.T("한창때: 해마다 조금씩 차분해진다"),
                LifeStage.Elder => Loc.T("노년: 누그러지고 신앙에 기운다"),
                _ => Loc.T("황혼: 야망을 내려놓고 하늘을 본다"),
            };
            string reign = person.Post == CharacterPost.Ruler && person.Faction >= 0
                ? ", " + Loc.F("재위 {0}년", world.ReignYearsOf(person.Faction)) : string.Empty;
            Add("    " + stage + reign, UiPalette.CreamLo, wrap: true);
            if (person.Post == CharacterPost.Ruler && person.Faction >= 0 && _run!.AmbitionLine(person.Faction) is { Length: > 0 } vow)
            {
                Add("    " + vow, UiPalette.GoldHi, wrap: true);
            }

            AddLifestyle(world, person);
        }

        int dread = world.DreadOf(person);
        if (dread >= 10)
        {
            Add("    " + Loc.F("공포 {0}, 이 사람을 두려워하는 이는 맞서려 하지 않는다", dread), UiPalette.Vermilion, wrap: true);
        }

        if (Self(_run!) is { } self && self.Id != person.Id)
        {
            int fear = world.FearOf(self, person);
            if (fear >= CampaignWorld.TerrifiedMargin)
            {
                Add("    " + Loc.T("나는 이 사람이 몹시 두렵다"), UiPalette.Vermilion);
            }
            else if (fear >= CampaignWorld.IntimidatedMargin)
            {
                Add("    " + Loc.T("나는 이 사람 앞에서 움츠러든다"), UiPalette.Vermilion);
            }
        }

        foreach (string line in SoulText.QuirkLines(world, person))
        {
            Add("    " + line, UiPalette.Cream, wrap: true);
        }

        string habit = SoulText.Habit(world, person);
        if (habit.Length > 0)
        {
            Add("    " + habit, UiPalette.CreamLo, wrap: true);
        }

        for (int i = world.Remarks.Count - 1, shown = 0; i >= 0 && shown < 3; i--)
        {
            if (world.Remarks[i].Person == person.Id)
            {
                Add("    " + Loc.F("최근 한마디: {0}", SoulText.Remark(_run!, world.Remarks[i])), UiPalette.Sky, wrap: true);
                shown++;
            }
        }
    }

    private void Reasons(CampaignWorld world, Character of, Character about, string indent)
    {
        List<OpinionPart> parts = world.OpinionParts(of, about);
        if (parts.Count == 0)
        {
            return;
        }

        var words = new List<string>();
        foreach (OpinionPart part in parts)
        {
            words.Add($"{SoulText.Reason(part.Reason)} {Signed(part.Value)}");
        }

        Add(indent + string.Join(", ", words), UiPalette.Muted, wrap: true);
    }

    private Button NameButton(int person)
    {
        Button button = Widgets.Button(_run!.PersonName(person), Vector2.Zero, new Vector2(96, 16), small: true);
        button.ClipText = true;
        button.Pressed += () => FocusOn(person);
        return button;
    }

    /// <summary>The path the person walks, the perks won on every path, and for the player's own hero or ruler the paths to turn to.</summary>
    private void AddLifestyle(CampaignWorld world, Character person)
    {
        int path = world.LifestyleOf(person.Id);
        if (path < 0)
        {
            return;
        }

        LifestyleDef def = world.LifestyleDefs[path];
        int won = world.PerksWon(person.Id, path);
        string next = won < def.Perks.Count
            ? Loc.F("다음 재주 {0} ({1}/{2})", def.Perks[won].Names.Local(), world.LifestyleXpOf(person.Id), world.NextPerkCost(person.Id, path))
            : Loc.T("이 길의 끝에 이르렀다");
        Add("    " + Loc.F("삶의 길: {0}, 재주 {1}/{2}, {3}", def.Names.Local(), won, def.Perks.Count, next), UiPalette.Jade, wrap: true);

        var perks = new List<string>();
        for (int l = 0; l < world.LifestyleDefs.Count; l++)
        {
            for (int p = 0; p < world.LifestyleDefs[l].Perks.Count; p++)
            {
                if (world.HasPerk(person.Id, l, p))
                {
                    perks.Add(world.LifestyleDefs[l].Perks[p].Names.Local());
                }
            }
        }

        if (perks.Count > 0)
        {
            Add("    " + Loc.F("얻은 재주: {0}", string.Join(", ", perks)), UiPalette.CreamLo, wrap: true);
        }

        if (!_run!.SpeaksFor(person) || !world.WalksLifestyle(person))
        {
            return;
        }

        var row = new HFlowContainer();
        row.CustomMinimumSize = new Vector2(_rows!.CustomMinimumSize.X - 4, 16);
        row.AddChild(Widgets.Text("    " + Loc.T("길 바꾸기"), TextStyle.Small, Vector2.Zero, new Vector2(64, 12), UiPalette.CreamLo));
        for (int l = 0; l < world.LifestyleDefs.Count; l++)
        {
            int chosen = l;
            Button button = Widgets.Button(world.LifestyleDefs[l].Names.Local(), Vector2.Zero, new Vector2(74, 16), primary: l == path, small: true);
            button.ClipText = true;
            button.Disabled = l == path;
            button.TooltipText = world.LifestyleDefs[l].Description?.Local() ?? string.Empty;
            button.Pressed += () =>
            {
                _run.ChooseLifestyle(person, chosen);
                GameAudio.Play("bookFlip2", -10f, 100);
                _builtTick = -1;
            };
            row.AddChild(button);
        }

        _rows.AddChild(row);
    }

    private void Add(string text, Color color, bool wrap = false, Container? entry = null)
    {
        float width = _rows!.CustomMinimumSize.X - 4;
        Label label = Widgets.Text(text, TextStyle.Small, Vector2.Zero, new Vector2(width, 12), color);
        label.CustomMinimumSize = new Vector2(width, 12);
        if (wrap)
        {
            label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        }
        else
        {
            label.ClipText = true;
        }

        (entry ?? _rows).AddChild(label);
    }

    private static string Signed(int value) => value > 0 ? $"+{value}" : value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static Color ToneColor(TalkTone tone) => tone switch
    {
        TalkTone.Friendly or TalkTone.Oath => UiPalette.Jade,
        TalkTone.Romance => UiPalette.Plum,
        TalkTone.Rivalry or TalkTone.Grudge or TalkTone.Challenge => UiPalette.Vermilion,
        TalkTone.Boast or TalkTone.Aim => UiPalette.Gold,
        TalkTone.Taste => UiPalette.Jade,
        _ => UiPalette.Sky,
    };

    /// <summary>The colour a bond is drawn in, on the web and in the lists.</summary>
    public static Color BondColor(BondKind bond) => bond switch
    {
        BondKind.Spouse or BondKind.Lover => UiPalette.Plum,
        BondKind.Sworn or BondKind.Kin => UiPalette.GoldHi,
        BondKind.Mentor => UiPalette.Sky,
        BondKind.Comrade => UiPalette.Gold,
        BondKind.Friend => UiPalette.Jade,
        BondKind.Nemesis or BondKind.Rival => UiPalette.Vermilion,
        _ => UiPalette.Muted,
    };

    /// <summary>One person in the middle and their bonds around them, the line's colour the bond, its width the strength of feeling.</summary>
    private sealed partial class RelationWeb : Control
    {
        private readonly List<(string Name, BondKind Bond, int Opinion)> _others = new();
        private string _centre = string.Empty;
        private float _age;

        public void SetWeb(Character? focus, IReadOnlyList<(Character Other, BondKind Bond, int Opinion)> bonds, CampaignRun run)
        {
            bool changed = focus?.Shown() != _centre || bonds.Count != _others.Count;
            _centre = focus?.Shown() ?? string.Empty;
            _others.Clear();
            foreach ((Character other, BondKind bond, int opinion) in bonds)
            {
                _others.Add((run.PersonName(other.Id), bond, opinion));
            }

            if (changed)
            {
                _age = 0;
            }

            QueueRedraw();
        }

        public override void _Process(double delta)
        {
            if (_age < 1f)
            {
                _age = Math.Min(1f, _age + (float)delta * 3f);
                QueueRedraw();
            }
        }

        public override void _Draw()
        {
            var centre = Size / 2f;
            DrawCircle(centre, Size.X / 2f - 2, UiPalette.Well);
            DrawArc(centre, Size.X / 2f - 2, 0, Mathf.Tau, 48, UiPalette.Line, 1f);
            if (_centre.Length == 0)
            {
                return;
            }

            float ease = 1f - (1f - _age) * (1f - _age);
            float radius = (Size.X / 2f - 30) * ease;
            int n = _others.Count;
            for (int i = 0; i < n; i++)
            {
                (string name, BondKind bond, int opinion) = _others[i];
                float angle = -Mathf.Pi / 2 + Mathf.Tau * i / Math.Max(1, n);
                var at = centre + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                Color color = BondColor(bond);
                float width = 1f + Math.Min(3f, Math.Abs(opinion) / 30f);
                if (bond is BondKind.Nemesis or BondKind.Rival)
                {
                    DrawDashedLine(centre, at, color, width, 4f);
                }
                else
                {
                    DrawLine(centre, at, color, width, true);
                }

                DrawCircle(at, 4, color);
                Vector2 label = at + new Vector2(-34, at.Y < centre.Y ? -14 : 6);
                DrawString(PixelFont.Small, label + new Vector2(1, 1), name, HorizontalAlignment.Center, 68, PixelFont.SmallSize, UiPalette.Shadow);
                DrawString(PixelFont.Small, label, name, HorizontalAlignment.Center, 68, PixelFont.SmallSize, UiPalette.Cream);
            }

            DrawCircle(centre, 7, UiPalette.Gold);
            DrawCircle(centre, 4, UiPalette.GoldHi);
            DrawString(PixelFont.Bold, centre + new Vector2(-45, 20), _centre, HorizontalAlignment.Center, 90, PixelFont.SmallSize + 1, UiPalette.GoldHi);
        }
    }
}
