using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignMarketCargoTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Fact]
    public void ACompletedShiftOpensTheDaylightShortcutBeforeTheTravellerPacksAMeal()
    {
        var setup = CampaignSetup.FromScenario(Content.Value, CampaignSetup.DefaultScenario, 0x722C_D854_D1E8_55F4UL);
        var world = CampaignWorld.Create(setup);
        int market = world.RegionIndexOf(ContentId.Parse("core:region/asashima"));
        int to = world.RegionIndexOf(ContentId.Parse("core:region/kurodake"));
        var hero = world.People.First(world.MayTravel);
        var partner = world.People.First(p => p != hero && world.MayTravel(p));
        hero.Region = partner.Region = market;
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        world.Advance([new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = hero.Id, Needs = true }]);
        var shift = Assert.IsType<MarketShiftQuote>(world.QuoteMarketShift(hero, partner));
        world.Advance([new DoActivityCommand
        {
            Tick = world.Tick, PlayerId = player, Sequence = 1, Activity = CampaignWorld.MarketShiftActivity, MarketShift = shift,
        }]);
        int end = world.LifeOf(hero.Id)!.BusyUntil;
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(world, end - 1);
        Assert.False(world.FoxWaitsAt(hero, to));
        world.Advance([]);
        Assert.True(world.FoxWaitsAt(hero, to));
        Assert.Null(world.QuoteFoxRoad(hero, to));
        Assert.Null(world.ForecastFoxCamp(hero, to));

        var sack = Assert.IsType<MarketSackMeal>(world.QuoteSackMeal(hero, market));
        world.Advance([new PackCommand { Tick = world.Tick, PlayerId = player, Sequence = 2, Sack = sack }]);
        var daily = world.DailyOf(hero.Id)!;
        daily.Fatigue = CampaignWorld.SleepyFatigue;
        var offer = Assert.IsType<FoxRoadOffer>(world.QuoteFoxRoad(hero, to));
        Assert.Equal((world.RideTicks(hero, market, to) + 1) / 2, offer.Road.TravelTicks);
        Assert.NotNull(world.ForecastRoadCamp(hero, to));
        Assert.Null(world.ForecastFoxCamp(hero, to));

        var ride = new TravelCommand { Tick = world.Tick, PlayerId = player, Sequence = 3, Region = to, FoxRoad = offer };
        world.Advance([ride, ride with { Sequence = 4 }]);
        Assert.True(world.OnFoxRoad(hero));
        Assert.Equal(offer.Road.Rations, daily.Rations);

        var writer = new SimWriter();
        world.Save(writer);
        var resumed = CampaignWorld.Create(setup);
        resumed.Load(new SimReader(writer.WrittenMemory));
        Assert.True(resumed.OnFoxRoad(resumed.CharacterById(hero.Id)!));
        Assert.Equal(daily.Rations, resumed.DailyOf(hero.Id)!.Rations);
    }

    [Theory]
    [InlineData(CampaignWorld.TicksPerHour, 1)]
    [InlineData(CampaignWorld.TicksPerDay, 2)]
    public void IncomingCargoStaysPendingUntilTheMidnightThatPostsIt(int arrived, int day)
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 3,
            ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"));
        CampaignWorld world = CampaignWorld.Create(setup);
        var simulation = new Simulation<CampaignWorld>(world);
        Way way = world.Ways.First(way => world.CityAt(way.A) is not null && world.CityAt(way.B) is not null);
        way.Camp = 0;
        int road = world.WayBetween(way.A, way.B);
        int trader = world.PasserList.ToList().FindIndex(def => def.Offers.Contains("trade"));
        int fish = world.CommodityIndexOf(ContentId.Parse("core:commodity/fish"));
        Assert.True(trader >= 0 && fish >= 0);
        var shipment = new Passer(99_000, trader, road, way.A, way.B)
        {
            Start = 1, Arrive = arrived, Goods = fish, Units = 3,
        };
        Assert.IsType<List<Passer>>(world.Passers).Add(shipment);
        int estimated = CampaignWorld.RoadPostingTick(shipment);
        Assert.Equal(day * CampaignWorld.TicksPerDay, estimated);

        while (world.Tick < estimated - 1)
        {
            simulation.Step();
        }

        if (arrived < estimated - 1)
        {
            Assert.False(world.OnTheRoad(shipment));
        }
        Assert.Contains(shipment, world.Passers);
        Assert.DoesNotContain(world.Events, Matches);

        way.Camp = 0;
        simulation.Step();

        Assert.Equal(estimated, world.Tick);
        Assert.DoesNotContain(shipment, world.Passers);
        CampaignEvent booked = Assert.Single(world.Events, Matches);
        Assert.Equal(3, booked.Amount);
        Assert.Equal(estimated - 1, booked.Tick);
        Assert.Equal(way.B, booked.Region);

        bool Matches(CampaignEvent item) => item.Kind == CampaignEventKind.MarketCargoPosted && item.Value == shipment.Id;
    }
}
