using System.Collections.Generic;
using System.Linq;
using Godot;
using Hanul.Client.Ui;
using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client.Campaign;

/// <summary>
/// What the "다음 할 일" button lists (docs/ui-principles.md, principles 2 and 3): court events and realm affairs
/// waiting on an answer, armies short of food or standing idle, empty council seats. Each line names the thing and
/// goes to it: the army is picked and the map turns to it, or the screen that answers it opens.
/// </summary>
public partial class CampaignScene
{
    /// <summary>Days left under which a waiting answer is shown as urgent.</summary>
    private const int UrgentDays = 2;

    private readonly List<NextUpItem> _nextUp = new();

    /// <summary>Screenshot tooling (--next-up): open the list once the map is up.</summary>
    private bool _openNextUp;

    private void UpdateNextUp()
    {
        if (_hudView?.NextUp is not { } button || _run is null)
        {
            return;
        }

        CollectNextUp(_run);
        button.Set(_nextUp);
        if (_openNextUp)
        {
            _openNextUp = false;
            button.Open();
        }
    }

    private void CollectNextUp(CampaignRun run)
    {
        _nextUp.Clear();
        int f = run.ViewFaction;
        int day = World.Day;
        StoryNextUp(run, day);
        if (run.RulesCourt && f >= 0)
        {
            DiplomaticNextUp(run, f, day);
        }
        Hero(run, day);
        FamilyLessons(run);
        CourtEvents(run, day);
        if (run.RulesCourt && f >= 0)
        {
            Affairs(run, day);
        }

        Armies(run);
        if (run.RulesCourt && f >= 0)
        {
            Seats(f);
        }

        Openings(run);
    }

    private void StoryNextUp(CampaignRun run, int day)
    {
        string group = Loc.T("이야기");
        foreach (SagaPending question in World.SagaPendings.Where(item => run.CanAnswer(item.Entry)).OrderBy(item => item.Deadline))
        {
            string name = World.SagaBeats[World.SagaLog[question.Entry].Beat].Names.Local();
            int left = System.Math.Max(0, question.Deadline - day);
            string text = Loc.F("{0}, 선택까지 {1}일", name, left);
            _nextUp.Add(new NextUpItem(group, "scroll", text, () => OpenPendingSaga(question.Entry), left <= UrgentDays, Identity: $"saga-question:{question.Entry}"));
        }

        if (!run.HeroMode)
        {
            return;
        }

        foreach (SagaVisit visit in run.StoryVisits())
        {
            string name = World.SagaBeats[World.SagaLog[visit.SourceEntry].Beat].Names.Local();
            int left = visit.EarliestDay - day;
            string status = visit.Tide is not null ? run.SagaSurveyStatus(visit)
                : left > 0 ? Loc.F("{0}일 뒤", left)
                : visit.DepartAtNight ? Loc.T("밤에 출발") : visit.ViaRegion >= 0 ? Loc.T("출항 가능")
                : visit.Festival >= 0 ? Loc.T("오늘") : Loc.T("방문 가능");
            string destination = visit.Site >= 0 ? ExploreText.SiteName(World, World.Sites[visit.Site]) : run.RegionName(visit.Region);
            string text = $"{name}, {destination} ({status})";
            _nextUp.Add(new NextUpItem(group, "map", text, () => OpenChronicleBeat(visit.SourceEntry),
                visit.Festival >= 0 && left <= 1, Identity: $"saga-visit:{visit.SourceEntry}"));
        }
    }

    private void Hero(CampaignRun run, int day)
    {
        if (!run.HeroMode || run.Hero is not { IsAlive: true } hero)
        {
            return;
        }

        string group = Loc.T("나의 일");
        if (run.RecentHandover(hero) is { } handover)
        {
            string text = Loc.F("{0}에게서 이어받은 이야기", run.PersonName(handover.Previous));
            _nextUp.Add(new NextUpItem(Loc.T("가족"), "book", text, () =>
            {
                if (_run == run && run.HeroId == hero.Id && run.AwaitingBattle is null)
                {
                    OpenHeroScreen(newMonth: false);
                }
            }, Identity: $"lineage:{hero.Id}:{handover.Entry.Generation}"));
        }
        if (ActiveMissionOpening(run) is { } mission)
        {
            int left = System.Math.Max(0, mission.DueDay - day);
            string text = Loc.F("{0}, {1}, {2}일 남음", PeopleText.MissionName(mission.Kind), run.RegionName(mission.Region), left);
            _nextUp.Add(new NextUpItem(group, "scroll", text, () =>
            {
                if (!CampaignOverlayOpen && mission.Matches(ActiveMissionOpening(run)))
                    OpenCourtOn("missions", mission.Issuer, mission.MissionId);
            }, left <= UrgentDays, Identity: mission.Identity));
        }

        if (PlannedSchoolHere(run, hero) is { } plannedDojo)
        {
            DojoDef hall = World.DojoDefs[plannedDojo.SchoolIndex];
            _nextUp.Add(new NextUpItem(group, "scroll", Loc.F("{0} 수련 살펴보기", hall.Names.Local()), () =>
            {
                if (_run == run && run.Hero == hero && !CampaignOverlayOpen && PlannedSchoolHere(run, hero) == plannedDojo)
                {
                    OpenDojos(preferred: null, school: plannedDojo.Visit.School, technique: plannedDojo.Visit.Technique);
                }
            }, Identity: plannedDojo.Identity));
        }

        if (PracticeReadyHere(run) is { } ready)
        {
            ActivityDef lesson = run.World.ActivityList[ready.Lesson];
            _nextUp.Add(new NextUpItem(group, "sprout", Loc.F("{0} 수련 준비 완료", lesson.Names.Local()), () =>
            {
                if (_run == run && !CampaignOverlayOpen && PracticeReadyHere(run) == ready
                    && _town?.OpenReadyPractice(run, ready) == true)
                {
                    GameAudio.Play("bookOpen", -8f, 100);
                }
            }, Identity: $"ready-practice:{ready.Hero}:{ready.Region}:{ready.Lesson}:{ready.Until}"));
        }

        if (TrainingVisitHere(run) is { } training)
        {
            int lessonIndex = training.Lesson;
            ActivityDef lesson = run.World.ActivityList[lessonIndex];
            string? obstacle = World.ActivityObstacle(hero, lesson);
            string text = obstacle is null ? Loc.F("예정한 수련 보기, {0}", lesson.Names.Local())
                : Loc.F("예정한 수련 ({0}), {1}", TownPanel.PlannedTrainingStatus(World, hero, lesson, obstacle), lesson.Names.Local());
            _nextUp.Add(new NextUpItem(group, "sprout", text, () =>
            {
                if (_run == run && run.Hero == hero && !CampaignOverlayOpen && TrainingVisitHere(run) == training
                    && _town?.OpenTrainingVisit(run, lessonIndex) == true)
                {
                    GameAudio.Play("bookOpen", -8f, 100);
                }
            }, Identity: training.Identity));
        }

        AddFamilyVisitReminder(run, hero);
        AddHouseTruceReminder(run, hero);
        if (BanditBountyOpening(run) is { } bounty)
        {
            _nextUp.Add(new NextUpItem(group, "scroll", Loc.T("고을에 붙은 산적 현상금 보기"), () =>
            {
                if (_run == run && !CampaignOverlayOpen && run.Hero == hero && bounty.Matches(BanditBountyOpening(run)))
                    _peoplePanel?.OpenBanditHunts(run);
            }, Identity: bounty.Identity));
        }
        if (BanditRetreatOpening(run) is { } retreat)
        {
            string text = Loc.F(retreat.Evidence.Kind == JournalKind.BanditReportRetreat
                ? "산적 제보를 듣고 돌아온 길, {0}까지 경로 비교"
                : "산적을 피해 돌아온 길, {0}까지 경로 비교", run.RegionName(retreat.Destination));
            _nextUp.Add(new NextUpItem(group, "map", text, () =>
            {
                if (_run == run && run.Hero == hero && !CampaignOverlayOpen && retreat.Matches(BanditRetreatOpening(run)))
                    ShowBanditReport(retreat.Evidence, compare: true);
            }, Identity: retreat.Identity));
        }
        else if (hero.TravelTo < 0 && run.AwaitingBattle is null && run.AutoResolvingBattle is null
            && _townView is not { Active: true, InnOpen: true } && run.PinnedRoadBandits(hero) is { } report)
        {
            string text = Loc.F("예정 경로에 산적 제보, {0} 방면", run.RegionName(report.To));
            _nextUp.Add(new NextUpItem(group, "map", text, () =>
            {
                if (_run == run && run.Hero == hero && hero.TravelTo < 0 && !CampaignOverlayOpen
                    && run.AwaitingBattle is null && run.AutoResolvingBattle is null
                    && _townView is not { Active: true, InnOpen: true } && run.PinnedRoadBandits(hero) == report)
                {
                    OpenRoadMap(hero.Region);
                    _peoplePanel?.OpenPinnedRoadComparison(run);
                }
            }, Identity: $"bandit-report:{hero.Id}:{report.Way}"));
        }
        if (RumourVisitOpening(run) is { } visit)
        {
            var (target, rumour) = visit;
            var lead = CampaignWorld.RumourSourceLead(rumour);
            bool urgent = World.RoadDeadlineMargin(lead, 0) is long margin && margin < CampaignWorld.TicksPerDay;
            var report = World.RumourReportOf(hero.Id, rumour.Id);
            int town = target.Town;
            bool canCorrectHere = report is { Kind: MemoryKind.RumourFabricated } proof
                && (town == rumour.Region || town == proof.Region);
            string text = canCorrectHere ? Loc.T("소문을 어떻게 정정할지 결정")
                : report.HasValue ? Loc.T("소문의 다른 증언 확인") : Loc.T("예정한 소문 조사");
            _nextUp.Add(new NextUpItem(group, "scroll", text, () =>
            {
                if (_run == run && run.Hero == hero && !CampaignOverlayOpen
                    && target.Matches(RumourVisitOpening(run)?.Target))
                {
                    _peoplePanel?.OpenRumourDossier(run, target.RumourId);
                }
            }, urgent, Identity: target.Identity));
        }
        if (CanUseLocalInteractionFromNextUp)
        {
            foreach (RoadDirectionsReunion reunion in run.RoadDirectionsReunionsHere())
            {
                string text = Loc.F("{0}에게 {1} 여정 이야기 전하기", run.PersonName(reunion.Guide), run.RegionName(reunion.Destination));
                _nextUp.Add(new NextUpItem(group, "scroll", text, () =>
                {
                    if (_run == run && run.Hero == hero && !CampaignOverlayOpen && CanUseLocalInteractionFromNextUp)
                    {
                        // The run revalidates the exact guide, town and reunion before submitting.
                        run.TryTellRoadDirectionsReunion(reunion);
                    }
                }, reunion.LastDay - World.Day <= UrgentDays,
                    Identity: $"road-directions-reunion:{hero.Id}:{reunion.Guide}:{reunion.Town}:{reunion.Destination}:{reunion.NoteDay}"));
            }
        }
        if (CanUseLocalInteractionFromNextUp && run.PilgrimAccountHere() is { } account)
        {
            _nextUp.Add(new NextUpItem(group, "scroll", Loc.F("{0}의 순례 이야기 듣기", run.PersonName(account.Witness)), () =>
            {
                if (_run == run && run.Hero == hero && !CampaignOverlayOpen && CanUseLocalInteractionFromNextUp)
                {
                    // The run revalidates the exact witness, meeting and account before submitting.
                    run.TryHearPilgrimAccount(account);
                }
            }, Identity: $"pilgrim-account:{hero.Id}:{account.Witness}:{account.Meeting}:{account.CompletedDay}"));
        }
        if (!WalkingField && run.World.MemorialInvitations(hero).FirstOrDefault(visit => CanOpenMemorialVisit(run, visit))
            is { DueDay: > 0 } memorial)
        {
            _nextUp.Add(new NextUpItem(group, "scroll", Loc.F("유족의 전갈, {0}", run.PersonName(memorial.Mourner)),
                () => OpenMemorialVisit(memorial), memorial.DueDay - World.Day <= UrgentDays,
                Identity: $"memorial-visit:{hero.Id}:{memorial.Mourner}:{memorial.Fallen}"));
        }
        if (CanUseLocalInteractionFromNextUp)
        {
            foreach (RoadRestStop stop in World.KnownRoadRestStops(hero).Where(run.CanRenewTeaWelcome))
            {
                _nextUp.Add(new NextUpItem(group, "inn", LifeText.RenewTeaWelcomeAction(), () =>
                {
                    if (_run == run && run.Hero == hero && !CampaignOverlayOpen && CanUseLocalInteractionFromNextUp)
                        run.TryRenewTeaWelcome(stop);
                }, Identity: $"road-welcome:{hero.Id}:{stop.Region}"));
            }
            foreach (RoadRestStop stop in World.KnownRoadRestStops(hero).Where(run.CanRestAtRoadStop)
                .OrderByDescending(stop => run.RoadPlan?.Shelter == stop))
            {
                bool planned = run.RoadPlan?.Shelter == stop;
                string label = planned ? Loc.F("계획한 쉼터, {0}", LifeText.RoadRestStopAction(stop)) : LifeText.RoadRestStopAction(stop);
                _nextUp.Add(new NextUpItem(group, "inn", label, () =>
                {
                    if (_run == run && run.Hero == hero && !CampaignOverlayOpen && CanUseLocalInteractionFromNextUp)
                        run.TryRestAtRoadStop(stop);
                }, Identity: $"road-rest:{hero.Id}:{stop.Region}:{stop.Kind}"));
            }
        }
        DailyNeedsNextUp(run, hero, group);
    }

    private NextUpActiveMission? ActiveMissionOpening(CampaignRun run)
    {
        if (_run != run || !run.HeroMode || run.Hero is not { IsAlive: true } hero)
            return null;

        return NextUpActiveMission.Resolve(hero.Id, run.World.MissionOf(hero.Id), run.World.Day,
            run.AwaitingBattle is not null, run.AutoResolvingBattle is not null, _townView is { Active: true, InnOpen: true });
    }

    private NextUpBanditRetreat? BanditRetreatOpening(CampaignRun run)
    {
        if (_run != run || !run.HeroMode || run.Hero is not { IsAlive: true } hero || _peoplePanel is null
            || run.World.RecentBanditRetreat(hero) is not { } entry
            || ExplorePanel.ChartedBanditReport(run, entry) is not { } way)
        {
            return null;
        }

        int blockedStop = ExplorePanel.BanditReportDestination(run, way);
        var plan = _peoplePanel.PinnedRoad(run, hero, hero.Region);
        return NextUpBanditRetreat.Resolve(hero.Id, hero.Region, entry, blockedStop, plan?.Stops, plan?.Leg ?? -1,
            run.AwaitingBattle is not null, run.AutoResolvingBattle is not null, _townView is { Active: true, InnOpen: true });
    }

    private NextUpBanditTown? BanditBountyOpening(CampaignRun run)
    {
        if (_run != run || !run.HeroMode || run.Hero is not { IsAlive: true } hero)
            return null;

        // Bind to the region used by QuoteBanditHunt, not the map cursor or a pinned destination.
        var town = NextUpBanditTown.Create(hero.Id, hero.Region, WalkingField,
            _townView is { Active: true, InnOpen: true }, run.AwaitingBattle is not null, run.AutoResolvingBattle is not null);
        return town is not null && run.World.BanditHuntOffers(hero).Any() ? town : null;
    }

    private (NextUpRumourVisit Target, Rumour Rumour)? RumourVisitOpening(CampaignRun run)
    {
        if (_run != run || !run.HeroMode || run.Hero is not { IsAlive: true } hero
            || WalkingField || _townView is { Active: true, InnOpen: true }
            || run.RumourVisitHere() is not { } rumour)
        {
            return null;
        }

        // The visit validates its live hero, town, battle and report state; the dossier also requires readability.
        int town = run.StationaryTownOf(hero);
        var target = NextUpRumourVisit.Create(hero.Id, rumour.Id, town,
            town >= 0 && run.CanReadRumour(rumour, hero, town));
        return target is { } opening ? (opening, rumour) : null;
    }

    private bool CanUseLocalInteractionFromNextUp =>
        NextUpLocalInteraction.CanInteract(WalkingField, _townView is { Active: true, InnOpen: true });

    private CampaignRun.PracticeAppointment? PracticeReadyHere(CampaignRun run) =>
        !WalkingField && _townView is not { Active: true, InnOpen: true } ? run.ReadyPractice : null;

    private NextUpTrainingVisit? TrainingVisitHere(CampaignRun run) =>
        CanUseLocalInteractionFromNextUp
            ? NextUpTrainingVisit.Available(run.TrainingVisit, run.TrainingVisitHere(), run.ReadyPractice?.Lesson)
            : null;

    private int HouseTruceTown(CampaignRun run, Character hero)
    {
        if (_run != run || !run.HeroMode || run.Hero != hero || !hero.IsAlive)
        {
            return -1;
        }

        int town = run.StationaryTownOf(hero);
        return NextUpHouseTruce.CanOffer(town, CanUseLocalInteractionFromNextUp,
            run.AwaitingBattle is not null, run.AutoResolvingBattle is not null) ? town : -1;
    }

    private static NextUpHouseTruce HouseTruceTarget(Character hero, int here, CampaignRun.TruceVisit visit) =>
        new(hero.Id, here, visit.Person, visit.Region, visit.Ends,
            visit.Trail is { } trail ? (trail.Region, trail.Day, (int)trail.Source, trail.HeardIn) : null,
            visit.TravelTicks);

    private void AddHouseTruceReminder(CampaignRun run, Character hero)
    {
        int here = HouseTruceTown(run, hero);
        if (here < 0 || run.TruceVisits().FirstOrDefault() is not { Ends: > 0 } visit
            || visit.Ends <= World.Day)
        {
            return;
        }

        var target = HouseTruceTarget(hero, here, visit);
        int left = visit.Ends - World.Day;
        _nextUp.Add(new NextUpItem(Loc.T("가족"), "scroll", Loc.F("휴전 논의 ({0}), {1}일 남음",
            run.PersonName(visit.Person), left), () =>
        {
            if (!CampaignOverlayOpen && HouseTruceTown(run, hero) == here && target.Ends > World.Day
                && run.TruceVisits(refresh: true).Any(current => target.Matches(HouseTruceTarget(hero, here, current))))
            {
                OpenPeople();
                _peoplePanel?.ShowFamily();
            }
        }, left <= UrgentDays, Identity: target.Identity));
    }

    private void AddFamilyVisitReminder(CampaignRun run, Character hero)
    {
        if (_run != run || !run.HeroMode || run.Hero != hero || !hero.IsAlive
            || !CanCheckFamilyVisit(run) || run.FamilyVisit is not { } visit || visit.Hero != hero.Id
            || World.CharacterById(visit.Person) is not { IsAlive: true } person)
        {
            return;
        }

        int here = run.StationaryTownOf(hero);
        int town = run.StationaryTownOf(person);
        if (here >= 0 && town >= 0 && town != here && town != visit.Region
            && run.FamilyJourneyTicks(town) is not null)
        {
            string route = Loc.F("{0} 만나러 갈 새 경로, {1}", PeopleText.Object(person.Shown()), run.RegionName(town));
            bool urgent = false;
            if (run.ChildhoodVisitLead(person.Id, town) is { DueDay: int due })
            {
                route = $"{route}, {PeoplePanel.ChildhoodTimeLeft(run, person)}";
                urgent = due + 1 - World.Day <= UrgentDays;
            }
            _nextUp.Add(new NextUpItem(Loc.T("가족"), "map", route, () =>
            {
                if (_run == run && run.Hero == hero && !CampaignOverlayOpen && CanCheckFamilyVisit(run)
                    && run.FamilyVisit == visit && run.StationaryTownOf(hero) == here
                    && run.StationaryTownOf(person) == town)
                {
                    _peoplePanel?.OpenRoadDestination(run, town, visitPerson: person.Id, changingFamilyRoute: true);
                }
            }, urgent, Identity: $"family-reroute:{hero.Id}:{person.Id}:{here}:{visit.Region}:{town}"));
            return;
        }

        bool present = here >= 0 && town == here;
        if (!present && here != visit.Region)
        {
            return;
        }

        var familyTarget = FamilyVisitTarget(run, hero, person, here, visit.Region, town);
        bool canSpeak = familyTarget.CanSpeak;
        ChildhoodEpisode? reunionLesson = familyTarget.ReunionLesson;
        bool reunion = reunionLesson is not null;
        string text = reunion && present
            ? canSpeak ? Loc.F(familyTarget.CanSeekCounsel
                ? "{0} 마음에 걸리는 일 이야기하기"
                : reunionLesson?.Reunion == SiblingReunionChoice.RememberOnRoad
                    ? "{0} 어릴 적 배운 일 이어가기" : "{0} 어릴 적 이야기 나누기", PeopleText.With(person.Shown()))
                : Loc.F("{0}의 재회 자리 보기", person.Shown())
            : canSpeak ? Loc.F("{0} 만나기", PeopleText.Object(person.Shown()))
            : present ? Loc.F("{0}의 성장 기록 보기", person.Shown())
            : Loc.F("{0} 지금 이 고을에 없다", PeopleText.Topic(person.Shown()));
        _nextUp.Add(new NextUpItem(Loc.T("가족"), canSpeak ? "heart" : "book", text, () =>
        {
            if (_run != run || !run.HeroMode || run.Hero != hero || !hero.IsAlive
                || CampaignOverlayOpen || !CanCheckFamilyVisit(run)
                || run.FamilyVisit != visit || !person.IsAlive || run.StationaryTownOf(hero) != here
                || run.StationaryTownOf(person) != town
                || familyTarget != FamilyVisitTarget(run, hero, person, here, visit.Region, town))
            {
                return;
            }

            if (familyTarget.OpensActionMenu)
            {
                OpenActionMenu(person.Id);
            }
            else
            {
                OpenPeople();
                _peoplePanel?.ShowFamily(person.Id);
            }

            if (familyTarget.ClearsVisit)
                run.FamilyVisit = null;
        }, Identity: familyTarget.Identity));
    }

    private static NextUpFamilyVisit FamilyVisitTarget(CampaignRun run, Character hero, Character person,
        int here, int plannedRegion, int town)
    {
        bool present = here >= 0 && town == here;
        ChildhoodEpisode? pending = run.PendingSiblingReunion(person);
        bool canSpeak = present && (pending is not null ? run.World.CanRevisitSiblingLesson(hero, person)
            : run.ContactWith(hero, person) == CampaignRun.PersonContact.Town);
        bool counsel = canSpeak && pending is { } lesson && run.World.CanSeekSiblingCounsel(hero, person, lesson);
        return new NextUpFamilyVisit(hero.Id, person.Id, here, plannedRegion, town, pending, canSpeak, counsel);
    }

    private bool CanCheckFamilyVisit(CampaignRun run) =>
        !WalkingField && _townView is not { Active: true, InnOpen: true }
        && run.AwaitingBattle is null && run.AutoResolvingBattle is null;

    private void DailyNeedsNextUp(CampaignRun run, Character hero, string group)
    {
        CampaignWorld world = run.World;
        if (run.AwaitingBattle is not null || run.AutoResolvingBattle is not null
            || world.DailyOf(hero.Id) is not { } daily)
        {
            return;
        }

        var needs = NextUpNeeds.Evaluate(daily, world.FeelsNeeds(hero), world.IsAsleep(hero));
        if (!needs.Wants("trailMeal"))
        {
            return;
        }

        if (hero.TravelTo >= 0)
        {
            int way = world.WayOfTraveller(hero);
            if (_fieldView?.CanOfferTrailMeal(run, hero, way) == true)
            {
                string text = Loc.F("길 위의 끼니 (허기 {0}, 피로 {1})", daily.Hunger, daily.Fatigue);
                _nextUp.Add(new NextUpItem(group, "food", text, () =>
                {
                    if (!CanOpenNeedsReminder(run, hero, "trailMeal") || _fieldView?.CanOfferTrailMeal(run, hero, way) != true)
                    {
                        return;
                    }
                    if (!WalkingField)
                    {
                        EnterFields();
                    }
                    _fieldView.OpenTrailMeal();
                }, Urgent: true, Identity: $"need:trailMeal:{hero.Id}:{way}"));
            }
            return;
        }

        int here = run.StationaryTownOf(hero);
        if (!CanOfferTownNeeds(run, hero, here))
        {
            return;
        }

        if (needs.Wants("dine") && world.DineObstacle(hero) is null)
        {
            AddTownNeed("dine", "food", Loc.F("주막에서 밥 사 먹기 (허기 {0})", daily.Hunger));
        }
        if (needs.Wants("sleep"))
        {
            AddTownNeed("sleep", "lamp", Loc.F("잠자리 찾기 (피로 {0})", daily.Fatigue));
        }

        void AddTownNeed(string verb, string icon, string text)
        {
            _nextUp.Add(new NextUpItem(group, icon, text, () =>
            {
                if (CanOpenNeedsReminder(run, hero, verb) && CanOfferTownNeeds(run, hero, here)
                    && (verb != "dine" || world.DineObstacle(hero) is null))
                {
                    OpenActionMenu(venue: "tavern", offeredVerb: verb);
                }
            }, Urgent: true, Identity: $"need:{verb}:{hero.Id}:{here}"));
        }
    }

    private bool CanOfferTownNeeds(CampaignRun run, Character hero, int town) => town >= 0 && !WalkingField
        && _townView is not { Active: true, InnOpen: true } && run.StationaryTownOf(hero) == town
        && run.World.DailyObstacle(hero) is null;

    private bool CanOpenNeedsReminder(CampaignRun run, Character hero, string verb) =>
        _run == run && run.HeroMode && run.Hero == hero && run.AwaitingBattle is null
        && run.AutoResolvingBattle is null && !CampaignOverlayOpen
        && NextUpNeeds.Evaluate(run.World.DailyOf(hero.Id), run.World.FeelsNeeds(hero), run.World.IsAsleep(hero)).Wants(verb);

    private void FamilyLessons(CampaignRun run)
    {
        Character? parent = run.Actor;
        if (parent is not { IsAlive: true } || run.AwaitingBattle is not null || run.AutoResolvingBattle is not null)
            return;

        foreach (var (episode, child) in World.ChildhoodLessonsFor(parent.Id)
            .Select(episode => (Episode: episode, Child: World.CharacterById(episode.Child)!))
            .OrderBy(item => World.ChildhoodStageEndDay(item.Child)).ThenBy(item => item.Child.Id))
        {
            if (ChildhoodLessonTarget(run, parent, episode) is not { } target)
                continue;

            int left = World.ChildhoodStageEndDay(child) - World.Day;
            string activity = target.TeachNow ? Loc.F("{0} 그날 본 일을 이야기한다", PeopleText.With(child.Shown()))
                : Loc.F("{0} 만나러 가는 길", PeopleText.Object(child.Shown()));
            string text = $"{activity}, {PeoplePanel.ChildhoodTimeLeft(run, child)}";
            _nextUp.Add(new NextUpItem(Loc.T("가족"), target.TeachNow ? "scroll" : "map", text, () =>
            {
                if (_run != run || CampaignOverlayOpen || ChildhoodLessonTarget(run, parent, episode) != target)
                    return;

                if (target.TeachNow)
                {
                    OpenPeople();
                    _peoplePanel?.ShowFamily(child.Id);
                }
                else
                {
                    _peoplePanel?.OpenRoadDestination(run, target.Town, visitPerson: child.Id);
                }
            }, left <= UrgentDays, Identity: target.Identity));
        }
    }

    private NextUpChildhoodLesson? ChildhoodLessonTarget(CampaignRun run, Character parent, ChildhoodEpisode episode)
    {
        if (run.Actor != parent || !parent.IsAlive || run.AwaitingBattle is not null || run.AutoResolvingBattle is not null
            || run.World.CharacterById(episode.Child) is not { IsAlive: true } child)
            return null;

        string? obstacle = PeoplePanel.FamilyLessonObstacle(run, parent, episode, ChildhoodResponse.HearThem);
        int town = -1;
        if (obstacle == "family_apart" && run.Hero == parent && child.HeldBy < 0 && !run.World.IsJailed(child))
        {
            int visitTown = run.StationaryTownOf(child);
            if (run.FamilyJourneyTicks(visitTown) is int travel && run.BeforeChildhoodDeadline(child, travel))
                town = visitTown;
        }

        bool reroute = CanCheckFamilyVisit(run) && run.StationaryTownOf(parent) >= 0
            && run.FamilyVisit is { } planned && planned.Person == child.Id && planned.Region != town;
        return NextUpChildhoodLesson.Resolve(parent.Id, run.World.LocationOf(parent), episode, obstacle, town, reroute);
    }

    private void CourtEvents(CampaignRun run, int day)
    {
        if (!CanOpenCourtEventReminder(run))
            return;

        string group = Loc.T("궁정 사건");
        foreach (PendingCourtEvent pending in World.PendingCourtEvents)
        {
            if (run.RecommendedCourtEvent(pending) is not { } target
                || !World.Content.TryGetCourtEvent(pending.EventId, out CourtEventDef? def))
            {
                continue;
            }

            int left = System.Math.Max(0, pending.ExpiresDay - day);
            string text = Loc.F("{0}, {1}, {2}일 남음", def!.Names.Local(), run.PersonName(pending.Subject), left);
            _nextUp.Add(new NextUpItem(group, "scroll", text, () => OpenCourtEventReminder(run, target),
                left <= UrgentDays, Identity: target.Identity));
        }
    }

    private bool CanOpenCourtEventReminder(CampaignRun run) =>
        _run == run && !_quietEvents && _eventWindow is not null
        && run.AwaitingBattle is null && run.AutoResolvingBattle is null
        && _townView is not { Active: true, InnOpen: true };

    private void OpenCourtEventReminder(CampaignRun run, NextUpCourtEvent target)
    {
        if (!CanOpenCourtEventReminder(run) || CampaignOverlayOpen
            || !target.Matches(run.RecommendedCourtEvent(run.World.PendingCourtEventById(target.PendingId))))
            return;

        if (_eventWindow?.OpenRecommended(run, target) == true)
        {
            _explorePanel?.DismissArrival();
            run.Time.Hold(Hanul.Shared.Time.ClockHold.Event);
        }
    }

    private void DiplomaticNextUp(CampaignRun run, int faction, int day)
    {
        string group = Loc.T("받은 외교 제안");
        foreach (DiplomaticOffer offer in World.Offers
            .Where(offer => offer.To == faction && offer.ExpiresDay > day)
            .OrderBy(offer => offer.ExpiresDay).ThenBy(offer => offer.Id))
        {
            int left = offer.ExpiresDay - day;
            string subject = offer.Action == DiplomaticAction.Ransom
                ? Loc.F("{0}의 몸값", run.PersonName(offer.Character))
                : PeopleText.ActionName(offer.Action);
            string deadline = left == 1 ? Loc.T("하루 남음") : Loc.F("{0}일 남음", left);
            string text = Loc.F("{0}, {1}의 {2}", deadline, run.FactionName(offer.From), subject);
            int offerId = offer.Id;
            _nextUp.Add(new NextUpItem(group, "scroll", text,
                () => OpenDiplomaticOffer(run, offerId), left <= UrgentDays, Identity: $"offer:{offerId}"));
        }
    }

    private void Affairs(CampaignRun run, int day)
    {
        if (!CanOpenRealmAffair(run))
            return;

        string group = Loc.T("나랏일");
        foreach (PendingAffair affair in World.PendingAffairs)
        {
            if (run.RecommendedAffair(affair) is not { } target)
            {
                continue;
            }

            int left = System.Math.Max(0, affair.DueDay - day);
            string where = affair.Region >= 0 ? run.RegionName(affair.Region) + ", " : string.Empty;
            string text = Loc.F("{0}{1}, {2}일 남음", where, World.AffairList[affair.Affair].Names.Local(), left);
            _nextUp.Add(new NextUpItem(group, "crown", text, () => OpenRealmAffair(run, target),
                left <= UrgentDays, Identity: target.Identity));
        }
    }

    private bool CanOpenRealmAffair(CampaignRun run) =>
        _run == run && _realm is not null && run.RulesCourt
        && run.AwaitingBattle is null && run.AutoResolvingBattle is null
        && _townView is not { Active: true, InnOpen: true };

    private void OpenRealmAffair(CampaignRun run, NextUpRealmAffair target)
    {
        if (!CanOpenRealmAffair(run) || CampaignOverlayOpen
            || !target.Matches(run.RecommendedAffair(World.PendingAffairs.FirstOrDefault(a => a.Id == target.PendingId))))
            return;

        if (_realm?.OpenRecommended(run, target) == true)
            GameAudio.Play("bookOpen", -8f, 100);
    }

    private void Armies(CampaignRun run)
    {
        string group = Loc.T("군대");
        foreach (SavedBattleReview review in run.RecentBattleReviews)
        {
            string text = $"{BattleReviewSummary(run, review)} ({run.ArmyLabel(review.Army)})";
            _nextUp.Add(new NextUpItem(group, "sword", text, () => OpenBattleReview(run, review),
                Identity: $"battle:{review.BattleId}"));
        }

        var idle = new List<NextUpItem>();
        foreach (Army army in World.Armies)
        {
            if (NextUpArmyReminder.Resolve(army, run.Commands(army), run.RulesCourt) is not { } reminder)
            {
                continue;
            }

            int id = reminder.ArmyId;
            if (reminder.ShortFood)
            {
                int food = army.Food.FloorToInt();
                _nextUp.Add(new NextUpItem(group, "food", Loc.F("{0}, 군량 {1}일", run.ArmyName(id), food),
                    () => OpenArmyReminder(run, reminder), true, Identity: reminder.Identity));
            }
            else
            {
                idle.Add(new NextUpItem(group, "sword", Loc.F("{0}, {1}에서 명령을 기다린다", run.ArmyName(id), run.RegionName(reminder.IdleNode)),
                    () => OpenArmyReminder(run, reminder), Identity: reminder.Identity));
            }
        }

        _nextUp.AddRange(idle);
    }

    private void Seats(int f)
    {
        string group = Loc.T("조정");
        IReadOnlyList<SeatDef> seats = World.SeatList;
        for (int s = 0; s < seats.Count; s++)
        {
            if (World.MinisterOf(f, s) is null)
            {
                _nextUp.Add(new NextUpItem(group, "crown", Loc.F("빈 자리: {0}", seats[s].Names.Local()), OpenCouncil));
            }
        }
    }

    // A delayed row can outlive a change of command, supplies or the army's orders.
    private void OpenArmyReminder(CampaignRun run, NextUpArmyReminder reminder)
    {
        if (_run != run || CampaignOverlayOpen
            || run.World.ArmyById(reminder.ArmyId) is not { } army
            || NextUpArmyReminder.Resolve(army, run.Commands(army), run.RulesCourt) != reminder)
            return;

        LookAtArmy(reminder.ArmyId);
    }

    /// <summary>Picks one of the player's armies and turns the map to it.</summary>
    private void LookAtArmy(int id)
    {
        if (World.ArmyById(id) is not { IsAlive: true } army)
        {
            return;
        }

        _selectedArmy = id;
        if (_armyPixels.TryGetValue(id, out Vector2 at))
        {
            _camera = FitFromScreen(at);
        }
        else if (army.Node >= 0 && army.Node < _regionPixels.Length)
        {
            _camera = _regionPixels[army.Node];
        }

        ClampCamera();
        GameAudio.PlayOneOf("drawKnife", 3, -8f, 120, 0.08f);
    }

    private void OpenTownMissionBoard()
    {
        if (_run is not null && _townView is { Active: true } town && _run.World.Regions[town.Region].Owner is int owner and >= 0)
        {
            OpenCourtOn("missions", owner);
        }
    }

    private void OpenDiplomaticOffer(CampaignRun run, int offerId)
    {
        if (_run != run || !run.RulesCourt)
        {
            return;
        }

        DiplomaticOffer? offer = run.World.Offers.FirstOrDefault(item => item.Id == offerId
            && item.To == run.ViewFaction && item.ExpiresDay > run.World.Day);
        if (offer is null)
        {
            run.Note(Loc.T("이미 처리됐거나 기한이 지난 제안이다."));
            return;
        }

        OpenCourtOn("diplomacy");
        _court?.FocusDiplomacyOn(offer);
    }

    private void OpenCourtOn(string page, int? missionBoard = null, int? missionId = null)
    {
        if (_court is null || _run is null || (_run.ViewFaction < 0 && !_run.HeroMode))
        {
            return;
        }

        Color accent = _factionColor.TryGetValue(missionBoard ?? _run.ViewFaction, out Color c) ? c : Colors.White;
        _manorView?.Close();
        _realm?.Close();
        _council?.Close();
        _court.Open(_run, accent, missionBoard, missionId);
        _court.Show(page);
        GameAudio.Play("bookOpen", -8f, 100);
    }
}
