using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class MarketPackTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly CampaignSaveHeader Header = new(CampaignSetup.BorderWarScenario.Value, "core:culture/hanmoe",
        "core:culture/cheonwon", 3, -1, -1, Content.Value.Version, "Market delivery", "", "", 0);

    [Fact]
    public void OneLoadSurvivesAReloadAndReachesTheOrdinaryFoodCounterOnce()
    {
        var (world, hero, buyer, from, to, good) = Leave(guided: true);
        Assert.Null(world.RecentMarketPack(hero.Id, to));
        world = Reload(world, hero.Id, new SavedMarketLeg(from, to));
        hero = world.CharacterById(hero.Id)!;
        City source = world.CityAt(from)!, target = world.CityAt(to)!;
        long origin = source.Coffer, destination = target.Coffer;
        int price = world.PriceOf(source, good), silver = hero.Silver;
        hero.ArriveTick = world.Tick;
        world.Advance([]);
        var shipment = Assert.IsType<RoadLeg>(world.RecentMarketPack(hero.Id, to));
        Assert.Equal((good, buyer.Id, false), (shipment.MarketGood, shipment.MarketBuyer, shipment.MarketSold));
        Assert.NotEqual(buyer.Id, world.GateTravellerFor(hero)?.Person);
        Assert.Equal((origin + price, destination - price), (source.Coffer, target.Coffer));
        Assert.Equal((99_000L, 101_000L), (source.Stock[good], target.Stock[good]));
        Assert.Equal(silver, hero.Silver);

        var offer = Assert.IsType<MarketFoodPurchase>(world.MarketFoodPurchaseOf(hero, to, good));
        Assert.Equal(1, offer.Units);
        var order = new BuyMarketFoodCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 2, Offer = offer, Quantity = 1,
        };
        world.Advance([order, order with { Sequence = 3 }]);
        Assert.Equal(silver - offer.Cost(1), hero.Silver);
        Assert.Equal(100_000L, target.Stock[good]);
        Assert.Equal(1, world.WayfarerOf(hero.Id)!.Satchel[good]);
        Assert.Null(world.MarketFoodPurchaseOf(hero, to, good));
        Assert.True(Reload(world, hero.Id).RecentMarketPack(hero.Id, to)?.MarketSold);
    }

    [Theory]
    [InlineData("ordinary")]
    [InlineData("return")]
    [InlineData("refusal")]
    [InlineData("closed")]
    [InlineData("short")]
    public void OnlyAnAcceptedGuidedArrivalCanMoveStock(string reason)
    {
        var (world, hero, buyer, from, to, good) = Leave(guided: reason != "ordinary");
        City source = world.CityAt(from)!, target = world.CityAt(to)!;
        if (reason == "refusal") buyer.ChangeRelation(hero.Id, -200);
        if (reason == "closed") target.Peril = 2;
        if (reason == "short") source.Stock[good] = 0;
        var before = (source.Stock[good], target.Stock[good], source.Coffer, target.Coffer);
        if (reason == "return")
        {
            world.Advance([new TravelCommand
            {
                Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 2, Region = from,
            }]);
            Assert.Empty(world.RecentRoadLegs(hero.Id));
        }
        else
        {
            hero.ArriveTick = world.Tick;
            world.Advance([]);
            var leg = Assert.Single(world.RecentRoadLegs(hero.Id));
            Assert.Equal(reason == "ordinary" ? -1 : good, leg.MarketGood);
            Assert.Equal(-1, leg.MarketBuyer);
        }
        Assert.Equal(-1, hero.TravelTo);
        Assert.Null(world.RecentMarketPack(hero.Id, to));
        Assert.Equal(before, (source.Stock[good], target.Stock[good], source.Coffer, target.Coffer));
    }

    private static (CampaignWorld World, Character Hero, Character Buyer, int From, int To, int Good) Leave(bool guided)
    {
        var world = CampaignWorld.Create(CampaignSaveFile.SetupFor(Content.Value, Header));
        var road = world.TradeRoutes.First(r => !r.BySea && world.RouteOpen(r)
            && world.WayBetween(r.A, r.B) is >= 0 and var i && world.WildOf(world.Ways[i]) is { Sea: false, Tidal: false });
        int from = road.A, to = road.B;
        world.Ways[world.WayBetween(from, to)].Camp = 0;
        Character[] free = world.People.Where(world.MayTravel).ToArray();
        foreach (var person in free) person.Region = from;
        Character hero = free[0], buyer = free[1];
        buyer.Region = to;
        buyer.ChangeRelation(hero.Id, 100);
        hero.Silver = 120;
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = hero.Id }]);
        foreach (int region in new[] { from, to })
        {
            var city = world.CityAt(region)!;
            world.Regions[region].Owner = 0;
            city.Peril = city.Hard = 0;
            city.Coffer = 10_000;
            Array.Fill(city.Stock, 100_000L);
            Array.Fill(city.Desired, 100_000L);
            Array.Fill(city.Price, 100);
        }
        int good = world.MarketPackGood(from, to);
        Assert.True(good >= 0);
        world.Advance([new TravelCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 1, Region = to, MarketGuide = guided,
        }]);
        Assert.Equal(to, hero.TravelTo);
        Assert.Equal(100_000L, world.CityAt(from)!.Stock[good]);
        Assert.Equal(100_000L, world.CityAt(to)!.Stock[good]);
        return (world, hero, buyer, from, to, good);
    }

    private static CampaignWorld Reload(CampaignWorld world, int hero, SavedMarketLeg? guide = null)
    {
        var header = Header with { HeroId = hero, Tick = world.Tick };
        byte[] save = CampaignSaveFile.Write(header, new CampaignSaveExtras([], []) { MarketLeg = guide }, world);
        var (loaded, extras, restored, _) = CampaignSaveFile.Restore(Content.Value, save);
        Assert.Equal(49, loaded.Version);
        Assert.Equal(guide, extras.MarketLeg);
        Assert.Equal(save, CampaignSaveFile.Write(loaded, extras, restored));
        return restored;
    }
}
