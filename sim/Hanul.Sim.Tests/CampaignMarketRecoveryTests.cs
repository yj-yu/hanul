using System.Reflection;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignMarketRecoveryTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Fish = ContentId.Parse("core:commodity/fish");

    [Fact]
    public void AResidentTravelsToRefugeAndReturnsOnlyWhenTheActualFoodArrives()
    {
        var setup = Setup();
        CampaignWorld world = CampaignWorld.Create(setup);
        TradeRoute road = world.TradeRoutes.First(r => !r.BySea && world.RouteOpen(r));
        City home = world.CityAt(road.A)!;
        City refuge = world.CityAt(road.B)!;
        int fish = world.CommodityIndexOf(Fish);
        foreach (City town in world.Cities)
        {
            SetFood(town, fish, 0);
        }
        SetFood(refuge, fish, 10_000);

        Character hero = world.People.First(world.MayTravel);
        hero.Region = home.Region;
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        Step(world, new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = hero.Id });
        Character resident = world.People.First(p => p.Id != hero.Id && world.MayTravel(p) && world.SoulOf(p.Id) is not null);
        resident.Region = home.Region;
        resident.TravelTo = -1;
        DailyMigration(world);
        Assert.Equal(refuge.Region, resident.TravelTo);
        Assert.Contains(world.SoulOf(resident.Id)!.Memories, m => m.Kind == MemoryKind.DisplacedByMarketHunger && m.Region == home.Region);
        bool AboutResident(LifeNote note) => note.Kind == LifeNoteKind.MarketMovement && note.Person == resident.Id;
        LifeNote leaving = Assert.Single(world.TownNewsOf(home.Region), AboutResident);
        Assert.Equal(resident.Id, leaving.Person);
        Assert.Equal(refuge.Region, leaving.Detail);
        Assert.False(leaving.Success);
        Assert.DoesNotContain(world.TownNewsOf(refuge.Region), AboutResident);

        resident.ArriveTick = world.Tick;
        Step(world);
        Assert.Equal(refuge.Region, resident.Region);
        DailyMigration(world);
        Assert.Equal(-1, resident.TravelTo);

        var satchel = Assert.IsType<Wayfarer>(Invoke(world, "WayfarerFor", hero));
        satchel.Satchel[fish] = 10;
        var offer = Assert.IsType<FrontierFoodAidQuote>(world.FrontierFoodAidOf(hero, home.Region, fish));
        Step(world, new DonateFrontierFoodCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, Offer = offer });
        Assert.Equal(10_000, home.Stock[fish]);
        Assert.Equal(0, world.WayfarerOf(hero.Id)!.Satchel[fish]);

        var saved = new SimWriter();
        world.Save(saved);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(saved.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Assert.Equal(leaving, Assert.Single(restored.TownNewsOf(home.Region), AboutResident));
        DailyMigration(world);
        DailyMigration(restored);
        Assert.Equal(home.Region, resident.TravelTo);
        Assert.Equal(Hash(world), Hash(restored));

        resident.ArriveTick = world.Tick;
        restored.CharacterById(resident.Id)!.ArriveTick = restored.Tick;
        Step(world);
        Step(restored);
        Assert.Equal(home.Region, resident.Region);
        Assert.Contains(world.SoulOf(resident.Id)!.Memories, m => m.Kind == MemoryKind.ReturnedAfterMarketRecovery && m.Region == home.Region);
        LifeNote[] reports = world.TownNewsOf(home.Region).Where(AboutResident).ToArray();
        Assert.Equal(2, reports.Length);
        Assert.Equal(leaving, reports[0]);
        Assert.True(reports[1].Success);
        Assert.Equal(resident.Id, reports[1].Person);
        Assert.Equal(reports, restored.TownNewsOf(home.Region).Where(AboutResident));
        var returnedSave = new SimWriter();
        world.Save(returnedSave);
        restored.Load(new SimReader(returnedSave.WrittenMemory));
        Assert.Equal(reports, restored.TownNewsOf(home.Region).Where(AboutResident));
        Assert.Equal(Hash(world), Hash(restored));
    }

    [Fact]
    public void AClosedRoadReturnsItsCargoAndPeaceLetsActualMerchantsRestockTheMarket()
    {
        CampaignWorld world = CampaignWorld.Create(Setup());
        TradeRoute road = world.TradeRoutes.First(r => !r.BySea && world.WayBetween(r.A, r.B) >= 0);
        City source = world.CityAt(road.A)!;
        City target = world.CityAt(road.B)!;
        world.Regions[source.Region].Owner = 0;
        world.Regions[target.Region].Owner = 1;
        world.SetStance(0, 1, Stance.War);
        int fish = world.CommodityIndexOf(Fish);
        SetFood(source, fish, 50_000);
        SetFood(target, fish, 0);
        source.Peril = target.Peril = 0;
        source.Price[fish] = 30;
        target.Price[fish] = 400;

        int index = world.WayBetween(road.A, road.B);
        int trader = world.PasserList.ToList().FindIndex(def => def.Offers.Contains("trade") && def.Role != "hunter");
        var shipment = new Passer(99_000, trader, index, road.A, road.B) { Goods = fish, Units = 3, Arrive = world.Tick };
        Assert.IsType<List<Passer>>(world.Passers).Add(shipment);
        source.Stock[fish] -= 3_000;
        Invoke(world, "ArrivePassers");
        Assert.Equal(50_000, source.Stock[fish]);
        Assert.Equal(0, target.Stock[fish]);
        Assert.Equal(0, Assert.Single(world.Events, e => e.Kind == CampaignEventKind.MarketCargoPosted && e.Value == shipment.Id).Amount);
        Assert.False(world.RouteOpen(road));
        Assert.Equal(WartimeTradeClosure.HostileCourts, world.TradeWarClosureBetween(road.A, road.B));
        Assert.True(world.MarketFoodAt(road.B).BlockedRoads > 0);
        target.Stock[fish] = 5_800;
        Assert.True(world.MarketFoodAt(road.B).InCrisis);
        target.Stock[fish] = 0;

        bool[] attended = Enumerable.Repeat(true, world.RegionCount).ToArray();
        foreach (TradeRoute link in world.TradeRoutes)
        {
            link.LastDay = world.Day;
        }

        road.LastDay = world.Day - 1;
        Invoke(world, "TradeDaily", attended);
        Assert.Equal(0, target.Stock[fish]);

        Step(world, new DiplomacyCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, Target = 1, Action = DiplomaticAction.OfferPeace });
        DiplomaticOffer peace = Assert.Single(world.Offers, offer => offer.Action == DiplomaticAction.OfferPeace);
        Step(world, new AnswerOfferCommand { Tick = world.Tick, PlayerId = 1, Sequence = 1, OfferId = peace.Id, Accept = true });
        Assert.True(world.RouteOpen(road));
        Assert.Equal(WartimeTradeClosure.None, world.TradeWarClosureBetween(road.A, road.B));
        target.Peril = 2;
        Assert.False(world.RouteOpen(road));
        Assert.Equal(WartimeTradeClosure.GuardedGates, world.TradeWarClosureBetween(road.A, road.B));
        target.Peril = 0;
        target.Stock[fish] = 5_800;
        Assert.False(world.MarketFoodAt(road.B).InCrisis);
        target.Stock[fish] = 0;

        int expectedPriceBefore = CityRules.TargetPrice(target.Stock[fish], target.Desired[fish]);
        road.LastDay = world.Day - 1;
        Invoke(world, "TradeDaily", attended);
        Assert.True(road.LastValue > 0);
        Assert.True(target.Stock[fish] > 0);
        Assert.True(CityRules.TargetPrice(target.Stock[fish], target.Desired[fish]) < expectedPriceBefore);
    }

    [Fact]
    public void AHeroCanBuySurplusCarryItAndFeedAnotherTownWithoutTakingTheSourceReserve()
    {
        CampaignSetup setup = Setup();
        CampaignWorld world = CampaignWorld.Create(setup);
        TradeRoute route = world.TradeRoutes.First(r => !r.BySea && world.RouteOpen(r));
        City source = world.CityAt(route.A)!;
        City destination = world.CityAt(route.B)!;
        Character hero = world.People.First(world.MayTravel);
        hero.Region = source.Region;
        hero.Silver = 100;
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        Step(world, new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = hero.Id });
        int fish = world.CommodityIndexOf(Fish);
        SetFood(source, fish, 20_000);
        SetFood(destination, fish, 0);
        source.Peril = destination.Peril = 0;
        Assert.Null(world.MarketFoodPurchaseOf(hero, destination.Region, fish));
        MarketFoodPurchase offer = Assert.IsType<MarketFoodPurchase>(world.MarketFoodPurchaseOf(hero, source.Region, fish));
        Assert.Equal(10, offer.Units);
        int silver = hero.Silver;
        long coffer = source.Coffer;

        var purchase = new BuyMarketFoodCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, Offer = offer, Quantity = 10 };
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Step(world, purchase, purchase with { Sequence = 2 });
        Step(restored, purchase, purchase with { Sequence = 2 });
        Assert.Equal(Hash(world), Hash(restored));
        Assert.Equal(10_000, source.Stock[fish]);
        Assert.Equal(10, world.WayfarerOf(hero.Id)!.Satchel[fish]);
        Assert.Equal(silver - offer.Cost(10), hero.Silver);
        Assert.Equal(coffer + offer.Cost(10) * 100L, source.Coffer);
        Assert.Single(world.Events, e => e.Kind == CampaignEventKind.MarketFoodBought && e.Amount == 10);
        Assert.Null(world.MarketFoodPurchaseOf(hero, source.Region, fish));

        Step(world, new TravelCommand { Tick = world.Tick, PlayerId = player, Sequence = 3, Region = destination.Region });
        Assert.Equal(destination.Region, hero.TravelTo);
        Assert.Null(world.FrontierFoodAidOf(hero, destination.Region, fish));
        hero.ArriveTick = world.Tick;
        Step(world);
        var aid = Assert.IsType<FrontierFoodAidQuote>(world.FrontierFoodAidOf(hero, destination.Region, fish));
        Step(world, new DonateFrontierFoodCommand { Tick = world.Tick, PlayerId = player, Sequence = 4, Offer = aid });
        Assert.Equal(0, world.WayfarerOf(hero.Id)!.Satchel[fish]);
        Assert.Equal(10_000, destination.Stock[fish]);
        Assert.False(world.MarketFoodAt(destination.Region).InCrisis);
    }

    [Fact]
    public void ALocalSurplusIsLimitedByMoneyAndBagSpaceAndThePriceCannotChangeOnCommit()
    {
        CampaignWorld world = CampaignWorld.Create(Setup());
        Character hero = world.People.First(p => world.MayTravel(p) && world.CityAt(p.Region) is not null);
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        Step(world, new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = hero.Id });
        int fish = world.CommodityIndexOf(Fish);
        City city = world.CityAt(hero.Region)!;
        SetFood(city, fish, 50_000);
        city.Peril = 0;
        hero.Silver = 0;
        Assert.Null(world.MarketFoodPurchaseOf(hero, city.Region, fish));

        hero.Silver = 100;
        var bag = Assert.IsType<Wayfarer>(Invoke(world, "WayfarerFor", hero));
        bag.Satchel[fish] = Wayfarer.SatchelSize - 1;
        MarketFoodPurchase offer = Assert.IsType<MarketFoodPurchase>(world.MarketFoodPurchaseOf(hero, city.Region, fish));
        Assert.Equal(1, offer.Units);
        city.Price[fish] += 100;
        Step(world, new BuyMarketFoodCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, Offer = offer, Quantity = 1 });
        Assert.Equal(100, hero.Silver);
        Assert.Equal(Wayfarer.SatchelSize - 1, bag.Carried);
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.MarketFoodBought);

        bag.Satchel[fish]++;
        Assert.Null(world.MarketFoodPurchaseOf(hero, city.Region, fish));
        bag.Satchel[fish]--;
        city.Peril = 2;
        Assert.Null(world.MarketFoodPurchaseOf(hero, city.Region, fish));
    }

    [Fact]
    public void ShowingAnOpenHomeRoadStartsOnlyTheResidentAndSurvivesSaving()
    {
        var (setup, world, hero, resident, home, refuge, fish) = RefugeForHomeRoad();
        Assert.Null(world.QuoteMarketHomeRoad(hero, resident));
        SetFood(home, fish, 7_500);
        MarketHomeRoad offer = Assert.IsType<MarketHomeRoad>(world.QuoteMarketHomeRoad(hero, resident));
        Assert.Equal(new MarketHomeRoad(resident.Id, refuge.Region, home.Region), offer);

        var history = world.SoulOf(resident.Id)!.Memories;
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        var show = new ShowMarketHomeRoadCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, Offer = offer };
        int silver = hero.Silver;
        int relation = resident.RelationWith(hero.Id);
        Step(world, show, show with { Sequence = 2 });
        Assert.Equal(home.Region, resident.TravelTo);
        Assert.Equal(refuge.Region, resident.Region);
        Assert.Equal(-1, hero.TravelTo);
        Assert.Equal(silver, hero.Silver);
        Assert.Equal(7_500, home.Stock[fish]);
        Assert.Equal(relation, resident.RelationWith(hero.Id));
        Assert.Single(history, m => m.Kind == MemoryKind.ShownMarketHomeRoad && m.Other == hero.Id);
        Assert.DoesNotContain(history, m => m.Kind == MemoryKind.ReturnedAfterMarketRecovery);

        var saved = new SimWriter();
        world.Save(saved);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(saved.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Character again = restored.CharacterById(resident.Id)!;
        Assert.Equal(home.Region, again.TravelTo);
        resident.ArriveTick = world.Tick;
        again.ArriveTick = restored.Tick;
        Step(world);
        Step(restored);
        Assert.Equal(Hash(world), Hash(restored));
        Assert.Equal(home.Region, again.Region);
        Assert.Equal(relation + 3, again.RelationWith(hero.Id));
        Memory homecoming = Assert.Single(restored.SoulOf(resident.Id)!.Memories,
            m => m.Kind == MemoryKind.ReturnedAfterMarketRecovery);
        Assert.Equal(hero.Id, homecoming.Other);
        Step(restored);
        Assert.Equal(relation + 3, again.RelationWith(hero.Id));
    }

    [Fact]
    public void AnExactHomeRoadOfferCanTakeARefugeeThroughASafeIntermediateTown()
    {
        var (setup, world, hero, resident, home, refuge, fish) = RefugeForHomeRoad(withDetour: true);
        int next = SafeDetour(world, refuge.Region, home.Region);
        City stop = world.CityAt(next)!;
        SetFood(stop, fish, 10_000);
        SetFood(home, fish, 10_000);
        world.Ways[world.WayBetween(refuge.Region, home.Region)].Camp = 2;

        var offer = Assert.IsType<MarketHomeRoad>(world.QuoteMarketHomeRoad(hero, resident));
        Assert.Equal(new MarketHomeRoad(resident.Id, refuge.Region, home.Region, next), offer);
        Step(world, new ShowMarketHomeRoadCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1, Offer = offer });
        Assert.Equal(next, resident.TravelTo);

        var saved = new SimWriter();
        world.Save(saved);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(saved.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        resident = restored.CharacterById(resident.Id)!;
        resident.ArriveTick = restored.Tick;
        Step(restored);
        Assert.Equal(next, resident.Region);
        Assert.DoesNotContain(restored.Events, e => e.Kind == CampaignEventKind.MarketHomewardArrived);
        DailyMigration(restored);
        Assert.Equal(home.Region, resident.TravelTo);
        resident.ArriveTick = restored.Tick;
        Step(restored);
        Assert.Equal(home.Region, resident.Region);
        Assert.Contains(restored.Events, e => e.Kind == CampaignEventKind.MarketHomewardArrived
            && e.CharacterA == hero.Id && e.CharacterB == resident.Id && e.Region == home.Region);
    }

    [Theory]
    [InlineData(211UL, true, false, false, 3)]
    [InlineData(371UL, true, true, false, 3)]
    [InlineData(371UL, true, true, true, 3)]
    [InlineData(211UL, true, false, false, CampaignWorld.RoadReportRecentDays + 1)]
    [InlineData(211UL, false, false, false, 0)]
    public void AReturneeCanWarnTheGuideAboutARealDetourInsteadOfOfferingAnotherFavor(
        ulong seed, bool detoured, bool campCleared, bool clearanceKnown, int daysOnRoad)
    {
        var (setup, world, hero, resident, home, refuge, fish) = RefugeForHomeRoad(withDetour: true, seed: seed);
        int stop = SafeDetour(world, refuge.Region, home.Region);
        SetFood(world.CityAt(stop)!, fish, 10_000);
        SetFood(home, fish, 10_000);
        int riskyWay = world.WayBetween(refuge.Region, home.Region);
        world.Ways[riskyWay].Camp = detoured ? 2 : 0;
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, 3 * CampaignWorld.TicksPerDay + 1);
        int observed = world.Day;
        var guidance = Assert.IsType<MarketHomeRoad>(world.QuoteMarketHomeRoad(hero, resident));
        Assert.Equal(detoured ? stop : home.Region, guidance.FirstStop);
        Step(world, new ShowMarketHomeRoadCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, Offer = guidance });
        resident.ArriveTick = world.Tick;
        Step(world);
        if (detoured)
        {
            typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world,
                (observed + daysOnRoad) * CampaignWorld.TicksPerDay + 1);
            if (campCleared)
                world.Ways[riskyWay].Camp = 0;
            DailyMigration(world);
            Assert.Equal(home.Region, resident.TravelTo);
            resident.ArriveTick = world.Tick;
            Step(world);
        }
        Assert.Equal(home.Region, resident.Region);
        Assert.Null(world.QuoteMarketWelcome(hero, resident, MarketWelcomeChoice.RoadWarning));

        hero.Region = home.Region;
        if (!detoured)
            world.Ways[riskyWay].Camp = 2;
        int heroId = hero.Id, residentId = resident.Id;
        var save = new SimWriter();
        world.Save(save);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(save.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        world = restored;
        hero = world.CharacterById(heroId)!;
        resident = world.CharacterById(residentId)!;
        resident.Silver = 10;
        Assert.NotNull(world.QuoteMarketWelcome(hero, resident, MarketWelcomeChoice.Provisions));

        MarketWelcome? warning = world.QuoteMarketWelcome(hero, resident, MarketWelcomeChoice.RoadWarning);
        if (!detoured || daysOnRoad > CampaignWorld.RoadReportRecentDays)
        {
            Assert.Null(warning);
            return;
        }

        var offer = Assert.IsType<MarketWelcome>(warning);
        Assert.Equal(riskyWay, offer.Way);
        Assert.Equal(observed, offer.WarningDay);
        Assert.Equal(observed + daysOnRoad, offer.ReturnDay);
        var accept = new AcceptMarketWelcomeCommand { Tick = world.Tick, PlayerId = player, Sequence = 2, Offer = offer };
        var introduction = Assert.IsType<MarketWelcome>(world.QuoteMarketWelcome(hero, resident, MarketWelcomeChoice.GoodWord));
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        // Hearing a report today does not make its observation newer than the returnee's.
        explorer.AppendJournal(new JournalEntry(world.Day, JournalKind.BanditRoadWarningRelayed, home.Region, observed - 1, riskyWay));
        Assert.Equal(offer, world.QuoteMarketWelcome(hero, resident, MarketWelcomeChoice.RoadWarning));
        if (clearanceKnown)
            explorer.AppendJournal(new JournalEntry(world.Day, JournalKind.BanditCampCleared, home.Region, -1, riskyWay));
        Step(world, accept with { Offer = offer with { Way = offer.Way + 1 } }, accept with { Sequence = 3 });
        if (clearanceKnown)
        {
            Assert.DoesNotContain(explorer.Journal, entry => entry.IsBanditReport && entry.BanditNewsDay == observed);
            Assert.Equal(introduction, world.QuoteMarketWelcome(hero, resident, MarketWelcomeChoice.GoodWord));
            return;
        }

        JournalEntry report = Assert.Single(explorer.Journal,
            entry => entry.Kind == JournalKind.BanditRoadWarningRelayed && entry.BanditNewsDay == observed);
        Assert.Equal((home.Region, riskyWay), (report.Region, report.Value));
        Assert.Equal(world.Day, report.Day);
        Assert.NotEqual(RegionKnowledge.Unknown, explorer.Regions[refuge.Region]);
        IReadOnlyList<RoadItinerary> routes = world.RoadItineraries(hero, refuge.Region);
        Assert.Contains(routes, route => route.Kind == RoadItineraryKind.Fastest && route.ReportedLegs == 1
            && route.LatestReportDay == observed && route.Regions.SequenceEqual(new[] { refuge.Region }));
        Assert.Contains(routes, route => route.Kind == RoadItineraryKind.FewerBanditReports && route.ReportedLegs == 0
            && route.Regions[^1] == refuge.Region
            && route.Regions.Prepend(home.Region).Zip(route.Regions)
                .All(leg => world.WayBetween(leg.First, leg.Second) != riskyWay));
        Assert.Equal(0, world.GratitudeOf(hero.Id, home.Region));
        Assert.Equal(10, resident.Silver);
        Step(world, accept with { Tick = world.Tick, Sequence = 4, Offer = introduction });
        Assert.Equal(0, world.GratitudeOf(hero.Id, home.Region));
        Assert.Null(world.QuoteMarketWelcome(hero, resident, MarketWelcomeChoice.RoadWarning));
        Assert.Null(world.QuoteMarketWelcome(hero, resident, MarketWelcomeChoice.Provisions));
        Assert.Null(world.QuoteMarketWelcome(hero, resident, MarketWelcomeChoice.GoodWord));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GuidedResidentsWaitSafelyWhenTheirFinalRoadOrMarketBecomesUnsafe(bool blockedRoad)
    {
        var (_, world, hero, resident, home, refuge, fish) = RefugeForHomeRoad();
        SetFood(home, fish, 10_000);
        var offer = Assert.IsType<MarketHomeRoad>(world.QuoteMarketHomeRoad(hero, resident));
        Step(world, new ShowMarketHomeRoadCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1, Offer = offer });
        int bond = resident.RelationWith(hero.Id);
        Way road = world.Ways[world.WayBetween(refuge.Region, home.Region)];
        if (blockedRoad)
            road.Camp = 2;
        else
            SetFood(home, fish, 1_000);
        resident.ArriveTick = world.Tick;
        Step(world);

        Assert.Equal(refuge.Region, resident.Region);
        Assert.Equal(-1, resident.TravelTo);
        Assert.Equal(bond, resident.RelationWith(hero.Id));
        CampaignEvent delayed = Assert.Single(world.Events, e => e.Kind == CampaignEventKind.MarketHomewardDelayed);
        Assert.Equal((hero.Id, resident.Id, refuge.Region, home.Region, blockedRoad ? 1 : 0),
            (delayed.CharacterA, delayed.CharacterB, delayed.Region, delayed.Value, delayed.Amount));
        Assert.DoesNotContain(world.SoulOf(resident.Id)!.Memories, m => m.Kind == MemoryKind.ReturnedAfterMarketRecovery);

        road.Camp = 0;
        SetFood(home, fish, 10_000);
        DailyMigration(world);
        Assert.Equal(home.Region, resident.TravelTo);
        resident.ArriveTick = world.Tick;
        Step(world);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.MarketHomewardArrived && e.CharacterB == resident.Id);
        Assert.Equal(bond + 3, resident.RelationWith(hero.Id));
    }

    [Theory]
    [InlineData(MarketWelcomeChoice.Provisions)]
    [InlineData(MarketWelcomeChoice.GoodWord)]
    public void ARealHomecomingOffersOneThankYouThatSurvivesASave(MarketWelcomeChoice choice)
    {
        var (setup, world, hero, resident, home, refuge, fish) = RefugeForHomeRoad();
        SetFood(home, fish, 10_000);
        var road = Assert.IsType<MarketHomeRoad>(world.QuoteMarketHomeRoad(hero, resident));
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        Assert.Null(world.QuoteMarketWelcome(hero, resident, choice));
        Step(world, new ShowMarketHomeRoadCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, Offer = road });
        Assert.Null(world.QuoteMarketWelcome(hero, resident, choice));
        resident.ArriveTick = world.Tick;
        Step(world);
        Assert.Null(world.QuoteMarketWelcome(hero, resident, choice));

        hero.Region = home.Region;
        resident.Silver = 10;
        Assert.Equal(2, world.QuoteMarketWelcome(hero, resident, MarketWelcomeChoice.Provisions)?.Amount);
        Assert.Equal(4, world.QuoteMarketWelcome(hero, resident, MarketWelcomeChoice.GoodWord)?.Amount);
        var offer = Assert.IsType<MarketWelcome>(world.QuoteMarketWelcome(hero, resident, choice));
        var accept = new AcceptMarketWelcomeCommand { Tick = world.Tick, PlayerId = player, Sequence = 2, Offer = offer };
        Step(world, accept with { Offer = offer with { Amount = offer.Amount + 1 } });
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.MarketWelcomeAccepted);
        Assert.Equal(10, resident.Silver);
        Assert.Equal(0, world.DailyOf(hero.Id)?.Rations ?? 0);
        Assert.Equal(0, world.GratitudeOf(hero.Id, home.Region));

        MarketWelcomeChoice alternative = choice == MarketWelcomeChoice.Provisions ? MarketWelcomeChoice.GoodWord : MarketWelcomeChoice.Provisions;
        var other = Assert.IsType<MarketWelcome>(world.QuoteMarketWelcome(hero, resident, alternative));
        Step(world, accept with { Tick = world.Tick }, accept with { Tick = world.Tick, Sequence = 3, Offer = other });
        CampaignEvent receipt = Assert.Single(world.Events, e => e.Kind == CampaignEventKind.MarketWelcomeAccepted);
        Assert.Equal((hero.Id, resident.Id, (int)choice, offer.Amount), (receipt.CharacterA, receipt.CharacterB, receipt.Value, receipt.Amount));
        Assert.Equal(choice == MarketWelcomeChoice.Provisions ? 8 : 10, resident.Silver);
        Assert.Equal(choice == MarketWelcomeChoice.Provisions ? 2 : 0, world.DailyOf(hero.Id)?.Rations ?? 0);
        Assert.Equal(choice == MarketWelcomeChoice.GoodWord ? 4 : 0, world.GratitudeOf(hero.Id, home.Region));

        var save = new SimWriter();
        world.Save(save);
        var restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(save.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        hero = restored.CharacterById(hero.Id)!;
        resident = restored.CharacterById(resident.Id)!;
        Assert.NotNull(restored.RecentGuidedHomecoming(resident.Id, hero.Id, home.Region));
        Assert.Null(restored.QuoteMarketWelcome(hero, resident, choice));
        Assert.Null(restored.QuoteMarketWelcome(hero, resident, alternative));
        Assert.Null(restored.RecentGuidedHomecoming(resident.Id, hero.Id, refuge.Region));
    }

    [Fact]
    public void HomeRoadAdviceIsRejectedWhenTheResidentOrRouteNoLongerMatches()
    {
        var (_, world, hero, resident, home, refuge, fish) = RefugeForHomeRoad();
        SetFood(home, fish, 10_000);
        Assert.Null(world.QuoteMarketHomeRoad(hero, hero));
        hero.Region = home.Region;
        Assert.Null(world.QuoteMarketHomeRoad(hero, resident));
        hero.Region = refuge.Region;
        MarketHomeRoad offer = Assert.IsType<MarketHomeRoad>(world.QuoteMarketHomeRoad(hero, resident));
        Way road = world.Ways[world.WayBetween(refuge.Region, home.Region)];
        road.Camp = 2;
        Assert.Null(world.QuoteMarketHomeRoad(hero, resident));

        Step(world, new ShowMarketHomeRoadCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1, Offer = offer,
        });
        Assert.Equal(-1, resident.TravelTo);
        Assert.DoesNotContain(world.SoulOf(resident.Id)!.Memories, m => m.Kind == MemoryKind.ShownMarketHomeRoad);

        road.Camp = 0;
        SetFood(home, fish, 7_499);
        Assert.Null(world.QuoteMarketHomeRoad(hero, resident));
        SetFood(home, fish, 7_500);
        home.Peril = 1;
        Assert.Null(world.QuoteMarketHomeRoad(hero, resident));
    }

    [Fact]
    public void HungerMigrationBecomesARealMeetingWithTheArrivingPerson()
    {
        var (_, world, hero, resident, home, refuge, _) = RefugeForHomeRoad();
        ContentId account = ContentId.Parse("core:event/zzz_displaced_account_opening");
        home.Peril = 1;
        world.SoulOf(resident.Id)!.RestUntil = 7;
        while (world.Day < 3 && !world.PendingCourtEvents.Any(item => item.Subject == hero.Id && item.EventId == account))
        {
            foreach (PendingCourtEvent unrelated in world.PendingCourtEvents.Where(item => item.Subject == hero.Id).ToArray())
            {
                Step(world, new ChooseCourtEventCommand
                {
                    Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, EventId = unrelated.Id, Option = 0,
                });
            }

            int day = world.Day;
            while (world.Day == day)
            {
                Step(world);
            }
        }

        PendingCourtEvent meeting = Assert.Single(world.PendingCourtEvents, item => item.Subject == hero.Id && item.EventId == account);
        Assert.Equal(resident.Id, meeting.Other);
        Assert.Equal(refuge.Region, world.LocationOf(resident));
        Assert.Equal(home.Region, world.DisplacementOriginOf(meeting));
    }

    [Fact]
    public void RefugeesWaitForAnOpenHomeRoadEvenWhenTheMarketHasRecovered()
    {
        var (_, world, hero, resident, home, refuge, fish) = RefugeForHomeRoad();
        SetFood(home, fish, 10_000);
        Way road = world.Ways[world.WayBetween(refuge.Region, home.Region)];
        road.Camp = 2;

        DailyMigration(world);

        Assert.Equal(refuge.Region, resident.Region);
        Assert.Equal(-1, resident.TravelTo);
        Assert.Null(world.QuoteMarketHomeRoad(hero, resident));
        Assert.DoesNotContain(world.SoulOf(resident.Id)!.Memories, m => m.Kind == MemoryKind.ReturnedAfterMarketRecovery);

        road.Camp = 0;
        DailyMigration(world);

        Assert.Equal(home.Region, resident.TravelTo);
        resident.ArriveTick = world.Tick;
        Step(world);
        Assert.Contains(world.SoulOf(resident.Id)!.Memories,
            m => m.Kind == MemoryKind.ReturnedAfterMarketRecovery && m.Region == home.Region);
    }

    private static (CampaignSetup Setup, CampaignWorld World, Character Hero, Character Resident, City Home, City Refuge, int Fish)
        RefugeForHomeRoad(bool withDetour = false, ulong seed = 211)
    {
        CampaignSetup setup = Setup(seed);
        CampaignWorld world = CampaignWorld.Create(setup);
        TradeRoute route = world.TradeRoutes.First(r => !r.BySea && world.RouteOpen(r)
            && (!withDetour || SafeDetour(world, r.B, r.A) >= 0));
        City home = world.CityAt(route.A)!;
        City refuge = world.CityAt(route.B)!;
        int fish = world.CommodityIndexOf(Fish);
        foreach (City city in world.Cities)
        {
            SetFood(city, fish, 0);
        }
        SetFood(refuge, fish, 10_000);
        home.Peril = refuge.Peril = 0;

        Character hero = world.People.First(world.MayTravel);
        hero.Region = refuge.Region;
        Step(world, new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id,
        });
        Character resident = world.People.First(p => p.Id != hero.Id && world.MayTravel(p) && world.SoulOf(p.Id) is not null);
        resident.Region = home.Region;
        resident.TravelTo = -1;
        DailyMigration(world);
        Assert.Equal(refuge.Region, resident.TravelTo);
        resident.ArriveTick = world.Tick;
        Step(world);
        Assert.Equal(refuge.Region, resident.Region);
        Assert.Equal(-1, resident.TravelTo);
        return (setup, world, hero, resident, home, refuge, fish);
    }

    private static int SafeDetour(CampaignWorld world, int from, int home) =>
        world.LinksOf(from).FirstOrDefault(stop => stop != home && world.CityAt(stop) is { Peril: < 2 }
            && world.LinksOf(stop).Contains(home) && world.WayBetween(from, stop) >= 0 && world.WayBetween(stop, home) >= 0
            && world.SeasonalCrossingSeason(from, stop) is null && world.SeasonalCrossingSeason(stop, home) is null
            && world.TradeWarClosureBetween(from, stop) == WartimeTradeClosure.None
            && world.TradeWarClosureBetween(stop, home) == WartimeTradeClosure.None, -1);

    private static CampaignSetup Setup(ulong seed = 211) => CampaignSetup.BorderWar(Content.Value, seed,
        ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"));

    private static void SetFood(City city, int fish, long stock)
    {
        Array.Clear(city.Stock);
        Array.Clear(city.Desired);
        city.Stock[fish] = stock;
        city.Desired[fish] = 10_000;
    }

    private static void DailyMigration(CampaignWorld world) => Invoke(world, "MarketMigrationDaily");

    private static object? Invoke(CampaignWorld world, string method, params object[] args) =>
        typeof(CampaignWorld).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(world, args);

    private static void Step(CampaignWorld world, params SimCommand[] commands) => world.Advance(commands);

    private static ulong Hash(CampaignWorld world)
    {
        var hash = new StateHasher();
        world.WriteHash(hash);
        return hash.Finish();
    }
}
