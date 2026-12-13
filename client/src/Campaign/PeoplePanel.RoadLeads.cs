using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Mind;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

public partial class PeoplePanel
{
    private const int RoadPage = 4;
    private RoadIntent _roadIntent;
    private RoadAdviceSnapshot? _adviceSnapshot;
    private int? _suggestedIndex;
    private CancellationTokenSource? _roadAdviceCancel;
    private Task<int?>? _roadAdvice;
    private (RoadLeadKind Kind, int Id, int Region)? _expandedRoad;
    private (CampaignRun Run, int Hero, int Origin, int[] Stops, RoadLead? Lead)? _pinnedRoad;
    private int _mapRoadDestination = -1;
    private int _mapRoadVisitPerson = -1;
    private bool _changingFamilyRoute;
    private int _builtFamilyVisitTown = -1;
    private int _builtFamilyVisitOrigin = -1;
    private string? _mapRoadReason;
    private ContentId? _mapRoadSchool;
    private ContentId? _mapRoadTraining;
    private string? _mapRoadTechnique;
    private RoadLead? _mapRoadRumour;
    private JournalEntry? _mapRoadDirections;
    private Mission? _mapRoadMission;
    private bool _showContinuationOnly;
    private bool _showSailingOnly;
    private (int Junction, RoadItinerary Route, int Arrival)? _queuedRoad;
    private int _queuedDestination = -1;
    private RoadContinuationPreference _queuedPreference;
    private int[]? _comparingPinnedStops;
    private int _roadArrival = -1;
    private int _unreachableRoadStop = -1;
    private int? _builtEbbDestination;
    private int? _builtReadyEbbDestination;
    private int? _builtSeasonalDestination;
    private int? _builtReadySeasonalDestination;
    private bool _builtRoadWaitPaused;
    private bool _builtRoadSleeping;
    private long _builtRoadJournalRevision;
    private (RoadRestStop? Place, int Hours)? _roadRestChoice;
    private Label? _roadWaitCountdown;
    private enum RoadChoice { Preview, Depart, WaitForEbb, WaitForSeasonalCrossing, PlanShelter }

    internal void AttachRoadPlan(CampaignRun run)
    {
        _run = run;
        if (run.Hero is not { IsAlive: true } hero || run.RoadPlan is not { } plan || plan.Hero != hero.Id)
        {
            return;
        }

        _pinnedRoad = (run, hero.Id, plan.Origin, plan.Stops.ToArray(), plan.Lead);
        _queuedDestination = plan.NextDestination;
        _queuedPreference = plan.NextPreference;
        _queuedRoad = _queuedDestination >= 0 ? QuoteRoadContinuation(run, hero, _queuedDestination, _queuedPreference) : null;

        UpdatePinnedRoad();
    }

    private void StoreRoadPlan(CampaignRun run, bool keepShelter = true, RoadRestStop? shelter = null)
    {
        if (_pinnedRoad is not { } pin || pin.Run != run)
        {
            run.RoadPlan = null;
            return;
        }

        if (keepShelter && run.RoadPlan is { Shelter: { } previous } stored && stored.Hero == pin.Hero
            && previous.Region != pin.Stops[^1] && (previous.Region == pin.Origin || pin.Stops.Contains(previous.Region)))
            shelter ??= previous;

        run.RoadPlan = new CampaignRoadPlan(pin.Hero, pin.Origin, pin.Stops, pin.Lead, _queuedDestination,
            _queuedDestination >= 0 ? _queuedPreference : RoadContinuationPreference.Fastest) { Shelter = shelter };
    }

    private void PauseRoadWaitOnLeave()
    {
        _run?.ClearRoadEbb();
        if (_run?.SeasonalRoadDestination is not null)
            _run.Time.Pause();
    }

    private void StopRoadWait()
    {
        _run?.ClearRoadEbb();
        _run?.StopSeasonalRoadWait();
    }

    public event Action<int>? RoadMapRequested;
    public event Action<int, bool, Action>? RoadDepartureRequested;
    public event Action? SeasonalRoadWaitStarted;
    public event Action<int, IReadOnlyList<int>>? RoadPreviewRequested;
    public event Action<int, int>? RoadBoardRequested;
    public event Action? RoadFieldsRequested;
    public event Action<MemorialInvitation>? MemorialVisitRequested;

    internal static bool HasSeasonalDeparture(CampaignRun run, Character hero, int destination) =>
        run.World.TravelObstacle(hero, destination) == "seasonal_crossing"
        && run.World.ForecastSeasonalDeparture(hero, destination) is not null;

    public bool OpenRoadDestination(CampaignRun run, int region, bool continuationOnly = false, string? reason = null, bool sailingOnly = false, ContentId? school = null, int visitPerson = -1, bool changingFamilyRoute = false, ContentId? trainingActivity = null, RoadLead? rumour = null, JournalEntry? directions = null, Mission? mission = null, string? trainingTechnique = null)
    {
        if (!CanOpenRoadDestination(run, region, continuationOnly, sailingOnly))
        {
            return false;
        }

        StopRoadAdvice();
        _page = RoadPage;
        Open(run, prepare: () =>
        {
            _mapRoadDestination = region;
            _mapRoadVisitPerson = visitPerson;
            _changingFamilyRoute = changingFamilyRoute;
            _showContinuationOnly = continuationOnly;
            _showSailingOnly = sailingOnly;
            _mapRoadReason = reason;
            _mapRoadSchool = school;
            _mapRoadTraining = trainingActivity;
            _mapRoadTechnique = trainingTechnique;
            _mapRoadRumour = rumour;
            _mapRoadDirections = directions;
            _mapRoadMission = mission;
            _filter!.Text = string.Empty;
        });
        _scroll!.SetDeferred(ScrollContainer.PropertyName.ScrollVertical, 0);
        return true;
    }

    internal bool OpenMissionRoad(CampaignRun run, Mission mission) =>
        !run.RulesCourt && run.Hero is { } hero && run.World.MissionRoadLead(hero, mission) is { } lead
        && OpenRoadDestination(run, lead.Region, mission: mission);

    internal bool OpenJournalDirections(CampaignRun run, JournalEntry note) =>
        run.Hero is { } hero && run.World.RoadDirectionsItinerary(hero, note) is not null
        && OpenRoadDestination(run, note.Region, reason: Loc.F("길손 {0}에게 들은 행선지", run.PersonName(note.Site)), directions: note);

    private bool CanOpenRoadDestination(CampaignRun run, int region, bool continuationOnly = false, bool sailingOnly = false)
    {
        if (run.Hero is not { IsAlive: true, TravelTo: < 0 } hero)
        {
            return false;
        }

        return continuationOnly ? QuoteRoadContinuation(run, hero, region) is not null
            : !sailingOnly && HasSeasonalDeparture(run, hero, region) || RoadRoutes(run.World, hero, region, sailingOnly).Count > 0;
    }

    internal bool OpenSeasonalFieldRoad(CampaignRun run, int crossing)
    {
        if (run.Hero is { } hero && PinnedRoad(run, hero, hero.Region) is { Leg: >= 0 } plan
            && plan.Stops[plan.Leg] == crossing)
            return OpenPinnedRoadComparison(run);

        return OpenRoadDestination(run, crossing);
    }

    internal bool OpenPinnedRoadAfterRetreat(CampaignRun run, Character hero, int blockedStop)
    {
        return PinnedRoad(run, hero, hero.Region) is { Leg: >= 0 } route && route.Stops[route.Leg] == blockedStop
            && OpenPinnedRoadComparison(run);
    }

    internal bool OpenPinnedRoadComparison(CampaignRun run)
    {
        if (_pinnedRoad is not { } pin || pin.Run != run)
            return false;

        StopRoadAdvice();
        _page = RoadPage;
        Open(run, prepare: () =>
        {
            ClearMapRoadDestination();
            _comparingPinnedStops = pin.Stops;
            _filter!.Text = string.Empty;
        });
        _scroll!.SetDeferred(ScrollContainer.PropertyName.ScrollVertical, 0);
        return true;
    }

    private void BuildRoadLeads(CampaignRun run, int here)
    {
        _summary!.Text = run.RegionName(here);
        if (run.Hero is not { IsAlive: true } hero)
        {
            _builtPinnedFamilyVisit = null;
            StopRoadAdvice();
            Add(Loc.T("길잡이는 여행하는 인물의 눈으로 소식과 행선지를 살핀다."), UiPalette.Muted, wrap: true);
            return;
        }

        CampaignWorld world = run.World;
        if (_mapRoadDestination < 0 && _mapRoadVisitPerson < 0 && _comparingPinnedStops is null)
            AddBanditHunts(run, hero);

        _builtPinnedFamilyVisit = PinnedFamilyVisit(run, hero, here);
        _builtRoadJournalRevision = world.ExplorerOf(hero.Id)?.JournalRevision ?? 0;
        if (!_changingFamilyRoute)
        {
            AddPinnedRoad(run, hero, here);
        }
        if (_mapRoadVisitPerson >= 0)
        {
            _builtFamilyVisitTown = FamilyVisitTown(run);
            _builtFamilyVisitOrigin = here;
            _mapRoadDestination = _builtFamilyVisitTown != here ? _builtFamilyVisitTown : -1;
        }
        if (_mapRoadDestination < 0 && _mapRoadVisitPerson < 0 && PinnedRoad(run, hero, here) is null && hero.TravelTo < 0)
        {
            AddBacktrack(run, hero, here);
        }
        if (_mapRoadDestination >= 0 || _mapRoadVisitPerson >= 0)
        {
            int destination = _mapRoadDestination;
            int visitPerson = _mapRoadVisitPerson;
            bool changingFamilyRoute = _changingFamilyRoute;
            ContentId? school = _mapRoadSchool;
            ContentId? training = _mapRoadTraining;
            string? technique = _mapRoadTechnique;
            RoadLead? rumour = _mapRoadRumour;
            JournalEntry? directions = _mapRoadDirections;
            Mission? mission = _mapRoadMission;
            RoadLead? missionLead = mission is null ? null : world.MissionRoadLead(hero, mission);
            RoadLead? visitLead = visitPerson >= 0
                ? run.ChildhoodVisitLead(visitPerson, destination, changingFamilyRoute ? _pinnedRoad?.Lead : null)
                : missionLead ?? rumour;
            var entry = new VBoxContainer();
            _rows!.AddChild(entry);
            string title = visitPerson >= 0
                ? Loc.F("{0} 만나러 가는 길", PeopleText.Object(run.PersonName(visitPerson)))
                : _showSailingOnly ? Loc.F("{0}까지 가는 해로", run.RegionName(destination))
                : Loc.F("{0}까지 가는 길", run.RegionName(destination));
            Add(title, UiPalette.GoldHi, wrap: true, entry: entry);
            AddChildhoodVisitDeadline(entry, run, visitLead);
            if (mission is not null && missionLead?.Region == destination)
                AddMissionRoadLink(entry, run, mission);
            if (changingFamilyRoute && run.FamilyVisit is { } planned)
            {
                Add(Loc.F("저장한 목적지는 {0}입니다.", run.RegionName(planned.Region)), UiPalette.Muted, wrap: true, entry: entry);
            }
            bool CurrentDestination() => _run == run && BookOpen && _page == RoadPage && _mapRoadDestination == destination
                && _mapRoadVisitPerson == visitPerson && (visitPerson < 0 || FamilyVisitTown(run) == destination)
                && _mapRoadDirections == directions && (directions is null || world.RoadDirectionsFor(hero, destination) == directions)
                && _mapRoadMission == mission && (mission is null || world.MissionRoadLead(hero, mission)?.Region == destination)
                && _mapRoadRumour == rumour && (rumour is not { } source
                    || world.Rumours.Any(item => item.Id == source.Id && world.CanFollowRumourLead(hero, item, destination, run.RumourNoteOf(item.Id))))
                && _mapRoadSchool == school && _mapRoadTraining == training && _mapRoadTechnique == technique && (training is not { } lesson
                    || run.Content.TryGetActivity(lesson, out ActivityDef? activity) && activity is not null
                    && world.ActivityOfferedAt(hero, activity, destination));
            if (_mapRoadReason is { } reason)
            {
                Add(reason, UiPalette.Sky, wrap: true, entry: entry);
            }
            if (rumour.HasValue)
                Add(Loc.F("현지 조사에 은 {0}, {1}시간", CampaignWorld.RumourInquiryFee, CampaignWorld.RumourInquiryHours),
                    UiPalette.CreamLo, wrap: true, entry: entry);
            if (mission is not null && missionLead?.Region != destination)
            {
                Add(Loc.T("이 의뢰의 여정을 지금은 계획할 수 없다."), UiPalette.Muted, wrap: true, entry: entry);
            }
            else if (changingFamilyRoute && run.FamilyVisit is { } saved && destination == saved.Region)
            {
                Add(Loc.T("저장한 목적지에 다시 머물고 있습니다."), UiPalette.Sky, wrap: true, entry: entry);
            }
            else if (visitPerson >= 0 && (destination < 0 || !CanOpenRoadDestination(run, destination)))
            {
                Add(FamilyVisitStatus(run, here, destination), UiPalette.Muted, wrap: true, entry: entry);
            }
            else if (_showContinuationOnly)
            {
                AddRoadContinuationChoice(entry, run, hero, destination);
            }
            else
            {
                if (visitPerson >= 0)
                {
                    Add(Loc.F("현재 머무는 곳은 {0}입니다.", run.RegionName(destination)), UiPalette.Sky, wrap: true, entry: entry);
                }
                AddRouteChoices(entry, run, hero, destination, visitLead, CurrentDestination, _showSailingOnly,
                    school, visitPerson, trainingActivity: training,
                    showDirectSeasonalRoute: !_showSailingOnly && directions is null && mission is not { State: MissionState.Open },
                    previewOnly: mission is { State: MissionState.Open }, trainingTechnique: technique);
            }
            Button close = HotkeyButtons.Make(Loc.T(changingFamilyRoute ? "저장한 경로로 돌아가기"
                : visitPerson >= 0 ? "가족으로 돌아가기" : "경로 접기"));
            close.Pressed += () =>
            {
                ClearMapRoadDestination();
                if (visitPerson >= 0 && !changingFamilyRoute)
                    ShowFamily();
                else
                    Rebuild();
            };
            entry.AddChild(close);
            if (visitPerson >= 0)
            {
                close.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
                entry.MoveChild(close, 1);
            }
            if (_showSailingOnly || mission is not null)
            {
                return;
            }

            entry.AddChild(new HSeparator());
        }
        RoadLead[] leads = world.RoadLeads(hero, _roadIntent, run.RumourNotes).ToArray();
        var aims = new HBoxContainer();
        _rows!.AddChild(aims);
        foreach (RoadIntent intent in Enum.GetValues<RoadIntent>())
        {
            Button choice = Widgets.Button(AimName(intent), Vector2.Zero, Vector2.Zero, small: true, primary: intent == _roadIntent);
            choice.Pressed += () =>
            {
                StopRoadAdvice();
                _roadIntent = intent;
                Rebuild();
            };
            aims.AddChild(choice);
        }

        if (leads.Length == 0)
        {
            StopRoadAdvice();
            Add(Loc.T("지금 갈 만한 곳이 없다. 마을에 도착해 소식을 듣거나 지도를 넓혀 보자."), UiPalette.Muted, wrap: true);
            return;
        }

        string[] facts = leads.Select(lead => LeadText(run, lead)).ToArray();
        IWorldMind mind = CampaignRun.Mind;
        if (mind.HasModel && leads.Length >= 2)
        {
            var row = new HBoxContainer();
            Button ask = HotkeyButtons.Make(Loc.T("길잡이에게 의견을 듣는다"), "scroll");
            ask.Disabled = _roadAdvice is not null;
            ask.Pressed += () =>
            {
                if (_roadAdvice is not null || _run != run || !BookOpen || _page != RoadPage
                    || run.Hero is not { IsAlive: true } currentHero || currentHero.Id != hero.Id)
                {
                    return;
                }

                RoadLead[] current = world.RoadLeads(currentHero, _roadIntent, run.RumourNotes).ToArray();
                if (current.Length < 2)
                {
                    Rebuild();
                    return;
                }

                string[] currentFacts = current.Select(lead => LeadText(run, lead)).ToArray();
                _adviceSnapshot = new RoadAdviceSnapshot(run, currentHero.Id, world.LocationOf(currentHero),
                    _roadIntent, Loc.IsEnglish, current, currentFacts);
                _suggestedIndex = null;
                _roadAdviceCancel = new CancellationTokenSource();
                var card = new RoadAdviceCard(AimName(_roadIntent), currentFacts, Loc.IsEnglish);
                _roadAdvice = mind.PickRoadLeadAsync(card, _roadAdviceCancel.Token);
                Rebuild();
            };
            row.AddChild(ask);
            if (_roadAdvice is not null)
            {
                row.AddChild(Widgets.Text(Loc.T("의견을 듣는 중…"), TextStyle.Muted, Vector2.Zero));
            }

            _rows.AddChild(row);
        }

        RoadLead? recommendation = _suggestedIndex is int index
            ? _adviceSnapshot?.Resolve(run, hero.Id, here, _roadIntent, Loc.IsEnglish, leads, facts, index)
            : null;
        if (_suggestedIndex.HasValue && recommendation is null)
        {
            // Do not revive a model recommendation once the facts it was based on have changed.
            _suggestedIndex = null;
            _adviceSnapshot = null;
        }

        RoadLead suggestedLead = recommendation ?? leads[0];
        for (int i = 0; i < leads.Length; i++)
        {
            RoadLead lead = leads[i];
            bool suggested = lead == suggestedLead;
            string text = facts[i];
            var entry = new VBoxContainer();
            entry.AddThemeConstantOverride("separation", 1);
            _rows.AddChild(entry);
            Add(suggested ? Loc.F("추천, {0}", text) : text, suggested ? UiPalette.GoldHi : UiPalette.Cream, wrap: true, entry: entry);
            AddRoadAction(entry, world, hero, here, lead);
            if (lead.TravelHours is > 0)
            {
                AddRoadItineraries(entry, run, hero, lead);
            }
        }
    }

    private bool AddSeasonalRoute(VBoxContainer entry, CampaignRun run, Character hero, int destination,
        Func<bool> available, RoadLead? lead, int immediateToll)
    {
        CampaignWorld world = run.World;
        if (world.TravelObstacle(hero, destination) != "seasonal_crossing"
            || world.ForecastSeasonalDeparture(hero, destination) is not int departure)
        {
            return false;
        }

        bool iceRoad = world.IsIceRoad(world.LocationOf(hero), destination);
        Add(SeasonalDepartureText(run, departure, iceRoad), UiPalette.GoldHi, wrap: true, entry: entry);
        if (SeasonalDeadlineText(run, hero.Region, destination, departure) is { } deadline)
            Add(deadline, UiPalette.CreamLo, wrap: true, entry: entry);
        if (world.ForecastPinnedRoad(hero, [destination], firstLeg: 0, departure) is { } forecast)
        {
            AddJourneyForecast(entry, run, lead, forecast.Ticks, forecast.GateToll, forecast.FirstCamp, afterOpening: true);
            if (forecast.GateToll < immediateToll)
                Add(Loc.F("바로 출발하는 경로보다 통행세 은 {0}푼 절약", immediateToll - forecast.GateToll),
                    UiPalette.Jade, wrap: true, entry: entry);
            if (TrainingRoadLesson(run, _mapRoadTraining) is { } lesson)
                AddTrainingRoadForecast(entry, hero, lesson, forecast.Ticks, forecast.GateToll);
        }

        Button pin = HotkeyButtons.Make(iceRoad ? Loc.T("얼음길을 지도에 표시") : Loc.T("여울길을 지도에 표시"), "map");
        pin.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        pin.Pressed += () =>
        {
            if (!available() || world.ForecastSeasonalDeparture(hero, destination) is null)
            {
                Rebuild();
                return;
            }

            int origin = world.LocationOf(hero);
            int[] stops = { destination };
            PinRoad(run, hero, origin, stops, lead, _mapRoadSchool, _mapRoadVisitPerson,
                trainingActivity: _mapRoadTraining, trainingTechnique: _mapRoadTechnique);
            Close();
            RoadPreviewRequested?.Invoke(origin, stops);
        };
        entry.AddChild(pin);
        if (run.SeasonalRoadDestination is not null || run.AwaitingBattle is not null || run.AutoResolvingBattle is not null)
            return true;

        Button wait = HotkeyButtons.Make(Loc.T("계절길이 열릴 때까지 기다리기"));
        wait.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        wait.Pressed += () =>
        {
            if (available() && run.WaitForSeasonalRoad(destination))
            {
                PinRoad(run, hero, world.LocationOf(hero), [destination], lead, _mapRoadSchool, _mapRoadVisitPerson,
                    trainingActivity: _mapRoadTraining, trainingTechnique: _mapRoadTechnique);
                SeasonalRoadWaitStarted?.Invoke();
            }
            Rebuild();
        };
        entry.AddChild(wait);
        return true;
    }

    internal static string SeasonalStopText(CampaignRun run, RoadSeasonalWait wait)
    {
        string date = run.CalendarDateWithYear(wait.Departure, run.DayOf(wait.Departure));

        string waitText = Loc.F("{0}에서 약 {1} 대기. {2}에 {3} 방면으로 건널 수 있다.",
            run.RegionName(wait.From), TimeText.JourneyDuration(wait.Departure - wait.Arrival), date, run.RegionName(wait.To));
        return SeasonalDeadlineText(run, wait.From, wait.To, wait.Departure) is { } deadline
            ? waitText + "\n" + deadline : waitText;
    }

    internal static string? SeasonalDeadlineText(CampaignRun run, int from, int to, int departure)
    {
        if (run.Hero is not { } hero || run.World.ForecastSeasonalLastDeparture(hero, from, to, departure) is not int deadline)
            return null;

        string date = run.CalendarDateWithYear(deadline, run.DayOf(deadline));
        int minute = (int)((long)(deadline % CampaignWorld.TicksPerDay) * 1440 / CampaignWorld.TicksPerDay);
        return Loc.F("{0}에서 {1} {2:00}:{3:00}까지 출발해야 건널 수 있다.", run.RegionName(from), date, minute / 60, minute % 60);
    }

    internal static string SeasonalDepartureText(CampaignRun run, int departure, bool iceRoad)
    {
        string date = run.CalendarDateWithYear(departure, run.DayOf(departure));
        int days = departure / CampaignWorld.TicksPerDay - run.World.Day;
        if (iceRoad)
        {
            return days == 1
                ? Loc.F("내일({0})부터 얼음길을 건널 수 있다.", date)
                : Loc.F("얼음길은 {0}부터 건널 수 있다. {1}일 남았다.", date, days);
        }

        return days == 1
            ? Loc.F("내일({0})부터 이 여울을 건널 수 있다.", date)
            : Loc.F("이 여울은 {0}부터 건널 수 있다. {1}일 남았다.", date, days);
    }

    private int FamilyVisitTown(CampaignRun run) =>
        run.World.CharacterById(_mapRoadVisitPerson) is { } person ? run.StationaryTownOf(person) : -1;

    private string FamilyVisitStatus(CampaignRun run, int here, int destination) =>
        run.World.CharacterById(_mapRoadVisitPerson) switch
        {
            { IsAlive: false } or null => Loc.T("이 가족을 만나러 갈 수 없습니다."),
            _ when here >= 0 && here == _builtFamilyVisitTown => Loc.T("같은 고을에 머물고 있습니다."),
            _ when destination >= 0 => Loc.F("{0}까지 알려진 길이 없습니다.", run.RegionName(destination)),
            _ => Loc.T("지금은 방문할 수 있는 고을에 머물고 있지 않습니다."),
        };

    private void ClearMapRoadDestination()
    {
        _mapRoadDestination = _mapRoadVisitPerson = _builtFamilyVisitTown = _builtFamilyVisitOrigin = -1;
        _changingFamilyRoute = false;
        _mapRoadReason = null;
        _comparingPinnedStops = null;
        _mapRoadSchool = null;
        _mapRoadTraining = null;
        _mapRoadTechnique = null;
        _mapRoadRumour = null;
        _mapRoadDirections = null;
        _mapRoadMission = null;
        _showContinuationOnly = _showSailingOnly = false;
    }

    private void PinRoad(CampaignRun run, Character hero, int origin, int[] stops, RoadLead? lead,
        ContentId? school = null, int visitPerson = -1, bool replacingPath = false, ContentId? trainingActivity = null,
        RoadRestStop? plannedShelter = null, string? trainingTechnique = null)
    {
        if ((_changingFamilyRoute || replacingPath) && (run.RoadEbbDestination ?? run.ReadyRoadEbbDestination) is int awaited
            && stops[0] != awaited)
        {
            run.ClearRoadEbb();
        }
        if (run.SeasonalRoadDestination is int crossing && stops[0] != crossing)
            run.StopSeasonalRoadWait();

        if (lead is { Kind: RoadLeadKind.ChildhoodLesson } lesson)
            lead = run.ChildhoodVisitLead(lesson.Id, stops[^1], lesson);

        if (lead is { Kind: RoadLeadKind.Rumour } rumour && stops[^1] == rumour.Region)
            run.RumourVisit = new SavedRumourVisit(hero.Id, rumour.Region, rumour.Id);
        else if (run.RumourVisit is { } former && former.Region != origin && former.Region != stops[^1])
            run.RumourVisit = null;

        _pinnedRoad = (run, hero.Id, origin, stops, lead);
        if (school is { } selected)
            run.DojoVisit = new SavedDojoVisit(hero.Id, stops[^1], selected, trainingTechnique);
        else if (run.DojoVisit is { } visit && origin != visit.Region && stops[^1] != visit.Region)
            run.DojoVisit = null;
        if (visitPerson >= 0)
            run.FamilyVisit = new SavedFamilyVisit(hero.Id, stops[^1], visitPerson);
        else if (run.FamilyVisit is { } family && origin != family.Region && stops[^1] != family.Region)
            run.FamilyVisit = null;
        if (trainingActivity is { } lessonId)
        {
            var next = new SavedTrainingVisit(hero.Id, stops[^1], lessonId, trainingTechnique);
            if (run.TrainingVisit is { } previous && previous != next && run.TrainingVisitHere() is >= 0 and var lessonHere)
                run.CancelTrainingVisitHere(lessonHere);
            run.TrainingVisit = next;
        }
        else if (run.TrainingVisit is { } training && origin != training.Region && stops[^1] != training.Region)
            run.TrainingVisit = null;
        if (!replacingPath || _queuedDestination == stops[^1])
        {
            _queuedRoad = null;
            _queuedDestination = -1;
        }
        else if (_queuedDestination >= 0)
        {
            _queuedRoad = QuoteRoadContinuation(run, hero, _queuedDestination, _queuedPreference);
        }
        StoreRoadPlan(run, keepShelter: false, shelter: plannedShelter);
        if (plannedShelter.HasValue)
            _roadRestChoice = null;
        ClearMapRoadDestination();
        _roadArrival = -1;
        _unreachableRoadStop = -1;
    }

    private void AddRoadItineraries(VBoxContainer entry, CampaignRun run, Character hero, RoadLead lead)
    {
        var key = (lead.Kind, lead.Id, lead.Region);
        bool expanded = _expandedRoad == key;
        Button details = HotkeyButtons.Make(expanded ? Loc.T("경로 접기") : Loc.T("경로 비교"));
        details.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        details.Pressed += () =>
        {
            _expandedRoad = expanded ? null : key;
            Rebuild();
        };
        entry.AddChild(details);
        if (!expanded)
        {
            return;
        }

        bool previewOnly = lead.Kind == RoadLeadKind.Mission
            && run.World.Missions.Any(mission => mission.Id == lead.Id && mission.State == MissionState.Open);
        AddRouteChoices(entry, run, hero, lead.Region, lead, () =>
            run.World.RoadLeads(hero, _roadIntent, run.RumourNotes).Any(current =>
                current.Kind == lead.Kind && current.Id == lead.Id && current.Region == lead.Region),
            previewOnly: previewOnly);
    }

    private static IReadOnlyList<RoadItinerary> RoadRoutes(CampaignWorld world, Character hero, int destination, bool sailingOnly,
        bool includeShelterDetour = false) =>
        sailingOnly ? world.SailingItineraries(hero).Where(route => route.Regions[^1] == destination).ToArray()
            : world.RoadItineraries(hero, destination, includeDirections: true, includeShelterDetour: includeShelterDetour);

    private void AddRouteChoices(VBoxContainer entry, CampaignRun run, Character hero, int destination,
        RoadLead? lead, Func<bool> available, bool sailingOnly = false, ContentId? school = null, int visitPerson = -1,
        IReadOnlyList<RoadItinerary>? replacementRoutes = null, int? comparedWaitTicks = null, ContentId? trainingActivity = null,
        int reportedWay = -1, int? comparedPinnedTicks = null, bool showDirectSeasonalRoute = false, bool previewOnly = false,
        int? comparedWaitToll = null, string? trainingTechnique = null)
    {
        bool replacingPath = replacementRoutes is not null;
        IReadOnlyList<RoadItinerary> routes = replacementRoutes ?? RoadRoutes(run.World, hero, destination, sailingOnly, includeShelterDetour: true);
        int immediateToll = routes.Where(route => route.FirstSeasonalWait is null)
            .Select(route => route.GateToll).DefaultIfEmpty(0).Min();
        if (showDirectSeasonalRoute && AddSeasonalRoute(entry, run, hero, destination, available, lead, immediateToll))
            routes = routes.Where(route => route.Kind != RoadItineraryKind.SeasonalWait || route.Regions.Count != 1).ToArray();
        if (sailingOnly && routes.Count == 0)
        {
            Add(Loc.T("지금 이 나루에서 확인할 수 있는 해로가 없다."), UiPalette.Muted, wrap: true, entry: entry);
            return;
        }

        if (!sailingOnly && !replacingPath && run.World.RecentBanditRetreat(hero) is { } retreat
            && run.World.Ways[retreat.Value].Other(hero.Region) == destination && routes.Count > 0)
        {
            if (routes[0].Regions[0] != destination)
                Add(Loc.T("가장 빠른 길도 방금 마주친 소굴은 지나지 않는다."), UiPalette.Jade, wrap: true, entry: entry);
            else if (!routes.Any(route => route.Kind == RoadItineraryKind.BanditDetour))
                Add(Loc.T("지금 아는 길로는 이 소굴을 우회할 수 없다."), UiPalette.GoldHi, wrap: true, entry: entry);
        }

        ActivityDef? trainingLesson = TrainingRoadLesson(run, trainingActivity);
        int? fastestWithoutShelter = routes.Where(route => route.Shelter is null).Min(route => (int?)route.TravelTicks);
        int cardsPerRow = routes.Count > 3 ? 2 : 3;
        var comparisons = new VBoxContainer();
        comparisons.AddThemeConstantOverride("separation", 5);
        entry.AddChild(comparisons);
        HBoxContainer? comparison = null;
        for (int index = 0; index < routes.Count; index++)
        {
            if (index % cardsPerRow == 0)
            {
                comparison = new HBoxContainer();
                comparison.AddThemeConstantOverride("separation", 5);
                comparisons.AddChild(comparison);
            }

            RoadItinerary route = routes[index];
            var card = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            card.AddThemeStyleboxOverride("panel", UiKit.Box("well", 5));
            comparison!.AddChild(card);
            var lines = new VBoxContainer();
            lines.AddThemeConstantOverride("separation", 2);
            card.AddChild(lines);
            string name = route.Kind switch
            {
                RoadItineraryKind.Fastest when routes.Any(other => other.Shelter is null && other.FirstSeasonalWait is not null)
                    => Loc.T("대기 없이 가는 길"),
                RoadItineraryKind.Fastest => Loc.T("가장 빠른 길"),
                RoadItineraryKind.SeasonalWait => Loc.T("계절길을 기다리는 경로"),
                RoadItineraryKind.TravellerDirections => Loc.T("길손이 알려 준 길"),
                RoadItineraryKind.Sailing => Loc.T("나루에서 확인한 해로"),
                RoadItineraryKind.ShelterDetour => Loc.T("쉼터에 들르는 길"),
                RoadItineraryKind.LowestToll => Loc.T("통행료가 가장 적은 길"),
                RoadItineraryKind.FewerBanditReports => Loc.T("산적 제보가 적은 길"),
                RoadItineraryKind.BanditDetour when reportedWay < 0 || run.World.RecentBanditRetreat(hero)?.Value == reportedWay
                    => Loc.T("마주친 소굴을 피하는 길"),
                RoadItineraryKind.BanditDetour => Loc.T("제보된 소굴을 피하는 길"),
                _ => Loc.T("다른 길"),
            };
            string stops = string.Join(" → ", route.Regions.Select((stop, index) =>
            {
                int from = index == 0 ? hero.Region : route.Regions[index - 1];
                string place = run.RegionName(stop);
                return run.World.IsIceRoad(from, stop) ? Loc.F("{0} (얼음길)", place) : place;
            }));
            RouteLine(name, UiPalette.GoldHi);
            string budget = route.FirstSeasonalWait is not null && route.TravelTicks >= CampaignWorld.TicksPerDay
                ? Loc.F("약 {0}, 관문 통행세 은 {1}", TimeText.JourneyDuration(route.TravelTicks), route.GateToll)
                : Loc.F("약 {0}시간, 관문 통행세 은 {1}", route.TravelHours, route.GateToll);
            RouteLine(budget, UiPalette.Cream);
            var arrival = RoadArrival(run, route.TravelTicks);
            RouteLine(arrival.Text, arrival.Tint);
            if (route.FirstSeasonalWait is { } seasonal)
            {
                RouteLine(SeasonalStopText(run, seasonal), UiPalette.GoldHi);
                if (route.GateToll < immediateToll)
                    RouteLine(Loc.F("바로 출발하는 경로보다 통행세 은 {0}푼 절약", immediateToll - route.GateToll), UiPalette.Jade);
            }
            else if (route.FirstSeasonalPassage is { } passage && SeasonalDeadlineText(run, passage.From, passage.To, passage.Departure) is { } crossingDeadline)
            {
                RouteLine(crossingDeadline, UiPalette.GoldHi);
            }
            int next = route.Regions[0];
            if (trainingLesson is not null)
            {
                int rationSilver = run.World.QuoteRoadDeparture(hero, next)?.RationSilver ?? 0;
                var training = TrainingRoadForecast(hero, trainingLesson, route.TravelTicks, route.GateToll, rationSilver);
                RouteLine(training.Completion, UiPalette.Sky);
                RouteLine(training.Budget, training.Tint);
            }
            if (comparedWaitTicks is int waiting)
            {
                int difference = route.TravelTicks - waiting;
                string duration = TimeText.JourneyDuration(Math.Abs((long)difference));
                string timing = difference switch
                {
                    < 0 => Loc.F("개방을 기다릴 때보다 {0} 먼저 도착", duration),
                    > 0 => Loc.F("개방을 기다릴 때보다 {0} 늦게 도착", duration),
                    _ => Loc.T("개방을 기다릴 때와 도착 시각이 같다"),
                };
                RouteLine(timing, difference < 0 ? UiPalette.Jade : UiPalette.Muted);
                if (comparedWaitToll is int waitedToll && route.GateToll != waitedToll)
                {
                    int tollDifference = route.GateToll - waitedToll;
                    RouteLine(tollDifference > 0
                            ? Loc.F("개방을 기다릴 때보다 통행세 은 {0}푼 더 듦", tollDifference)
                            : Loc.F("개방을 기다릴 때보다 통행세 은 {0}푼 절약", -tollDifference),
                        tollDifference > 0 ? UiPalette.GoldHi : UiPalette.Jade);
                }
            }
            else if (comparedPinnedTicks is int planned)
            {
                int difference = route.TravelTicks - planned;
                string duration = TimeText.Duration(Math.Abs((long)difference));
                string timing = difference switch
                {
                    < 0 => Loc.F("지금 경로보다 {0} 빠름", duration),
                    > 0 => Loc.F("지금 경로보다 {0} 더 걸림", duration),
                    _ => Loc.T("지금 경로와 소요 시간이 같다."),
                };
                RouteLine(timing, difference < 0 ? UiPalette.Jade : UiPalette.Muted);
            }
            RoadCampSupplies? campSupplies = null;
            if (route.FirstCamp is { } overnight)
            {
                RouteLine(RoadCampOutlook(run, overnight), UiPalette.GoldHi);
                campSupplies = run.World.ForecastRoadCampSupplies(hero, next);
                if (campSupplies is { } supplies)
                    RouteLine(run.RoadCampSupplyLine(supplies), supplies.RationsAtBedtime > 0 ? UiPalette.CreamLo : UiPalette.GoldHi);
            }
            if (JourneyDeadline(run.World, lead, route.TravelTicks) is { } deadline)
            {
                RouteLine(deadline.Text, deadline.Tint);
            }
            IReadOnlyList<RoadShelterLayover> layovers = route.Shelter is null
                ? run.World.ForecastRoadShelterLayovers(hero, route.Regions) : [];
            if (route.Shelter is { } restStop)
            {
                RouteLine(Loc.F("쉬어 갈 곳, {0}의 {1}", run.RegionName(restStop.Region),
                    LifeText.RoadRestStopName(restStop.Kind)), UiPalette.Jade);
                RouteLine(LifeText.RoadRestPreview(restStop, run.World.RoadRestBenefitsAt(hero, restStop)), UiPalette.CreamLo);
                if (fastestWithoutShelter is int fastestTicks && route.TravelTicks > fastestTicks)
                    RouteLine(Loc.F("가장 빠른 길보다 {0} 더 걸림", TimeText.JourneyDuration(route.TravelTicks - fastestTicks)), UiPalette.Muted);
            }
            RouteLine(stops, UiPalette.Muted);
            if (BanditWarningLine(run.World, route) is { } warning)
            {
                RouteLine(warning, BanditWarningTint(route));
            }
            if (DepartureExpenses(run, hero, next) is { } expenses)
            {
                RouteLine(expenses, UiPalette.Muted);
            }
            if (LastRoadReading(run.World, hero, next) is { } reading)
            {
                RouteLine(reading, UiPalette.Sky);
            }
            var outlook = TidalOutlook(run.World, hero, next);
            if (outlook is { } tide)
            {
                RouteLine(tide.Text, tide.Tint);
            }
            var actions = new VBoxContainer();
            lines.AddChild(actions);
            if (!previewOnly && campSupplies is { CanBuyBeforeLeaving: > 0 } stock)
                AddRoadCampPacking(actions, run, hero, next, stock, available);
            Button show = HotkeyButtons.Make(replacingPath ? Loc.T("이 경로로 바꾸기") : Loc.T("이 경로를 지도에 표시"));
            show.Pressed += () => SelectRoute(RoadChoice.Preview);
            actions.AddChild(show);
            if (!previewOnly)
            {
                Button leave = HotkeyButtons.Make(Loc.T("이 경로로 출발"));
                leave.Disabled = hero.TravelTo >= 0 || run.World.TravelObstacle(hero, next) is not null;
                leave.Pressed += () => SelectRoute(RoadChoice.Depart);
                actions.AddChild(leave);
            }
            if (!previewOnly && route.FirstSeasonalWait is { } crossing && crossing.From == hero.Region && crossing.To == next
                && hero.TravelTo < 0 && run.SeasonalRoadDestination is null && run.AwaitingBattle is null
                && run.AutoResolvingBattle is null && run.World.TravelObstacle(hero, next) == "seasonal_crossing")
            {
                Button wait = HotkeyButtons.Make(Loc.T("계절길이 열릴 때까지 기다리기"));
                wait.Pressed += () => SelectRoute(RoadChoice.WaitForSeasonalCrossing);
                actions.AddChild(wait);
            }
            if (!previewOnly && outlook is not null && !run.World.IsLowTide(run.World.Tick) && run.RoadEbbDestination is null)
            {
                Button wait = HotkeyButtons.Make(Loc.T("다음 썰물까지 기다리기"));
                wait.Pressed += () => SelectRoute(RoadChoice.WaitForEbb);
                actions.AddChild(wait);
            }

            foreach (RoadShelterLayover shelter in layovers)
            {
                RouteLine(Loc.F("{0}의 {1}에서 쉬어 간다면", run.RegionName(shelter.Stop.Region),
                    LifeText.RoadRestStopName(shelter.Stop.Kind)), UiPalette.Jade);
                RouteLine(LifeText.RoadRestPreview(shelter.Stop, shelter.Benefits), UiPalette.CreamLo);
                var restedArrival = RoadArrival(run, shelter.TravelTicks);
                RouteLine(restedArrival.Text, restedArrival.Tint);
                if (shelter.LaterOpening is { } opening)
                    RouteLine(ShelterCrossingDelay(run, opening), UiPalette.GoldHi);
                if (JourneyDeadline(run.World, lead, shelter.TravelTicks) is { } restedDeadline)
                    RouteLine(restedDeadline.Text, restedDeadline.Tint);
                Button planShelter = HotkeyButtons.Make(layovers.Count == 1 ? Loc.T("쉼터를 들르는 여정으로 잡기")
                    : Loc.F("{0}에 들르기", LifeText.RoadRestStopName(shelter.Stop.Kind)), "fatigue");
                planShelter.Name = layovers.Count == 1 ? "PlanRoadShelter" : $"PlanRoadShelter{shelter.Stop.Region}_{shelter.Stop.Kind}";
                planShelter.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
                planShelter.Pressed += () => SelectRoute(RoadChoice.PlanShelter, shelter);
                lines.AddChild(planShelter);
            }

            void RouteLine(string text, Color color)
            {
                Label line = Widgets.Text(text, TextStyle.Small, Vector2.Zero, color: color);
                line.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                lines.AddChild(line);
            }

            void SelectRoute(RoadChoice choice, RoadShelterLayover? selectedShelter = null)
            {
                if (!available() || hero.TravelTo >= 0 || choice == RoadChoice.Depart && run.World.TravelObstacle(hero, next) is not null ||
                    !StillOffered())
                {
                    Rebuild();
                    return;
                }

                bool StillOffered()
                {
                    bool Matches(RoadItinerary current) =>
                        current.GateToll == route.GateToll && current.Regions.SequenceEqual(route.Regions)
                        && current.Shelter == route.Shelter
                        && (route.Kind != RoadItineraryKind.TravellerDirections || current.Kind == route.Kind);

                    if (reportedWay >= 0 && route.Kind == RoadItineraryKind.BanditDetour)
                        return run.World.RoadDetourAround(hero, destination, reportedWay) is { } detour && Matches(detour);
                    return RoadRoutes(run.World, hero, destination, sailingOnly, includeShelterDetour: route.Shelter.HasValue).Any(Matches);
                }
                bool waiting = choice is RoadChoice.WaitForEbb or RoadChoice.WaitForSeasonalCrossing;
                bool accepted = choice switch
                {
                    RoadChoice.WaitForEbb => run.WaitForRoadEbb(next),
                    RoadChoice.WaitForSeasonalCrossing => run.WaitForSeasonalRoad(next),
                    _ => true,
                };
                if (!accepted)
                {
                    Rebuild();
                    return;
                }

                int origin = run.World.LocationOf(hero);
                RoadRestStop? plannedShelter = route.Shelter;
                if (choice == RoadChoice.PlanShelter)
                {
                    if (selectedShelter is not { } shown
                        || !run.World.ForecastRoadShelterLayovers(hero, route.Regions)
                            .Any(current => current.Stop == shown.Stop && current.LaterOpening == shown.LaterOpening))
                    {
                        Rebuild();
                        return;
                    }
                    plannedShelter = shown.Stop;
                }
                RoadLead? selectedLead = lead;
                if (lead is null or { Kind: RoadLeadKind.TravellerDirections })
                {
                    selectedLead = route.Kind == RoadItineraryKind.TravellerDirections
                        && run.World.RoadDirectionsFor(hero, destination) is { } note
                            ? new RoadLead(RoadLeadKind.TravellerDirections, note.Site, destination, route.TravelHours, next, null)
                            : null;
                }
                PinRoad(run, hero, origin, route.Regions.ToArray(), selectedLead, school, visitPerson, replacingPath, trainingActivity,
                    plannedShelter, trainingTechnique);
                if (waiting)
                {
                    Rebuild();
                    if (choice == RoadChoice.WaitForSeasonalCrossing)
                        SeasonalRoadWaitStarted?.Invoke();
                    return;
                }

                if (choice == RoadChoice.Depart)
                {
                    Rebuild();
                    RoadDepartureRequested?.Invoke(next, false, Close);
                }
                else
                {
                    Close();
                    RoadPreviewRequested?.Invoke(origin, route.Regions);
                }
            }
        }
    }

    private (int Junction, RoadItinerary Route, int Arrival)? QuoteRoadContinuation(CampaignRun run, Character hero, int destination,
        RoadContinuationPreference preference = RoadContinuationPreference.Fastest)
    {
        CampaignWorld world = run.World;
        int here = world.LocationOf(hero);
        if (PinnedRoad(run, hero, here) is not { Leg: >= 0 } plan
            || world.ForecastPinnedRoad(hero, plan.Stops, plan.Leg, world.Tick, allowSeasonalWait: true) is not { } first)
            return null;

        int junction = plan.Stops[^1];
        int departure = world.Tick + first.Ticks;
        return world.RoadContinuation(hero, junction, destination, departure, preference) is { } route
            ? (junction, route, departure + route.TravelTicks) : null;
    }

    private void AddRoadContinuationChoice(VBoxContainer entry, CampaignRun run, Character hero, int destination)
    {
        if (QuoteRoadContinuation(run, hero, destination) is not { } choice)
        {
            Add(Loc.T("다음 목적지까지 알려진 길이 없다."), UiPalette.Muted, wrap: true, entry: entry);
            return;
        }

        var cheaper = QuoteRoadContinuation(run, hero, destination, RoadContinuationPreference.LowestToll);
        if (cheaper is { } option && option.Route.GateToll >= choice.Route.GateToll)
            cheaper = null;
        var cautious = choice.Route.ReportedLegs > 0
            ? QuoteRoadContinuation(run, hero, destination, RoadContinuationPreference.FewerBanditReports) : null;
        if (cautious is { } checkedRoad && checkedRoad.Route.ReportedLegs >= choice.Route.ReportedLegs)
            cautious = null;

        bool showFastest = cheaper is not { } lowToll || lowToll.Arrival > choice.Arrival
            || lowToll.Route.ReportedLegs > choice.Route.ReportedLegs;
        bool compare = cautious.HasValue || showFastest && cheaper.HasValue;
        if (showFastest)
            AddChoice(choice, RoadContinuationPreference.Fastest);
        if (cheaper is { } low)
            AddChoice(low, RoadContinuationPreference.LowestToll);
        if (cautious is { } quiet)
            AddChoice(quiet, RoadContinuationPreference.FewerBanditReports);

        void AddChoice((int Junction, RoadItinerary Route, int Arrival) quote, RoadContinuationPreference preference)
        {
            Add(Loc.F("{0}에 들른 뒤, 약 {1}시간, 통행세 은 {2}", run.RegionName(quote.Junction),
                quote.Route.TravelHours, quote.Route.GateToll), UiPalette.Cream, wrap: true, entry: entry);
            var arrival = RoadArrival(run, quote.Arrival - run.World.Tick);
            Add(arrival.Text, arrival.Tint, wrap: true, entry: entry);
            if (quote.Route.FirstSeasonalWait is { } wait)
                Add(SeasonalStopText(run, wait), UiPalette.GoldHi, wrap: true, entry: entry);
            Add(string.Join(" → ", quote.Route.Regions.Select(run.RegionName)), UiPalette.Muted, wrap: true, entry: entry);
            if (BanditWarningLine(run.World, quote.Route) is { } warning)
                Add(warning, BanditWarningTint(quote.Route), wrap: true, entry: entry);

            Button set = HotkeyButtons.Make(!compare ? Loc.T("다음 목적지로 정하기") : preference switch
            {
                RoadContinuationPreference.LowestToll => Loc.T("통행세가 적은 길로 예약"),
                RoadContinuationPreference.FewerBanditReports => Loc.T("산적 제보가 적은 길로 예약"),
                _ => Loc.T("빨리 도착하는 길로 예약"),
            });
            set.Name = $"ReserveOnwardRoad{preference}";
            set.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            set.Pressed += () =>
            {
                if (_run == run && _mapRoadDestination == destination && _showContinuationOnly
                    && QuoteRoadContinuation(run, hero, destination, preference) is { } current
                    && current.Junction == quote.Junction)
                {
                    _queuedRoad = current;
                    _queuedDestination = destination;
                    _queuedPreference = preference;
                    StoreRoadPlan(run);
                    _mapRoadDestination = -1;
                }
                Rebuild();
            };
            entry.AddChild(set);
        }
    }

    private static string? BanditWarningLine(CampaignWorld world, RoadItinerary route)
    {
        if (route.LatestReportDay is not int day)
        {
            return null;
        }
        string recent = day == world.Day ? Loc.T("오늘") : Loc.F("{0}일 전", world.Day - day);
        string reports = Loc.F("산적 제보 {0}구간, 최근 {1}", route.ReportedLegs, recent);
        return route.OlderReportsOnArrival == 0 ? reports
            : reports + "\n" + Loc.F("이대로 가면 {0}구간의 제보는 지날 때쯤 오래된 소식이 된다.", route.OlderReportsOnArrival);
    }

    private static Color BanditWarningTint(RoadItinerary route) =>
        route.OlderReportsOnArrival == route.ReportedLegs ? UiPalette.GoldHi : UiPalette.Vermilion;

    internal (int Junction, RoadItinerary Route, int Arrival)? QueuedRoad(CampaignRun run, Character hero) =>
        _pinnedRoad is { } pin && pin.Run == run && pin.Hero == hero.Id ? _queuedRoad : null;

    // The pinned itinerary belongs to this hero's campaign. It can be consulted even after its lead expires.
    internal (IReadOnlyList<int> Stops, int Leg)? PinnedRoad(CampaignRun run, Character hero, int here)
    {
        if (_pinnedRoad is not { } pin || pin.Run != run || pin.Hero != hero.Id || here == pin.Stops[^1] && hero.TravelTo < 0)
        {
            return null;
        }

        int stop = Array.IndexOf(pin.Stops, here);
        int leg = here == pin.Origin ? 0 : stop >= 0 && stop + 1 < pin.Stops.Length ? stop + 1 : -1;
        return (pin.Stops, leg);
    }

    private void UpdatePinnedRoad()
    {
        if (_pinnedRoad is not { } pin)
        {
            return;
        }

        if (pin.Run != _run || pin.Run.Hero is not { IsAlive: true } hero || pin.Hero != hero.Id)
        {
            _pinnedRoad = null;
            _queuedRoad = null;
            _queuedDestination = -1;
            _unreachableRoadStop = -1;
            StoreRoadPlan(pin.Run);
            return;
        }

        int where = pin.Run.World.LocationOf(hero);
        if (pin.Run.RoadPlan is { Shelter: { } shelter } road)
        {
            int current = where == pin.Origin ? -1 : Array.IndexOf(pin.Stops, where);
            if (current > Array.IndexOf(pin.Stops, shelter.Region) || where == shelter.Region && hero.TravelTo >= 0)
                pin.Run.RoadPlan = road with { Shelter = null };
        }
        if (hero.TravelTo < 0 && where == pin.Stops[0] && Array.IndexOf(pin.Stops, pin.Origin) > 0)
        {
            // A reroute from the next stop can pass back through the original starting point.
            _pinnedRoad = (pin.Run, pin.Hero, where, pin.Stops[1..], pin.Lead);
            StoreRoadPlan(pin.Run);
            if (BookOpen && _page == RoadPage)
                Rebuild();
            return;
        }
        if (where == pin.Stops[^1] && hero.TravelTo < 0)
        {
            _roadArrival = where;
            _pinnedRoad = null;
            if (_queuedDestination >= 0)
            {
                int destination = _queuedDestination;
                if (pin.Run.World.RoadContinuation(hero, where, destination, preference: _queuedPreference) is { } updated)
                {
                    _pinnedRoad = (pin.Run, hero.Id, where, updated.Regions.ToArray(), null);
                }
                else
                {
                    _unreachableRoadStop = destination;
                }
                _queuedRoad = null;
                _queuedDestination = -1;
            }
            StoreRoadPlan(pin.Run, keepShelter: false);
            if (BookOpen && _page == RoadPage)
            {
                Rebuild();
            }
        }
    }

    private void AddRoadCampPacking(Container row, CampaignRun run, Character hero, int next, RoadCampSupplies stock, Func<bool> available)
    {
        int meals = stock.CanBuyBeforeLeaving;
        bool replacesKitchenMeal = run.World.QuoteRoadDeparture(hero, next) is { GivenRations: > 0 };
        string label = replacesKitchenMeal ? "부엌의 한 끼 대신 {0}끼 사기 (은 {1})" : "야영용 길양식 {0}끼 사기 (은 {1})";
        Button pack = HotkeyButtons.Make(Loc.F(label, meals, meals * CampaignWorld.MealPrice));
        pack.Name = $"PackForRoadCamp{next}";
        pack.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        if (replacesKitchenMeal)
            pack.TooltipText = Loc.T("길양식을 미리 사 두면 부엌에서 내주는 한 끼는 받지 않는다.");
        pack.Pressed += () =>
        {
            if (_run == run && run.Hero == hero && available()
                && run.World.ForecastRoadCampSupplies(hero, next)?.CanBuyBeforeLeaving == meals)
            {
                run.Pack(meals);
                run.StepOnce();
            }
            Rebuild();
        };
        row.AddChild(pack);
    }

    private void AddPinnedRoad(CampaignRun run, Character hero, int here)
    {
        if (_roadArrival >= 0)
        {
            if (_roadArrival == here)
            {
                Add(Loc.F("{0} 도착", run.RegionName(here)), UiPalette.GoldHi);
            }
            _roadArrival = -1;
        }

        if (_unreachableRoadStop >= 0)
        {
            Add(Loc.F("다음 목적지 {0}까지 길을 다시 찾아야 한다.", run.RegionName(_unreachableRoadStop)),
                UiPalette.GoldHi, wrap: true);
        }

        if (PinnedRoad(run, hero, here) is not { } plan)
        {
            return;
        }

        var entry = new VBoxContainer();
        _rows!.AddChild(entry);
        RoadLead? lead = _pinnedRoad!.Value.Lead;
        Add(Loc.F("{0}까지 가는 길", run.RegionName(plan.Stops[^1])), UiPalette.GoldHi, wrap: true, entry: entry);
        if (lead is { Kind: RoadLeadKind.Mission } errand)
        {
            Mission? mission = run.World.Missions.FirstOrDefault(item => item.Id == errand.Id);
            if (mission is { State: MissionState.Open } && run.World.MissionRoadLead(hero, mission) is not null)
                AddMissionRoadLink(entry, run, mission);
            else if (mission is { State: MissionState.Taken } && mission.Assignee == hero.Id && run.World.Day <= mission.DueDay)
                Add(MissionLeadTitle(run, mission), UiPalette.Sky, wrap: true, entry: entry);
            else
                lead = null;
        }
        if (lead is { Kind: RoadLeadKind.Rumour } source)
        {
            if (run.World.Rumours.FirstOrDefault(rumour => rumour.Id == source.Id) is { } watched && !watched.Debunked)
                Add(RoadRumourTitle(run, watched, source.Region), UiPalette.Sky, wrap: true, entry: entry);
            else
                Add(Loc.T("이 소문은 더 이상 조사할 수 없다."), UiPalette.CreamLo, wrap: true, entry: entry);
        }
        if (lead is { Kind: RoadLeadKind.MemorialVisit } memorial)
            Add(Loc.F("유족의 전갈, {0}", run.PersonName(memorial.Id)), UiPalette.Sky, wrap: true, entry: entry);
        if (lead is { Kind: RoadLeadKind.TravellerDirections } directions)
            Add(Loc.F("길손 {0}에게 들은 행선지", run.PersonName(directions.Id)), UiPalette.Sky, wrap: true, entry: entry);

        ActivityDef? trainingLesson = run.TrainingVisit is { } studyTrip && studyTrip.Region == plan.Stops[^1]
            ? TrainingRoadLesson(run, studyTrip.Activity) : null;
        if (trainingLesson is { } lesson)
            Add(Loc.F("{0} 수련", lesson.Names.Local()), UiPalette.Sky, wrap: true, entry: entry);
        if (run.FamilyVisit is { } family && family.Region == plan.Stops[^1])
        {
            Add(Loc.F("{0} 만나러 가는 길", PeopleText.Object(run.PersonName(family.Person))), UiPalette.Sky, wrap: true, entry: entry);
            if (run.World.CharacterById(family.Person) is { } relative && run.PendingSiblingReunion(relative) is not null)
                Add(Loc.T("형제자매에게 어린 시절의 이야기를 꺼내는 길"), UiPalette.CreamLo, wrap: true, entry: entry);
            if (lead is null or { Kind: RoadLeadKind.ChildhoodLesson })
                lead = run.ChildhoodVisitLead(family.Person, family.Region, lead);
            AddChildhoodVisitDeadline(entry, run, lead);
            if (_builtPinnedFamilyVisit is { } visit)
            {
                if (visit.Town != visit.Visit.Region && run.FamilyRoadWaitStop is { Length: > 0 } familyStop)
                    Add(familyStop, UiPalette.GoldHi, wrap: true, entry: entry);
                AddFamilyRouteUpdate(entry, run, hero, visit);
            }
        }
        if (run.DojoVisit is { } training && training.Region == plan.Stops[^1]
            && run.World.DojoIndexOf(training.School) is >= 0 and var school)
        {
            Add(Loc.F("수련, {0}", run.World.DojoDefs[school].Names.Local()), UiPalette.Sky, wrap: true, entry: entry);
        }
        string detail = plan.Leg < 0
            ? Loc.T("계획한 경로에서 벗어남")
            : string.Join(" → ", plan.Stops.Skip(plan.Leg).Select(run.RegionName));
        Add(detail, UiPalette.Cream, wrap: true, entry: entry);
        int next = plan.Leg >= 0 ? plan.Stops[plan.Leg] : -1;
        var shownFamilyVisit = _builtPinnedFamilyVisit;
        bool familyAway = shownFamilyVisit is { } shown && shown.Town != shown.Visit.Region;
        bool waitingSeasonal = next >= 0 && run.SeasonalRoadDestination == next;
        bool waiting = waitingSeasonal || next >= 0 && run.RoadEbbDestination == next;
        bool ready = next >= 0 && run.ReadyRoadEbbDestination == next;
        bool floodRisk = ready && run.World.ForecastTidalDeparture(hero, next) is { FloodNow: true };
        bool seasonalClosure = next >= 0 && hero.TravelTo < 0 && run.World.TravelObstacle(hero, next) == "seasonal_crossing";
        bool interrupted = plan.Leg < 0 || seasonalClosure;
        int? waitedTicks = null;
        int? waitedToll = null;
        int? plannedTicks = null;
        RoadSeasonalPassage? plannedCrossing = null;
        bool plannedCamp = false;
        bool canWaitForSeasonalRoad = false;
        CampaignWorld world = run.World;
        RoadRestStop? plannedShelter = run.RoadPlan?.Shelter;
        bool restWouldMissDeadline = plannedShelter is { } shelter && !familyAway
            && AddPlannedShelter(entry, run, hero, plan.Stops, plan.Leg, shelter, lead);
        bool sleepingHere = hero.TravelTo < 0 && world.IsAsleep(hero);
        if (sleepingHere && world.DailyOf(hero.Id) is { } needs)
        {
            Add(Loc.F("{0}에 일어나면 여정을 이어갈 수 있다.", run.Clock(needs.SleepUntil)), UiPalette.GoldHi, wrap: true, entry: entry);
        }
        else if (seasonalClosure)
        {
            if ((waitingSeasonal ? run.SeasonalRoadOpensAt : world.ForecastSeasonalDeparture(hero, next)) is int departure)
            {
                canWaitForSeasonalRoad = !waitingSeasonal && departure > world.Tick;
                if (!waitingSeasonal)
                    Add(SeasonalDepartureText(run, departure, world.IsIceRoad(here, next)), UiPalette.GoldHi, wrap: true, entry: entry);
                if (SeasonalDeadlineText(run, here, next, departure) is { } deadline)
                    Add(deadline, UiPalette.CreamLo, wrap: true, entry: entry);
                if (world.ForecastPinnedRoad(hero, plan.Stops, plan.Leg, departure, allowSeasonalWait: true) is { } forecast)
                {
                    waitedTicks = forecast.Ticks;
                    waitedToll = forecast.GateToll;
                    plannedCrossing = forecast.FirstSeasonalPassage;
                    if (forecast.FirstSeasonalWait is { } later)
                        Add(SeasonalStopText(run, later), UiPalette.GoldHi, wrap: true, entry: entry);
                    AddJourneyForecast(entry, run, lead, forecast.Ticks, forecast.GateToll, forecast.FirstCamp, afterOpening: true);
                    if (trainingLesson is not null)
                        AddTrainingRoadForecast(entry, hero, trainingLesson, forecast.Ticks, forecast.GateToll);
                }
                else
                {
                    Add(Loc.T("길이 열린 뒤에도 남은 여정의 도착 시각을 계산할 수 없다."), UiPalette.Vermilion, wrap: true, entry: entry);
                }
            }
            else
            {
                Add(CampaignScene.SeasonalCrossingNotice(world, here, next), UiPalette.GoldHi, wrap: true, entry: entry);
            }
        }
        else if (!waiting && !ready && plan.Leg >= 0 && (hero.TravelTo < 0 || hero.TravelTo == next) && !world.IsHalted(hero))
        {
            if (world.ForecastPinnedRoad(hero, plan.Stops, plan.Leg, world.Tick, allowSeasonalWait: true) is { } forecast)
            {
                plannedTicks = forecast.Ticks;
                plannedCrossing = forecast.FirstSeasonalPassage;
                plannedCamp = forecast.FirstCamp.HasValue;
                if (forecast.FirstSeasonalWait is { } later)
                {
                    interrupted = true;
                    waitedTicks = forecast.Ticks;
                    waitedToll = forecast.GateToll;
                    Add(SeasonalStopText(run, later), UiPalette.GoldHi, wrap: true, entry: entry);
                }
                if (forecast.FirstSeasonalWait is null && forecast.FirstSeasonalPassage is { } passage
                    && SeasonalDeadlineText(run, passage.From, passage.To, passage.Departure) is { } deadline)
                    Add(deadline, UiPalette.GoldHi, wrap: true, entry: entry);
                AddJourneyForecast(entry, run, lead, forecast.Ticks, forecast.GateToll, forecast.FirstCamp);
                if (forecast.FirstCamp.HasValue && world.ForecastRoadCampSupplies(hero, next) is { } supplies)
                {
                    Add(run.RoadCampSupplyLine(supplies), supplies.RationsAtBedtime > 0 ? UiPalette.CreamLo : UiPalette.GoldHi,
                        wrap: true, entry: entry);
                    if (supplies.CanBuyBeforeLeaving > 0)
                        AddRoadCampPacking(entry, run, hero, next, supplies, SamePlannedLeg);
                }
                if (trainingLesson is not null)
                {
                    int rationSilver = hero.TravelTo < 0 ? world.QuoteRoadDeparture(hero, next)?.RationSilver ?? 0 : 0;
                    AddTrainingRoadForecast(entry, hero, trainingLesson, forecast.Ticks, forecast.GateToll, rationSilver);
                }
            }
            else
            {
                interrupted = true;
                Add(Loc.T("예상 시각에 계절길을 건널 수 없다."), UiPalette.Vermilion, wrap: true, entry: entry);
            }
        }

        var outlook = next >= 0 && !waiting && !ready ? TidalOutlook(run.World, hero, next) : null;
        if (!ready && next >= 0 && DepartureExpenses(run, hero, next) is { } expenses)
        {
            Add(expenses, UiPalette.Muted, wrap: true, entry: entry);
        }
        if (next >= 0 && hero.TravelTo < 0 && LastRoadReading(run.World, hero, next) is { } reading)
        {
            Add(reading, UiPalette.Sky, wrap: true, entry: entry);
        }
        if (waiting)
        {
            _roadWaitCountdown = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, color: UiPalette.GoldHi);
            _roadWaitCountdown.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            entry.AddChild(_roadWaitCountdown);
            UpdateRoadWaitCountdown();
        }
        else if (next >= 0 && run.ReadySeasonalRoadDestination == next)
        {
            Add(Loc.T("계절길이 열렸다. 이제 출발할 수 있다."), UiPalette.Jade, wrap: true, entry: entry);
        }
        else if (ready)
        {
            Add(Loc.T("썰물에 맞춰 시간이 멈췄다. 출발할 길을 고르자."), UiPalette.Jade, wrap: true, entry: entry);
            if (floodRisk)
            {
                Add(Loc.T("해안길은 건너는 도중 물이 찰 수 있다."), UiPalette.GoldHi, wrap: true, entry: entry);
            }
        }
        else if (outlook is { } tide)
        {
            Add(tide.Text, tide.Tint, wrap: true, entry: entry);
        }

        bool plannedRestHere = !sleepingHere && !waiting && !ready && !familyAway && !restWouldMissDeadline && plan.Leg >= 0
            && plannedShelter is { } preferredRest && run.CanRestAtRoadStop(preferredRest);
        int? banditDeparture = waitingSeasonal ? run.SeasonalRoadOpensAt : waiting ? run.RoadEbbOpensAt : null;
        if (sleepingHere && world.DailyOf(hero.Id) is { } sleepingNeeds)
            banditDeparture = Math.Max(banditDeparture ?? world.Tick, sleepingNeeds.SleepUntil);
        if (plannedRestHere && plannedShelter is { } stop
            && world.ForecastRoadRestStop(hero, stop, plan.Stops, plan.Leg, banditDeparture ?? world.Tick) is { } rest)
            banditDeparture = rest.Wake;
        RoadBanditOutlook? bandits = world.ForecastRoadBanditOutlook(hero, plan.Stops, plan.Leg, banditDeparture, plannedShelter);
        if (bandits is { Report: var warning } forecastBandits)
        {
            string line = world.RecentBanditRetreat(hero) is { Kind: JournalKind.BanditRetreat } retreat
                && retreat.Value == warning.Way
                ? Loc.F("{0} 방면에서 산적이 길을 막았다.", run.RegionName(warning.To))
                : Loc.F("산적 제보, {0}에서 {1}로 가는 길 ({2})",
                    run.RegionName(warning.From), run.RegionName(warning.To), run.DayOf(warning.Day * CampaignWorld.TicksPerDay));
            Add(line, forecastBandits.OlderOnArrival ? UiPalette.GoldHi : UiPalette.Vermilion, wrap: true, entry: entry);
            if (forecastBandits.OlderOnArrival && forecastBandits.AgeAtEntry is int age)
                Add(Loc.F("이 구간을 지날 때는 {0}일 지난 제보다.", age), UiPalette.Muted, wrap: true, entry: entry);
        }
        if ((bandits.HasValue || interrupted && !waiting && !ready || waitingSeasonal) && !familyAway && hero.TravelTo < 0
            && !sleepingHere && _mapRoadDestination < 0 && _mapRoadVisitPerson < 0)
        {
            AddPinnedRouteAlternatives(entry, run, hero, here, plan.Leg, lead, waitedTicks, plannedTicks, bandits?.Report.Way ?? -1,
                waitedToll, seasonalClosure || waitingSeasonal ? next : null);
        }
        if (!familyAway && hero.TravelTo >= 0 && _mapRoadDestination < 0 && _mapRoadVisitPerson < 0)
            AddRoadDetourAfterLanding(entry, run, hero, here, plan.Stops, plan.Leg, lead, plannedTicks);

        var actions = new HBoxContainer();
        entry.AddChild(actions);
        if (waiting)
        {
            bool paused = run.Time.PlayerPaused;
            Button clock = HotkeyButtons.Make(paused ? Loc.T("대기 재개") : Loc.T("대기 잠시 멈추기"));
            clock.Pressed += () =>
            {
                if (SamePlannedLeg() && StillWaiting() && run.Time.PlayerPaused == paused)
                {
                    if (paused)
                    {
                        if (waitingSeasonal)
                        {
                            if (run.ResumeSeasonalRoadWait(next))
                                SeasonalRoadWaitStarted?.Invoke();
                        }
                        else
                        {
                            run.ResumeRoadEbb(next);
                        }
                    }
                    else
                    {
                        run.Time.Pause();
                    }
                }
                Rebuild();
            };
            actions.AddChild(clock);

            Button cancel = HotkeyButtons.Make(waitingSeasonal ? Loc.T("대기 취소") : Loc.T("물때 대기 취소"));
            cancel.Pressed += () =>
            {
                if (StillWaiting() && SamePlannedLeg())
                    StopRoadWait();
                Rebuild();
            };
            actions.AddChild(cancel);
        }
        else if (canWaitForSeasonalRoad && !familyAway)
        {
            Button wait = HotkeyButtons.Make(Loc.T("계절길이 열릴 때까지 기다리기"));
            wait.Pressed += () =>
            {
                if (SamePlannedLeg() && run.WaitForSeasonalRoad(next))
                    SeasonalRoadWaitStarted?.Invoke();
                Rebuild();
            };
            actions.AddChild(wait);
        }
        else if (next >= 0 && hero.TravelTo < 0 && run.World.TravelObstacle(hero, next) is null)
        {
            if (ready && run.World.QuoteRoadDeparture(hero, next) is { } coast
                && run.World.QuoteRoadDeparture(hero, next, cliffPath: true) is { } cliff)
            {
                AddDeparture(Loc.F("해안길로 출발 (약 {0})", TimeText.Duration(coast.TravelTicks)),
                    cliffPath: false, primary: !floodRisk, quote: coast);
                AddDeparture(Loc.F("절벽길로 출발 (약 {0})", TimeText.Duration(cliff.TravelTicks)),
                    cliffPath: true, primary: floodRisk, quote: cliff);
            }
            else
            {
                AddDeparture(Loc.F("{0} 방면으로 출발", run.RegionName(next)), cliffPath: false);
            }

            if (!familyAway && outlook is not null && !run.World.IsLowTide(run.World.Tick) && run.RoadEbbDestination is null)
            {
                Button wait = HotkeyButtons.Make(Loc.T("다음 썰물까지 기다리기"));
                wait.Pressed += () =>
                {
                    if (SamePlannedLeg())
                    {
                        run.WaitForRoadEbb(next);
                    }
                    Rebuild();
                };
                actions.AddChild(wait);
            }
        }

        if (!sleepingHere && !waiting && !ready && !familyAway && plan.Leg >= 0 && run.InFields?.Invoke() != true
            && run.AwaitingBattle is null && run.AutoResolvingBattle is null)
        {
            var restOptions = new List<RoadInnStop>(5);
            foreach (RoadRestStop place in world.KnownRoadRestStops(hero).Where(place => place.Region == here))
            {
                if (world.ForecastRoadRestStop(hero, place, plan.Stops, plan.Leg) is { } offer)
                    restOptions.Add(offer);
            }
            if (world.ForecastRoadInnStopBeforeCrossing(hero, plan.Stops, plan.Leg) is { Hours: not (2 or 4 or 8) } crossingRest)
                restOptions.Add(crossingRest);
            foreach (int hours in new[] { 2, 4, 8 })
            {
                if (world.ForecastRoadInnStop(hero, plan.Stops, plan.Leg, hours) is { } offer)
                    restOptions.Add(offer);
            }
            if (restOptions.Count > 0)
                AddRoadRestOptions(entry, run, restOptions.OrderBy(stop => stop.RecordedStop.HasValue ? 0 : stop.Hours).ToArray(),
                    lead, plannedTicks ?? waitedTicks, plannedCrossing, plannedCamp, RefreshRest,
                    plannedShelter, emphasizePlannedShelter: !restWouldMissDeadline);
        }

        RoadInnStop? RefreshRest(RoadInnStop shown)
        {
            if (!SamePlannedLeg() || run.InFields?.Invoke() == true || run.AwaitingBattle is not null || run.AutoResolvingBattle is not null
                || run.SeasonalRoadDestination is not null || run.RoadEbbDestination is not null
                || PinnedRoad(run, hero, here) is not { } current || current.Leg != plan.Leg || !current.Stops.SequenceEqual(plan.Stops))
                return null;

            return shown.RecordedStop is { } place ? world.ForecastRoadRestStop(hero, place, current.Stops, current.Leg)
                : world.ForecastRoadInnStop(hero, current.Stops, current.Leg, shown.Hours);
        }

        bool StillWaiting() => waitingSeasonal ? run.SeasonalRoadDestination == next : run.RoadEbbDestination == next;

        bool SamePlannedLeg() =>
            _run == run && BookOpen && _page == RoadPage && hero.TravelTo < 0 && run.World.LocationOf(hero) == here
            && shownFamilyVisit == PinnedFamilyVisit(run, hero, here)
            && PinnedRoad(run, hero, here) is { Leg: >= 0 } current && current.Stops[current.Leg] == next;

        void AddDeparture(string text, bool cliffPath, bool primary = true, RoadDepartureQuote? quote = null)
        {
            Button depart = Widgets.Button(text, Vector2.Zero, new Vector2(0f, 17f),
                primary: primary && !familyAway && !plannedRestHere, icon: "map", small: true);
            if (quote is { } estimate)
            {
                depart.TooltipText = LifeText.FirstLegExpenses(estimate);
            }
            depart.Pressed += () =>
            {
                if (!SamePlannedLeg() || run.RoadEbbDestination is not null
                    || ready && run.ReadyRoadEbbDestination != next || run.World.QuoteRoadDeparture(hero, next, cliffPath) is null)
                {
                    Rebuild();
                    return;
                }

                RoadDepartureRequested?.Invoke(next, cliffPath, Close);
            };
            actions.AddChild(depart);
        }
        if (_queuedDestination >= 0)
        {
            _queuedRoad = QuoteRoadContinuation(run, hero, _queuedDestination, _queuedPreference);
            if (_queuedRoad is { } queued)
            {
                Add(Loc.F("그다음, {0}, 약 {1}시간, 통행세 은 {2}",
                    run.RegionName(_queuedDestination), queued.Route.TravelHours, queued.Route.GateToll),
                    UiPalette.Sky, wrap: true, entry: entry);
                if (_queuedPreference == RoadContinuationPreference.LowestToll)
                    Add(Loc.T("통행세가 적은 길로 예약됨"), UiPalette.Muted, wrap: true, entry: entry);
                if (_queuedPreference == RoadContinuationPreference.FewerBanditReports)
                    Add(Loc.T("산적 제보가 적은 길로 예약됨"), UiPalette.Muted, wrap: true, entry: entry);
                if (BanditWarningLine(world, queued.Route) is { } queuedWarning)
                    Add(queuedWarning, BanditWarningTint(queued.Route), wrap: true, entry: entry);
                var arrival = RoadArrival(run, queued.Arrival - world.Tick);
                Add(arrival.Text, arrival.Tint, wrap: true, entry: entry);
                if (queued.Route.FirstSeasonalWait is { } wait)
                    Add(SeasonalStopText(run, wait), UiPalette.GoldHi, wrap: true, entry: entry);
            }
            else
            {
                Add(Loc.F("다음 목적지 {0}까지 길을 다시 찾아야 한다.", run.RegionName(_queuedDestination)),
                    UiPalette.Muted, wrap: true, entry: entry);
            }
            Button drop = HotkeyButtons.Make(Loc.T("다음 목적지 빼기"));
            drop.Pressed += () =>
            {
                _queuedRoad = null;
                _queuedDestination = -1;
                StoreRoadPlan(run);
                Rebuild();
            };
            actions.AddChild(drop);
        }
        else
        {
            Add(Loc.T("정차 중 지도에서 Shift+우클릭으로 다음 목적지를 고른다."),
                UiPalette.Muted, wrap: true, entry: entry);
        }
        Button clear = HotkeyButtons.Make(Loc.T("경로 지우기"));
        clear.Pressed += () =>
        {
            StopRoadWait();
            if (run.DojoVisit is { } visit && plan.Stops[^1] == visit.Region)
                run.DojoVisit = null;
            if (run.FamilyVisit is { } familyVisit && plan.Stops[^1] == familyVisit.Region)
                run.FamilyVisit = null;
            if (run.TrainingVisit is { } trainingVisit && plan.Stops[^1] == trainingVisit.Region)
                run.TrainingVisit = null;
            if (run.RumourVisit is { } rumourVisit && plan.Stops[^1] == rumourVisit.Region)
                run.RumourVisit = null;
            _pinnedRoad = null;
            _queuedRoad = null;
            _queuedDestination = -1;
            _unreachableRoadStop = -1;
            _comparingPinnedStops = null;
            StoreRoadPlan(run);
            Rebuild();
        };
        actions.AddChild(clear);
        entry.AddChild(new HSeparator());
    }

    private void AddRoadDetourAfterLanding(VBoxContainer entry, CampaignRun run, Character hero, int here,
        IReadOnlyList<int> stops, int leg, RoadLead? lead, int? plannedTicks)
    {
        CampaignWorld world = run.World;
        if (world.RoadDetourAfterCurrentLeg(hero, stops, leg, run.RoadPlan?.Shelter) is not { } detour)
            return;

        RoadItinerary route = detour.Route;
        Add(Loc.F("{0}에 도착한 뒤 {1}에서 {2}로 가는 길을 피할 수 있다.", run.RegionName(hero.TravelTo),
            run.RegionName(detour.Warning.From), run.RegionName(detour.Warning.To)), UiPalette.GoldHi, wrap: true, entry: entry);
        Add(string.Join(" → ", route.Regions.Select(run.RegionName)), UiPalette.Muted, wrap: true, entry: entry);
        if (plannedTicks is int planned && route.TravelTicks != planned)
        {
            string duration = TimeText.JourneyDuration(Math.Abs(route.TravelTicks - planned));
            Add(route.TravelTicks > planned ? Loc.F("지금 경로보다 {0} 더 걸림", duration)
                : Loc.F("지금 경로보다 {0} 빠름", duration), UiPalette.Muted, wrap: true, entry: entry);
        }
        AddJourneyForecast(entry, run, lead, route.TravelTicks, route.GateToll, route.FirstCamp);
        if (route.FirstSeasonalWait is { } wait)
            Add(SeasonalStopText(run, wait), UiPalette.GoldHi, wrap: true, entry: entry);
        if (BanditWarningLine(world, route) is { } warning)
            Add(warning, BanditWarningTint(route), wrap: true, entry: entry);
        else
            Add(Loc.T("이 경로의 남은 구간에는 최근 산적 제보가 없다."), UiPalette.Muted, wrap: true, entry: entry);

        Button choose = HotkeyButtons.Make(Loc.T("도착 후 우회로 예약"), "map");
        choose.Name = "ReserveRoadDetourAfterLanding";
        choose.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        if (detour.Outlook is { OlderOnArrival: true, AgeAtEntry: int age })
            choose.TooltipText = Loc.F("이 구간을 지날 때는 {0}일 지난 제보다.", age);
        choose.Pressed += () =>
        {
            FamilyRouteLocation? family = PinnedFamilyVisit(run, hero, Here(run));
            if (_run == run && BookOpen && _page == RoadPage && world.LocationOf(hero) == here
                && PinnedRoad(run, hero, here) is { } current && ReferenceEquals(stops, current.Stops) && current.Leg == leg
                && (family is not { } visit || visit.Town == visit.Visit.Region)
                && world.RoadDetourAfterCurrentLeg(hero, stops, leg, run.RoadPlan?.Shelter) is { } updated && updated.Warning == detour.Warning
                && updated.Outlook?.OlderOnArrival == detour.Outlook?.OlderOnArrival
                && updated.Route.GateToll == route.GateToll && updated.Route.ReportedLegs == route.ReportedLegs
                && updated.Route.LatestReportDay == route.LatestReportDay && updated.Route.Regions.SequenceEqual(route.Regions))
            {
                RoadRestStop? shelter = run.RoadPlan?.Shelter;
                PinRoad(run, hero, here, updated.Route.Regions.ToArray(), lead, replacingPath: true,
                    plannedShelter: shelter is { } stop && updated.Route.Regions.Contains(stop.Region) ? stop : null);
            }
            Rebuild();
        };
        entry.AddChild(choose);
    }

    private void AddPinnedRouteAlternatives(VBoxContainer entry, CampaignRun run, Character hero, int here, int leg,
        RoadLead? lead, int? waitedTicks, int? plannedTicks, int reportedWay, int? waitedToll, int? waitingCrossing)
    {
        if (_pinnedRoad is not { } pin)
            return;

        int destination = pin.Stops[^1];
        IEnumerable<int> remaining = leg >= 0 ? pin.Stops.Skip(leg) : Array.Empty<int>();
        var alternatives = new List<RoadItinerary>(3);
        bool CanLeaveNow(RoadItinerary route) => waitingCrossing is not int crossing
            || route.Regions[0] != crossing && run.World.TravelObstacle(hero, route.Regions[0]) is null;
        if (reportedWay >= 0 && run.World.RoadDetourAround(hero, destination, reportedWay) is { } detour
            && CanLeaveNow(detour) && !detour.Regions.SequenceEqual(remaining))
            alternatives.Add(detour);
        foreach (RoadItinerary route in run.World.RoadItineraries(hero, destination))
        {
            if (alternatives.Count == 3)
                break;
            if (CanLeaveNow(route) && !route.Regions.SequenceEqual(remaining) && !alternatives.Any(other => other.Regions.SequenceEqual(route.Regions)))
                alternatives.Add(reportedWay >= 0 && route.Kind == RoadItineraryKind.BanditDetour
                    ? route with { Kind = RoadItineraryKind.Alternate } : route);
        }
        if (reportedWay >= 0 && !alternatives.Any(route => route.Kind == RoadItineraryKind.BanditDetour))
            Add(Loc.T("지금 아는 길로는 이 소굴을 우회할 수 없다."), UiPalette.GoldHi, wrap: true, entry: entry);
        if (alternatives.Count == 0)
        {
            if (reportedWay < 0)
                Add(Loc.T("지금 확인할 수 있는 다른 길이 없다."), UiPalette.Muted, wrap: true, entry: entry);
            return;
        }

        bool expanded = ReferenceEquals(_comparingPinnedStops, pin.Stops);
        FamilyRouteLocation? family = _builtPinnedFamilyVisit;
        bool StillHere() => _run == run && BookOpen && _page == RoadPage && hero.TravelTo < 0
            && !run.World.IsAsleep(hero) && run.World.LocationOf(hero) == here && ReferenceEquals(_pinnedRoad?.Stops, pin.Stops)
            && PinnedFamilyVisit(run, hero, here) == family;

        string comparison = Loc.T("다른 길 비교");
        if (waitingCrossing.HasValue && waitedTicks is int waiting)
        {
            int fastest = alternatives.Min(route => route.TravelTicks);
            if (lead is { } deadline && run.World.RoadDeadlineMargin(deadline, waiting) is <= 0
                && run.World.RoadDeadlineMargin(deadline, fastest) is > 0)
                comparison = Loc.T("기한에 맞는 우회로 비교");
            else if (fastest < waiting)
                comparison = Loc.F("우회로 비교 (최대 {0} 단축)", TimeText.JourneyDuration(waiting - fastest));
        }
        Button compare = HotkeyButtons.Make(expanded ? Loc.T("경로 접기") : comparison, "map");
        compare.Name = "ComparePinnedRoadAlternatives";
        compare.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        compare.Pressed += () =>
        {
            if (StillHere())
                _comparingPinnedStops = expanded ? null : pin.Stops;
            Rebuild();
        };
        entry.AddChild(compare);
        if (expanded)
            AddRouteChoices(entry, run, hero, destination, lead, StillHere,
                replacementRoutes: alternatives, comparedWaitTicks: waitedTicks,
                reportedWay: reportedWay, comparedPinnedTicks: plannedTicks, comparedWaitToll: waitedToll);
    }

    private void AddChildhoodVisitDeadline(VBoxContainer entry, CampaignRun run, RoadLead? lead)
    {
        if (lead is not { Kind: RoadLeadKind.ChildhoodLesson, DueDay: int due })
            return;

        int closes = (int)Math.Min(int.MaxValue, ((long)due + 1) * CampaignWorld.TicksPerDay);
        string date = run.DayOf(closes);
        Add(Loc.F("{0} 전까지 이야기할 수 있다.", date), UiPalette.GoldHi, wrap: true, entry: entry);
    }

    private void AddJourneyForecast(VBoxContainer entry, CampaignRun run, RoadLead? lead, int ticks, int toll,
        RoadCampForecast? firstCamp, bool afterOpening = false)
    {
        int hours = (int)(((long)ticks + CampaignWorld.TicksPerHour - 1) / CampaignWorld.TicksPerHour);
        string total = afterOpening
            ? Loc.F("개방을 기다리면 약 {0}, 통행세 은 {1}", TimeText.JourneyDuration(ticks), toll)
            : Loc.F("남은 여정, 약 {0}시간, 통행세 은 {1}", hours, toll);
        Add(total, UiPalette.Muted, wrap: true, entry: entry);
        var arrival = RoadArrival(run, ticks);
        Add(arrival.Text, arrival.Tint, wrap: true, entry: entry);
        if (firstCamp is { } overnight)
            Add(RoadCampOutlook(run, overnight), UiPalette.GoldHi, wrap: true, entry: entry);
        if (JourneyDeadline(run.World, lead, ticks) is { } deadline)
            Add(deadline.Text, deadline.Tint, wrap: true, entry: entry);
    }

    private bool AddPlannedShelter(VBoxContainer entry, CampaignRun run, Character hero, IReadOnlyList<int> stops, int leg,
        RoadRestStop shelter, RoadLead? lead)
    {
        CampaignWorld world = run.World;
        RoadShelterPlanReview review = Review();
        bool skipRestForDeadline = review.ContinueTicks is int direct && review.RestTicks is int delayed && lead is { } errand
            && world.RoadDeadlineMargin(errand, direct) is > 0 && world.RoadDeadlineMargin(errand, delayed) is <= 0;
        Add(Loc.F("쉬어 갈 곳, {0}의 {1}", run.RegionName(shelter.Region), LifeText.RoadRestStopName(shelter.Kind)),
            UiPalette.Jade, wrap: true, entry: entry);
        if (review.RestTicks is int restTicks)
        {
            var arrival = RoadArrival(run, restTicks, afterShelter: true);
            Add(arrival.Text, arrival.Tint, wrap: true, entry: entry);
            if (review.LaterOpening is { } opening)
                Add(ShelterCrossingDelay(run, opening), UiPalette.GoldHi, wrap: true, entry: entry);
            if (JourneyDeadline(world, lead, restTicks) is { } deadline)
                Add(deadline.Text, deadline.Tint, wrap: true, entry: entry);
            if (skipRestForDeadline)
                Add(Loc.T("이대로 쉬지 않고 가면 기한을 맞출 수 있다."), UiPalette.Jade, wrap: true, entry: entry);
        }
        else if (world.LocationOf(hero) == shelter.Region && world.RoadRestStopAvailableDay(hero, shelter) is int day)
        {
            int tick = day * CampaignWorld.TicksPerDay;
            Add(Loc.F("{0}부터 다시 쉴 수 있다.", run.CalendarDateWithYear(tick, run.DayOf(tick))),
                UiPalette.CreamLo, wrap: true, entry: entry);
        }
        else if (leg >= 0 && world.LocationOf(hero) != shelter.Region && !run.Sleeping)
        {
            Add(Loc.T("지금 상황에서는 이 쉼터에 들렀을 때의 도착 시각을 예상하기 어렵다."), UiPalette.GoldHi, wrap: true, entry: entry);
        }

        Button remove = HotkeyButtons.Make(Loc.T("쉼터를 계획에서 빼기"));
        remove.Name = "RemovePlannedRoadShelter";
        remove.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        remove.Pressed += () =>
        {
            if (_run == run && run.RoadPlan is { } road && road.Shelter == shelter)
                run.RoadPlan = road with { Shelter = null };
            Rebuild();
        };
        entry.AddChild(remove);

        if (review.Shortcut is not { } shortcut || !CanChangeRoad())
            return skipRestForDeadline;

        var quickerArrival = RoadArrival(run, shortcut.TravelTicks);
        Add(Loc.F("쉼터를 빼고 빠른 길로 가면 약 {0}, 통행세 은 {1}",
            TimeText.JourneyDuration(shortcut.TravelTicks), shortcut.GateToll), UiPalette.Sky, wrap: true, entry: entry);
        Add(quickerArrival.Text, quickerArrival.Tint, wrap: true, entry: entry);
        if (JourneyDeadline(world, lead, shortcut.TravelTicks) is { } shortcutDeadline)
            Add(shortcutDeadline.Text, shortcutDeadline.Tint, wrap: true, entry: entry);
        if (shortcut.FirstSeasonalWait is { } wait)
            Add(SeasonalStopText(run, wait), UiPalette.GoldHi, wrap: true, entry: entry);
        if (BanditWarningLine(world, shortcut) is { } warning)
            Add(warning, BanditWarningTint(shortcut), wrap: true, entry: entry);

        Button change = HotkeyButtons.Make(Loc.T("쉼터를 빼고 빠른 길로 바꾸기"), "map");
        change.Name = "SkipShelterAndReroute";
        change.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        entry.AddChild(change);
        change.Pressed += () =>
        {
            if (CanChangeRoad() && _run == run && BookOpen && _page == RoadPage && run.RoadPlan?.Shelter == shelter
                && _pinnedRoad is { } pin && ReferenceEquals(pin.Stops, stops)
                && PinnedRoad(run, hero, world.LocationOf(hero)) is { Leg: var currentLeg } && currentLeg == leg
                && Review().Shortcut is { } current && current.Regions.SequenceEqual(shortcut.Regions)
                && current.GateToll == shortcut.GateToll)
                PinRoad(run, hero, world.LocationOf(hero), current.Regions.ToArray(), pin.Lead, replacingPath: true);
            Rebuild();
        };

        return skipRestForDeadline;

        bool CanChangeRoad() => hero.TravelTo < 0 && !run.Sleeping && run.InFields?.Invoke() != true
            && run.AwaitingBattle is null && run.AutoResolvingBattle is null;

        RoadShelterPlanReview Review()
        {
            int next = (uint)leg < (uint)stops.Count ? stops[leg] : -1;
            int? waitUntil = next == run.SeasonalRoadDestination ? run.SeasonalRoadOpensAt
                : next == run.RoadEbbDestination ? run.RoadEbbOpensAt : null;
            return world.ReviewRoadShelterPlan(hero, stops, leg, shelter, waitUntil);
        }
    }

    private static string ShelterCrossingDelay(CampaignRun run, RoadSeasonalPassage opening) =>
        Loc.F("이 쉼터에서 쉬고 가면 {0}에서 {1}까지 이어지는 계절길을 {2}에야 건널 수 있다.",
            run.RegionName(opening.From), run.RegionName(opening.To), run.CalendarDateWithYear(opening.Departure, run.Clock(opening.Departure)));

    private void AddRoadRestOptions(VBoxContainer entry, CampaignRun run, IReadOnlyList<RoadInnStop> stops,
        RoadLead? lead, int? plannedTicks, RoadSeasonalPassage? plannedCrossing, bool plannedCamp,
        Func<RoadInnStop, RoadInnStop?> refresh, RoadRestStop? plannedShelter,
        bool emphasizePlannedShelter)
    {
        var row = new HBoxContainer();
        entry.AddChild(row);
        var duration = new OptionButton
        {
            Name = "RoadInnDuration",
            SizeFlagsHorizontal = SizeFlags.ShrinkBegin,
            Theme = new Theme { DefaultFont = PixelFont.Bold, DefaultFontSize = PixelFont.SmallSize },
        };
        duration.AddThemeStyleboxOverride("normal", UiKit.Box("button"));
        duration.AddThemeStyleboxOverride("hover", UiKit.Box("button_hover"));
        duration.AddThemeStyleboxOverride("pressed", UiKit.Box("button_pressed"));
        duration.AddThemeFontOverride("font", PixelFont.Bold);
        duration.AddThemeFontSizeOverride("font_size", PixelFont.SmallSize);
        RoadRestStop? defaultShelter = plannedShelter ?? stops[0].RecordedStop;
        var preferred = _roadRestChoice ?? (defaultShelter, defaultShelter?.Hours ?? 4);
        int selected = -1, defaultOption = 0;
        bool namedOptions = stops.Any(stop => stop.RecordedStop.HasValue);
        for (int i = 0; i < stops.Count; i++)
        {
            RoadInnStop offer = stops[i];
            duration.AddItem(offer.RecordedStop is { } place
                ? Loc.F("{0} ({1}시간)", LifeText.RoadRestStopName(place.Kind), offer.Hours)
                : namedOptions ? Loc.F("숙소 ({0}시간)", offer.Hours) : Loc.F("{0}시간", offer.Hours));
            if ((offer.RecordedStop, offer.Hours) == preferred)
                selected = i;
            if (!namedOptions && offer.Hours == 4)
                defaultOption = i;
        }
        int usual = selected < 0 ? defaultOption : selected;
        int? crossingDeadline = plannedCrossing is { } crossing && run.Hero is { } rider
            ? run.World.ForecastSeasonalLastDeparture(rider, crossing.From, crossing.To, crossing.Departure) : null;
        if (_roadRestChoice is null && plannedShelter is null && MissesCrossing(stops[usual]))
        {
            int better = Enumerable.Range(0, stops.Count)
                .Where(index => stops[index].TravelTicks.HasValue && !MissesCrossing(stops[index]))
                .OrderBy(index => stops[index].FatigueAfter).ThenBy(index => stops[index].TravelTicks)
                .DefaultIfEmpty(usual).First();
            usual = better;
        }
        duration.Select(usual);
        duration.Visible = stops.Count > 1;
        row.AddChild(duration);

        bool atPlannedShelter = emphasizePlannedShelter && plannedShelter.HasValue && stops.Any(stop => stop.RecordedStop == plannedShelter);
        Button rest = atPlannedShelter
            ? Widgets.Button(string.Empty, Vector2.Zero, new Vector2(0f, 17f), primary: true, icon: "fatigue", small: true)
            : HotkeyButtons.Make(string.Empty);
        rest.Name = "RestBeforeRoad";
        row.AddChild(rest);

        float width = _rows!.CustomMinimumSize.X - 4;
        Label details = Widgets.Text(string.Empty, TextStyle.Small, Vector2.Zero, new Vector2(width, 12), UiPalette.CreamLo);
        details.Name = "RoadInnForecast";
        details.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        entry.AddChild(details);
        duration.ItemSelected += index =>
        {
            RoadInnStop chosen = stops[(int)index];
            _roadRestChoice = (chosen.RecordedStop, chosen.Hours);
            UpdateForecast();
        };
        rest.Pressed += () =>
        {
            RoadInnStop shown = stops[duration.Selected];
            if (refresh(shown) is { } current && current.Silver == shown.Silver
                && current.TravelTicks.HasValue == shown.TravelTicks.HasValue
                && current.NextLegCamp.HasValue == shown.NextLegCamp.HasValue
                && current.FirstSeasonalWait?.Departure == shown.FirstSeasonalWait?.Departure
                && MeetsDeadline(current) == MeetsDeadline(shown))
            {
                bool step = run.Time.Running || current.RecordedStop is null;
                if (current.RecordedStop is { } place)
                {
                    if (!run.TryRestAtRoadStop(place))
                    {
                        Rebuild();
                        return;
                    }
                }
                else
                    run.Sleep(current.Hours);
                if (step)
                    run.StepOnce();
                if (run.Sleeping)
                    run.Time.Resume();
            }
            Rebuild();
        };
        UpdateForecast();

        bool MissesCrossing(RoadInnStop stop) => crossingDeadline is int deadline
            && plannedCrossing is { } planned && stop.FirstSeasonalPassage is { } passage
            && passage.From == planned.From && passage.To == planned.To && passage.Departure > deadline;

        bool? MeetsDeadline(RoadInnStop stop) =>
            lead is { DueDay: not null } timeLimit && stop.TravelTicks is int ticks
                ? run.World.RoadDeadlineMargin(timeLimit, ticks) > 0
                : null;

        void UpdateForecast()
        {
            RoadInnStop stop = stops[duration.Selected];
            rest.Text = stop.RecordedStop is { } place ? LifeText.RoadRestStopAction(place)
                : stop.Silver > 0 ? Loc.F("여관에서 쉬기 (은 {0})", stop.Silver) : Loc.T("숙소에서 쉬기");
            var lines = new List<string> { Loc.F("{0}에 기상, 피로 {1} 예상", run.Clock(stop.Wake), stop.FatigueAfter) };
            if (stop.RecordedStop is { } recorded && run.Hero is { } traveller)
            {
                RoadRestBenefits benefits = run.World.RoadRestBenefitsAt(traveller, recorded);
                int comfort = Math.Min(traveller.Stress, benefits.Comfort);
                lines.Add(comfort > 0 ? Loc.F("무료, 스트레스 {0} 감소", comfort) : Loc.T("무료로 쉴 수 있다."));
                if (benefits.Supplies && run.World.DailyOf(traveller.Id) is { Rations: < CampaignWorld.MaxRations })
                    lines.Add(Loc.T("쉬어 갈 때 길양식 한 끼를 받는다."));
            }
            Color tint = UiPalette.CreamLo;
            if (stop.TravelTicks is int ticks)
            {
                lines.Add(RoadArrival(run, ticks).Text);
                if (plannedTicks is int planned)
                {
                    long difference = (long)ticks - planned;
                    lines.Add(difference switch
                    {
                        < 0 => Loc.F("기존 계획보다 {0} 먼저 도착", TimeText.JourneyDuration(-difference)),
                        > 0 => Loc.F("기존 계획보다 {0} 늦게 도착", TimeText.JourneyDuration(difference)),
                        _ => Loc.T("기존 계획과 도착 시각이 같다."),
                    });
                }
                if (MissesCrossing(stop))
                {
                    lines.Add(Loc.T("이만큼 쉬면 이번 계절길을 놓친다."));
                    tint = UiPalette.GoldHi;
                }
                if (stop.FirstSeasonalWait is { } wait)
                {
                    lines.Add(SeasonalStopText(run, wait));
                    tint = UiPalette.GoldHi;
                }
                else if (stop.FirstSeasonalPassage is { } passage
                    && SeasonalDeadlineText(run, passage.From, passage.To, passage.Departure) is { } latest)
                {
                    lines.Add(latest);
                }
                if (stop.NextLegCamp.HasValue)
                    lines.Add(Loc.T("쉬고 떠나도 다음 구간에서 야영할 전망이다."));
                else if (plannedCamp && stop.FirstSeasonalWait is null)
                    lines.Add(Loc.T("다음 구간은 야영 없이 지날 전망이다."));
                if (JourneyDeadline(run.World, lead, ticks) is { } deadline)
                {
                    lines.Add(deadline.Text);
                    tint = deadline.Tint;
                }
            }
            else
            {
                lines.Add(Loc.T("쉬고 난 뒤의 도착 시각을 계산할 수 없다."));
                tint = UiPalette.Vermilion;
            }
            details.Text = string.Join("\n", lines);
            details.AddThemeColorOverride("font_color", tint);
            rest.TooltipText = details.Text;
        }
    }

    private static ActivityDef? TrainingRoadLesson(CampaignRun run, ContentId? activity) =>
        activity is { } id && run.Content.TryGetActivity(id, out ActivityDef? lesson) ? lesson : null;

    private static (string Completion, string Budget, Color Tint) TrainingRoadForecast(Character hero, ActivityDef lesson,
        int journeyTicks, int gateToll, int rationSilver)
    {
        long remaining = journeyTicks + (long)lesson.Hours * CampaignWorld.TicksPerHour;
        string completion = Loc.F("지금부터 수련 완료까지 약 {0} (도착 즉시 시작)", TimeText.JourneyDuration(remaining));
        long expenses = (long)gateToll + lesson.Cost + rationSilver;
        long missing = expenses + lesson.Requires.MinSilver - hero.Silver;
        string budget = rationSilver > 0 ? Loc.F("통행료, 수련비와 첫 구간 식량에 은 {0}", expenses)
            : Loc.F("통행료와 수련비에 은 {0}", expenses);
        if (lesson.Requires.MinSilver > 0)
            budget += ", " + Loc.F("수련 뒤 남겨야 할 은 {0}", lesson.Requires.MinSilver);
        if (missing > 0)
            budget += ", " + Loc.F("은 {0} 부족", missing);
        return (completion, budget, missing > 0 ? UiPalette.Vermilion : UiPalette.Cream);
    }

    private void AddTrainingRoadForecast(VBoxContainer entry, Character hero, ActivityDef lesson, int journeyTicks, int gateToll, int rationSilver = 0)
    {
        var forecast = TrainingRoadForecast(hero, lesson, journeyTicks, gateToll, rationSilver);
        Add(forecast.Completion, UiPalette.Sky, wrap: true, entry: entry);
        Add(forecast.Budget, forecast.Tint, wrap: true, entry: entry);
    }

    private static string? DepartureExpenses(CampaignRun run, Character hero, int destination) =>
        hero.TravelTo < 0 && run.World.QuoteRoadDeparture(hero, destination) is { } quote
            && LifeText.FirstLegExpenses(quote) is { Length: > 0 } expenses ? expenses : null;

    private void AddBacktrack(CampaignRun run, Character hero, int here)
    {
        foreach (RoadLeg leg in run.World.RecentRoadLegs(hero.Id))
        {
            if (leg.To != here || run.World.TravelObstacle(hero, leg.From) is not null)
            {
                continue;
            }

            var entry = new VBoxContainer();
            _rows!.AddChild(entry);
            Add(Loc.F("최근 지나온 길, {0} → {1}", run.RegionName(leg.From), run.RegionName(here)),
                UiPalette.GoldHi, wrap: true, entry: entry);
            Add(RoadReading(leg), UiPalette.Muted, wrap: true, entry: entry);
            Button back = HotkeyButtons.Make(Loc.F("되돌아가는 길 보기, {0}", run.RegionName(leg.From)), "map");
            back.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            back.Pressed += () =>
            {
                if (hero.TravelTo < 0 && run.World.LocationOf(hero) == here && run.World.TravelObstacle(hero, leg.From) is null)
                {
                    PinRoad(run, hero, here, [leg.From], null);
                }
                Rebuild();
            };
            entry.AddChild(back);
            entry.AddChild(new HSeparator());
            break;
        }
    }

    private static string? LastRoadReading(CampaignWorld world, Character hero, int destination)
    {
        foreach (RoadLeg leg in world.RecentRoadLegs(hero.Id))
        {
            if (leg.From == hero.Region && leg.To == destination)
            {
                return RoadReading(leg);
            }
        }
        return null;
    }

    private static string RoadReading(RoadLeg leg) =>
        leg.HaltedTicks > 0
            ? Loc.F("지난 이동, 실제 {0} (멈춘 시간 {1}), 당시 예상 {2}",
                TimeText.Duration(leg.ElapsedTicks), TimeText.Duration(leg.HaltedTicks), TimeText.Duration(leg.ExpectedTicks))
            : Loc.F("지난 이동, 실제 {0}, 당시 예상 {1}", TimeText.Duration(leg.ElapsedTicks), TimeText.Duration(leg.ExpectedTicks));

    private static string RoadCampOutlook(CampaignRun run, RoadCampForecast overnight) =>
        Loc.F("첫 구간 야영 포함, {0} {1:00}시까지 쉼",
            run.DayOf(overnight.Wake), overnight.Wake % CampaignWorld.TicksPerDay / CampaignWorld.TicksPerHour);

    private void UpdateRoadWaitCountdown()
    {
        if (_roadWaitCountdown is not { } label || _run is not { } run
            || (run.SeasonalRoadOpensAt ?? run.RoadEbbOpensAt) is not int opens)
        {
            return;
        }

        string duration = TimeText.Duration(Math.Max(0, opens - run.World.Tick));
        bool seasonal = run.SeasonalRoadDestination.HasValue;
        bool waking = seasonal && run.Hero is { } hero && run.World.DailyOf(hero.Id)?.SleepUntil == opens;
        string status = (seasonal, waking, run.Time.PlayerPaused) switch
        {
            (true, true, true) => Loc.F("대기가 멈췄다. 일어나 건널 수 있기까지 {0} 남았다.", duration),
            (true, true, false) => Loc.F("일어나 건널 수 있기까지 {0} 남았다.", duration),
            (true, false, true) => Loc.F("대기가 멈췄다. 계절길이 열리기까지 {0} 남았다.", duration),
            (true, false, false) => Loc.F("계절길이 열리기까지 {0} 남았다.", duration),
            (false, _, true) => Loc.F("대기가 멈췄다. 썰물까지 {0} 남았다.", duration),
            _ => Loc.F("썰물까지 {0} 남았다.", duration),
        };
        if (label.Text != status)
        {
            label.Text = status;
        }
    }

    private static (string Text, Color Tint)? TidalOutlook(CampaignWorld world, Character hero, int destination)
    {
        if (world.ForecastTidalDeparture(hero, destination) is not { } tide)
        {
            return null;
        }

        string text = Loc.F("첫 구간 물때, 지금 {0}, 다음 썰물까지 {1}, 기다리면 도착까지 {2}",
            TimeText.Duration(tide.NowTicks), TimeText.Duration(tide.EbbWaitTicks), TimeText.Duration((long)tide.EbbWaitTicks + tide.EbbRideTicks));
        string phase = world.IsLowTide(world.Tick) ? Loc.T("지금 썰물") :
            world.IsHighTide(world.Tick) ? Loc.T("지금은 절벽길로 우회") : string.Empty;
        string risk = (tide.FloodNow, tide.FloodAtEbb) switch
        {
            (true, true) => Loc.T("두 경우 모두 건너는 도중 밀물"),
            (true, false) => Loc.T("지금 건너면 도중 밀물"),
            (false, true) => Loc.T("다음 썰물에 떠나도 도중 밀물"),
            _ => string.Empty,
        };
        string notice = phase.Length == 0 ? risk : risk.Length == 0 ? phase : phase + ", " + risk;
        return (notice.Length == 0 ? text : text + "\n" + notice,
            tide.FloodNow || tide.FloodAtEbb ? UiPalette.GoldHi : UiPalette.Muted);

    }

    private static (string Text, Color Tint) RoadArrival(CampaignRun run, int travelTicks, bool afterShelter = false)
    {
        int arrival = (int)Math.Min(int.MaxValue, (long)run.World.Tick + travelTicks);
        int time = arrival % CampaignWorld.TicksPerDay;
        int hour = time / CampaignWorld.TicksPerHour;
        int minute = (time % CampaignWorld.TicksPerHour) * 60 / CampaignWorld.TicksPerHour;
        string date = run.CalendarDateWithYear(arrival, run.DayOf(arrival));
        bool night = CampaignWorld.IsNightAt(arrival);
        if (afterShelter)
            return night
                ? (Loc.F("쉬어 가면 {0} {1:00}:{2:00} 도착 예정, 밤", date, hour, minute), UiPalette.GoldHi)
                : (Loc.F("쉬어 가면 {0} {1:00}:{2:00} 도착 예정", date, hour, minute), UiPalette.Sky);
        return night
            ? (Loc.F("예상 도착, {0} {1:00}:{2:00}, 밤", date, hour, minute), UiPalette.GoldHi)
            : (Loc.F("예상 도착, {0} {1:00}:{2:00}", date, hour, minute), UiPalette.Sky);
    }

    internal static (string Text, Color Tint)? JourneyDeadline(CampaignWorld world, RoadLead? lead, int ticks)
    {
        if (lead is not { DueDay: int due } timedLead || world.RoadDeadlineMargin(timedLead, ticks) is not long margin)
        {
            return null;
        }

        string text = margin switch
        {
            _ when world.Day > due => Loc.T("마감이 지났다."),
            <= 0 => Loc.T("예상, 기한 초과"),
            < CampaignWorld.TicksPerHour => Loc.T("예상, 기한 여유 1시간 미만"),
            _ => Loc.F("예상, 기한 여유 {0}", TimeText.JourneyDuration(margin / CampaignWorld.TicksPerHour * CampaignWorld.TicksPerHour)),
        };
        return (text, margin <= 0 ? UiPalette.Vermilion : UiPalette.Jade);
    }

    private static string RoadRumourTitle(CampaignRun run, Rumour rumour, int destination)
    {
        CampaignWorld world = run.World;
        Character hero = run.Hero!;
        if (destination == rumour.Region)
            return Loc.F("소문 확인, {0}", SoulText.RumourAt(run, rumour, run.RumourAccountRegion(rumour, world.LocationOf(hero))));

        return Loc.F("다른 증언 듣기, {0} ({1})", SoulText.RumourAt(run, rumour, rumour.Region),
            RumourWitnessOpenness(world.RumourWitnessTrust(hero, destination)));
    }

    private static string LeadText(CampaignRun run, RoadLead lead)
    {
        CampaignWorld world = run.World;
        string title;
        if (lead.Kind == RoadLeadKind.Mission)
        {
            Mission mission = world.Missions.First(m => m.Id == lead.Id);
            title = MissionLeadTitle(run, mission);
        }
        else if (lead.Kind == RoadLeadKind.Rumour)
        {
            Rumour rumour = world.Rumours.First(r => r.Id == lead.Id);
            title = RoadRumourTitle(run, rumour, lead.Region);
        }
        else if (lead.Kind == RoadLeadKind.MemorialVisit)
        {
            title = Loc.F("유족의 전갈, {0}", run.PersonName(lead.Id));
        }
        else if (lead.Kind == RoadLeadKind.TravellerDirections)
        {
            title = Loc.F("길손 {0}에게 들은 행선지", run.PersonName(lead.Id));
        }
        else if (lead.Kind == RoadLeadKind.Pilgrim)
        {
            Character pilgrim = world.CharacterById(lead.Id)!;
            title = Loc.F("순례 후원, {0}, 성지 {1}까지, 은 {2}", run.PersonName(lead.Id),
                run.RegionName(world.PilgrimDestination(pilgrim)), CampaignWorld.PilgrimSupportSilver);
        }
        else
        {
            title = Loc.F("탐방, {0}", ExploreText.SiteName(world, world.Sites[lead.Id]));
        }

        string travel = lead.TravelHours switch
        {
            0 => Loc.T("이곳"),
            int hours when lead.Kind == RoadLeadKind.TravellerDirections && hours >= 24
                => Loc.F("길 약 {0}", TimeText.JourneyDuration((long)hours * CampaignWorld.TicksPerHour)),
            int hours => Loc.F("길 약 {0}시간", hours),
            _ => Loc.T("길을 계산할 수 없음"),
        };
        string details = $"{title}, {run.RegionName(lead.Region)}, {travel}";
        return lead.DueDay is int day ? (day == world.Day ? Loc.F("{0}, 오늘 마감", details)
            : Loc.F("{0}, {1}일 후 마감", details, day - world.Day)) : details;
    }

    private static string MissionLeadTitle(CampaignRun run, Mission mission)
    {
        string name = run.World.QuestOf(mission)?.Names.Local()
            ?? (run.World.ReliefDefinitionOf(mission) is { } crisis
                ? Loc.F("{0} 구호", crisis.Names.Local())
                : PeopleText.MissionName(mission.Kind));
        return mission.State == MissionState.Taken ? Loc.F("맡은 일, {0}", name) : Loc.F("의뢰, {0}", name);
    }

    private void AddMissionRoadLink(VBoxContainer entry, CampaignRun run, Mission mission)
    {
        string title = MissionLeadTitle(run, mission);
        Add(mission.State == MissionState.Open ? Loc.F("{0} (수락 전)", title) : title, UiPalette.Sky, wrap: true, entry: entry);
        Button board = HotkeyButtons.Make(Loc.T("의뢰판에서 이 의뢰 보기"), "book");
        board.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        board.Pressed += () =>
        {
            if (_run != run || !BookOpen)
                return;
            Close();
            RoadBoardRequested?.Invoke(mission.Faction, mission.Id);
        };
        entry.AddChild(board);
    }

    private void AddRoadAction(VBoxContainer entry, CampaignWorld world, Character hero, int here, RoadLead lead)
    {
        string label;
        Action go;
        if (lead.Kind == RoadLeadKind.Mission && world.Missions.First(m => m.Id == lead.Id) is { State: MissionState.Open } mission)
        {
            label = Loc.T("의뢰판을 연다");
            go = () => { Close(); RoadBoardRequested?.Invoke(mission.Faction, mission.Id); };
        }
        else if (lead.Kind == RoadLeadKind.Pilgrim)
        {
            label = Loc.T("이곳 순례자를 만난다");
            go = () => Turn(2);
        }
        else if (lead.Kind == RoadLeadKind.Site && here == lead.Region)
        {
            label = Loc.T("이곳 들판으로 나간다");
            go = () => { Close(); RoadFieldsRequested?.Invoke(); };
        }
        else if (lead.Kind == RoadLeadKind.MemorialVisit && here == lead.Region)
        {
            if (world.MemorialInvitations(hero).FirstOrDefault(visit => visit.Mourner == lead.Id && visit.Town == here) is not { DueDay: > 0 } visit
                || _run?.InFields?.Invoke() == true || !world.CanHearMemorialStory(hero, visit))
            {
                Add(Loc.T("지금은 유족을 만날 수 없다."), UiPalette.Muted, wrap: true, entry: entry);
                return;
            }

            label = Loc.F("{0} 만나러 가기", PeopleText.Object(_run!.PersonName(lead.Id)));
            go = () =>
            {
                if (_run?.InFields?.Invoke() == true || !world.CanHearMemorialStory(hero, visit))
                {
                    Rebuild();
                    return;
                }
                Close();
                MemorialVisitRequested?.Invoke(visit);
            };
        }
        else if (lead.Kind == RoadLeadKind.Rumour && here == lead.Region)
        {
            label = world.Rumours.First(rumour => rumour.Id == lead.Id).Region == here
                ? Loc.T("현지 소문을 본다") : Loc.T("다른 증언 확인");
            go = () => OpenRumourDossier(_run!, lead.Id);
        }
        else
        {
            int target = lead.NextRegion >= 0 ? lead.NextRegion : lead.Region;
            if (lead.TravelHours is null || target == here || _expandedRoad == (lead.Kind, lead.Id, lead.Region))
            {
                return;
            }

            label = Loc.F("지도에서 {0} 찾기", _run!.RegionName(target));
            go = () =>
            {
                // Only react to the same lead if it is still available after the player opened the list.
                if (world.RoadLeads(hero, _roadIntent, _run!.RumourNotes).Any(current => current.Kind == lead.Kind && current.Id == lead.Id
                    && current.Region == lead.Region && current.NextRegion == lead.NextRegion))
                {
                    Close();
                    RoadMapRequested?.Invoke(target);
                }
                else
                {
                    Rebuild();
                }
            };
        }

        Button button = HotkeyButtons.Make(label);
        button.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        button.Pressed += () => go();
        entry.AddChild(button);
    }

    private void UpdateRoadAdvice()
    {
        if (_roadAdvice is not { IsCompleted: true } answer)
        {
            return;
        }

        CampaignRun? run = _run;
        if (BookOpen && _page == RoadPage && run?.Hero is { IsAlive: true } hero
            && _adviceSnapshot is { } snapshot && answer.IsCompletedSuccessfully && answer.Result is int index)
        {
            RoadLead[] current = run.World.RoadLeads(hero, _roadIntent, run.RumourNotes).ToArray();
            string[] facts = current.Select(lead => LeadText(run, lead)).ToArray();
            if (snapshot.Resolve(run, hero.Id, run.World.LocationOf(hero), _roadIntent, Loc.IsEnglish,
                current, facts, index) is not null)
            {
                _suggestedIndex = index;
            }
        }

        if (!_suggestedIndex.HasValue)
        {
            _adviceSnapshot = null;
        }

        ReleaseRoadAdvice();
        Rebuild();
    }

    private void StopRoadAdvice()
    {
        _suggestedIndex = null;
        _adviceSnapshot = null;
        _roadAdviceCancel?.Cancel();
        ReleaseRoadAdvice();
    }

    private void ReleaseRoadAdvice()
    {
        _roadAdviceCancel?.Dispose();
        _roadAdviceCancel = null;
        _roadAdvice = null;
    }

    public override void _ExitTree() => StopRoadAdvice();

    private static string AimName(RoadIntent intent) => intent switch
    {
        RoadIntent.HelpPeople => Loc.T("사람을 돕는다"),
        RoadIntent.Explore => Loc.T("새로운 곳을 찾는다"),
        _ => Loc.T("약속을 지킨다"),
    };
}
