using System.Reflection;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignCargoTollTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void AProfitableForeignShipmentPaysActualTollsAndDomesticGoodsRemainExempt()
    {
        var foreign = Setup(importPrice: 160, rate: 3);
        int treasury = foreign.World.Factions[0].Silver;
        long amountBefore = foreign.Target.Stock[foreign.Grain];
        Trade(foreign.World);
        Assert.True(foreign.Target.Stock[foreign.Grain] > amountBefore);
        Assert.True(foreign.Route.LastValue > 0);
        Assert.True(foreign.Way.TollTaken > 0);
        Assert.Equal(foreign.Way.TollTaken, foreign.World.Factions[0].Silver - treasury);

        var domestic = Setup(importPrice: 160, rate: 3);
        domestic.World.Regions[domestic.Source.Region].Owner = 0;
        treasury = domestic.World.Factions[0].Silver;
        Trade(domestic.World);
        Assert.True(domestic.Route.LastValue > 0);
        Assert.Equal(0, domestic.Way.TollTaken);
        Assert.Equal(treasury, domestic.World.Factions[0].Silver);
    }

    [Fact]
    public void WaivingAGateRestoresTheBorderlineGrainSupplyTheTownStewardSees()
    {
        var fixture = Setup(importPrice: 117, rate: 1);
        Assert.True(fixture.World.TollBlocksFoodSupply(0, fixture.Way, 1));
        Assert.Equal(0, fixture.World.EmergencyStapleImports(fixture.Target, new[] { fixture.Grain }, new CityRules(fixture.World)));
        int treasury = fixture.World.Factions[0].Silver;

        Trade(fixture.World);
        Assert.Equal(0, fixture.Route.LastValue);
        Assert.Equal(0, fixture.Way.TollTaken);
        Assert.Equal(treasury, fixture.World.Factions[0].Silver);

        // A rival quote with a tempting make cannot sell back out of an empty granary.
        fixture.Target.Premium[fixture.Grain] = 200;
        fixture.Way.Toll = 0;
        fixture.Way.TollBy = -1;
        fixture.Route.LastDay = fixture.World.Day - 1;
        Assert.True(fixture.World.EmergencyStapleImports(fixture.Target, new[] { fixture.Grain }, new CityRules(fixture.World)) > 0);
        Trade(fixture.World);
        Assert.True(fixture.Route.LastValue > 0);
        Assert.True(fixture.Target.Stock[fixture.Grain] > 0);
    }

    [Fact]
    public void TheCourtLowersTheGateOnlyForAnOpenEconomicallyRealFoodRoute()
    {
        var fixture = Setup(importPrice: 117, rate: 1);
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(fixture.World,
            CampaignAi.CourtHour * CampaignWorld.TicksPerHour);
        var ai = new CampaignAi(0, 0);
        var tolls = ai.Think(fixture.World).OfType<SetTollCommand>();
        Assert.Contains(tolls, entry => entry.Way == fixture.Index && entry.Rate == 0);

        fixture.Target.Peril = 2;
        Assert.False(fixture.World.TollBlocksFoodSupply(0, fixture.Way, 1));
        fixture.Target.Peril = 0;
        fixture.Source.Stock[fixture.Grain] = 0;
        Assert.False(fixture.World.TollBlocksFoodSupply(0, fixture.Way, 1));
    }

    [Fact]
    public void TheImportEstimateUsesTheSameDirectionAsActualArbitrage()
    {
        var fixture = Setup(importPrice: 117, rate: 0);
        fixture.Target.Stock[fixture.Grain] = 60_000;
        fixture.Source.Stock[fixture.Grain] = 90_000;
        fixture.Target.Premium[fixture.Grain] = 200;
        Assert.Equal(0, fixture.World.EmergencyStapleImports(fixture.Target, new[] { fixture.Grain }, new CityRules(fixture.World)));
        Assert.False(fixture.World.TollBlocksFoodSupply(0, fixture.Way, 1));
        Trade(fixture.World);
        Assert.True(fixture.Target.Stock[fixture.Grain] < 60_000);
    }

    [Fact]
    public void TinyCargoPaymentsAccumulateAcrossSaveAndReload()
    {
        var fixture = Setup(importPrice: 160, rate: 3, priceScale: 1);
        int initial = fixture.World.Factions[0].Silver;
        Trade(fixture.World);
        Assert.InRange(fixture.Way.CargoTollRemainder, (byte)1, (byte)99);
        Assert.Equal(0, fixture.Way.TollTaken);
        var writer = new SimWriter();
        fixture.World.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 3, Hanmoe, Cheonwon));
        restored.Load(new SimReader(writer.WrittenMemory));
        Way gate = restored.Ways[fixture.Index];
        Assert.Equal(fixture.Way.CargoTollRemainder, gate.CargoTollRemainder);

        for (int delivery = 0; delivery < 40 && gate.TollTaken == 0; delivery++)
        {
            restored.CityAt(fixture.Target.Region)!.Stock[fixture.Grain] = 0;
            restored.CityAt(fixture.Source.Region)!.Stock[fixture.Grain] = 250_000;
            restored.TradeRoutes.First(r => r.A == fixture.Route.A && r.B == fixture.Route.B && !r.BySea).LastDay = restored.Day - 1;
            Trade(restored);
        }

        Assert.True(gate.TollTaken > 0);
        Assert.Equal(initial + gate.TollTaken, restored.Factions[0].Silver);
    }

    private static (CampaignWorld World, TradeRoute Route, Way Way, int Index, City Source, City Target, int Grain) Setup(int importPrice, int rate, int priceScale = 20)
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 3, Hanmoe, Cheonwon));
        TradeRoute route = world.TradeRoutes.First(r => !r.BySea && world.RouteOpen(r) && world.WayBetween(r.A, r.B) >= 0);
        foreach (TradeRoute link in world.TradeRoutes)
        {
            link.LastDay = world.Day;
            world.CityAt(link.A)!.Peril = 2;
            world.CityAt(link.B)!.Peril = 2;
        }
        City target = world.CityAt(route.A)!;
        City source = world.CityAt(route.B)!;
        world.Regions[target.Region].Owner = 0;
        world.Regions[source.Region].Owner = 1;
        world.SetStance(0, 1, Stance.Peace);
        world.Factions[0].Silver = 1500;

        int i = world.WayBetween(route.A, route.B);
        Way way = world.Ways[i];
        way.Paved = true;
        way.Worn = 1000;
        way.TollBy = 0;
        way.Toll = rate;
        way.TollTaken = 0;
        route.LastDay = world.Day - 1;
        int grain = Enumerable.Range(0, world.CommodityList.Count).First(k => world.CommodityList[k].Id.Name == "rice");
        for (int k = 0; k < world.CommodityList.Count; k++)
        {
            target.Price[k] = 100;
            source.Price[k] = 100;
            target.Stock[k] = source.Stock[k] = 100_000;
            target.Desired[k] = source.Desired[k] = 100_000;
            target.Premium[k] = source.Premium[k] = 0;
        }

        target.Peril = 0;
        source.Peril = 0;
        target.Price[grain] = importPrice * priceScale;
        source.Price[grain] = 100 * priceScale;
        target.Stock[grain] = 0;
        source.Stock[grain] = 250_000;
        return (world, route, way, i, source, target, grain);
    }

    private static void Trade(CampaignWorld world)
    {
        bool[] all = Enumerable.Repeat(true, world.RegionCount).ToArray();
        typeof(CampaignWorld).GetMethod("TradeDaily", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(world, new object[] { all });
    }
}
