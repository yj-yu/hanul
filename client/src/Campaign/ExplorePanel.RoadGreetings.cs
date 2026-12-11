using Godot;
using Hanul.Client.Ui;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

public partial class ExplorePanel
{
    public event Action<int>? JournalMapRequested;
    public event Action<int>? JournalMarketRequested;
    public event Action<int>? JournalReliefRequested;
    public event Action<int>? JournalStoryRequested;
    public event Action<Mission>? JournalPilgrimLetterRequested;
    internal Func<int, bool>? PlanJournalRoute { get; set; }
    internal Func<JournalEntry, bool>? PlanJournalDirections { get; set; }
    internal Func<int, bool>? PlanJournalGuideTrail { get; set; }
    private IReadOnlyList<int>? _journalFirstStops;
    private bool _showAllRoadRestStops;
    private bool _filteringJournal;

    private HBoxContainer DestinationActions(CampaignRun run, int region, JournalEntry? directions = null)
    {
        var actions = new HBoxContainer();
        Button map = HotkeyButtons.Make(Loc.F("지도에서 {0} 찾기", run.RegionName(region)), "map");
        map.Pressed += () =>
        {
            Close();
            JournalMapRequested?.Invoke(region);
        };
        actions.AddChild(map);

        if (directions is { } note && PlanJournalDirections is { } follow)
        {
            Button guided = HotkeyButtons.Make(Loc.T("길손이 알려 준 경로 비교"), "scroll");
            guided.Name = $"CompareJournalDirections{region}";
            guided.Pressed += () =>
            {
                if (_run == run && BookOpen && follow(note))
                    Close();
                else
                {
                    Rebuild();
                    Notice(Loc.T("지금은 이곳으로 가는 길을 잡을 수 없다."));
                }
            };
            actions.AddChild(guided);
            return actions;
        }

        if (PlanJournalRoute is { } plan && run.Hero is { IsAlive: true, TravelTo: < 0 } hero
            && run.Explorer is { } explorer && (uint)region < (uint)explorer.Regions.Length
            && explorer.Regions[region] != RegionKnowledge.Unknown)
        {
            _journalFirstStops ??= run.World.RoadFirstStops(hero);
            if ((region < _journalFirstStops.Count && _journalFirstStops[region] >= 0)
                || PeoplePanel.HasSeasonalDeparture(run, hero, region))
            {
                Button route = HotkeyButtons.Make(Loc.T("가는 길 보기"), "scroll");
                route.TooltipText = Loc.F("{0}까지 걸리는 시간과 통행료를 확인한다.", run.RegionName(region));
                route.Pressed += () =>
                {
                    if (plan(region))
                    {
                        Close();
                    }
                    else
                    {
                        Rebuild();
                        Notice(Loc.T("지금은 이곳으로 가는 길을 잡을 수 없다."));
                    }
                };
                actions.AddChild(route);
            }
        }
        return actions;
    }

    private void BuildJournalGuideReunions(CampaignWorld world, Character hero)
    {
        const int limit = 3;
        CampaignRun run = _run!;
        int here = run.StationaryTownOf(hero);
        var available = run.RoadDirectionsReunionsHere()
            .ToDictionary(offer => (offer.Guide, offer.Destination, offer.NoteDay));
        var notes = world.UnfinishedRoadDirections(hero)
            .OrderByDescending(note => available.ContainsKey((note.Site, note.Region, note.Day)));
        var tracks = new HashSet<int>();
        int added = 0;
        foreach (JournalEntry note in notes)
        {
            if (world.CharacterById(note.Site) is not { } guide)
                continue;

            bool canTell = available.TryGetValue((note.Site, note.Region, note.Day), out var meeting);
            CampaignRun.PersonTrailClue? trail = !canTell && PlanJournalGuideTrail is not null
                && run.ContactWith(hero, guide) == CampaignRun.PersonContact.Away && tracks.Add(note.Site)
                ? run.PersonTrailFor(hero, guide.Id, here) : null;
            if (!canTell && trail is null)
                continue;

            if (added == 0)
                _rows!.AddChild(Row(Loc.T("길손에게 전할 이야기"), UiPalette.GoldHi));

            var row = new VBoxContainer { Name = $"JournalGuideReunion{note.Site}_{note.Region}" };
            _rows!.AddChild(row);
            row.AddChild(Row(Loc.F("{0}에게 {1} 여정 이야기 전하기", run.PersonName(note.Site), run.RegionName(note.Region)),
                UiPalette.Sky, wrap: true));

            if (canTell)
            {
                int days = meeting.LastDay - world.Day;
                if (days <= 2)
                    row.AddChild(Row(days == 0 ? Loc.T("오늘까지") : Loc.F("{0}일 남음", days), UiPalette.GoldHi));
                Button tell = HotkeyButtons.Make(Loc.T("다녀온 이야기 전하기"), "scroll");
                tell.Name = $"TellJournalGuide{note.Site}_{note.Region}";
                tell.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
                tell.Pressed += () =>
                {
                    if (_run == run && run.Hero == hero && BookOpen && run.TryTellRoadDirectionsReunion(meeting))
                        Close();
                    else
                        Rebuild();
                };
                row.AddChild(tell);
            }
            else if (trail is { } clue)
            {
                row.AddChild(Row(run.PersonTrailText(clue), UiPalette.CreamLo, wrap: true));
                Button seek = HotkeyButtons.Make(Loc.T("행방 단서 보기"), "map");
                seek.Name = $"FindJournalGuide{note.Site}";
                seek.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
                seek.Pressed += () =>
                {
                    if (_run == run && BookOpen && PlanJournalGuideTrail?.Invoke(note.Site) == true)
                        Close();
                    else
                        Rebuild();
                };
                row.AddChild(seek);
            }

            if (++added == limit)
                break;
        }
    }

    private void BuildJournalRoadRestStops(CampaignWorld world, Character hero)
    {
        CampaignRun run = _run!;
        const int previewLimit = 4;
        int here = world.LocationOf(hero);
        RoadRestStop[] stops = world.KnownRoadRestStops(hero).OrderByDescending(stop => stop.Region == here)
            .ThenByDescending(stop => world.InheritedTeaWelcomeFrom(hero, stop).HasValue).ToArray();
        if (stops.Length == 0)
            return;

        _rows!.AddChild(Row(Loc.T("길에서 쉴 곳"), UiPalette.GoldHi));
        bool showAll = _showAllRoadRestStops || _filteringJournal;
        foreach (RoadRestStop stop in stops.Take(showAll ? stops.Length : previewLimit))
        {
            var row = new VBoxContainer { Name = $"JournalRoadRest{stop.Region}_{stop.Kind}" };
            _rows.AddChild(row);
            row.AddChild(Row(Loc.F("{0}, {1}", run.RegionName(stop.Region), LifeText.RoadRestStopName(stop.Kind)), UiPalette.Sky, wrap: true));
            RoadRestBenefits benefits = world.RoadRestBenefitsAt(hero, stop);
            row.AddChild(Row(LifeText.RoadRestPreview(stop, benefits), UiPalette.CreamLo, wrap: true));
            if (world.RoadRestStopAvailableDay(hero, stop) is int day)
            {
                int tick = day * CampaignWorld.TicksPerDay;
                string date = run.CalendarDateWithYear(tick, run.DayOf(tick));
                row.AddChild(Row(Loc.F("{0}부터 다시 쉴 수 있다.", date), UiPalette.CreamLo, wrap: true));
            }
            if (world.InheritedTeaWelcomeFrom(hero, stop) is int elder)
            {
                row.AddChild(Row(Loc.F("주인에게 {0}의 이름을 전하면 환대를 이어받을 수 있다.", run.PersonName(elder)),
                    UiPalette.CreamLo, wrap: true));
                if (run.CanRenewTeaWelcome(stop))
                {
                    Button greet = HotkeyButtons.Make(LifeText.RenewTeaWelcomeAction(), "inn");
                    greet.Name = "RenewInheritedTeaWelcome";
                    greet.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
                    greet.Pressed += () =>
                    {
                        if (_run == run && BookOpen)
                            run.TryRenewTeaWelcome(stop);
                        Rebuild();
                    };
                    row.AddChild(greet);
                }
            }
            if (run.CanRestAtRoadStop(stop))
            {
                Button rest = HotkeyButtons.Make(LifeText.RoadRestStopAction(stop), "inn");
                rest.Name = "RestAtRecordedRoadStop";
                rest.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
                rest.Pressed += () =>
                {
                    if (_run == run && BookOpen && run.TryRestAtRoadStop(stop))
                        Close();
                    else
                        Rebuild();
                };
                row.AddChild(rest);
            }
            else if (here != stop.Region)
            {
                row.AddChild(DestinationActions(run, stop.Region));
            }
        }

        if (stops.Length > previewLimit && !_filteringJournal)
        {
            Button more = HotkeyButtons.Make(_showAllRoadRestStops ? Loc.T("쉼터 목록 접기")
                : Loc.F("쉼터 {0}곳 더 보기", stops.Length - previewLimit), "book");
            more.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            more.Pressed += () =>
            {
                _showAllRoadRestStops = !_showAllRoadRestStops;
                RebuildWhileReading();
            };
            _rows.AddChild(more);
        }
    }

    private bool BuildJournalPilgrimLetters(CampaignWorld world, Character hero)
    {
        CampaignRun run = _run!;
        bool any = false;
        foreach (Mission letter in world.PilgrimReferralsOf(hero).Take(4))
        {
            if (!any)
                _rows!.AddChild(Row(Loc.T("순례자가 보낸 추천장"), UiPalette.GoldHi));
            any = true;

            var card = new VBoxContainer { Name = $"JournalPilgrimLetter{letter.Id}" };
            _rows!.AddChild(card);
            card.AddChild(Row(Loc.F("{0}의 추천장, {1}", run.PersonName(letter.TargetCharacter), run.RegionName(letter.Region)),
                UiPalette.Sky, wrap: true));

            int days = letter.DueDay - world.Day;
            string status = letter.State switch
            {
                MissionState.Done => Loc.T("궁정에 추천장을 전했다."),
                MissionState.Withdrawn => Loc.T("이 추천장의 효력이 끝났다."),
                MissionState.Failed => Loc.T("추천장을 전하는 데 실패했다."),
                _ when days < 0 => Loc.T("알현 기한이 지났다."),
                _ when days == 0 => Loc.T("오늘까지 추천장을 전해야 한다."),
                _ => Loc.F("추천장을 전할 수 있는 날이 {0}일 남았다.", days),
            };
            Color statusColor = letter.State == MissionState.Done ? UiPalette.Jade
                : letter.Closed || days < 0 ? UiPalette.Muted : days <= 2 ? UiPalette.GoldHi : UiPalette.CreamLo;
            card.AddChild(Row(status, statusColor, wrap: true));

            if (!letter.Closed && days >= 0 && JournalPilgrimLetterRequested is not null)
            {
                Button open = HotkeyButtons.Make(Loc.T("추천장 의뢰 보기"), "scroll");
                open.Name = $"OpenJournalPilgrimLetter{letter.Id}";
                open.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
                open.Pressed += () =>
                {
                    if (_run != run || run.HeroId != hero.Id || !BookOpen || letter.Closed || world.Day > letter.DueDay
                        || !world.PilgrimReferralsOf(hero).Contains(letter))
                    {
                        Rebuild();
                        return;
                    }

                    Close();
                    JournalPilgrimLetterRequested?.Invoke(letter);
                };
                card.AddChild(open);
            }
        }

        return any;
    }

    private bool BuildJournalPilgrims(CampaignWorld world, Character hero)
    {
        CampaignRun run = _run!;
        int here = world.LocationOf(hero);
        int count = 0;
        var journeys = world.PilgrimPatronageLeads(hero)
            .Select(lead => (Lead: lead, Account: lead.Arrived ? run.PilgrimAccountHere(lead.Pilgrim) : null))
            .OrderByDescending(journey => journey.Account.HasValue);
        foreach ((PilgrimPatronageLead lead, PilgrimAccountOffer? account) in journeys.Take(3))
        {
            if (count++ == 0)
                _rows!.AddChild(Row(Loc.T("여비를 댄 순례"), UiPalette.GoldHi));

            var row = new VBoxContainer { Name = $"JournalPilgrim{lead.Pilgrim}" };
            _rows!.AddChild(row);
            string pilgrim = run.PersonName(lead.Pilgrim);
            string shrine = run.RegionName(lead.Shrine);
            string date = run.DayOf(lead.Day * CampaignWorld.TicksPerDay);
            string status = lead switch
            {
                { Referral: true } => Loc.F("{0}, {1} {2}에서 순례를 마치고 추천장을 보냈다.", date, PeopleText.Subject(pilgrim), shrine),
                { Arrived: true } => Loc.F("{0}, {1} {2}에서 순례를 마치고 감사 인사를 전했다.", date, PeopleText.Subject(pilgrim), shrine),
                _ => Loc.F("{0}에 {1} 성지로 향하는 {2}의 여비를 댔다.", date, shrine, pilgrim),
            };
            row.AddChild(Row(status, UiPalette.Sky, wrap: true));

            if (account is { } offer)
            {
                Button hear = HotkeyButtons.Make(Loc.F("순례 이야기 듣기 ({0}시간)", CampaignWorld.PilgrimAccountHours), "scroll");
                hear.Name = $"HearJournalPilgrim{lead.Pilgrim}";
                hear.TooltipText = Loc.F("{0}에게 직접 듣는다. 신앙 수련 +{1}", pilgrim, CampaignWorld.PilgrimAccountPractice);
                hear.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
                hear.Pressed += () =>
                {
                    if (_run == run && BookOpen && run.TryHearPilgrimAccount(offer))
                        Close();
                    else
                        Rebuild();
                };
                row.AddChild(hear);
            }
            else if (!lead.Arrived)
            {
                if (here != lead.Shrine)
                    row.AddChild(DestinationActions(run, lead.Shrine));
            }
            else if (world.CharacterById(lead.Pilgrim) is { } traveller
                && run.ContactWith(hero, traveller) == CampaignRun.PersonContact.Away)
            {
                if (run.PersonTrailFor(hero, lead.Pilgrim, here) is { } clue && clue.Day >= lead.Day)
                {
                    row.AddChild(Row(run.PersonTrailText(clue), UiPalette.CreamLo, wrap: true));
                    if (clue.Region != here)
                        row.AddChild(DestinationActions(run, clue.Region));
                }
                else if (world.Day - lead.Day <= CampaignWorld.RumourDays)
                {
                    row.AddChild(Row(Loc.T("마지막 소식은 성지에서 왔다."), UiPalette.CreamLo, wrap: true));
                    if (here != lead.Shrine)
                        row.AddChild(DestinationActions(run, lead.Shrine));
                }
            }
        }

        return count > 0;
    }

    private HashSet<int> BuildJournalDirections(CampaignWorld world, Explorer explorer, Character hero)
    {
        const int featuredLimit = 3;
        var featured = new HashSet<int>();
        if (hero.TravelTo >= 0 || PlanJournalDirections is null)
            return featured;

        CampaignRun run = _run!;
        var seen = new HashSet<int>();
        for (int i = explorer.Journal.Count - 1; i >= 0 && featured.Count < featuredLimit; i--)
        {
            JournalEntry note = explorer.Journal[i];
            if (note.Kind != JournalKind.RoadFoodDirections || !seen.Add(note.Region)
                || world.RoadDirectionsItinerary(hero, note) is not { } route)
                continue;

            if (featured.Count == 0)
                _rows!.AddChild(Row(Loc.T("아직 가보지 않은 곳"), UiPalette.GoldHi));

            featured.Add(note.Region);
            var row = new VBoxContainer { Name = $"JournalDirections{note.Region}" };
            _rows!.AddChild(row);
            row.AddChild(Row(ExploreText.Journal(world, note, run.RegionName), UiPalette.Sky, wrap: true));
            row.AddChild(Row(Loc.F("약 {0}, 통행세 은 {1}", TimeText.JourneyDuration(route.TravelTicks), route.GateToll),
                UiPalette.CreamLo, wrap: true));
            if (route.FirstSeasonalWait is { } wait)
                row.AddChild(Row(PeoplePanel.SeasonalStopText(run, wait), UiPalette.Muted, wrap: true));
            row.AddChild(DestinationActions(run, note.Region, note));
        }

        return featured;
    }

    private void BuildRoadJournalEntry(Explorer explorer, JournalEntry entry, bool latest)
    {
        CampaignRun run = _run!;
        string text = ExploreText.Journal(run.World, entry, run.RegionName);
        if (text.Length == 0)
        {
            return;
        }

        Label line = Row($"{run.DayOf(entry.Day * CampaignWorld.TicksPerDay)}  {text}", UiPalette.Sky, wrap: true);
        if (!latest || (uint)entry.Region >= (uint)explorer.Regions.Length
            || explorer.Regions[entry.Region] == RegionKnowledge.Unknown)
        {
            _rows!.AddChild(line);
            return;
        }

        var row = new VBoxContainer();
        _rows!.AddChild(row);
        row.AddChild(line);
        JournalEntry? directions = entry.Kind == JournalKind.RoadFoodDirections && PlanJournalDirections is not null
            && run.Hero is { } routeHero && run.World.RoadDirectionsItinerary(routeHero, entry) is not null ? entry : null;
        var actions = DestinationActions(run, entry.Region, directions);
        row.AddChild(actions);
        if (!entry.IsMarketReport || run.World.CityAt(entry.Region) is null)
        {
            return;
        }

        Button market = HotkeyButtons.Make(Loc.T("현재 장터 보기"), "coin");
        market.Pressed += () =>
        {
            Close();
            JournalMarketRequested?.Invoke(entry.Region);
        };
        actions.AddChild(market);

        if (entry.Kind == JournalKind.ReliefMarketRecovered
            || run.Hero is not { } hero || run.World.QuoteFrontierReliefWagon(hero, entry.Region) is not { } quote)
            return;

        var relief = new HBoxContainer();
        row.AddChild(relief);
        Button send = HotkeyButtons.Make(entry.Kind == JournalKind.ReliefNeedsFollowUp
            ? Loc.T("추가 구호 살펴보기")
            : Loc.T("이 고을에 보낼 구호 살펴보기"), "coin");
        send.TooltipText = Loc.F("{0} 장터에서 여유 식량을 실어 보낼 수 있다.", run.RegionName(quote.From));
        send.Pressed += () =>
        {
            if (run.Hero is { } traveller && run.World.QuoteFrontierReliefWagon(traveller, entry.Region) is not null)
            {
                Close();
                JournalReliefRequested?.Invoke(entry.Region);
            }
            else
            {
                Rebuild();
                Notice(Loc.T("구호 수레의 출발 조건이 바뀌었다."));
            }
        };
        relief.AddChild(send);
    }
}
