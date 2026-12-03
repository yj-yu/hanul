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
        Assert.Equal(new FrontierReliefCargo(route.A, rice), returned.ReliefCargo);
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

    private static (CampaignSetup Setup, CampaignWorld World, TradeRoute Route, Character Hero, int Rice) Border()
    {
        var setup = CampaignSetup.BorderWar(Content.Value, 211, ContentId.Parse("core:culture/hanmoe"),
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
