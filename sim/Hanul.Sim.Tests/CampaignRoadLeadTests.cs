using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignRoadLeadTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Theory]
    [InlineData(711UL)]
    [InlineData(1879UL)]
    public void RoadComparisonCanFollowAKnownDetourToAnOffRouteShelter(ulong seed)
    {
        (CampaignWorld world, Character hero, Explorer explorer) = Start(seed);
        world.Advance([new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1, CharacterId = hero.Id, Needs = true,
        }]);
        var (origin, junction, shelter, destination) = (
            from start in world.LandRegions
            from bend in world.LinksOf(start)
            where !world.IsSea(bend) && world.WayBetween(start, bend) >= 0
            from rest in world.LinksOf(bend)
            where rest != start && world.HasTown(rest) && world.WayBetween(bend, rest) >= 0
                && !world.LinksOf(start).Contains(rest)
            from goal in world.LinksOf(bend)
            where goal != start && goal != rest && !world.IsSea(goal) && !world.LinksOf(start).Contains(goal)
                && world.WayBetween(bend, goal) >= 0 && world.WayBetween(rest, goal) >= 0
            where world.TravelTicks(bend, goal) < world.TravelTicks(bend, rest) + world.TravelTicks(rest, goal)
            select (start, bend, rest, goal)).First();
        hero.Region = origin;
        Array.Clear(explorer.Regions);
        explorer.Regions[origin] = RegionKnowledge.Visited;
        explorer.Regions[junction] = explorer.Regions[shelter] = explorer.Regions[destination] = RegionKnowledge.Known;
        Assert.Equal(new[] { junction, destination }, Assert.Single(world.RoadItineraries(hero, destination)).Regions);

        var restStop = new RoadRestStop(shelter, RoadRestStopKind.TeaHouse);
        explorer.AppendJournal(new JournalEntry(world.Day, JournalKind.RoadRestStopRecorded, shelter, -1, (int)restStop.Kind));
        var before = new StateHasher();
        world.WriteHash(before);
        IReadOnlyList<RoadItinerary> choices = world.RoadItineraries(hero, destination, includeShelterDetour: true);
        var after = new StateHasher();
        world.WriteHash(after);

        Assert.Equal(before.Finish(), after.Finish());
        Assert.Equal(2, choices.Count);
        RoadItinerary detour = Assert.Single(choices, choice => choice.Kind == RoadItineraryKind.ShelterDetour);
        Assert.Equal(new[] { junction, shelter, destination }, detour.Regions);
        Assert.Equal(restStop, detour.Shelter);
        Assert.Equal(world.ForecastPlannedRoadShelter(hero, detour.Regions, 0, restStop)?.TravelTicks, detour.TravelTicks);
        Assert.True(detour.TravelTicks > choices[0].TravelTicks);

        RoadShelterPlanReview travelling = world.ReviewRoadShelterPlan(hero, detour.Regions, 0, restStop);
        Assert.Equal(detour.TravelTicks, travelling.RestTicks);
        Assert.True(travelling.ContinueTicks < travelling.RestTicks);
        RoadItinerary shortcut = Assert.IsType<RoadItinerary>(travelling.Shortcut);
        Assert.Equal(new[] { junction, destination }, shortcut.Regions);
        Assert.True(shortcut.TravelTicks < travelling.ContinueTicks);

        int beforeJourney = world.Tick;
        hero.Region = shelter;
        DailyRecord daily = world.DailyOf(hero.Id)!;
        daily.Fatigue = 40;
        RoadShelterPlanReview atShelter = world.ReviewRoadShelterPlan(hero, detour.Regions, 2, restStop);
        int directTicks = Assert.IsType<int>(atShelter.ContinueTicks);
        Assert.True(atShelter.RestTicks > directTicks);
        int leaveAfterWait = world.Tick + 3 * CampaignWorld.TicksPerHour;
        var withWait = world.ReviewRoadShelterPlan(hero, detour.Regions, 2, restStop, waitUntil: leaveAfterWait);
        Assert.Equal(withWait.ContinueTicks, withWait.RestTicks);
        Assert.True(withWait.RestTicks > atShelter.RestTicks);

        const int dueDay = 3;
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world,
            (dueDay + 1) * CampaignWorld.TicksPerDay - directTicks - CampaignWorld.TicksPerHour / 2);
        var late = world.ReviewRoadShelterPlan(hero, detour.Regions, 2, restStop);
        var errand = new RoadLead(RoadLeadKind.Mission, 1, destination, null, -1, dueDay);
        Assert.True(world.RoadDeadlineMargin(errand, late.ContinueTicks!.Value) > 0);
        Assert.True(world.RoadDeadlineMargin(errand, late.RestTicks!.Value) <= 0);

        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, beforeJourney);
        daily.Fatigue = 0;
        hero.Region = origin;
        explorer.Regions[shelter] = RegionKnowledge.Unknown;
        Assert.Single(world.RoadItineraries(hero, destination, includeShelterDetour: true));
        explorer.Regions[shelter] = RegionKnowledge.Known;
        explorer.AppendJournal(new JournalEntry(world.Day, JournalKind.RoadRestStopUsed, shelter, -1, (int)restStop.Kind));
        Assert.Single(world.RoadItineraries(hero, destination, includeShelterDetour: true));
    }

    [Theory]
    [InlineData(711UL)]
    [InlineData(1879UL)]
    public void RoadComparisonIncludesOnlyUsableIntermediateShelters(ulong seed)
    {
        (CampaignWorld world, Character hero, Explorer explorer) = Start(seed);
        world.Advance([new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1, CharacterId = hero.Id, Needs = true,
        }]);

        var (start, middle, destination) = (from a in world.LandRegions
            from b in world.TravelLinksOf(a)
            where world.HasTown(b) && world.IsRoad(a, b) && !world.IsIceRoad(a, b)
            from c in world.TravelLinksOf(b)
            where c != a && world.IsRoad(b, c) && !world.IsIceRoad(b, c)
            select (a, b, c)).First();
        hero.Region = start;
        explorer.Regions[start] = RegionKnowledge.Visited;
        explorer.Regions[middle] = explorer.Regions[destination] = RegionKnowledge.Known;
        int[] route = [middle, destination];
        var tea = new RoadRestStop(middle, RoadRestStopKind.TeaHouse);
        explorer.AppendJournal(new JournalEntry(world.Day, JournalKind.RoadRestStopArranged,
            destination, -1, (int)RoadRestArrangement.WellSupplies));
        Assert.Null(world.ForecastRoadShelterLayover(hero, route));

        explorer.AppendJournal(new JournalEntry(world.Day, JournalKind.RoadRestStopArranged,
            middle, -1, (int)RoadRestArrangement.TeaWelcome));
        var forecast = Assert.IsType<RoadShelterLayover>(world.ForecastRoadShelterLayover(hero, route));
        Assert.Equal(tea, forecast.Stop);
        Assert.Equal(CampaignWorld.TeaWelcomeComfort, forecast.Benefits.Comfort);
        int reachShelter = world.Tick + world.EstimateRoadLegTicks(hero, start, middle, world.Tick)!.Value;
        int leaveShelter = reachShelter + tea.Hours * CampaignWorld.TicksPerHour + 1;
        Assert.Equal(leaveShelter + world.EstimateRoadLegTicks(hero, middle, destination, leaveShelter)!.Value - world.Tick,
            forecast.TravelTicks);
        Assert.Null(world.ForecastRoadShelterLayover(hero, [middle]));

        var plan = new CampaignRoadPlan(hero.Id, start, route, null);
        var header = new CampaignSaveHeader(CampaignSetup.BorderWarScenario.ToString(), "core:culture/hanmoe", "core:culture/cheonwon",
            seed, -1, hero.Id, Content.Value.Version, "Shelter plan", "", "", world.Tick);
        var plain = Restore(plan);
        Assert.True(plain.Header.Version < CampaignSaveFile.Version);
        Assert.Null(Assert.IsType<CampaignRoadPlan>(plain.Extras.RoadPlan).Shelter);
        var saved = Restore(plan with { Shelter = tea });
        Assert.Equal(32, saved.Header.Version);
        Assert.Equal(tea, Assert.IsType<CampaignRoadPlan>(saved.Extras.RoadPlan).Shelter);
        Assert.Null(Assert.IsType<CampaignRoadPlan>(
            Restore(plan with { Shelter = new RoadRestStop(destination, RoadRestStopKind.PublicWell) }).Extras.RoadPlan).Shelter);

        hero.TravelTo = middle;
        hero.ArriveTick = reachShelter;
        Assert.Equal(forecast, world.ForecastPlannedRoadShelter(hero, route, 0, tea));
        Assert.Null(world.ForecastPlannedRoadShelter(hero, route, 1, tea));
        hero.TravelTo = hero.ArriveTick = -1;

        explorer.AppendJournal(new JournalEntry(world.Day, JournalKind.RoadRestStopUsed, middle, -1, (int)tea.Kind));
        int reuse = forecast.Benefits.ReuseDays;
        Assert.Null(world.ForecastRoadShelterLayover(hero, route));
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, reuse * CampaignWorld.TicksPerDay - 1);
        Assert.NotNull(world.RoadRestStopAvailableDay(hero, tea));
        Assert.Equal(tea, world.ForecastRoadShelterLayover(hero, route)?.Stop);
        var well = new RoadRestStop(middle, RoadRestStopKind.PublicWell);
        explorer.AppendJournal(new JournalEntry(world.Day, JournalKind.RoadRestStopArranged,
            middle, -1, (int)RoadRestArrangement.WellSupplies));
        var choices = world.ForecastRoadShelterLayovers(hero, route);
        Assert.Equal(new[] { tea, well }, choices.Select(item => item.Stop));
        Assert.False(choices[0].Benefits.Supplies);
        Assert.True(choices[1].Benefits.Supplies);
        Assert.True(choices[1].TravelTicks > choices[0].TravelTicks);
        Assert.Equal(well, Assert.IsType<CampaignRoadPlan>(Restore(plan with { Shelter = well }).Extras.RoadPlan).Shelter);
        explorer.AppendJournal(new JournalEntry(world.Day, JournalKind.RoadRestStopUsed, middle, -1, (int)tea.Kind));
        Assert.Equal(well, Assert.Single(world.ForecastRoadShelterLayovers(hero, route)).Stop);
        Assert.Equal(start, hero.Region);
        Assert.Equal(-1, hero.TravelTo);

        (CampaignSaveHeader Header, CampaignSaveExtras Extras, CampaignWorld World, CampaignSetup Setup) Restore(CampaignRoadPlan storedPlan) =>
            CampaignSaveFile.Restore(Content.Value,
                CampaignSaveFile.Write(header, new CampaignSaveExtras([], [], RoadPlan: storedPlan), world));
    }

    [Fact]
    public void TheGuideCanRankANewPlaceOrAnExistingCommitmentWithoutChangingTheWorld()
    {
        (CampaignWorld world, Character hero, Explorer explorer) = Start();
        Site site = world.Sites.First(s => s.Region == hero.Region);
        explorer.Sites[site.Id] = SiteKnowledge.Found;
        Mission offered = AddCourier(world, hero, hero.Id, Nearby(world, hero));
        Assert.Equal(RoadLeadKind.Mission, world.RoadLeads(hero, RoadIntent.KeepPromises)[0].Kind);

        // A nearby public offer ranks below a site when exploration is the player's stated aim.
        Assert.IsType<List<Mission>>(world.Missions).Remove(offered);
        Mission publicOffer = AddCourier(world, hero, -1, Nearby(world, hero));
        Assert.Equal(RoadLeadKind.Site, world.RoadLeads(hero, RoadIntent.Explore)[0].Kind);

        world.Advance(new SimCommand[]
        {
            new TakeMissionCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0,
                CharacterId = hero.Id, MissionId = publicOffer.Id },
        });
        Assert.Equal(MissionState.Taken, publicOffer.State);
        int silver = hero.Silver;
        int day = world.Day;
        Assert.Equal(publicOffer.Id, world.RoadLeads(hero, RoadIntent.KeepPromises)[0].Id);
        Assert.Equal(publicOffer.Id, world.RoadLeads(hero, RoadIntent.Explore)[0].Id);
        Assert.Equal(silver, hero.Silver);
        Assert.Equal(day, world.Day);
        Assert.Equal(-1, hero.TravelTo);
    }

    [Theory]
    [InlineData(711UL)]
    [InlineData(1879UL)]
    public void MissionBoardPlansASelectedErrandWithoutTakingItOrRevealingAnUnknownRoad(ulong seed)
    {
        (CampaignWorld world, Character hero, Explorer explorer) = Start(seed);
        int from = hero.Region;
        int to = Nearby(world, hero);
        Mission otherOffer = AddCourier(world, hero, hero.Id + 1, to);
        Assert.Null(world.MissionRoadLead(hero, otherOffer));
        Mission publicOffer = AddCourier(world, hero, -1, to);
        int owner = world.Regions[from].Owner;
        world.Regions[from].Owner = -1;
        Assert.Null(world.MissionRoadLead(hero, publicOffer));
        world.Regions[from].Owner = owner;

        Mission offer = AddCourier(world, hero, hero.Id, to);
        Array.Clear(explorer.Regions);
        explorer.Regions[from] = RegionKnowledge.Visited;
        var expected = new RoadLead(RoadLeadKind.Mission, offer.Id, to, null, -1, offer.DueDay);
        Assert.Equal(expected, world.MissionRoadLead(hero, offer));
        Assert.Empty(world.RoadItineraries(hero, to));
        explorer.Regions[to] = RegionKnowledge.Known;
        RoadItinerary road = Assert.Single(world.RoadItineraries(hero, to));
        Assert.True(world.RoadDeadlineMargin(expected, road.TravelTicks) > 0);
        Assert.Equal(MissionState.Open, offer.State);

        var header = new CampaignSaveHeader(CampaignSetup.BorderWarScenario.ToString(), "core:culture/hanmoe", "core:culture/cheonwon",
            seed, -1, hero.Id, Content.Value.Version, "Test", "", "", world.Tick);
        var plan = new CampaignRoadPlan(hero.Id, from, road.Regions, expected);
        var restored = CampaignSaveFile.Restore(Content.Value,
            CampaignSaveFile.Write(header, new CampaignSaveExtras([], [], RoadPlan: plan), world));
        Assert.Equal(expected, restored.Extras.RoadPlan?.Lead);
        world = restored.World;
        hero = world.CharacterById(hero.Id)!;
        offer = world.Missions.Single(mission => mission.Id == expected.Id);
        world.Advance([new TakeMissionCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 22, CharacterId = hero.Id, MissionId = offer.Id,
        }]);
        Assert.Equal(MissionState.Taken, offer.State);
        Assert.Equal(expected, world.MissionRoadLead(hero, offer));
        Assert.Null(world.MissionRoadLead(hero, world.Missions.Single(mission => mission.Id == publicOffer.Id)));
    }

    [Fact]
    public void OrdersAndRoadAdviceUseOnlyKnownLinksAndTheShortestRideOnThoseLinks()
    {
        (CampaignWorld world, Character hero, Explorer explorer) = Start();
        int here = hero.Region;
        int next = Nearby(world, hero);
        Mission mission = AddCourier(world, hero, hero.Id, next);

        Array.Clear(explorer.Regions);
        explorer.Regions[here] = RegionKnowledge.Visited;
        RoadLead blocked = Assert.Single(world.RoadLeads(hero, RoadIntent.KeepPromises), lead => lead.Kind == RoadLeadKind.Mission);
        Assert.Null(blocked.TravelHours);
        Assert.Equal(-1, blocked.NextRegion);

        explorer.Regions[next] = RegionKnowledge.Known;
        RoadLead known = Assert.Single(world.RoadLeads(hero, RoadIntent.KeepPromises), lead => lead.Kind == RoadLeadKind.Mission);
        Assert.Equal(mission.Id, known.Id);
        Assert.Equal(next, known.NextRegion);
        Assert.Equal((world.RideTicks(here, next) + CampaignWorld.TicksPerHour - 1) / CampaignWorld.TicksPerHour, known.TravelHours);
    }

    [Fact]
    public void RoadComparisonUsesDifferentKnownFirstLegsWithoutChangingState()
    {
        (CampaignWorld world, Character hero, Explorer explorer) = Start();
        int here = hero.Region;
        Array.Fill(explorer.Regions, RegionKnowledge.Known);
        int destination = world.LinksOf(here).First(region => world.RoadItineraries(hero, region).Count == 2);
        var before = new StateHasher();
        world.WriteHash(before);
        IReadOnlyList<RoadItinerary> routes = world.RoadItineraries(hero, destination);
        var after = new StateHasher();
        world.WriteHash(after);

        Assert.Equal(before.Finish(), after.Finish());
        Assert.Equal(2, routes.Count);
        Assert.NotEqual(routes[0].Regions[0], routes[1].Regions[0]);
        Assert.True(routes[0].TravelHours <= routes[1].TravelHours);
        foreach (RoadItinerary route in routes)
        {
            Assert.Equal(destination, route.Regions[^1]);
            Assert.Equal(route.Regions.Count, route.Regions.Distinct().Count());
            int region = here;
            foreach (int step in route.Regions)
            {
                Assert.Contains(step, world.LinksOf(region));
                region = step;
            }
        }

        Array.Clear(explorer.Regions);
        explorer.Regions[here] = RegionKnowledge.Visited;
        explorer.Regions[destination] = RegionKnowledge.Known;
        Assert.Equal(new[] { destination }, Assert.Single(world.RoadItineraries(hero, destination)).Regions);
        explorer.Regions[destination] = RegionKnowledge.Unknown;
        Assert.Empty(world.RoadItineraries(hero, destination));
    }

    [Fact]
    public void TravellersDirectionsOfferTheirActualJunctionUntilTheDestinationIsVisited()
    {
        var (world, hero, explorer) = Start();
        var paths = (
            from start in Enumerable.Range(0, world.RegionCount)
            where !world.IsSea(start)
            from via in world.LinksOf(start)
            from alternate in world.LinksOf(start)
            where via != alternate && !world.IsSea(via) && !world.IsSea(alternate)
                && world.WayBetween(start, via) >= 0 && world.WayBetween(start, alternate) >= 0
            from destination in world.LinksOf(via)
            where destination != start && destination != alternate && !world.IsSea(destination)
                && world.WayBetween(via, destination) >= 0 && world.WayBetween(alternate, destination) >= 0
            select (Home: start, Via: via, Alternate: alternate, Goal: destination)).First();
        int here = hero.Region = paths.Home;
        Character guide = world.People.First(person => person.Id != hero.Id);

        Array.Clear(explorer.Regions);
        explorer.Regions[here] = RegionKnowledge.Visited;
        explorer.Regions[paths.Via] = explorer.Regions[paths.Alternate] = explorer.Regions[paths.Goal] = RegionKnowledge.Known;
        var note = new JournalEntry(world.Day, JournalKind.RoadFoodDirections, paths.Goal, guide.Id, paths.Via);
        explorer.AppendJournal(note);
        explorer.AppendJournal(note);

        RoadLead lead = Assert.Single(world.RoadLeads(hero, RoadIntent.Explore),
            item => item.Kind == RoadLeadKind.TravellerDirections);
        Assert.Equal((guide.Id, paths.Goal), (lead.Id, lead.Region));
        Assert.DoesNotContain(world.RoadLeads(hero, RoadIntent.KeepPromises),
            item => item.Kind == RoadLeadKind.TravellerDirections);
        Assert.DoesNotContain(world.RoadItineraries(hero, paths.Goal),
            route => route.Kind == RoadItineraryKind.TravellerDirections);

        var hash = new StateHasher();
        world.WriteHash(hash);
        IReadOnlyList<RoadItinerary> routes = world.RoadItineraries(hero, paths.Goal, includeDirections: true);
        var unchanged = new StateHasher();
        world.WriteHash(unchanged);
        Assert.Equal(hash.Finish(), unchanged.Finish());
        RoadItinerary directions = Assert.Single(routes, route => route.Kind == RoadItineraryKind.TravellerDirections);
        Assert.Equal(new[] { paths.Via, paths.Goal }, directions.Regions);
        Assert.Contains(routes, route => route.Regions.SequenceEqual(new[] { paths.Alternate, paths.Goal }));
        PinnedRoadForecast expected = Assert.IsType<PinnedRoadForecast>(
            world.ForecastPinnedRoad(hero, directions.Regions, 0, world.Tick, allowSeasonalWait: true));
        Assert.Equal((expected.Ticks, expected.GateToll), (directions.TravelTicks, directions.GateToll));

        explorer.Regions[paths.Via] = RegionKnowledge.Unknown;
        Assert.DoesNotContain(world.RoadItineraries(hero, paths.Goal, includeDirections: true),
            route => route.Kind == RoadItineraryKind.TravellerDirections);
        explorer.Regions[paths.Via] = RegionKnowledge.Known;
        explorer.Regions[paths.Goal] = RegionKnowledge.Visited;
        Assert.DoesNotContain(world.RoadLeads(hero, RoadIntent.Explore),
            item => item.Kind == RoadLeadKind.TravellerDirections);
        Assert.Null(world.RoadDirectionsFor(hero, paths.Goal));
        Assert.Contains(note, explorer.Journal);
    }

    [Fact]
    public void ARecentRetreatComparesAgainstADetourThatAvoidsTheExactCamp()
    {
        var (world, hero, explorer) = Start();
        int home = hero.Region;
        Array.Fill(explorer.Regions, RegionKnowledge.Known);
        int road = world.LinksOf(home).First(next => world.WayBetween(home, next) >= 0
            && world.RoadItineraries(hero, next) is [var direct, ..] and { Count: > 1 } && direct.Regions.Count == 1);
        int way = world.WayBetween(home, road);
        var retreat = new JournalEntry(world.Day, JournalKind.BanditRetreat, home, world.Tick, way);
        explorer.AppendJournal(retreat);

        Assert.Equal(retreat, world.RecentBanditRetreat(hero));
        IReadOnlyList<RoadItinerary> options = world.RoadItineraries(hero, road);
        Assert.Equal(RoadItineraryKind.Fastest, options[0].Kind);
        Assert.Equal(1, options[0].ReportedLegs);
        RoadItinerary detour = Assert.Single(options, option => option.Kind == RoadItineraryKind.BanditDetour);
        Assert.NotEqual(road, detour.Regions[0]);
        Assert.Equal(road, detour.Regions[^1]);
        Assert.Equal(0, detour.ReportedLegs);
        Assert.True(detour.TravelTicks > options[0].TravelTicks);

        Array.Clear(explorer.Regions);
        explorer.Regions[home] = RegionKnowledge.Visited;
        explorer.Regions[road] = RegionKnowledge.Known;
        Assert.Equal(new[] { road }, Assert.Single(world.RoadItineraries(hero, road)).Regions);
        explorer.AppendJournal(new JournalEntry(world.Day, JournalKind.BanditCampCleared, home, -1, way));
        Assert.Null(world.RecentBanditRetreat(hero));
        Assert.Equal(0, Assert.Single(world.RoadItineraries(hero, road)).ReportedLegs);
    }

    [Theory]
    [InlineData(711UL)]
    [InlineData(821UL)]
    public void ATravelerCanCompareARealDetourBeforeTurningBack(ulong seed)
    {
        var (world, hero, explorer) = Start(seed);
        int home = hero.Region;
        Array.Fill(explorer.Regions, RegionKnowledge.Known);
        int destination = world.LinksOf(home).First(next => !world.IsSea(next) && world.WayBetween(home, next) >= 0
            && world.RoadItineraries(hero, next) is [var direct, ..] and { Count: > 1 } && direct.Regions.Count == 1);
        int way = world.WayBetween(home, destination);
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        world.Advance([new TravelCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Region = destination }]);
        explorer.AppendJournal(new JournalEntry(world.Day, JournalKind.BanditReport, home, -1, way));
        var offer = Assert.IsType<ReportedRoadRetreat>(world.QuoteReportedRoadRetreat(hero));
        int tick = world.Tick, arrival = hero.ArriveTick;
        var detour = Assert.IsType<RoadItinerary>(world.ForecastReportedRoadDetour(hero, destination, offer));
        Assert.Equal(destination, detour.Regions[^1]);
        Assert.DoesNotContain(way, detour.Regions.Prepend(home).Zip(detour.Regions, world.WayBetween));
        Assert.Equal((tick, home, destination, arrival), (world.Tick, hero.Region, hero.TravelTo, hero.ArriveTick));
        Assert.Null(world.ForecastReportedRoadDetour(hero, destination, offer with { ReportDay = offer.ReportDay - 1 }));

        Array.Clear(explorer.Regions);
        explorer.Regions[home] = RegionKnowledge.Visited;
        explorer.Regions[destination] = RegionKnowledge.Known;
        Assert.Null(world.ForecastReportedRoadDetour(hero, destination, offer));
        Assert.Equal(offer, world.QuoteReportedRoadRetreat(hero));
        Array.Fill(explorer.Regions, RegionKnowledge.Known);

        world.Advance([new TurnBackOnRoadReportCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 1, Way = way, Departure = offer.Departure, ReportDay = offer.ReportDay,
        }]);
        Assert.Equal((home, tick + offer.ReturnTicks), (hero.TravelTo, hero.ArriveTick));
        while (hero.TravelTo >= 0)
            world.Advance([]);
        Assert.Equal(home, hero.Region);
        Assert.Equal(detour.Regions, world.RoadDetourAround(hero, destination, way)?.Regions);
    }

    [Fact]
    public void AReportOnALaterLegCanBeAvoidedWithoutCancellingTheTrip()
    {
        var (world, hero, explorer) = Start();
        int home = hero.Region;
        Array.Fill(explorer.Regions, RegionKnowledge.Known);
        int first = world.LinksOf(home).First(next => !world.IsSea(next) && world.WayBetween(home, next) >= 0);
        hero.Region = first;
        int goal = world.LinksOf(first).First(next => next != home && !world.IsSea(next) && world.WayBetween(first, next) >= 0
            && world.RoadItineraries(hero, next) is [var direct, ..] and { Count: > 1 } && direct.Regions.Count == 1);
        hero.Region = home;
        int way = world.WayBetween(first, goal);
        int[] stops = [first, goal];

        Assert.Null(world.FirstReportedBanditLeg(hero, stops, 0));
        Assert.Null(world.RoadDetourAround(hero, goal, way));
        explorer.AppendJournal(new JournalEntry(world.Day, JournalKind.BanditReport, first, -1, way));
        var warning = new ReportedBanditLeg(way, first, goal, world.Day);
        Assert.Equal(warning, world.FirstReportedBanditLeg(hero, stops, 0));
        hero.TravelTo = first;
        Assert.Equal(warning, world.FirstReportedBanditLeg(hero, stops, 0));
        Assert.Null(world.RoadDetourAround(hero, goal, way));

        hero.TravelTo = -1;
        hero.Region = first;
        Assert.Equal(warning, world.FirstReportedBanditLeg(hero, stops, 1));
        var detour = Assert.IsType<RoadItinerary>(world.RoadDetourAround(hero, goal, way));
        Assert.Equal(RoadItineraryKind.BanditDetour, detour.Kind);
        Assert.Equal(goal, detour.Regions[^1]);
        Assert.DoesNotContain(way, detour.Regions.Prepend(first).Zip(detour.Regions, world.WayBetween));
        Assert.Equal(first, hero.Region);
        Assert.Equal(-1, hero.TravelTo);

        explorer.AppendJournal(new JournalEntry(world.Day, JournalKind.BanditCampCleared, first, -1, way));
        Assert.Null(world.FirstReportedBanditLeg(hero, stops, 1));
        Assert.Null(world.RoadDetourAround(hero, goal, way));
    }

    [Fact]
    public void JournalReachabilityMatchesTheFastestKnownRoute()
    {
        (CampaignWorld world, Character hero, Explorer explorer) = Start();
        Array.Fill(explorer.Regions, RegionKnowledge.Known);
        var before = new StateHasher();
        world.WriteHash(before);

        IReadOnlyList<int> firstStops = world.RoadFirstStops(hero);
        Assert.Contains(firstStops, stop => stop >= 0);
        for (int destination = 0; destination < world.RegionCount; destination++)
        {
            IReadOnlyList<RoadItinerary> routes = world.RoadItineraries(hero, destination);
            Assert.Equal(routes.Count > 0 ? routes[0].Regions[0] : -1, firstStops[destination]);
        }

        var after = new StateHasher();
        world.WriteHash(after);
        Assert.Equal(before.Finish(), after.Finish());

        hero.TravelTo = firstStops.First(stop => stop >= 0);
        Assert.Empty(world.RoadFirstStops(hero));
    }

    [Fact]
    public void AHarbourItineraryUsesChartedWaterEvenWhenItsLandfallHasAShorterRoad()
    {
        CampaignSetup setup = CampaignSetup.FromScenario(Content.Value, ContentId.Parse("core:scenario/five_continents"), 701);
        CampaignWorld world = CampaignWorld.Create(setup);
        Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Faction < 0
            && p.Region >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear));
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        world.Advance(new SimCommand[]
        {
            new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = hero.Id },
        });

        int here = world.RegionIndexOf(ContentId.Parse("core:region/namapalace"));
        int sea = world.RegionIndexOf(ContentId.Parse("core:region/sea_blue_dawn_sea"));
        int port = world.RegionIndexOf(ContentId.Parse("core:region/deepisle"));
        hero.Region = here;
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        Array.Clear(explorer.Regions);
        explorer.Regions[here] = RegionKnowledge.Visited;
        explorer.Regions[port] = RegionKnowledge.Known;
        Assert.Empty(world.SailingItineraries(hero));
        Assert.Contains(world.RoadItineraries(hero, port), route => route.Regions.SequenceEqual(new[] { port }));

        explorer.Regions[sea] = RegionKnowledge.Known;
        var before = new StateHasher();
        world.WriteHash(before);
        RoadItinerary sailing = Assert.Single(world.SailingItineraries(hero));
        var after = new StateHasher();
        world.WriteHash(after);
        Assert.Equal(before.Finish(), after.Finish());
        Assert.Equal(RoadItineraryKind.Sailing, sailing.Kind);
        Assert.Equal(new[] { sea, port }, sailing.Regions);
        int firstLeg = world.RideTicks(hero, here, sea);
        Assert.Equal(firstLeg + world.RideTicks(hero, sea, port), sailing.TravelTicks);
        Assert.Null(sailing.FirstCamp);

        explorer.Regions[port] = RegionKnowledge.Unknown;
        Assert.Equal(new[] { sea }, Assert.Single(world.SailingItineraries(hero)).Regions);
        world.Advance(new SimCommand[]
        {
            new TravelCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, Region = sailing.Regions[0] },
        });
        Assert.Equal(sea, hero.TravelTo);
        Assert.Empty(world.SailingItineraries(hero));
    }

    [Fact]
    public void AnOnwardQuoteKeepsTheLegAlreadyInProgress()
    {
        (CampaignWorld world, Character hero, Explorer explorer) = Start();
        int origin = hero.Region;
        int junction = Nearby(world, hero);
        int goal = world.LinksOf(junction).First(region => region != origin);
        Array.Fill(explorer.Regions, RegionKnowledge.Known);

        var loop = new CampaignRoadPlan(hero.Id, origin, [junction, origin], null, goal);
        Assert.Null(RestoredPlan());
        Assert.Null(world.RoadAfterCurrentLeg(hero, goal));
        world.Advance([new TravelCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1, Region = junction,
        }]);
        Assert.Equal(junction, hero.TravelTo);
        var before = new StateHasher();
        world.WriteHash(before);

        var landing = Assert.IsType<RoadItinerary>(world.RoadAfterCurrentLeg(hero, junction));
        Assert.Equal(new[] { junction }, landing.Regions);
        Assert.Equal(hero.ArriveTick - world.Tick, landing.TravelTicks);
        Assert.Equal(0, landing.GateToll);

        var onward = Assert.IsType<RoadItinerary>(world.RoadContinuation(hero, junction, goal, hero.ArriveTick));
        var route = Assert.IsType<RoadItinerary>(world.RoadAfterCurrentLeg(hero, goal));
        Assert.Equal(new[] { junction }.Concat(onward.Regions), route.Regions);
        Assert.Equal(landing.TravelTicks + onward.TravelTicks, route.TravelTicks);
        Assert.Equal(onward.GateToll, route.GateToll);
        var returnRoad = Assert.IsType<RoadItinerary>(world.RoadAfterCurrentLeg(hero, origin));
        Assert.Equal(new[] { junction, origin }, returnRoad.Regions);
        CampaignRoadPlan saved = Assert.IsType<CampaignRoadPlan>(RestoredPlan());
        Assert.Equal(returnRoad.Regions, saved.Stops);
        Assert.Equal(goal, saved.NextDestination);
        var after = new StateHasher();
        world.WriteHash(after);
        Assert.Equal(before.Finish(), after.Finish());

        explorer.Regions[goal] = RegionKnowledge.Unknown;
        Assert.Null(world.RoadAfterCurrentLeg(hero, goal));

        CampaignRoadPlan? RestoredPlan()
        {
            var header = new CampaignSaveHeader(CampaignSetup.BorderWarScenario.ToString(), "core:culture/hanmoe", "core:culture/cheonwon",
                world.Seed, -1, hero.Id, Content.Value.Version, "Test", "", "", world.Tick);
            byte[] bytes = CampaignSaveFile.Write(header, new CampaignSaveExtras([], [], RoadPlan: loop), world);
            return CampaignSaveFile.Restore(Content.Value, bytes).Extras.RoadPlan;
        }
    }

    [Fact]
    public void TheOtherRoadCanTradeTimeForLowerGateTolls()
    {
        (CampaignWorld world, Character hero, Explorer explorer) = Start();
        Array.Fill(explorer.Regions, RegionKnowledge.Known);
        int here = hero.Region;
        int destination = world.LinksOf(here).First(region =>
            world.WayBetween(here, region) >= 0 &&
            world.RoadItineraries(hero, region) is [var fastest, _] && fastest.Regions.Count == 1);
        foreach (Way way in world.Ways)
        {
            way.Toll = 0;
        }
        Way gate = world.Ways[world.WayBetween(here, destination)];
        world.Regions[gate.A].Owner = 0;
        gate.Paved = true;
        gate.Toll = 2;
        gate.TollBy = 0;
        IReadOnlyList<RoadItinerary> routes = world.RoadItineraries(hero, destination);
        Assert.Equal(6, routes[0].GateToll);
        Assert.Equal(0, routes[1].GateToll);
        Assert.True(routes[1].TravelHours >= routes[0].TravelHours);

        int departure = world.Tick + CampaignWorld.TicksPerHour;
        var onwardFastest = Assert.IsType<RoadItinerary>(world.RoadContinuation(hero, here, destination, departure));
        var onwardCheapest = Assert.IsType<RoadItinerary>(world.RoadContinuation(hero, here, destination, departure, RoadContinuationPreference.LowestToll));
        Assert.Equal(RoadItineraryKind.LowestToll, onwardCheapest.Kind);
        Assert.True(onwardCheapest.GateToll < onwardFastest.GateToll);
        Assert.True(onwardCheapest.TravelTicks >= onwardFastest.TravelTicks);

        int origin = world.LinksOf(here).First(region => region != destination);
        var header = new CampaignSaveHeader(CampaignSetup.BorderWarScenario.ToString(), "core:culture/hanmoe", "core:culture/cheonwon",
            world.Seed, -1, hero.Id, Content.Value.Version, "Test", "", "", world.Tick);
        foreach (var (preference, delegation, version) in new[]
        {
            (RoadContinuationPreference.Fastest, CampaignDelegation.None, 2),
            (RoadContinuationPreference.LowestToll, CampaignDelegation.None, 23),
            (RoadContinuationPreference.LowestToll, CampaignDelegation.Routine, 24),
            (RoadContinuationPreference.FewerBanditReports, CampaignDelegation.Routine, 25),
        })
        {
            var plan = new CampaignRoadPlan(hero.Id, origin, [here], null, destination, preference);
            byte[] saved = CampaignSaveFile.Write(header, new CampaignSaveExtras([], [], RoadPlan: plan, Delegation: delegation), world);
            var restored = CampaignSaveFile.Restore(Content.Value, saved);
            var restoredPlan = Assert.IsType<CampaignRoadPlan>(restored.Extras.RoadPlan);
            Assert.Equal(preference, restoredPlan.NextPreference);
            Assert.Equal(destination, restoredPlan.NextDestination);
            Assert.Equal(delegation, restored.Extras.Delegation);
            Assert.Equal(version, restored.Header.Version);
            Assert.Equal(saved, CampaignSaveFile.Write(restored.Header, restored.Extras, restored.World));
        }


        IReadOnlyList<(int Ticks, int GateToll)> estimates = world.KnownRoadTravelEstimates(hero);
        Assert.Equal((routes[0].TravelTicks, routes[0].GateToll), estimates[destination]);
        foreach (int region in world.LandRegions.Where(region => region != here && estimates[region].Ticks != int.MaxValue).Take(12))
        {
            RoadItinerary fastest = world.RoadItineraries(hero, region)[0];
            Assert.Equal((fastest.TravelTicks, fastest.GateToll), estimates[region]);
        }
    }

    [Theory]
    [InlineData(711UL)]
    [InlineData(912UL)]
    [InlineData(1618UL)]
    public void TheGuideCanReserveADetourPastTheCurrentRideWhenATravelerRelaysAWarning(ulong seed)
    {
        (CampaignWorld world, Character hero, Explorer explorer) = Start(seed);
        Array.Fill(explorer.Regions, RegionKnowledge.Known);
        int origin = hero.Region;
        int junction = Nearby(world, hero);
        int currentWay = world.WayBetween(origin, junction);
        world.Advance([new TravelCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1, Region = junction,
        }]);
        Assert.Equal(junction, hero.TravelTo);

        explorer.AppendJournal(new JournalEntry(world.Day, JournalKind.BanditReport, origin, -1, currentWay));
        int destination = -1;
        int warnedWay = -1;
        foreach (int neighbor in world.LinksOf(junction))
        {
            if (neighbor == origin || world.WayBetween(junction, neighbor) is not (>= 0 and var way))
                continue;

            int[] probe = [junction, neighbor];
            Assert.Null(world.RoadDetourAfterCurrentLeg(hero, probe, 0));
            explorer.Journal.Add(new JournalEntry(world.Day, JournalKind.BanditRoadWarningRelayed, junction, world.Day, way));
            if (world.RoadDetourAfterCurrentLeg(hero, probe, 0) is not null)
            {
                destination = neighbor;
                warnedWay = way;
                break;
            }

            explorer.Journal.RemoveAt(explorer.Journal.Count - 1);
        }
        Assert.True(destination >= 0);
        int[] stops = [junction, destination];

        var before = new StateHasher();
        world.WriteHash(before);
        var detour = Assert.IsType<RoadLandingDetour>(world.RoadDetourAfterCurrentLeg(hero, stops, 0));
        var after = new StateHasher();
        world.WriteHash(after);
        Assert.Equal(before.Finish(), after.Finish());
        Assert.Equal(new ReportedBanditLeg(warnedWay, junction, destination, world.Day), detour.Warning);
        Assert.Equal(junction, detour.Route.Regions[0]);
        Assert.Equal(destination, detour.Route.Regions[^1]);
        Assert.True(detour.Route.Regions.Count >= 3);
        Assert.Equal(0, detour.Route.ReportedLegs);
        Assert.DoesNotContain(detour.Route.Regions.Zip(detour.Route.Regions.Skip(1)), pair =>
            world.WayBetween(pair.First, pair.Second) == warnedWay);
        var forecast = Assert.IsType<PinnedRoadForecast>(
            world.ForecastPinnedRoad(hero, detour.Route.Regions, 0, world.Tick, allowSeasonalWait: true));
        Assert.Equal(forecast.Ticks, detour.Route.TravelTicks);
        Assert.Equal(forecast.GateToll, detour.Route.GateToll);
        Assert.Equal(junction, hero.TravelTo);
        Assert.Null(world.RoadDetourAfterCurrentLeg(hero, stops, 1));

        var header = new CampaignSaveHeader(CampaignSetup.BorderWarScenario.ToString(), "core:culture/hanmoe", "core:culture/cheonwon",
            world.Seed, -1, hero.Id, Content.Value.Version, "Test", "", "", world.Tick);
        var road = new CampaignRoadPlan(hero.Id, origin, detour.Route.Regions, null);
        byte[] bytes = CampaignSaveFile.Write(header, new CampaignSaveExtras([], [], RoadPlan: road), world);
        var restored = CampaignSaveFile.Restore(Content.Value, bytes);
        Assert.Equal(road.Stops, Assert.IsType<CampaignRoadPlan>(restored.Extras.RoadPlan).Stops);
        Assert.Equal(junction, restored.World.CharacterById(hero.Id)!.TravelTo);

        int realArrival = hero.ArriveTick;
        hero.ArriveTick = (world.Day + CampaignWorld.RoadReportRecentDays + 1) * CampaignWorld.TicksPerDay;
        var slower = Assert.IsType<RoadLandingDetour>(world.RoadDetourAfterCurrentLeg(hero, stops, 0));
        Assert.Equal(detour.Warning, slower.Warning);
        Assert.True(slower.Outlook?.OlderOnArrival);
        hero.ArriveTick = realArrival;

        explorer.AppendJournal(new JournalEntry(world.Day, JournalKind.BanditCampCleared, junction, -1, warnedWay));
        Assert.Null(world.RoadDetourAfterCurrentLeg(hero, stops, 0));
    }

    [Fact]
    public void TheGuideHighlightsASecondReportIfTheFirstWillBeOldByThen()
    {
        (CampaignWorld world, Character hero, Explorer explorer) = Start();
        int here = hero.Region;
        var path = (from bend in world.LinksOf(here)
                    from beyond in world.LinksOf(bend)
                    where beyond != here && !world.IsSea(bend) && !world.IsSea(beyond)
                    select (Bend: bend, Beyond: beyond)).First();
        int firstWay = world.WayBetween(here, path.Bend);
        int secondWay = world.WayBetween(path.Bend, path.Beyond);
        int reportDay = world.Day;
        explorer.AppendJournal(new JournalEntry(reportDay, JournalKind.BanditReport, here, -1, firstWay));
        int today = reportDay + CampaignWorld.RoadReportRecentDays;
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, today * CampaignWorld.TicksPerDay);
        int departure = world.Tick + CampaignWorld.TicksPerDay;
        int[] stops = [path.Bend, path.Beyond];
        var earlyReport = new ReportedBanditLeg(firstWay, here, path.Bend, reportDay);
        Assert.Equal(new RoadBanditOutlook(earlyReport, departure), world.ForecastRoadBanditOutlook(hero, stops, 0, departure));

        explorer.AppendJournal(new JournalEntry(today, JournalKind.BanditReport, path.Bend, -1, secondWay));
        int ride = Assert.IsType<int>(world.EstimateRoadLegTicks(hero, here, path.Bend, departure));
        var freshReport = new ReportedBanditLeg(secondWay, path.Bend, path.Beyond, today);
        Assert.Equal(new RoadBanditOutlook(freshReport, departure + ride), world.ForecastRoadBanditOutlook(hero, stops, 0, departure));
        Assert.Equal(earlyReport, world.FirstReportedBanditLeg(hero, stops, 0));
    }

    [Fact]
    public void TheGuideCanCompareADetourUsingOnlyRecentReportsTheHeroHeard()
    {
        (CampaignWorld world, Character hero, Explorer explorer) = Start();
        Array.Fill(explorer.Regions, RegionKnowledge.Known);
        int here = hero.Region;
        int destination = world.LinksOf(here).First(region => world.WayBetween(here, region) >= 0
            && world.RoadItineraries(hero, region) is [var shortest, _] && shortest.Regions.Count == 1);
        int reported = world.WayBetween(here, destination);
        world.Ways[reported].Camp = 8;
        RoadItinerary[] old = world.RoadItineraries(hero, destination).ToArray();
        Assert.All(old, route => Assert.Equal(0, route.ReportedLegs));

        var warning = new JournalEntry(world.Day, JournalKind.BanditReport, here, -1, reported);
        explorer.Journal.Add(warning);
        explorer.Journal.Add(warning);
        int differentWay = world.WayBetween(here, old[1].Regions[0]);
        Assert.True(differentWay >= 0);
        explorer.Journal.Add(warning with { Day = world.Day + 1, Value = differentWay });
        world.Ways[reported].Camp = 0;

        var before = new StateHasher();
        world.WriteHash(before);
        var routes = world.RoadItineraries(hero, destination);
        var after = new StateHasher();
        world.WriteHash(after);
        Assert.Equal(before.Finish(), after.Finish());
        Assert.Equal(old[0].Regions, routes[0].Regions);
        Assert.Equal(1, routes[0].ReportedLegs);
        Assert.Equal(world.Day, routes[0].LatestReportDay);
        int departure = world.Tick + 3 * CampaignWorld.TicksPerHour;
        RoadItinerary onward = Assert.IsType<RoadItinerary>(world.RoadContinuation(hero, here, destination, departure));
        RoadItinerary cautious = Assert.IsType<RoadItinerary>(world.RoadContinuation(hero, here, destination, departure,
            RoadContinuationPreference.FewerBanditReports));
        Assert.Equal(1, onward.ReportedLegs);
        Assert.Equal(0, onward.OlderReportsOnArrival);
        int lastRecentDay = (world.Day + CampaignWorld.RoadReportRecentDays + 1) * CampaignWorld.TicksPerDay - 1;
        var beforeExpiry = Assert.IsType<RoadBanditOutlook>(world.ForecastRoadBanditOutlook(hero, onward.Regions, 0, lastRecentDay));
        var afterExpiry = Assert.IsType<RoadBanditOutlook>(world.ForecastRoadBanditOutlook(hero, onward.Regions, 0, lastRecentDay + 1));
        Assert.False(beforeExpiry.OlderOnArrival);
        Assert.True(afterExpiry.OlderOnArrival);
        Assert.Equal(beforeExpiry.Report, afterExpiry.Report);
        RoadItinerary later = Assert.IsType<RoadItinerary>(world.RoadContinuation(hero, here, destination, lastRecentDay + 1));
        Assert.Equal(1, later.ReportedLegs);
        Assert.Equal(1, later.OlderReportsOnArrival);
        Assert.Equal(0, cautious.ReportedLegs);
        Assert.NotEqual(destination, cautious.Regions[0]);
        Assert.Equal(destination, cautious.Regions[^1]);
        Assert.True(cautious.TravelTicks >= onward.TravelTicks);
        RoadItinerary detour = Assert.Single(routes, route => route.Kind == RoadItineraryKind.FewerBanditReports);
        Assert.Equal(0, detour.ReportedLegs);
        Assert.Null(detour.LatestReportDay);
        Assert.NotEqual(destination, detour.Regions[0]);
        Assert.Equal(destination, detour.Regions[^1]);
        Assert.True(detour.TravelTicks >= routes[0].TravelTicks);
        Assert.Equal(-1, hero.TravelTo);

        explorer.Journal.Add(warning with { Kind = JournalKind.BanditCampCleared });
        Assert.All(world.RoadItineraries(hero, destination), route => Assert.Equal(0, route.ReportedLegs));
        Assert.DoesNotContain(world.RoadItineraries(hero, destination), route => route.Kind == RoadItineraryKind.FewerBanditReports);
        RoadItinerary reconsidered = Assert.IsType<RoadItinerary>(world.RoadContinuation(hero, here, destination, departure,
            RoadContinuationPreference.FewerBanditReports));
        Assert.Equal(0, reconsidered.ReportedLegs);
        Assert.Equal(onward.Regions, reconsidered.Regions);

        // A fresh report later that same day can supersede the firsthand clearance.
        explorer.Journal.Add(warning);
        Assert.Equal(1, world.RoadItineraries(hero, destination)[0].ReportedLegs);
    }

    [Fact]
    public void TheGuideDoesNotExposeOtherPeoplesOffersUnheardRumoursOrHiddenSites()
    {
        (CampaignWorld world, Character hero, Explorer explorer) = Start();
        int here = hero.Region;
        int next = Nearby(world, hero);
        Character someoneElse = world.People.First(p => p.Id != hero.Id);
        Mission privateOffer = AddCourier(world, hero, someoneElse.Id, next);
        Site site = world.Sites.First(s => s.Region == here);
        explorer.Sites[site.Id] = SiteKnowledge.Unknown;
        List<Rumour> rumours = Assert.IsType<List<Rumour>>(world.Rumours);
        var local = new Rumour(999, world.Day, RumourKind.Slander, someoneElse.Id, -1, here, -1, -1, 3);
        local.Regions.Add(here);
        rumours.Add(local);
        var unheard = new Rumour(1000, world.Day, RumourKind.Slander, someoneElse.Id, -1, next, -1, -1, 3);
        unheard.Regions.Add(next);
        rumours.Add(unheard);
        explorer.Regions[next] = RegionKnowledge.Known;

        IReadOnlyList<RoadLead> leads = world.RoadLeads(hero, RoadIntent.HelpPeople);
        Assert.DoesNotContain(leads, l => l.Kind == RoadLeadKind.Mission && l.Id == privateOffer.Id);
        Assert.DoesNotContain(leads, l => l.Kind == RoadLeadKind.Site && l.Id == site.Id);
        Assert.DoesNotContain(leads, l => l.Kind == RoadLeadKind.Rumour && l.Id == unheard.Id);
        Assert.Contains(leads, l => l.Kind == RoadLeadKind.Rumour && l.Id == local.Id && l.TravelHours == 0);
        local.Debunked = true;
        Assert.DoesNotContain(world.RoadLeads(hero, RoadIntent.HelpPeople), l => l.Kind == RoadLeadKind.Rumour && l.Id == local.Id);
    }

    [Fact]
    public void AnIntroductionNamesTheReceivingCourtAfterTheCompanionJoins()
    {
        (CampaignWorld world, Character hero, Explorer explorer) = Start();
        int court = world.Regions[hero.Region].Owner;
        int capital = world.CapitalOf(court);
        if (hero.Region == capital)
        {
            hero.Region = Nearby(world, hero);
        }

        Character contact = world.People.First(p => p.Id != hero.Id && p.Post == CharacterPost.Drifter && p.IsAlive);
        var mission = new Mission(900, MissionKind.Introduce, court, hero.Region, -1,
            world.Day, world.Day + 7, 5, 1, 0, targetCharacter: contact.Id, isPublic: true);
        Assert.IsType<List<Mission>>(world.Missions).Add(mission);
        Assert.DoesNotContain(world.RoadLeads(hero, RoadIntent.KeepPromises), lead => lead.Id == mission.Id && lead.Kind == RoadLeadKind.Mission);
        Assert.Null(world.MissionRoadLead(hero, mission));
        world.Advance(new SimCommand[]
        {
            new TakeMissionCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0,
                CharacterId = hero.Id, MissionId = mission.Id },
        });
        Assert.Equal(MissionState.Taken, mission.State);
        contact.Follows = hero.Id;
        contact.Post = CharacterPost.Companion;
        Array.Fill(explorer.Regions, RegionKnowledge.Known);

        RoadLead result = Assert.Single(world.RoadLeads(hero, RoadIntent.KeepPromises), lead => lead.Id == mission.Id && lead.Kind == RoadLeadKind.Mission);
        Assert.Equal(capital, result.Region);
        Assert.Equal(capital, world.MissionRoadLead(hero, mission)?.Region);
        Assert.NotEqual(hero.Region, result.Region);
    }

    [Fact]
    public void RepeatingAQueuedDepartureDoesNotPayAgainOrRestartTheLeg()
    {
        (CampaignWorld world, Character hero, _) = Start();
        int next = world.LinksOf(hero.Region).First(r => world.WayBetween(hero.Region, r) >= 0);
        Way way = world.Ways[world.WayBetween(hero.Region, next)];
        world.Regions[way.A].Owner = 0;
        way.Paved = true;
        way.Toll = CampaignWorld.MaxToll;
        way.TollBy = 0;
        hero.Silver = 100;
        int fee = world.HeroToll(hero, world.WayBetween(hero.Region, next));
        Assert.Equal(9, fee);
        int issuer = CampaignWorld.HeroPlayerId(hero.Id);
        world.Advance(new SimCommand[]
        {
            new TravelCommand { Tick = world.Tick, PlayerId = issuer, Sequence = 0, Region = next },
            new TravelCommand { Tick = world.Tick, PlayerId = issuer, Sequence = 1, Region = next },
        });
        int arrival = hero.ArriveTick;
        world.Advance(new SimCommand[] { new TravelCommand { Tick = world.Tick, PlayerId = issuer, Sequence = 0, Region = next } });

        Assert.Equal(100 - fee, hero.Silver);
        Assert.Equal(arrival, hero.ArriveTick);
        Assert.Equal(next, hero.TravelTo);
    }

    [Fact]
    public void DeadlineMarginsUseExactTicksAndLeaveTimeForInquiries()
    {
        (CampaignWorld world, Character hero, _) = Start();
        int destination = Nearby(world, hero);
        var mission = new RoadLead(RoadLeadKind.Mission, 1, destination, null, -1, world.Day);
        int remaining = (world.Day + 1) * CampaignWorld.TicksPerDay - world.Tick;
        var early = new RoadItinerary(new[] { destination }, remaining - 1, 6, RoadItineraryKind.Fastest);
        var late = new RoadItinerary(new[] { destination }, remaining, 0, RoadItineraryKind.LowestToll);
        var before = new StateHasher();
        world.WriteHash(before);

        Assert.Equal(early.TravelHours, late.TravelHours);
        Assert.Equal(1L, world.RoadDeadlineMargin(mission, early.TravelTicks));
        Assert.Equal(0L, world.RoadDeadlineMargin(mission, late.TravelTicks));
        Assert.Equal(-1L, world.RoadDeadlineMargin(mission, late.TravelTicks + 1));
        Assert.Null(world.RoadDeadlineMargin(mission with { DueDay = null }, early.TravelTicks));

        var rumor = mission with { Kind = RoadLeadKind.Rumour };
        int latestInquiry = remaining - CampaignWorld.RumourInquiryHours * CampaignWorld.TicksPerHour;
        Assert.Equal(1L, world.RoadDeadlineMargin(rumor, latestInquiry - 1));
        Assert.Equal(0L, world.RoadDeadlineMargin(rumor, latestInquiry));

        var after = new StateHasher();
        world.WriteHash(after);
        Assert.Equal(before.Finish(), after.Finish());
    }

    [Fact]
    public void FollowingRumoursRequiresHearingThemAndSavesTheExactSourceAfterArrival()
    {
        (CampaignWorld world, Character hero, _) = Start();
        int origin = hero.Region;
        int source = Nearby(world, hero);
        var rumour = new Rumour(992, world.Day, RumourKind.Slander, -1, -1, source, -1, -1, 3);
        rumour.Regions.Add(source);
        var rumours = Assert.IsType<List<Rumour>>(world.Rumours);
        rumours.Add(rumour);
        Assert.False(world.CanFollowRumour(hero, rumour));
        rumour.Regions.Add(origin);
        rumour.Regions.Sort();
        Assert.True(world.CanFollowRumour(hero, rumour));
        Assert.Equal(new RoadLead(RoadLeadKind.Rumour, rumour.Id, source, null, -1, world.Day + CampaignWorld.RumourDays),
            CampaignWorld.RumourSourceLead(rumour));
        hero.TravelTo = source;
        Assert.False(world.CanFollowRumour(hero, rumour));
        hero.TravelTo = -1;
        hero.Region = source;
        Assert.False(world.CanFollowRumour(hero, rumour));

        var header = new CampaignSaveHeader(CampaignSetup.BorderWarScenario.ToString(), "core:culture/hanmoe", "core:culture/cheonwon",
            world.Seed, -1, hero.Id, Content.Value.Version, "Test", "", "", world.Tick);
        var visit = new SavedRumourVisit(hero.Id, source, rumour.Id);
        var extras = new CampaignSaveExtras([], [], RumourVisit: visit);
        byte[] saved = CampaignSaveFile.Write(header, extras, world);
        var restored = CampaignSaveFile.Restore(Content.Value, saved);
        Assert.Equal(18, restored.Header.Version);
        Assert.Null(restored.Extras.RoadPlan);
        Assert.Equal(visit, restored.Extras.RumourVisit);
        Assert.Equal(saved, CampaignSaveFile.Write(restored.Header, restored.Extras, restored.World));
        Assert.Null(CampaignSaveFile.Restore(Content.Value, CampaignSaveFile.Write(header,
            extras with { RumourVisit = visit with { Region = origin } }, world)).Extras.RumourVisit);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NotebookCarriesOnlyTheRecordedRumourToANewTown(bool withPlannedVisit)
    {
        (CampaignWorld world, Character hero, Explorer explorer) = Start();
        int heardAt = hero.Region;
        int source = Nearby(world, hero);
        int elsewhere = world.TravelLinksOf(heardAt).First(region => region != source && world.HasTown(region));
        var rumour = new Rumour(991, world.Day, RumourKind.Slander, -1, -1, source, -1, -1, 3);
        rumour.Regions.AddRange(new[] { source, heardAt }.Order());
        var rumours = Assert.IsType<List<Rumour>>(world.Rumours);
        rumours.Add(rumour);
        var hidden = new Rumour(993, world.Day, RumourKind.Slander, -1, -1, source, -1, -1, 3);
        hidden.Regions.Add(source);
        rumours.Add(hidden);

        foreach (int known in new[] { heardAt, source, elsewhere })
            explorer.Regions[known] = RegionKnowledge.Visited;
        hero.Region = elsewhere;
        var note = new SavedRumourNote(rumour.Id, heardAt);
        var fabricatedNote = new SavedRumourNote(hidden.Id, heardAt);
        Assert.False(world.CanFollowRumour(hero, rumour));
        Assert.True(world.CanFollowRumourLead(hero, rumour, source, note));
        Assert.False(world.CanFollowRumourLead(hero, hidden, source, fabricatedNote));
        Assert.DoesNotContain(world.RoadLeads(hero, RoadIntent.HelpPeople), lead => lead.Id == rumour.Id);
        var leads = world.RoadLeads(hero, RoadIntent.HelpPeople, [note, note, fabricatedNote]);
        Assert.Single(leads, lead => lead.Kind == RoadLeadKind.Rumour && lead.Id == rumour.Id && lead.Region == source);
        Assert.DoesNotContain(leads, lead => lead.Kind == RoadLeadKind.Rumour && lead.Id == hidden.Id);

        var header = new CampaignSaveHeader(CampaignSetup.BorderWarScenario.ToString(), "core:culture/hanmoe", "core:culture/cheonwon",
            world.Seed, -1, hero.Id, Content.Value.Version, "Test", "", "", world.Tick);
        SavedRumourVisit? visit = withPlannedVisit ? new SavedRumourVisit(hero.Id, source, rumour.Id) : null;
        var extras = new CampaignSaveExtras([], [], RumourVisit: visit, RumourNotes: [fabricatedNote, note, note]);
        byte[] file = CampaignSaveFile.Write(header, extras, world);
        var loaded = CampaignSaveFile.Restore(Content.Value, file);
        Assert.Equal(20, loaded.Header.Version);
        Assert.Equal(note, Assert.Single(loaded.Extras.RumourNotes!));
        Assert.Equal(visit, loaded.Extras.RumourVisit);
        Assert.Equal(file, CampaignSaveFile.Write(loaded.Header, loaded.Extras, loaded.World));
        byte[] old = CampaignSaveFile.Write(header, extras with { RumourNotes = null }, world);
        Assert.Null(CampaignSaveFile.Restore(Content.Value, old).Extras.RumourNotes);

        rumour.Debunked = true;
        Assert.False(world.CanFollowRumour(hero, rumour, note));
        Assert.DoesNotContain(world.RoadLeads(hero, RoadIntent.HelpPeople, [note]), lead => lead.Id == rumour.Id);
    }

    [Theory]
    [InlineData(711)]
    [InlineData(719)]
    [InlineData(728)]
    public void AFirstInterviewOpensTheQuickestAndMostTrustedWitnessJourneys(int seed)
    {
        (CampaignWorld world, Character hero, Explorer explorer) = Start((ulong)seed);
        int here = hero.Region;
        Array.Fill(explorer.Regions, RegionKnowledge.Known);
        explorer.Regions[here] = RegionKnowledge.Visited;
        var roads = world.KnownRoadTravelTicks(hero);
        int[] towns = Enumerable.Range(0, world.RegionCount)
            .Where(town => town != here && world.HasTown(town) && roads[town] < CampaignWorld.TicksPerDay * 2)
            .OrderBy(town => roads[town]).ThenBy(town => town).Take(4).ToArray();
        Assert.Equal(4, towns.Length);
        int closest = towns[0], ignored = towns[1], trusted = towns[2], source = towns[3];
        var rumour = new Rumour(995, world.Day, RumourKind.Slander, -1, -1, source, -1, -1, 3);
        foreach (int town in towns.Append(here))
            rumour.Tell(town);
        Assert.IsType<List<Rumour>>(world.Rumours).Add(rumour);
        world.AddRepute(hero, trusted, 80);

        RoadLead[] Leads() => world.RoadLeads(hero, RoadIntent.HelpPeople)
            .Where(lead => lead.Kind == RoadLeadKind.Rumour && lead.Id == rumour.Id).ToArray();

        Assert.Equal(source, Assert.Single(Leads()).Region);
        Soul soul = world.SoulOf(hero.Id)!;
        soul.Memories.Add(new Memory(world.Day, MemoryKind.RumourUnclear, -1, source, rumour.Id));
        var leads = Leads();
        Assert.Contains(leads, lead => lead.Region == here && lead.TravelHours == 0);
        Assert.Contains(leads, lead => lead.Region == trusted && lead.TravelHours > 0);
        Assert.DoesNotContain(leads, lead => lead.Region == source || lead.Region == ignored);

        // Move to a place where the tale was never heard. The first interview still gives us a lead.
        rumour.Regions.Remove(here);
        Assert.False(world.RumourKnownAt(rumour, here));
        leads = Leads();
        Assert.Equal(new[] { closest, trusted }.Order(), leads.Select(lead => lead.Region).Order());
        Assert.All(leads, lead => Assert.True(world.RoadDeadlineMargin(lead, roads[lead.Region]) > 0));
        Assert.True(new SavedRumourVisit(hero.Id, trusted, rumour.Id).Fits(world, hero.Id));

        explorer.Regions[trusted] = RegionKnowledge.Unknown;
        Assert.Equal(closest, Assert.Single(Leads()).Region);
        hero.Silver = 0;
        Assert.Empty(Leads());
        hero.Silver = 50;
        soul.Memories.Add(new Memory(world.Day, MemoryKind.RumourCorroborated, -1, closest, rumour.Id));
        Assert.Empty(Leads());
    }

    [Fact]
    public void WitnessInquiryNeedsEnoughTimeToFinishOnTheLastDay()
    {
        (CampaignWorld world, Character hero, _) = Start();
        int latest = (world.Day + 1) * CampaignWorld.TicksPerDay - CampaignWorld.RumourInquiryHours * CampaignWorld.TicksPerHour;
        while (world.Tick < latest - 1)
            world.Advance([]);
        var rumour = new Rumour(994, world.Day - CampaignWorld.RumourDays, RumourKind.Slander, -1, -1, hero.Region, -1, -1, 3);
        rumour.Regions.Add(hero.Region);
        Assert.Null(world.RumourInquiryObstacle(hero, rumour, RumourInquiryAction.Investigate));
        world.Advance([]);
        Assert.Equal("rumour_time", world.RumourInquiryObstacle(hero, rumour, RumourInquiryAction.Investigate));
    }

    [Fact]
    public void ASecondStopUsesItsOwnOriginAndNeverDiscoversRoadsOrMovesTheHero()
    {
        (CampaignWorld world, Character hero, Explorer explorer) = Start();
        int home = hero.Region;
        int stop = Nearby(world, hero);
        int next = world.LinksOf(stop).First(r => r != home);
        Array.Clear(explorer.Regions);
        explorer.Regions[home] = RegionKnowledge.Visited;
        explorer.Regions[stop] = RegionKnowledge.Known;

        Assert.Null(world.RoadContinuation(hero, stop, next));
        Assert.Null(world.RoadContinuation(hero, next, home));

        explorer.Regions[next] = RegionKnowledge.Known;
        var before = new StateHasher();
        world.WriteHash(before);
        RoadItinerary onward = Assert.IsType<RoadItinerary>(world.RoadContinuation(hero, stop, next));
        RoadItinerary returning = Assert.IsType<RoadItinerary>(world.RoadContinuation(hero, stop, home));
        var after = new StateHasher();
        world.WriteHash(after);

        Assert.Equal(new[] { next }, onward.Regions);
        Assert.Equal(world.RideTicks(hero, stop, next), onward.TravelTicks);
        Assert.Equal(world.HeroToll(hero, world.WayBetween(stop, next)), onward.GateToll);
        Assert.Equal(new[] { home }, returning.Regions);
        Assert.Equal(before.Finish(), after.Finish());
        Assert.Equal(home, hero.Region);
        Assert.Equal(-1, hero.TravelTo);
    }


    [Theory]
    [InlineData(711UL)]
    [InlineData(853UL)]
    public void AFamilyInvitationNamesATownAndLeadsToOneConversationAfterReload(ulong seed)
    {
        var (world, hero, explorer) = Start(seed);
        int field = world.RegionIndexOf(ContentId.Parse("core:region/baeksugwan"));
        int town = world.RegionIndexOf(ContentId.Parse("core:region/cheonghahyeon"));
        hero.Region = field;
        explorer.Regions[field] = RegionKnowledge.Visited;
        var participants = world.People.Where(person => person.IsAlive && person.Id != hero.Id
            && person.Post == CharacterPost.Courtier && person.Army < 0 && person.IsAdultAt(world.Day, world.DaysPerYear)).Take(2).ToArray();
        Character mourner = participants[0], fallen = participants[1];
        mourner.Region = town;
        fallen.Region = field;
        world.Die(fallen, world.Day, CampaignEventKind.CharacterFell, fallen.Faction);
        world.SoulOf(mourner.Id)!.Remember(new Memory(world.Day, MemoryKind.MournedBattleDead, fallen.Id, field, (int)BondKind.Kin));
        hero.Silver = 500;
        while (!world.IsHaunted(field))
            world.HauntAfterBattle(world.Armies.First(army => army.IsAlive), field);
        world.LayDeadToRest(hero, world.RitesAt(field)[0]);

        Assert.Empty(world.MemorialInvitations(hero));
        explorer.Regions[town] = RegionKnowledge.Unknown;
        Rumour news = Assert.Single(world.RumoursHeardAt(field), item => item.Kind == RumourKind.SharedMemorial);
        typeof(CampaignWorld).GetMethod("TellRumour", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(world, [news, town]);
        MemorialInvitation visit = Assert.Single(world.MemorialInvitations(hero));
        Assert.Equal(town, visit.Town);
        Assert.Equal(RegionKnowledge.Known, explorer.Regions[town]);
        RoadLead lead = Assert.Single(world.RoadLeads(hero, RoadIntent.HelpPeople), item => item.Kind == RoadLeadKind.MemorialVisit);
        Assert.Equal(mourner.Id, lead.Id);
        Assert.Equal(town, lead.NextRegion);
        Assert.Equal(visit.DueDay, lead.DueDay);

        var header = new CampaignSaveHeader(CampaignSetup.BorderWarScenario.ToString(), "core:culture/hanmoe", "core:culture/cheonwon",
            seed, -1, hero.Id, Content.Value.Version, "Test", "", "", world.Tick);
        var plan = new CampaignRoadPlan(hero.Id, field, [town], lead);
        var loaded = CampaignSaveFile.Restore(Content.Value, CampaignSaveFile.Write(header, new CampaignSaveExtras([], [], RoadPlan: plan), world));
        Assert.Equal(lead, loaded.Extras.RoadPlan?.Lead);
        world = loaded.World;
        hero = world.CharacterById(hero.Id)!;
        mourner = world.CharacterById(mourner.Id)!;
        Assert.Equal(visit, Assert.Single(world.MemorialInvitations(hero)));
        Assert.False(world.CanHearMemorialStory(hero, visit));
        hero.Region = town;
        mourner.Region = field;
        Assert.False(world.CanHearMemorialStory(hero, visit));
        Assert.Equal(town, Assert.Single(world.MemorialInvitations(hero)).Town);
        mourner.Region = town;
        Assert.True(world.CanHearMemorialStory(hero, visit));
        int before = mourner.RelationWith(hero.Id);

        Hear(1);
        Assert.Equal(before + 7, mourner.RelationWith(hero.Id));
        Assert.True(world.IsBusy(hero));
        Assert.Empty(world.MemorialInvitations(hero));
        Assert.Contains(world.SoulOf(hero.Id)!.Memories,
            memory => memory.Kind == MemoryKind.MemorialStoryHeard && memory.Value == fallen.Id);
        Assert.Contains(world.SoulOf(mourner.Id)!.Memories,
            memory => memory.Kind == MemoryKind.MemorialStoryShared && memory.Other == hero.Id && memory.Value == fallen.Id);
        Hear(2);
        Assert.Equal(before + 7, mourner.RelationWith(hero.Id));

        void Hear(int sequence) => world.Advance([new HearMemorialStoryCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence, Invitation = visit,
        }]);
    }

    private static (CampaignWorld World, Character Hero, Explorer Explorer) Start(ulong seed = 711)
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, seed,
            ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"));
        CampaignWorld world = CampaignWorld.Create(setup);
        Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter
            && p.Region >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear));
        world.Advance(new SimCommand[]
        {
            new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id },
        });
        hero.Region = world.Sites.First(s => world.Regions[s.Region].Owner >= 0
            && world.LinksOf(s.Region).Any(r => world.Regions[r].Owner == world.Regions[s.Region].Owner)).Region;
        hero.Silver = 50;
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        explorer.Regions[hero.Region] = RegionKnowledge.Visited;
        explorer.Regions[Nearby(world, hero)] = RegionKnowledge.Known;
        return (world, hero, explorer);
    }

    private static int Nearby(CampaignWorld world, Character hero) =>
        world.LinksOf(hero.Region).First(r => world.Regions[r].Owner == world.Regions[hero.Region].Owner);

    private static Mission AddCourier(CampaignWorld world, Character hero, int offeredTo, int region)
    {
        List<Mission> missions = Assert.IsType<List<Mission>>(world.Missions);
        var mission = new Mission(missions.Count + 100, MissionKind.Courier, world.Regions[hero.Region].Owner,
            region, -1, world.Day, world.Day + 10, 10, 1, 0, isPublic: true, offeredTo: offeredTo);
        missions.Add(mission);
        return mission;
    }
}
