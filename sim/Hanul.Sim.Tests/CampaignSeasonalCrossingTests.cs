using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignSeasonalCrossingTests
{
    private static readonly Lazy<ContentDatabase> Catalog = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Scenario = ContentId.Parse("core:scenario/five_continents");

    [Theory]
    [InlineData("coralisle", "sarothrone", "winter")]
    [InlineData("coralneck", "shakadvipa", "autumn")]
    public void TheRoadGuideAndTravelOrderUseTheSameSeasonalWindow(string island, string shore, string season)
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.FromScenario(Catalog.Value, Scenario, 73));
        int from = Index(world, island);
        int to = Index(world, shore);
        Assert.Equal(season, world.SeasonalCrossingSeason(from, to));
        Assert.Equal(season, world.SeasonalCrossingSeason(to, from));
        Assert.DoesNotContain(to, world.LinksOf(from));
        Assert.Contains(to, world.TravelLinksOf(from));
        Assert.Equal(-1, world.WayBetween(from, to));

        Character hero = world.People.First(p => world.MayTravel(p));
        int issuer = CampaignWorld.HeroPlayerId(hero.Id);
        world.Advance(new SimCommand[]
        {
            new ClaimHeroCommand { Tick = world.Tick, PlayerId = issuer, Sequence = 0, CharacterId = hero.Id, Needs = true },
        });
        hero.Region = from;
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        Array.Clear(explorer.Regions);
        explorer.Regions[from] = RegionKnowledge.Visited;
        explorer.Regions[to] = RegionKnowledge.Known;
        int opening = Enumerable.Range(1, world.DaysPerYear * 2)
            .First(day => world.SeasonOf(day).Season?.Id == season && world.SeasonOf(day).Day == 0) * CampaignWorld.TicksPerDay;

        JumpTo(world, opening - 1);
        Assert.Equal("seasonal_crossing", world.TravelObstacle(hero, to));
        Assert.Null(world.EstimateRoadLegTicks(hero, from, to, opening - 1));
        Assert.NotNull(world.EstimateRoadLegTicks(hero, from, to, opening));
        var waitHere = Assert.Single(world.RoadItineraries(hero, to));
        Assert.Equal(RoadItineraryKind.SeasonalWait, waitHere.Kind);
        Assert.Equal(new RoadSeasonalWait(from, to, world.Tick, opening), waitHere.FirstSeasonalWait);
        Assert.Equal(opening, world.ForecastSeasonalDeparture(hero, to));
        Assert.Equal(new RoadSeasonalPassage(from, to, opening), waitHere.FirstSeasonalPassage);
        Assert.Null(world.ForecastSeasonalLastDeparture(hero, from, to, opening - 1));
        int closes = opening + CampaignWorld.SeasonalEbbDays * CampaignWorld.TicksPerDay;
        int unguidedDeadline = Assert.IsType<int>(world.ForecastSeasonalLastDeparture(hero, from, to, opening));
        Assert.Equal(closes, unguidedDeadline + world.EstimateRoadLegTicks(hero, from, to, unguidedDeadline)!.Value);
        Assert.Null(world.EstimateRoadLegTicks(hero, from, to, unguidedDeadline + 1));

        int previousGuide = explorer.GuideUntil;
        explorer.GuideUntil = closes / CampaignWorld.TicksPerDay;
        int guidedDeadline = Assert.IsType<int>(world.ForecastSeasonalLastDeparture(hero, from, to, opening));
        Assert.True(guidedDeadline > unguidedDeadline);
        explorer.GuideUntil = guidedDeadline / CampaignWorld.TicksPerDay;
        int exact = Enumerable.Range(opening, closes - opening).Reverse()
            .First(tick => world.EstimateRoadLegTicks(hero, from, to, tick).HasValue);
        Assert.Equal(exact, world.ForecastSeasonalLastDeparture(hero, from, to, opening));
        Assert.True(exact < guidedDeadline);
        explorer.GuideUntil = previousGuide;
        Assert.Equal(opening - 1, world.Tick);
        int claimant = world.Regions[from].Owner;
        var errand = new Mission(1500, MissionKind.Courier, claimant, to, -1, world.Day, world.Day, 15, 1, 0,
            isPublic: true, offeredTo: hero.Id);
        var missions = Assert.IsType<List<Mission>>(world.Missions);
        missions.Add(errand);
        var lead = Assert.IsType<RoadLead>(world.MissionRoadLead(hero, errand));
        Assert.True(world.RoadDeadlineMargin(lead, waitHere.TravelTicks) < 0);
        Assert.Equal(MissionState.Open, errand.State);
        missions.Remove(errand);

        int onward = world.LinksOf(to).First(region => region != from);
        int[] pinned = [to, onward];
        Assert.Null(world.ForecastPinnedRoad(hero, pinned, 0, world.Tick));
        int crossing = world.EstimateRoadLegTicks(hero, from, to, opening)!.Value;
        int onwardTicks = world.EstimateRoadLegTicks(hero, to, onward, opening + crossing)!.Value;
        var seasonal = world.ForecastPinnedRoad(hero, pinned, 0, opening);
        Assert.NotNull(seasonal);
        Assert.Equal(1 + crossing + onwardTicks, seasonal.Value.Ticks);
        Assert.Equal(new RoadSeasonalPassage(from, to, opening), seasonal.Value.FirstSeasonalPassage);
        var dueToday = new RoadLead(RoadLeadKind.Mission, 0, onward, null, to, world.Day);
        Assert.Equal(-(long)(crossing + onwardTicks), world.RoadDeadlineMargin(dueToday, seasonal.Value.Ticks));

        explorer.Regions[to] = RegionKnowledge.Unknown;
        Assert.Null(world.ForecastSeasonalDeparture(hero, to));
        explorer.Regions[to] = RegionKnowledge.Known;
        world.Advance(new SimCommand[]
        {
            new TravelCommand { Tick = world.Tick, PlayerId = issuer, Sequence = 1, Region = to },
        });
        Assert.Equal(-1, hero.TravelTo);

        JumpTo(world, opening);
        Assert.Null(world.TravelObstacle(hero, to));
        Assert.Equal(opening, world.ForecastSeasonalDeparture(hero, to));
        RoadItinerary direct = Assert.Single(world.RoadItineraries(hero, to));
        Assert.Equal(new[] { to }, direct.Regions);
        Assert.Equal(new RoadSeasonalPassage(from, to, opening), direct.FirstSeasonalPassage);
        Assert.True(world.CanCompleteSeasonalCrossing(from, to, opening, world.RideTicks(hero, from, to)));

        var header = new CampaignSaveHeader(Scenario.ToString(), "", "", 73, -1, hero.Id, "", "", "", "", world.Tick);
        var plan = new CampaignRoadPlan(hero.Id, from, new[] { to }, null);
        byte[] bytes = CampaignSaveFile.Write(header, new CampaignSaveExtras(Array.Empty<string>(), Array.Empty<int>(), plan), world);
        var saved = CampaignSaveFile.Restore(Catalog.Value, bytes);
        Assert.Equal(new[] { to }, Assert.IsType<CampaignRoadPlan>(saved.Extras.RoadPlan).Stops);

        world.Advance(new SimCommand[]
        {
            new TravelCommand { Tick = world.Tick, PlayerId = issuer, Sequence = 2, Region = to },
        });
        Assert.Equal(to, hero.TravelTo);
        var inTransit = world.ForecastPinnedRoad(hero, pinned, 0, world.Tick);
        Assert.NotNull(inTransit);
        int resumedLeg = world.EstimateRoadLegTicks(hero, to, onward, hero.ArriveTick)!.Value;
        Assert.Equal(hero.ArriveTick - world.Tick + resumedLeg, inTransit.Value.Ticks);
        JumpTo(world, hero.ArriveTick);
        world.Advance(Array.Empty<SimCommand>());
        Assert.Equal(to, hero.Region);
        Assert.Equal(-1, hero.TravelTo);

        int closing = opening + CampaignWorld.SeasonalEbbDays * CampaignWorld.TicksPerDay;
        // A camp on the previous road can make the rider miss the remaining seasonal crossing.
        JumpTo(world, opening);
        int lastPossibleArrival = Enumerable.Range(opening, closing - opening)
            .Last(departure => world.EstimateRoadLegTicks(hero, to, from, departure).HasValue);
        Assert.True(lastPossibleArrival > world.Tick);
        Assert.Null(world.ForecastPinnedRoad(hero, [from], 0, world.Tick, lastPossibleArrival));
        hero.Region = onward;
        hero.TravelTo = to;
        hero.ArriveTick = lastPossibleArrival;
        int? finalLeg = world.EstimateRoadLegTicks(hero, to, from, lastPossibleArrival);
        var beforeClosure = world.ForecastPinnedRoad(hero, [to, from], 0, world.Tick, lastPossibleArrival);
        Assert.NotNull(beforeClosure);
        Assert.Equal(lastPossibleArrival - world.Tick + finalLeg, beforeClosure.Value.Ticks);
        Assert.Null(beforeClosure.Value.FirstCamp);
        Assert.Null(world.ForecastPinnedRoad(hero, [to, from], 0, world.Tick, closing));
        int nextYear = opening + world.DaysPerYear * CampaignWorld.TicksPerDay;
        var later = world.ForecastPinnedRoad(hero, [to, from], 0, world.Tick, closing, allowSeasonalWait: true)!.Value;
        Assert.Equal(new RoadSeasonalWait(to, from, closing, nextYear), later.FirstSeasonalWait);
        Assert.Equal(nextYear - world.Tick + world.EstimateRoadLegTicks(hero, to, from, nextYear), later.Ticks);
        var rumour = new RoadLead(RoadLeadKind.Rumour, 0, from, null, to, closing / CampaignWorld.TicksPerDay - 1);
        Assert.Equal((long)closing - lastPossibleArrival - finalLeg - CampaignWorld.RumourInquiryHours * CampaignWorld.TicksPerHour,
            world.RoadDeadlineMargin(rumour, beforeClosure.Value.Ticks));
        var rideOn = Assert.IsType<RoadCampArrival>(world.ForecastRoadCampArrival(hero, [to, from], 0, lastPossibleArrival, rumour));
        var campFirst = Assert.IsType<RoadCampArrival>(world.ForecastRoadCampArrival(hero, [to, from], 0, closing, rumour));
        Assert.Equal(world.Tick + beforeClosure.Value.Ticks, rideOn.Tick);
        Assert.Null(rideOn.SeasonalWait);
        Assert.Equal(world.RoadDeadlineMargin(rumour, beforeClosure.Value.Ticks), rideOn.DeadlineMargin);
        Assert.Equal(world.Tick + later.Ticks, campFirst.Tick);
        Assert.Equal(later.FirstSeasonalWait, campFirst.SeasonalWait);
        Assert.Equal(world.RoadDeadlineMargin(rumour, later.Ticks), campFirst.DeadlineMargin);
        var courier = rumour with { Kind = RoadLeadKind.Mission, DueDay = rideOn.Tick / CampaignWorld.TicksPerDay };
        Assert.True(world.ForecastRoadCampArrival(hero, [to, from], 0, lastPossibleArrival, courier)?.DeadlineMargin > 0);
        Assert.True(world.ForecastRoadCampArrival(hero, [to, from], 0, closing, courier)?.DeadlineMargin < 0);
        Assert.Null(world.ForecastRoadCampArrival(hero, [to, from], 0, closing, courier with { Region = to })?.DeadlineMargin);
        Assert.Null(world.ForecastRoadCampArrival(hero, [to, from], 0, world.Tick - 1, courier));
        hero.Region = to;
        hero.TravelTo = -1;
        // A short stop still catches the crossing. A full night's rest means waiting another year.
        Assert.True(world.HasTown(to));
        var daily = Assert.IsType<DailyRecord>(world.DailyOf(hero.Id));
        daily.Home = to;
        daily.Fatigue = CampaignWorld.WearyFatigue;
        JumpTo(world, lastPossibleArrival - 3 * CampaignWorld.TicksPerHour);
        var shortRest = Assert.IsType<RoadInnStop>(world.ForecastRoadInnStop(hero, [from], 0, hours: 2));
        var longRest = Assert.IsType<RoadInnStop>(world.ForecastRoadInnStop(hero, [from], 0, hours: 8));
        Assert.Null(shortRest.FirstSeasonalWait);
        Assert.Equal(new RoadSeasonalWait(to, from, longRest.Wake, nextYear), longRest.FirstSeasonalWait);
        Assert.Equal(nextYear - world.Tick + world.EstimateRoadLegTicks(hero, to, from, nextYear), longRest.TravelTicks);
        Assert.Null(longRest.NextLegCamp);
        Assert.True(shortRest.TravelTicks < longRest.TravelTicks);
        Assert.Equal(new RoadSeasonalPassage(to, from, shortRest.Wake), shortRest.FirstSeasonalPassage);
        Assert.Equal(new RoadSeasonalPassage(to, from, nextYear), longRest.FirstSeasonalPassage);
        Assert.Equal(shortRest, world.ForecastRoadInnStopBeforeCrossing(hero, [from], 0));

        JumpTo(world, lastPossibleArrival - 2 * CampaignWorld.TicksPerHour - 1);
        var exactRest = Assert.IsType<RoadInnStop>(world.ForecastRoadInnStopBeforeCrossing(hero, [from], 0));
        Assert.Equal((2, lastPossibleArrival), (exactRest.Hours, exactRest.Wake));
        JumpTo(world, world.Tick + 1);
        var shorterRest = Assert.IsType<RoadInnStop>(world.ForecastRoadInnStopBeforeCrossing(hero, [from], 0));
        Assert.Equal(1, shorterRest.Hours);
        Assert.Equal(new RoadSeasonalPassage(to, from, shorterRest.Wake), shorterRest.FirstSeasonalPassage);
        JumpTo(world, lastPossibleArrival - CampaignWorld.TicksPerHour);
        Assert.Null(world.ForecastRoadInnStopBeforeCrossing(hero, [from], 0));

        JumpTo(world, closing - 1);
        Assert.True(world.CanCompleteSeasonalCrossing(to, from, world.Tick, 1));
        Assert.Null(world.EstimateRoadLegTicks(hero, to, from, world.Tick));
        Assert.Equal("seasonal_crossing", world.TravelObstacle(hero, from));
        Assert.Equal(opening + world.DaysPerYear * CampaignWorld.TicksPerDay, world.ForecastSeasonalDeparture(hero, from));
    }

    [Theory]
    [InlineData("sarothrone", "coralisle", "winter", false)]
    [InlineData("coralneck", "shakadvipa", "autumn", true)]
    public void ARecordedShelterPreviewsMissingALaterCrossing(string shore, string island, string season, bool crossesBeforeRest)
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.FromScenario(Catalog.Value, Scenario, 73));
        int stopRegion = Index(world, shore);
        int destination = Index(world, island);
        int start = crossesBeforeRest ? destination : world.LinksOf(stopRegion).First(region => region != destination);
        Character hero = world.People.First(world.MayTravel);
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = player,
            Sequence = 0, CharacterId = hero.Id, Needs = true }]);
        hero.Region = start;
        var shelter = new RoadRestStop(stopRegion, RoadRestStopKind.PublicWell);
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        explorer.Regions[destination] = RegionKnowledge.Known;
        explorer.AppendJournal(new JournalEntry(world.Day, JournalKind.RoadRestStopRecorded, stopRegion, -1, (int)shelter.Kind));
        int opening = Enumerable.Range(1, world.DaysPerYear * 2)
            .First(day => world.SeasonOf(day) is { Season.Id: var id, Day: 0 } && id == season)
            * CampaignWorld.TicksPerDay;
        int nextOpening = opening + world.DaysPerYear * CampaignWorld.TicksPerDay;
        int lastReturn = Assert.IsType<int>(world.ForecastSeasonalLastDeparture(hero, stopRegion, destination, opening));
        int[] route = [stopRegion, destination];

        JumpTo(world, crossesBeforeRest ? opening - 1 : opening - 3 * CampaignWorld.TicksPerDay);
        var early = Assert.Single(world.ForecastRoadShelterLayovers(hero, route));
        Assert.Null(early.LaterOpening);
        Assert.True(world.ForecastPinnedRoad(hero, route, 0, world.Tick, allowSeasonalWait: true)?.FirstSeasonalWait.HasValue);

        int lastOutward = Enumerable.Range(opening, lastReturn - opening + 1).Reverse().First(departure =>
            world.EstimateRoadLegTicks(hero, start, stopRegion, departure) is int travel && departure + travel <= lastReturn);
        JumpTo(world, lastOutward);
        var direct = Assert.IsType<PinnedRoadForecast>(world.ForecastPinnedRoad(hero, route, 0, world.Tick));
        if (crossesBeforeRest)
            Assert.Equal(new RoadSeasonalPassage(start, stopRegion, lastOutward), direct.FirstSeasonalPassage);

        var late = Assert.Single(world.ForecastRoadShelterLayovers(hero, route));
        var expected = new RoadSeasonalPassage(stopRegion, destination, nextOpening);
        Assert.Equal(expected, late.LaterOpening);
        Assert.Equal(nextOpening - world.Tick + world.EstimateRoadLegTicks(hero, stopRegion, destination, nextOpening), late.TravelTicks);
        RoadShelterPlanReview planned = world.ReviewRoadShelterPlan(hero, route, 0, shelter);
        Assert.Equal((direct.Ticks, late.TravelTicks, expected), (planned.ContinueTicks, planned.RestTicks, planned.LaterOpening));

        int arrival = lastOutward + world.EstimateRoadLegTicks(hero, start, stopRegion, lastOutward)!.Value;
        hero.Region = stopRegion;
        world.DailyOf(hero.Id)!.Fatigue = CampaignWorld.WearyFatigue;
        JumpTo(world, arrival);
        RoadShelterPlanReview atShelter = world.ReviewRoadShelterPlan(hero, route, 1, shelter);
        Assert.Equal(expected, atShelter.LaterOpening);
        Assert.Equal(late.TravelTicks - (arrival - lastOutward), atShelter.RestTicks);
        Assert.Null(world.TravelObstacle(hero, destination));
        var rest = Assert.IsType<RoadInnStop>(world.ForecastRoadRestStop(hero, shelter, route, 1));
        world.Advance([new RestAtRoadStopCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, Stop = shelter }]);
        Assert.Equal(rest.Wake, world.DailyOf(hero.Id)!.SleepUntil);
        JumpTo(world, rest.Wake);
        Assert.Equal("seasonal_crossing", world.TravelObstacle(hero, destination));
        Assert.Equal(expected.Departure, world.ForecastSeasonalDeparture(hero, destination));
    }

    [Theory]
    [InlineData("coralisle", "sarothrone", "winter")]
    [InlineData("coralneck", "shakadvipa", "autumn")]
    public void AnInlandTravellerCanPlanForTheNextOpening(string island, string shore, string season)
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.FromScenario(Catalog.Value, Scenario, 73));
        int crossing = Index(world, shore);
        int destination = Index(world, island);
        int start = world.LinksOf(crossing).First(region => region != destination);
        Character hero = world.People.First(world.MayTravel);
        world.Advance(new SimCommand[]
        {
            new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id },
        });
        hero.Region = start;
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        Array.Clear(explorer.Regions);
        explorer.Regions[start] = RegionKnowledge.Visited;
        explorer.Regions[destination] = RegionKnowledge.Known;
        int openingDay = Enumerable.Range(1, world.DaysPerYear * 2)
            .First(day => world.SeasonOf(day).Season?.Id == season && world.SeasonOf(day).Day == 0);
        int opening = openingDay * CampaignWorld.TicksPerDay;
        JumpTo(world, opening - 3 * CampaignWorld.TicksPerDay);
        Assert.Empty(world.RoadItineraries(hero, destination));

        explorer.Regions[crossing] = RegionKnowledge.Known;
        RoadItinerary route = Assert.Single(world.RoadItineraries(hero, destination));
        Assert.Equal(new[] { crossing, destination }, route.Regions);
        Assert.Equal(RoadItineraryKind.SeasonalWait, route.Kind);

        var first = Assert.IsType<PinnedRoadForecast>(world.ForecastPinnedRoad(hero, [crossing], 0, world.Tick));
        int leavesShore = world.Tick + first.Ticks;
        var continuation = Assert.IsType<RoadItinerary>(world.RoadContinuation(hero, crossing, destination, leavesShore));
        Assert.Equal(new[] { destination }, continuation.Regions);
        Assert.Equal(new RoadSeasonalWait(crossing, destination, leavesShore, opening), continuation.FirstSeasonalWait);
        Assert.Equal(route.TravelTicks, first.Ticks + continuation.TravelTicks);

        var noWait = Assert.IsType<RoadItinerary>(world.RoadContinuation(hero, crossing, destination, opening));
        Assert.Null(noWait.FirstSeasonalWait);
        Assert.Equal(world.EstimateRoadLegTicks(hero, crossing, destination, opening), noWait.TravelTicks);
        int late = opening + CampaignWorld.SeasonalEbbDays * CampaignWorld.TicksPerDay;
        var missed = Assert.IsType<RoadItinerary>(world.RoadContinuation(hero, crossing, destination, late));
        Assert.Equal(new RoadSeasonalWait(crossing, destination, late, opening + world.DaysPerYear * CampaignWorld.TicksPerDay),
            missed.FirstSeasonalWait);
        Assert.Null(world.RoadContinuation(hero, crossing, destination, world.Tick - 1));
        var wait = Assert.IsType<RoadSeasonalWait>(route.FirstSeasonalWait);
        Assert.Equal(crossing, wait.From);
        Assert.Equal(destination, wait.To);
        Assert.Equal(opening, wait.Departure);
        Assert.InRange(wait.Arrival, world.Tick + 1, opening - 1);
        Assert.Equal(opening - world.Tick + world.EstimateRoadLegTicks(hero, crossing, destination, opening), route.TravelTicks);
        Assert.Null(world.ForecastPinnedRoad(hero, route.Regions, 0, world.Tick));
    }

    [Theory]
    [InlineData("coralisle", "sarothrone", "winter")]
    [InlineData("coralneck", "shakadvipa", "autumn")]
    public void TravellersDirectionsKeepTheWholeJourneyAvailableWhenTheFirstCrossingIsClosed(
        string island, string shore, string season)
    {
        const ulong seed = 73;
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.FromScenario(Catalog.Value, Scenario, seed));
        int from = Index(world, island);
        int via = Index(world, shore);
        int destination = world.LinksOf(via).First(region => region != from && !world.IsSea(region)
            && world.WayBetween(via, region) >= 0 && world.WayBetween(from, region) < 0);
        Character hero = world.People.First(world.MayTravel);
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = hero.Id }]);
        hero.Region = from;
        Character guide = world.People.First(person => person.Id != hero.Id);
        Explorer map = world.ExplorerOf(hero.Id)!;
        Array.Clear(map.Regions);
        map.Regions[from] = RegionKnowledge.Visited;
        map.Regions[via] = map.Regions[destination] = RegionKnowledge.Known;
        int opening = Enumerable.Range(1, world.DaysPerYear * 2)
            .First(day => world.SeasonOf(day) is { Season.Id: var id, Day: 0 } && id == season)
            * CampaignWorld.TicksPerDay;
        JumpTo(world, opening - 1);
        var note = new JournalEntry(world.Day, JournalKind.RoadFoodDirections, destination, guide.Id, via);
        map.AppendJournal(note);
        int way = world.WayBetween(via, destination);
        int originalReportDay = world.Day - CampaignWorld.RoadReportRecentDays;
        map.AppendJournal(new JournalEntry(world.Day, JournalKind.BanditRoadWarningRelayed, via, originalReportDay, way));

        RoadLead lead = Assert.Single(world.RoadLeads(hero, RoadIntent.Explore),
            item => item.Kind == RoadLeadKind.TravellerDirections);
        RoadItinerary route = Assert.Single(world.RoadItineraries(hero, destination, includeDirections: true),
            item => item.Kind == RoadItineraryKind.TravellerDirections);
        Assert.Equal(new[] { via, destination }, route.Regions);
        Assert.Equal((via, route.TravelHours), (lead.NextRegion, lead.TravelHours));
        Assert.Equal(new RoadSeasonalWait(from, via, world.Tick, opening), route.FirstSeasonalWait);
        Assert.Equal("seasonal_crossing", world.TravelObstacle(hero, via));
        Assert.Equal(-1, world.RoadFirstStops(hero)[destination]);
        RoadItinerary journalRoute = Assert.IsType<RoadItinerary>(world.RoadDirectionsItinerary(hero, note));
        Assert.Equal(route.Regions, journalRoute.Regions);
        Assert.Equal(route.FirstSeasonalWait, journalRoute.FirstSeasonalWait);
        Assert.Equal((route.TravelTicks, route.GateToll), (journalRoute.TravelTicks, journalRoute.GateToll));
        Assert.Equal(1, journalRoute.ReportedLegs);
        Assert.Equal(1, journalRoute.OlderReportsOnArrival);
        var oldReport = new ReportedBanditLeg(way, via, destination, originalReportDay);
        int shoreArrival = opening + world.EstimateRoadLegTicks(hero, from, via, opening)!.Value;
        var predictedReport = new RoadBanditOutlook(oldReport, shoreArrival);
        Assert.Equal(oldReport, world.FirstReportedBanditLeg(hero, journalRoute.Regions, 0));
        Assert.Equal(predictedReport, world.ForecastRoadBanditOutlook(hero, journalRoute.Regions, 0));
        Assert.True(predictedReport.OlderOnArrival);
        Assert.Null(world.ForecastPinnedRoad(hero, route.Regions, 0, world.Tick));

        var header = new CampaignSaveHeader(Scenario.ToString(), "", "", seed, -1, hero.Id, "", "", "", "", world.Tick);
        var plan = new CampaignRoadPlan(hero.Id, from, route.Regions, lead);
        var extras = new CampaignSaveExtras([], [], plan);
        byte[] legacy = CampaignSaveFile.Write(header, extras, world);
        var old = CampaignSaveFile.Restore(Catalog.Value, legacy);
        Assert.True(old.Header.Version < 30);
        Assert.Null(old.Extras.SeasonalRoadWait);
        Assert.Equal(legacy, CampaignSaveFile.Write(old.Header, old.Extras, old.World));

        var waiting = new SavedSeasonalRoadWait(hero.Id, from, via, opening);
        byte[] bytes = CampaignSaveFile.Write(header, extras with { SeasonalRoadWait = waiting }, world);
        var saved = CampaignSaveFile.Restore(Catalog.Value, bytes);
        Assert.Equal(30, saved.Header.Version);
        Assert.Equal(waiting, saved.Extras.SeasonalRoadWait);
        Assert.Equal(bytes, CampaignSaveFile.Write(saved.Header, saved.Extras, saved.World));
        CampaignRoadPlan restored = Assert.IsType<CampaignRoadPlan>(saved.Extras.RoadPlan);
        Assert.Equal(route.Regions, restored.Stops);
        Assert.Equal(lead, restored.Lead);
        Assert.Equal(predictedReport, saved.World.ForecastRoadBanditOutlook(saved.World.CharacterById(hero.Id)!,
            restored.Stops, 0, waiting.Opening));

        var stale = extras with { SeasonalRoadWait = waiting with { Destination = destination } };
        Assert.Equal(legacy, CampaignSaveFile.Write(header, stale, world));
        var staleShore = extras with { SeasonalRoadWait = waiting with { Region = via } };
        Assert.Equal(legacy, CampaignSaveFile.Write(header, staleShore, world));

        map.Regions[via] = RegionKnowledge.Unknown;
        Assert.DoesNotContain(world.RoadLeads(hero, RoadIntent.Explore), item => item.Kind == RoadLeadKind.TravellerDirections);
        map.Regions[via] = RegionKnowledge.Known;
        JumpTo(world, opening);
        Assert.Null(world.TravelObstacle(hero, via));
        Assert.Null(Assert.Single(world.RoadItineraries(hero, destination, includeDirections: true),
            item => item.Kind == RoadItineraryKind.TravellerDirections).FirstSeasonalWait);
        byte[] atOpening = CampaignSaveFile.Write(header, extras with { SeasonalRoadWait = waiting }, world);
        Assert.Equal(waiting, CampaignSaveFile.Restore(Catalog.Value, atOpening).Extras.SeasonalRoadWait);
        JumpTo(world, opening + 1);
        byte[] expired = CampaignSaveFile.Write(header, extras with { SeasonalRoadWait = waiting }, world);
        Assert.Null(CampaignSaveFile.Restore(Catalog.Value, expired).Extras.SeasonalRoadWait);

        JournalEntry newer = note with { Day = world.Day };
        map.AppendJournal(newer);
        Assert.Null(world.RoadDirectionsItinerary(hero, note));
        Assert.NotNull(world.RoadDirectionsItinerary(hero, newer));
        map.Regions[destination] = RegionKnowledge.Visited;
        Assert.Null(world.RoadDirectionsItinerary(hero, newer));
    }

    [Theory]
    [InlineData("coralisle", "sarothrone", "winter")]
    [InlineData("coralneck", "shakadvipa", "autumn")]
    public void WaitingSurvivesSleepAndSaveOnlyIfTheSameOpeningIsStillUsable(string island, string shore, string season)
    {
        const ulong seed = 73;
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.FromScenario(Catalog.Value, Scenario, seed));
        int from = Index(world, island);
        int to = Index(world, shore);
        Character hero = world.People.First(world.MayTravel);
        world.Advance([new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id, Needs = true,
        }]);
        hero.Region = from;
        var explorer = world.ExplorerOf(hero.Id)!;
        explorer.Regions[from] = RegionKnowledge.Visited;
        explorer.Regions[to] = RegionKnowledge.Known;
        int opening = Enumerable.Range(1, world.DaysPerYear * 2)
            .First(day => world.SeasonOf(day) is { Season.Id: var id, Day: 0 } && id == season) * CampaignWorld.TicksPerDay;
        JumpTo(world, opening - CampaignWorld.TicksPerHour);

        var daily = world.DailyOf(hero.Id)!;
        daily.SleepUntil = opening - 1;
        Assert.Equal("asleep", world.TravelObstacle(hero, to));
        Assert.Equal(opening, world.ForecastSeasonalWaitEnd(hero, to, opening));

        int wake = opening + 2 * CampaignWorld.TicksPerHour;
        daily.SleepUntil = wake;
        Assert.Equal(wake, world.ForecastSeasonalWaitEnd(hero, to, opening));

        var header = new CampaignSaveHeader(Scenario.ToString(), "", "", seed, -1, hero.Id, "", "", "", "", world.Tick);
        var plan = new CampaignRoadPlan(hero.Id, from, [to], null);
        var waiting = new SavedSeasonalRoadWait(hero.Id, from, to, opening);
        var extras = new CampaignSaveExtras([], [], plan) { SeasonalRoadWait = waiting };
        byte[] bytes = CampaignSaveFile.Write(header, extras, world);
        var restored = CampaignSaveFile.Restore(Catalog.Value, bytes);
        Assert.Equal(waiting with { Opening = wake }, restored.Extras.SeasonalRoadWait);
        Assert.Equal(bytes, CampaignSaveFile.Write(restored.Header, restored.Extras, restored.World));

        Character restoredHero = restored.World.CharacterById(hero.Id)!;
        JumpTo(restored.World, opening);
        Assert.Equal(wake, restored.World.ForecastSeasonalWaitEnd(restoredHero, to, wake));
        JumpTo(restored.World, wake);
        Assert.Equal(wake, restored.World.ForecastSeasonalWaitEnd(restoredHero, to, wake));
        Assert.Null(restored.World.TravelObstacle(restoredHero, to));

        daily.SleepUntil = opening + CampaignWorld.SeasonalEbbDays * CampaignWorld.TicksPerDay;
        Assert.Null(world.ForecastSeasonalWaitEnd(hero, to, opening));
        byte[] missed = CampaignSaveFile.Write(header, extras, world);
        Assert.Null(CampaignSaveFile.Restore(Catalog.Value, missed).Extras.SeasonalRoadWait);

        daily.SleepUntil = opening + world.DaysPerYear * CampaignWorld.TicksPerDay;
        Assert.NotNull(world.EstimateRoadLegTicks(hero, from, to, daily.SleepUntil));
        Assert.Null(world.ForecastSeasonalWaitEnd(hero, to, opening));
    }

    [Theory]
    [InlineData("coralisle", "sarothrone", "winter", 74UL)]
    [InlineData("coralneck", "shakadvipa", "autumn", 75UL)]
    public void TravellersCanWaitForTheCheaperCrossingEvenWhenTheDetourIsFaster(
        string island, string shore, string season, ulong seed)
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.FromScenario(Catalog.Value, Scenario, seed));
        int from = Index(world, island);
        int to = Index(world, shore);
        Character hero = world.People.First(world.MayTravel);
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = hero.Id }]);
        hero.Region = from;
        hero.Faction = -1;
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        Array.Fill(explorer.Regions, RegionKnowledge.Known);
        explorer.Regions[from] = RegionKnowledge.Visited;

        // The nearby sea passage is unknown. The longer known routes leave by a land gate.
        foreach (int neighbor in world.LinksOf(from).Where(world.IsSea))
            explorer.Regions[neighbor] = RegionKnowledge.Unknown;
        world.Regions[from].Owner = 0;
        Way[] gates = world.Ways.Where(way => way.A == from || way.B == from).ToArray();
        Assert.NotEmpty(gates);
        foreach (Way gate in gates)
        {
            gate.Paved = true;
            gate.Toll = CampaignWorld.MaxToll;
            gate.TollBy = 0;
        }

        int firstOpening = Enumerable.Range(1, world.DaysPerYear * 2)
            .First(day => world.SeasonOf(day) is { Season.Id: var id, Day: 0 } && id == season);
        JumpTo(world, (firstOpening + CampaignWorld.SeasonalEbbDays) * CampaignWorld.TicksPerDay);
        int nextOpening = (firstOpening + world.DaysPerYear) * CampaignWorld.TicksPerDay;
        IReadOnlyList<RoadItinerary> options = world.RoadItineraries(hero, to);
        RoadItinerary detour = Assert.Single(options, option => option.Kind == RoadItineraryKind.Fastest);
        RoadItinerary waiting = Assert.Single(options, option => option.Kind == RoadItineraryKind.SeasonalWait);
        Assert.Equal(detour, options[0]);
        Assert.True(detour.GateToll > waiting.GateToll);
        Assert.True(detour.TravelTicks < waiting.TravelTicks);
        Assert.Equal(0, waiting.GateToll);
        Assert.Equal(new[] { to }, waiting.Regions);
        Assert.Equal(new RoadSeasonalWait(from, to, world.Tick, nextOpening), waiting.FirstSeasonalWait);
        Assert.Equal(nextOpening - world.Tick + world.EstimateRoadLegTicks(hero, from, to, nextOpening),
            waiting.TravelTicks);

        foreach (Way gate in gates)
            gate.Toll = 0;
        Assert.DoesNotContain(world.RoadItineraries(hero, to), option => option.Kind == RoadItineraryKind.SeasonalWait);

        hero.Silver = 0;
        JumpTo(world, nextOpening);
        world.Advance([new TravelCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, Region = to }]);
        Assert.Equal(to, hero.TravelTo);
        Assert.Equal(0, hero.Silver);
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(5, false)]
    public void AFreeWandererOnlyTakesTheShortcutWhenThereIsTimeToCross(int openingDayOffset, bool crosses)
    {
        CampaignSetup setup = CampaignSetup.FromScenario(Catalog.Value, Scenario, 73);
        CampaignWorld world = CampaignWorld.Create(setup);
        int from = Index(world, "coralneck");
        int to = Index(world, "shakadvipa");
        Assert.True(world.Hops(from, to) > 1);
        Character wanderer = world.People.First(world.MayTravel);
        wanderer.Region = from;
        Soul soul = world.SoulOf(wanderer.Id)!;
        int goal = Enumerable.Range(0, world.AspirationDefs.Count)
            .Single(index => world.AspirationDefs[index].Id.Name == "world_walker");
        world.TakeAspirationNow(wanderer.Id, goal);
        Assert.Equal(1, world.AspirationGoals(wanderer).Single().Now);

        int opening = Enumerable.Range(1, world.DaysPerYear * 2)
            .First(day => world.SeasonOf(day).Season?.Id == "autumn" && world.SeasonOf(day).Day == 0);
        JumpTo(world, (opening + openingDayOffset + 1) * CampaignWorld.TicksPerDay - 1);
        soul.Aim = Enumerable.Range(0, world.AimList.Count).First(index => world.AimList[index].Kind == AimKind.Wander);
        soul.Target = to;
        soul.Since = world.Day;
        Assert.Equal(crosses, world.CanCompleteSeasonalCrossing(from, to, world.Tick, world.TravelTicks(from, to)));
        world.Advance(Array.Empty<SimCommand>());

        if (!crosses)
        {
            Assert.Contains(wanderer.TravelTo, world.LinksOf(from));
            Assert.Equal(to, soul.Target);
            return;
        }

        Assert.Equal(to, wanderer.TravelTo);
        Assert.Equal(1, world.AspirationGoals(wanderer).Single().Now);
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Character rider = restored.CharacterById(wanderer.Id)!;
        Assert.Equal(to, rider.TravelTo);
        JumpTo(restored, rider.ArriveTick);
        restored.Advance(Array.Empty<SimCommand>());
        Assert.Equal(to, rider.Region);
        Assert.Equal(2, restored.AspirationGoals(rider).Single().Now);
    }

    [Theory]
    [InlineData(5, -1, true)]
    [InlineData(5, 0, false)]
    [InlineData(20, -1, false)]
    [InlineData(20, 0, true)]
    [InlineData(24, 0, true)]
    public void ProjectedNightFollowsTheSameDawnAndDuskAsTheWorld(int hour, int offset, bool night)
    {
        int tick = CampaignWorld.TicksPerDay + hour * CampaignWorld.TicksPerHour + offset;
        Assert.Equal(night, CampaignWorld.IsNightAt(tick));
    }

    [Fact]
    public void MarchOrdersCrossTheAutumnCausewayOnlyWithTimeToReachTheFarShore()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.FromScenario(Catalog.Value, Scenario, 73));
        int from = Index(world, "coralneck");
        int to = Index(world, "shakadvipa");
        Army army = world.Armies.First(army => army.Faction >= 0 && !army.Militia);
        army.Node = from;
        typeof(CampaignWorld).GetMethod("Reveal", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(world, new object[] { army.Faction, to, false });
        int opening = Enumerable.Range(1, world.DaysPerYear * 2)
            .First(day => world.SeasonOf(day).Season?.Id == "autumn" && world.SeasonOf(day).Day == 0) * CampaignWorld.TicksPerDay;

        JumpTo(world, opening - 1);
        Assert.False(world.CanMarchSeasonalCrossing(army, from, to));
        Assert.NotEqual(new[] { to }, world.FindPath(army, from, to));

        JumpTo(world, opening);
        Assert.True(world.CanMarchSeasonalCrossing(army, from, to));
        Assert.Equal(new[] { to }, world.FindPath(army, from, to));
        world.Advance(new SimCommand[]
        {
            new ArmyMoveCommand { Tick = world.Tick, PlayerId = army.Faction, Sequence = 0, ArmyId = army.Id,
                Target = ContentId.Parse("core:region/shakadvipa") },
        });
        Assert.Equal(-1, army.Node);
        Assert.Equal(to, army.EdgeTo);
    }

    [Fact]
    public void AnExistingCampaignSaveKeepsItsRoadIndicesAndItsExactPayload()
    {
        CampaignSetup current = CampaignSetup.FromScenario(Catalog.Value, Scenario, 73);
        var oldSetup = new CampaignSetup(current.Content, current.Seed, current.Factions, current.Armies,
            current.Regions.Select(region => region with { SeasonalLinks = Array.Empty<SeasonalCrossing>() }).ToArray(),
            current.LevyPercent, current.Calendar, current.StartSeason, current.Drifters);
        CampaignWorld oldWorld = CampaignWorld.Create(oldSetup);
        var header = new CampaignSaveHeader(Scenario.ToString(), "", "", 73, 0, -1, "", "", "", "", oldWorld.Tick);
        var extras = new CampaignSaveExtras(new[] { "existing chronicle" }, Array.Empty<int>());
        byte[] bytes = CampaignSaveFile.Write(header, extras, oldWorld);

        var saved = CampaignSaveFile.Restore(Catalog.Value, bytes);
        Assert.Equal(1, saved.Header.Version);
        Assert.Equal(oldWorld.Ways.Select(way => (way.A, way.B)), saved.World.Ways.Select(way => (way.A, way.B)));
        Assert.Equal(bytes, CampaignSaveFile.Write(saved.Header, saved.Extras, saved.World));
        Assert.Contains(Index(saved.World, "sarothrone"), saved.World.TravelLinksOf(Index(saved.World, "coralisle")));
    }

    private static int Index(CampaignWorld world, string region) =>
        world.RegionIndexOf(ContentId.Parse($"core:region/{region}"));

    private static void JumpTo(CampaignWorld world, int tick) =>
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, tick);
}
