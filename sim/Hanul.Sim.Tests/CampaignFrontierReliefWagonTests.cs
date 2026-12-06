using System.Reflection;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignFrontierReliefWagonTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Fact]
    public void AReliefWagonTakesRealFoodAcrossTheBorderWhileNormalTradeStaysClosed()
    {
        var (setup, world, route, hero, rice) = Border();
        City source = world.CityAt(route.A)!;
        City target = world.CityAt(route.B)!;
        Assert.False(world.RouteOpen(route));
        FrontierReliefWagonQuote quote = Assert.IsType<FrontierReliefWagonQuote>(world.QuoteFrontierReliefWagon(hero, route.B));
        Assert.Equal(rice, quote.Commodity);
        Assert.Equal(10, quote.Units);
        Assert.Equal(100, world.FrontierReliefCoverage(quote));
        int purse = hero.Silver;
        long coffer = source.Coffer;
        Send(world, hero, quote);
        Passer wagon = Assert.Single(world.Passers, passer => world.PasserKindOf(passer).Role == "relief");
        Assert.True(world.OnTheRoad(wagon));
        Assert.Equal(10, wagon.Units);
        Assert.Equal(20_000, source.Stock[rice]);
        Assert.Equal(0, target.Stock[rice]);
        Assert.Equal(purse - quote.Silver, hero.Silver);
        Assert.True(source.Coffer > coffer);
        Assert.Null(world.QuoteFrontierReliefWagon(hero, route.B));

        var saved = new SimWriter();
        world.Save(saved);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(saved.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Assert.Equal(world.PasserKindOf(wagon).Id, restored.PasserKindOf(restored.PasserById(wagon.Id)!).Id);

        Arrive(world);
        Assert.Equal(0, target.Stock[rice]);
        Assert.NotNull(world.PasserById(wagon.Id));
        foreach (CampaignWorld fork in new[] { world, restored })
        {
            Passer shipment = fork.PasserById(wagon.Id)!;
            shipment.Arrive = fork.Tick;
            int caravan = Enumerable.Range(0, fork.PasserList.Count).Single(i => fork.PasserList[i].Role == "caravan");
            var regular = new Passer(99_000, caravan, shipment.Way, route.A, route.B)
            {
                Goods = rice, Units = 3, Arrive = fork.Tick,
            };
            Assert.IsAssignableFrom<IList<Passer>>(fork.Passers).Add(regular);
            fork.CityAt(route.A)!.Stock[rice] -= 3_000;
            Arrive(fork);
            Assert.False(fork.RouteOpen(route));
            Assert.True(fork.AtWar(0, 1));
            Assert.Equal(20_000, fork.CityAt(route.A)!.Stock[rice]);
            Assert.Equal(10_000, fork.CityAt(route.B)!.Stock[rice]);
            CampaignEvent delivered = Assert.Single(fork.Events, e => e.Kind == CampaignEventKind.MarketCargoPosted && e.Value == wagon.Id);
            Assert.Equal(10, delivered.Amount);
            Assert.Equal(new FrontierReliefCargo(route.A, rice), delivered.ReliefCargo);
            CampaignEvent blocked = Assert.Single(fork.Events, e => e.Kind == CampaignEventKind.MarketCargoPosted && e.Value == regular.Id);
            Assert.Equal(0, blocked.Amount);
            Assert.Null(blocked.ReliefCargo);
        }
        Assert.Equal(Hash(world), Hash(restored));
    }

    [Theory]
    [InlineData(211UL, true)]
    [InlineData(419UL, false)]
    public void DifferentFoodCargoesTradeOffSilverAndTheSourceReserve(ulong seed, bool cheapCargo)
    {
        var (setup, world, route, hero, rice) = Border(seed);
        City source = world.CityAt(route.A)!;
        City target = world.CityAt(route.B)!;
        int barley = world.CommodityIndexOf(ContentId.Parse("core:commodity/barley"));
        int fish = world.CommodityIndexOf(ContentId.Parse("core:commodity/fish"));
        source.Desired[barley] = 8_000;
        source.Stock[barley] = 18_000;
        source.Price[rice] = 500;
        source.Price[barley] = 100;
        target.Desired[rice] = 12_000;
        target.Desired[barley] = 10_000;
        target.Desired[fish] = target.Stock[fish] = 26_000;

        IReadOnlyList<FrontierReliefWagonQuote> cargoes = world.FrontierReliefCargoOptions(hero, route.B);
        Assert.Equal(new[] { rice, barley }, cargoes.Select(quote => quote.Commodity));
        Assert.Equal(new[] { 12, 10 }, cargoes.Select(quote => quote.Units));
        Assert.Equal(cargoes[0], world.QuoteFrontierReliefWagon(hero, route.B));
        var riceRecovery = Assert.IsType<FrontierReliefWagonQuote>(world.FrontierReliefRecoveryQuote(cargoes[0]));
        var barleyRecovery = Assert.IsType<FrontierReliefWagonQuote>(world.FrontierReliefRecoveryQuote(cargoes[1]));
        Assert.Equal(10, riceRecovery.Units);
        Assert.Equal(10, barleyRecovery.Units);
        Assert.Equal(world.FrontierReliefCoverage(riceRecovery), world.FrontierReliefCoverage(barleyRecovery));
        Assert.True(riceRecovery.Silver > barleyRecovery.Silver);
        Assert.Equal(10, world.FrontierReliefSourceSpare(riceRecovery));
        Assert.Equal(0, world.FrontierReliefSourceSpare(barleyRecovery));
        int originalSilver = hero.Silver;
        hero.Silver = barleyRecovery.Silver;
        Assert.Null(world.QuoteFrontierReliefWagon(hero, route.B, riceRecovery.Units, rice));
        Assert.Equal(barleyRecovery, world.QuoteFrontierReliefWagon(hero, route.B, barleyRecovery.Units, barley));
        hero.Silver = originalSilver;

        FrontierReliefWagonQuote chosen = cheapCargo ? barleyRecovery : riceRecovery;
        Assert.Equal(chosen, world.QuoteFrontierReliefWagon(hero, route.B, chosen.Units, chosen.Commodity));
        long oldSourceStock = source.Stock[chosen.Commodity];
        source.Stock[chosen.Commodity] = source.Desired[chosen.Commodity] + (chosen.Units - 1) * 1000L;
        Send(world, hero, chosen);
        Assert.Equal(originalSilver, hero.Silver);
        Assert.DoesNotContain(world.Passers, passer => world.PasserKindOf(passer).Role == "relief");
        source.Stock[chosen.Commodity] = oldSourceStock;

        Send(world, hero, chosen);
        Passer wagon = Assert.Single(world.Passers, passer => world.PasserKindOf(passer).Role == "relief");
        Assert.Equal(chosen.Commodity, wagon.Goods);
        Assert.Equal(originalSilver - chosen.Silver, hero.Silver);
        Assert.Equal(oldSourceStock - chosen.Units * 1000L, source.Stock[chosen.Commodity]);
        int unselected = cheapCargo ? rice : barley;
        Assert.Equal(cheapCargo ? 30_000 : 18_000, source.Stock[unselected]);

        var saved = new SimWriter();
        world.Save(saved);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(saved.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        restored.PasserById(wagon.Id)!.Arrive = restored.Tick;
        Arrive(restored);
        Assert.Equal(chosen.Units * 1000L, restored.CityAt(route.B)!.Stock[chosen.Commodity]);
        Assert.Equal(0, restored.CityAt(route.B)!.Stock[unselected]);
        Assert.True(restored.MarketFoodAt(route.B).HasRoomToFeedReturnees);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HeardShortageEnablesPeacetimeReliefAndTheRecoveryLoadUsesCurrentStocks(bool stale)
    {
        var (setup, world, route, hero, rice) = Border();
        world.SetStance(0, 1, Stance.Peace);
        Assert.Null(world.QuoteFrontierReliefWagon(hero, route.B));
        Assert.True(world.RouteOpen(route));
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        world.Advance([new TravelCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Region = route.B }]);
        Assert.Equal(route.B, hero.TravelTo);
        int way = world.WayBetween(route.A, route.B);
        int warning = world.LinksOf(route.B).Select(region => world.WayBetween(route.B, region)).First(link => link >= 0 && link != way);
        world.Ways[warning].Camp = 1;
        int peddler = Enumerable.Range(0, world.PasserList.Count).Single(index => world.PasserList[index].Role == "peddler");
        var witness = new Passer(80_002, peddler, way, route.B, route.A)
        {
            Start = world.Tick,
            Arrive = world.Tick + CampaignWorld.TicksPerHour * 12,
        };
        Assert.IsAssignableFrom<IList<Passer>>(world.Passers).Add(witness);
        Assert.Null(world.PasserObstacle(hero, witness.Id, PasserAct.News));
        world.Advance([new MeetPasserCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, Passer = witness.Id, Act = PasserAct.News }]);
        Assert.Contains(world.Events, item => item.Kind == CampaignEventKind.PasserNews && item.Value == warning
            && item.Amount == (int)PasserNewsKind.Bandits);
        Assert.Contains(world.Events, item => item.Kind == CampaignEventKind.PasserNews && item.Value == route.B
            && item.Amount == (int)PasserNewsKind.MarketShortage);
        JournalEntry report = Assert.Single(world.ExplorerOf(hero.Id)!.Journal, entry => entry.Kind == JournalKind.MarketShortageReport);
        Assert.Equal(0, report.Value);

        // Put the rider back in town after hearing the roadside witness.
        hero.TravelTo = hero.ArriveTick = -1;
        typeof(CampaignWorld).GetMethod("ForgetAbandonedRoadLegs", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(world, null);
        int day = report.Day + CampaignWorld.FoodReportFreshDays;
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, day * CampaignWorld.TicksPerDay);
        Assert.True(world.HasFreshFoodReport(hero, route.B));
        var save = new SimWriter();
        world.Save(save);
        world = CampaignWorld.Create(setup);
        world.Load(new SimReader(save.WrittenMemory));
        hero = world.CharacterById(hero.Id)!;

        var maximum = Assert.IsType<FrontierReliefWagonQuote>(world.QuoteFrontierReliefWagon(hero, route.B));
        Assert.Equal(8, world.FrontierReliefRecoveryLoad(maximum));
        var quote = Assert.IsType<FrontierReliefWagonQuote>(world.QuoteFrontierReliefWagon(hero, route.B, 8));
        Assert.Equal(80, world.FrontierReliefCoverage(quote));
        if (stale)
        {
            typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, (day + 1) * CampaignWorld.TicksPerDay);
            Assert.False(world.HasFreshFoodReport(hero, route.B));
            Assert.Null(world.QuoteFrontierReliefWagon(hero, route.B));
        }

        int purse = hero.Silver;
        Send(world, hero, quote);
        if (stale)
        {
            Assert.Equal(purse, hero.Silver);
            Assert.DoesNotContain(world.Passers, passer => world.PasserKindOf(passer).Role == "relief");
            return;
        }

        Assert.Equal(purse - quote.Silver, hero.Silver);
        Passer wagon = Assert.Single(world.Passers, passer => world.PasserKindOf(passer).Role == "relief");
        Character resident = world.People.First(person => person.Id != hero.Id && person.Post == CharacterPost.Drifter
            && world.MayTravel(person) && world.SoulOf(person.Id) is not null);
        resident.Region = route.A;
        resident.TravelTo = -1;
        world.SoulOf(resident.Id)!.Remember(new Memory(world.Day, MemoryKind.DisplacedByMarketHunger, -1, route.B, route.A));
        var migration = typeof(CampaignWorld).GetMethod("MarketMigrationDaily", BindingFlags.Instance | BindingFlags.NonPublic)!;
        migration.Invoke(world, null);
        Assert.Equal(-1, resident.TravelTo);
        wagon.Arrive = world.Tick;
        Arrive(world);
        Assert.Equal(8_000, world.CityAt(route.B)!.Stock[rice]);
        Assert.True(world.MarketFoodAt(route.B).HasRoomToFeedReturnees);
        migration.Invoke(world, null);
        Assert.Equal(route.B, resident.TravelTo);
        Assert.Null(world.QuoteFrontierReliefWagon(hero, route.B));
    }

    [Fact]
    public void AStaleQuoteCannotSendTheWagonAndANewSiegeSendsItsActualCargoBack()
    {
        var (_, world, route, hero, rice) = Border();
        City source = world.CityAt(route.A)!;
        City target = world.CityAt(route.B)!;
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        explorer.Regions[route.B] = RegionKnowledge.Unknown;
        Assert.Null(world.QuoteFrontierReliefWagon(hero, route.B));
        explorer.Regions[route.B] = RegionKnowledge.Known;
        FrontierReliefWagonQuote quote = Assert.IsType<FrontierReliefWagonQuote>(world.QuoteFrontierReliefWagon(hero, route.B));
        int purse = hero.Silver;

        target.Peril = 2;
        Send(world, hero, quote);
        Assert.DoesNotContain(world.Passers, passer => world.PasserKindOf(passer).Role == "relief");
        Assert.Equal(purse, hero.Silver);
        Assert.Equal(30_000, source.Stock[rice]);
        target.Peril = 0;

        Send(world, hero, Assert.IsType<FrontierReliefWagonQuote>(world.QuoteFrontierReliefWagon(hero, route.B)));
        Passer wagon = Assert.Single(world.Passers, passer => world.PasserKindOf(passer).Role == "relief");
        wagon.Arrive = world.Tick;
        target.Peril = 2;
        Arrive(world);
        Assert.Null(world.PasserById(wagon.Id));
        Assert.Equal(30_000, source.Stock[rice]);
        Assert.Equal(0, target.Stock[rice]);
        CampaignEvent returned = Assert.Single(world.Events, e => e.Kind == CampaignEventKind.MarketCargoPosted && e.Value == wagon.Id);
        Assert.Equal(0, returned.Amount);
        Assert.Equal(hero.Id, returned.CharacterA);
        Assert.Null(returned.ReliefImpact);
        Assert.Null(world.ExplorerOf(hero.Id)!.LatestMarketReport(route.B));
        Assert.Equal(new FrontierReliefCargo(route.A, rice), returned.ReliefCargo);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnUnloadedWagonRefreshesPeacefulReliefUntilTheMarketCanFeedReturnees(bool letReportExpire)
    {
        var (setup, world, route, hero, rice) = Border();
        world.SetStance(0, 1, Stance.Peace);
        Explorer explorer = world.ExplorerOf(hero.Id)!;
        JournalEntry first = new(world.Day, JournalKind.MarketShortageReport, route.B, -1, 0);
        explorer.AppendJournal(first);
        Send(world, hero, Assert.IsType<FrontierReliefWagonQuote>(world.QuoteFrontierReliefWagon(hero, route.B, 4)));
        Passer wagon = Assert.Single(world.Passers, passer => world.PasserKindOf(passer).Role == "relief");
        var tick = typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!;
        int postingDay = world.Day + CampaignWorld.FoodReportFreshDays + 1;
        tick.SetValue(world, postingDay * CampaignWorld.TicksPerDay);
        Assert.False(world.HasFreshFoodReport(hero, route.B));

        wagon.Arrive = world.Tick;
        Arrive(world);
        MarketFoodStatus food = world.MarketFoodAt(route.B);
        Assert.Equal(40, food.Coverage);
        Assert.False(food.InCrisis);
        Assert.False(food.HasRoomToFeedReturnees);
        var followUp = new JournalEntry(postingDay, JournalKind.ReliefNeedsFollowUp, route.B, -1, 40);
        Assert.Equal(followUp, explorer.LatestMarketReport(route.B));

        var save = new SimWriter();
        world.Save(save);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(save.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        hero = restored.CharacterById(hero.Id)!;
        Assert.Equal(followUp, restored.ExplorerOf(hero.Id)!.LatestMarketReport(route.B));

        if (letReportExpire)
        {
            tick.SetValue(restored, (postingDay + CampaignWorld.FoodReportFreshDays + 1) * CampaignWorld.TicksPerDay);
            Assert.False(restored.HasFreshFoodReport(hero, route.B));
            Assert.Null(restored.QuoteFrontierReliefWagon(hero, route.B));
            return;
        }

        var maximum = Assert.IsType<FrontierReliefWagonQuote>(restored.QuoteFrontierReliefWagon(hero, route.B));
        int units = Assert.IsType<int>(restored.FrontierReliefRecoveryLoad(maximum));
        Assert.Equal(4, units);
        Send(restored, hero, Assert.IsType<FrontierReliefWagonQuote>(restored.QuoteFrontierReliefWagon(hero, route.B, units)));
        wagon = Assert.Single(restored.Passers, passer => restored.PasserKindOf(passer).Role == "relief");
        wagon.Arrive = restored.Tick;
        Arrive(restored);
        Assert.Equal(new JournalEntry(restored.Day, JournalKind.ReliefMarketRecovered, route.B, -1, 80),
            restored.ExplorerOf(hero.Id)!.LatestMarketReport(route.B));
        Assert.True(restored.MarketFoodAt(route.B).HasRoomToFeedReturnees);
        Assert.False(restored.HasFreshFoodReport(hero, route.B));
        restored.CityAt(route.B)!.Stock[rice] = 0;
        Assert.Null(restored.QuoteFrontierReliefWagon(hero, route.B));
    }

    [Fact]
    public void APlunderedWagonReportsTheSponsorsLostFoodWithoutAMarketImpact()
    {
        var (_, world, route, hero, rice) = Border();
        Send(world, hero, Assert.IsType<FrontierReliefWagonQuote>(world.QuoteFrontierReliefWagon(hero, route.B, 8)));
        Passer wagon = Assert.Single(world.Passers, passer => world.PasserKindOf(passer).Role == "relief");
        wagon.Arrive = world.Tick;
        world.Ways[wagon.Way].Camp = CampaignWorld.MaxCamp;
        // A low deterministic road roll makes the unescorted convoy lose its load.
        typeof(CampaignWorld).GetField("_roadRandom", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(world, DeterministicRandom.FromState(new RandomState(1, 1, 1, 1)));
        Arrive(world);

        CampaignEvent receipt = Assert.Single(world.Events,
            item => item.Kind == CampaignEventKind.MarketCargoPosted && item.Value == wagon.Id);
        Assert.Equal(-8, receipt.Amount);
        Assert.Equal(hero.Id, receipt.CharacterA);
        Assert.Equal(new FrontierReliefCargo(route.A, rice), receipt.ReliefCargo);
        Assert.Null(receipt.ReliefImpact);
        Assert.Equal(0, world.CityAt(route.B)!.Stock[rice]);
        Assert.Null(world.ExplorerOf(hero.Id)!.LatestMarketReport(route.B));
        Assert.Equal(22_000, world.CityAt(route.A)!.Stock[rice]);
        Assert.Equal(0, world.GratitudeOf(hero.Id, route.B));
    }

    [Theory]
    [InlineData(20_000, 2_000, 10, 50, false)]
    [InlineData(10_000, 1_000, 10, 90, true)]
    [InlineData(10_000, 8_000, 80, 100, false)]
    public void ReliefReceiptsDistinguishDispatchProjectionsFromConditionsAtUnloading(
        int demand, int stock, int before, int after, bool restored)
    {
        var (setup, world, route, hero, rice) = Border();
        var quote = Assert.IsType<FrontierReliefWagonQuote>(world.QuoteFrontierReliefWagon(hero, route.B, 8));
        Send(world, hero, quote);
        CampaignEvent dispatch = Assert.Single(world.Events, item => item.Kind == CampaignEventKind.FrontierReliefDispatched);
        Assert.Equal(hero.Id, dispatch.CharacterA);
        Assert.Equal(8, dispatch.Amount);
        Assert.Equal(80, dispatch.People);
        Assert.Null(dispatch.ReliefImpact);

        var save = new SimWriter();
        world.Save(save);
        world = CampaignWorld.Create(setup);
        world.Load(new SimReader(save.WrittenMemory));
        City target = world.CityAt(route.B)!;
        target.Desired[rice] = demand;
        target.Stock[rice] = stock;
        Passer wagon = world.PasserById(dispatch.Value)!;
        wagon.Arrive = world.Tick;
        Arrive(world);

        CampaignEvent receipt = Assert.Single(world.Events,
            item => item.Kind == CampaignEventKind.MarketCargoPosted && item.Value == wagon.Id);
        Assert.Equal(hero.Id, receipt.CharacterA);
        Assert.Equal(dispatch.ReliefCargo, receipt.ReliefCargo);
        Assert.Equal(dispatch.Amount, receipt.Amount);
        Assert.Equal(new FrontierReliefImpact(before, after, restored, restored ? 3 : 0), receipt.ReliefImpact);

        target.Stock[rice] = 0;
        Assert.Equal(after, receipt.ReliefImpact!.Value.After);
    }

    [Theory]
    [InlineData(8, false, false, true)]
    [InlineData(8, false, true, true)]
    [InlineData(8, false, false, false)]
    [InlineData(8, true, false, true)]
    [InlineData(7, false, false, true)]
    public void ReliefRecognitionFollowsTheActualDeliveryAndSurvivesASave(
        int units, bool turnedBack, bool sponsorEscorts, bool hasEscort)
    {
        var (setup, world, route, sponsor, _) = Border();
        Character escort = sponsorEscorts ? sponsor : world.People.First(person =>
            person.Post == CharacterPost.Drifter && person.Id != sponsor.Id && world.MayTravel(person));
        int sponsorId = sponsor.Id;
        int escortId = escort.Id;
        int destination = route.B;
        Character witness = world.People.First(person => person.Id != sponsorId && person.Id != escortId
            && world.MayTravel(person) && !world.IsAsleep(person) && world.SoulOf(person.Id) is not null);
        witness.Region = destination;
        witness.TravelTo = -1;
        Send(world, sponsor, Assert.IsType<FrontierReliefWagonQuote>(world.QuoteFrontierReliefWagon(sponsor, destination, units)));
        Passer wagon = Assert.Single(world.Passers, passer => world.PasserKindOf(passer).Role == "relief");
        Assert.Equal(sponsorId, wagon.ReliefSponsor);
        Assert.Equal(0, world.GratitudeOf(sponsorId, destination));
        Assert.DoesNotContain(world.Events, item => item.Kind == CampaignEventKind.SponsoredReliefRecognized);
        if (hasEscort)
        {
            // The shipping tests separately exercise joining, travelling, and arriving with the wagon.
            wagon.Escort = escortId;
            escort.TravelTo = -1;
            escort.Region = destination;
        }

        var saved = new SimWriter();
        world.Save(saved);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(saved.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Passer shipment = restored.PasserById(wagon.Id)!;
        Assert.Equal(sponsorId, shipment.ReliefSponsor);
        if (turnedBack)
        {
            restored.CityAt(destination)!.Peril = 2;
        }

        shipment.Arrive = restored.Tick;
        Arrive(restored);
        bool recovered = units >= 8 && !turnedBack;
        Assert.Equal(recovered, restored.MarketFoodAt(destination).HasRoomToFeedReturnees);
        Assert.Equal(turnedBack ? 0 : sponsorEscorts ? 6 : recovered ? 3 : 0, restored.GratitudeOf(sponsorId, destination));
        if (hasEscort && !sponsorEscorts)
        {
            Assert.Equal(turnedBack ? 0 : 6, restored.GratitudeOf(escortId, destination));
        }

        CampaignEvent[] receipts = restored.Events.Where(item => item.Kind == CampaignEventKind.SponsoredReliefRecognized).ToArray();
        if (!recovered)
        {
            Assert.Empty(receipts);
            Assert.DoesNotContain(restored.People, person => restored.RecentMarketReliefWitness(person.Id, destination).HasValue);
            return;
        }

        CampaignEvent receipt = Assert.Single(receipts);
        Assert.Equal(sponsorId, receipt.CharacterA);
        Assert.Equal(sponsorEscorts ? 0 : 3, receipt.Amount);
        Assert.Equal(MemoryKind.WitnessedSponsoredRelief,
            restored.RecentMarketReliefWitness(receipt.CharacterB, destination, sponsorId)?.Kind);
        if (hasEscort && !sponsorEscorts)
        {
            Assert.Equal(MemoryKind.WitnessedEscortedRelief,
                restored.RecentMarketReliefWitness(receipt.CharacterB, destination, escortId)?.Kind);
        }

        saved = new SimWriter();
        restored.Save(saved);
        world = CampaignWorld.Create(setup);
        world.Load(new SimReader(saved.WrittenMemory));
        Assert.Equal(Hash(restored), Hash(world));
        Assert.Equal(MemoryKind.WitnessedSponsoredRelief,
            world.RecentMarketReliefWitness(receipt.CharacterB, destination, sponsorId)?.Kind);
        Assert.Equal(restored.RecentMarketReliefWitness(receipt.CharacterB, destination, escortId),
            world.RecentMarketReliefWitness(receipt.CharacterB, destination, escortId));
    }

    [Fact]
    public void APartialReliefShipmentChargesAndMovesOnlyTheChosenLoads()
    {
        var (_, world, route, hero, rice) = Border();
        City origin = world.CityAt(route.A)!;
        origin.Price[rice] = 400;
        FrontierReliefWagonQuote full = Assert.IsType<FrontierReliefWagonQuote>(world.QuoteFrontierReliefWagon(hero, route.B));
        FrontierReliefWagonQuote half = Assert.IsType<FrontierReliefWagonQuote>(
            world.QuoteFrontierReliefWagon(hero, route.B, full.Units / 2));
        Assert.Equal(full.Commodity, half.Commodity);
        Assert.Equal(5, half.Units);
        Assert.Equal(50, world.FrontierReliefCoverage(half));
        Assert.True(half.Silver < full.Silver);
        Assert.Null(world.QuoteFrontierReliefWagon(hero, route.B, 0));
        Assert.Null(world.QuoteFrontierReliefWagon(hero, route.B, full.Units + 1));

        int purse = hero.Silver;
        Send(world, hero, half);
        Passer wagon = Assert.Single(world.Passers, passer => world.PasserKindOf(passer).Role == "relief");
        Assert.Equal(5, wagon.Units);
        Assert.Equal(25_000, origin.Stock[rice]);
        Assert.Equal(purse - half.Silver, hero.Silver);

        wagon.Arrive = world.Tick;
        Arrive(world);
        Assert.Equal(5_000, world.CityAt(route.B)!.Stock[rice]);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.MarketCargoPosted && e.Value == wagon.Id && e.Amount == 5);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnEscortCanLeaveTownWithTheWagonAndTheWagonWaitsThroughACamp(bool turnBack)
    {
        var (setup, world, route, hero, rice) = Border();
        Send(world, hero, Assert.IsType<FrontierReliefWagonQuote>(world.QuoteFrontierReliefWagon(hero, route.B)));
        Passer wagon = Assert.Single(world.Passers, item => world.PasserKindOf(item).Role == "relief");
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        int purse = hero.Silver;
        ReliefEscortDeparture offer = Assert.IsType<ReliefEscortDeparture>(world.QuoteReliefEscortDeparture(hero, wagon.Id));
        var join = new TravelCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, Region = route.B, ReliefEscort = offer };
        world.Advance([join with { ReliefEscort = offer with { WagonArrival = offer.WagonArrival + 1 } }]);
        Assert.Equal(-1, hero.TravelTo);
        Assert.Equal(-1, wagon.Escort);
        Assert.Equal(purse, hero.Silver);

        offer = Assert.IsType<ReliefEscortDeparture>(world.QuoteReliefEscortDeparture(hero, wagon.Id));
        world.Advance([join with { Tick = world.Tick, ReliefEscort = offer }]);
        Assert.Equal((route.B, hero.Id, hero.ArriveTick), (hero.TravelTo, wagon.Escort, wagon.Arrive));
        Assert.Equal(purse - offer.Road.RationSilver - offer.Road.GateSilver, hero.Silver);
        Assert.True(Assert.Single(world.ActiveRoadEscorts(hero)).Relief);
        Assert.Contains(world.Events, item => item.Kind == CampaignEventKind.PasserMet && item.Value == wagon.Id);

        // Cover enough distance to see a halt rather than integer rounding at the origin.
        for (int i = 0; i < 20; i++)
            world.Advance([]);
        int arrival = wagon.Arrive;
        int progress = world.PasserProgress(wagon);
        world.Advance([new HaltOnWayCommand { Tick = world.Tick, PlayerId = player, Sequence = 0 }]);
        for (int i = 0; i < 16; i++)
            world.Advance([]);
        Assert.Equal(arrival + 17, wagon.Arrive);
        Assert.Equal(hero.ArriveTick, wagon.Arrive);
        Assert.Equal(progress, world.PasserProgress(wagon));

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        hero = restored.CharacterById(hero.Id)!;
        wagon = restored.PasserById(wagon.Id)!;
        Assert.Equal(hero.ArriveTick, wagon.Arrive);
        Assert.Equal(progress, restored.PasserProgress(wagon));

        if (turnBack)
        {
            int continuesAt = wagon.Arrive;
            restored.Advance([new TravelCommand { Tick = restored.Tick, PlayerId = player, Sequence = 0, Region = route.A }]);
            Assert.Equal(-1, wagon.Escort);
            Assert.Equal(continuesAt, wagon.Arrive);
            Assert.Contains(restored.Events, item => item.Kind == CampaignEventKind.ReliefEscortLost && item.Value == wagon.Id);
            Assert.Empty(restored.ActiveRoadEscorts(hero));
            return;
        }

        restored.Advance([new HaltOnWayCommand { Tick = restored.Tick, PlayerId = player, Sequence = 0, Halt = false }]);
        hero.ArriveTick = wagon.Arrive = restored.Tick;
        Arrive(restored);
        Assert.Equal(10_000, restored.CityAt(route.B)!.Stock[rice]);
        Assert.Contains(restored.Events, item => item.Kind == CampaignEventKind.EscortPaid && item.CharacterA == hero.Id);
        Assert.Equal(6, restored.GratitudeOf(hero.Id, route.B));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheEscortEarnsLocalThanksOnlyWhenTheFoodIsDelivered(bool sieged)
    {
        var (setup, world, route, hero, rice) = Border();
        Send(world, hero, Assert.IsType<FrontierReliefWagonQuote>(world.QuoteFrontierReliefWagon(hero, route.B)));
        Passer wagon = Assert.Single(world.Passers, passer => world.PasserKindOf(passer).Role == "relief");
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        world.Advance(new SimCommand[]
        {
            new TravelCommand { Tick = world.Tick, PlayerId = player, Sequence = world.Tick, Region = route.B },
        });
        Assert.Null(world.PasserObstacle(hero, wagon.Id, PasserAct.Escort));
        int fare = wagon.Silver;
        Assert.Equal(fare, world.ForecastEscortPay(wagon));

        world.Advance(new SimCommand[]
        {
            new MeetPasserCommand { Tick = world.Tick, PlayerId = player, Sequence = world.Tick, Passer = wagon.Id, Act = PasserAct.Escort },
        });
        Assert.Equal(hero.Id, wagon.Escort);
        Assert.Equal(0, world.GratitudeOf(hero.Id, route.B));

        var saved = new SimWriter();
        world.Save(saved);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(saved.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));

        foreach (CampaignWorld fork in new[] { world, restored })
        {
            Passer shipment = fork.PasserById(wagon.Id)!;
            Character escort = fork.CharacterById(hero.Id)!;
            int purse = escort.Silver;
            escort.Region = route.B;
            escort.TravelTo = -1;
            shipment.Arrive = fork.Tick;
            fork.CityAt(route.B)!.Peril = sieged ? 2 : 0;
            Arrive(fork);
            Assert.Equal(sieged ? 0 : 6, fork.GratitudeOf(escort.Id, route.B));
            Assert.Equal(purse + (sieged ? 0 : fare), escort.Silver);
            Assert.Equal(sieged ? 0 : 10_000, fork.CityAt(route.B)!.Stock[rice]);
            CampaignEvent[] wages = fork.Events.Where(item => item.Kind == CampaignEventKind.EscortPaid
                && item.Value == wagon.Id).ToArray();
            if (sieged)
            {
                Assert.Empty(wages);
            }
            else
            {
                CampaignEvent paid = Assert.Single(wages);
                Assert.Equal(new FrontierReliefCargo(route.A, rice), paid.ReliefCargo);
                Assert.Equal(escort.Id, paid.CharacterA);
            }
        }
        Assert.Equal(Hash(world), Hash(restored));
    }

    private static (CampaignSetup Setup, CampaignWorld World, TradeRoute Route, Character Hero, int Rice) Border(ulong seed = 211)
    {
        var setup = CampaignSetup.BorderWar(Content.Value, seed, ContentId.Parse("core:culture/hanmoe"),
            ContentId.Parse("core:culture/cheonwon"));
        CampaignWorld world = CampaignWorld.Create(setup);
        TradeRoute route = world.TradeRoutes.First(route => !route.BySea && world.WayBetween(route.A, route.B) >= 0);
        Character hero = world.People.First(world.MayTravel);
        hero.Region = route.A;
        hero.Silver = 100;
        world.Advance(new SimCommand[]
        {
            new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id },
        });
        world.ExplorerOf(hero.Id)!.Regions[route.B] = RegionKnowledge.Known;
        int rice = world.CommodityIndexOf(ContentId.Parse("core:commodity/rice"));
        Stock(world.CityAt(route.A)!, rice, 30_000);
        Stock(world.CityAt(route.B)!, rice, 0);
        world.Regions[route.A].Owner = 0;
        world.Regions[route.B].Owner = 1;
        world.SetStance(0, 1, Stance.War);
        world.Ways[world.WayBetween(route.A, route.B)].Camp = 0;
        return (setup, world, route, hero, rice);
    }

    private static void Stock(City city, int rice, long stock)
    {
        city.Peril = 0;
        Array.Clear(city.Stock);
        Array.Clear(city.Desired);
        city.Stock[rice] = stock;
        city.Desired[rice] = 10_000;
    }

    private static void Send(CampaignWorld world, Character hero, FrontierReliefWagonQuote offer) =>
        world.Advance(new SimCommand[]
        {
            new SendFrontierReliefWagonCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = world.Tick, Offer = offer },
        });

    private static void Arrive(CampaignWorld world) =>
        typeof(CampaignWorld).GetMethod("ArrivePassers", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(world, null);

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
