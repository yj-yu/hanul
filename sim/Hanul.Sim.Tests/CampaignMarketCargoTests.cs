using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignMarketCargoTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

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
        int estimated = CampaignWorld.MarketPostingTick(shipment);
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
