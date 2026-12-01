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
    public void TheForecastChecksWhetherMoreProfitableGoodsFillTheSameCarts()
    {
        var fixture = Setup(importPrice: 117, rate: 0);
        var rules = new CityRules(fixture.World);
        int ware = Enumerable.Range(0, fixture.World.CommodityList.Count)
            .First(c => rules.Kind[c] != (int)CommodityKind.Staple);
        fixture.Target.Stock[ware] = 100_000_000;
        fixture.Source.Stock[ware] = 0;
        fixture.Target.Desired[ware] = fixture.Source.Desired[ware] = 100_000_000;
        fixture.Target.Price[ware] = 100;
        fixture.Source.Price[ware] = 10_000;

        Assert.Equal(0, fixture.World.EmergencyStapleImports(fixture.Target, new[] { fixture.Grain }, rules));
        Assert.False(fixture.World.TollBlocksFoodSupply(0, fixture.Way, 1));
        Trade(fixture.World);
        Assert.True(fixture.Source.Stock[ware] > 0);
        Assert.Equal(0, fixture.Target.Stock[fixture.Grain]);
    }

    [Fact]
    public void ARemoteRoadCanCarryGrainInItsNextBatchEvenWithAFullyBookedDay()
    {
        var fixture = Setup(importPrice: 117, rate: 1);
        var rules = new CityRules(fixture.World);
        int ware = Enumerable.Range(0, fixture.World.CommodityList.Count)
            .First(c => rules.Kind[c] != (int)CommodityKind.Staple);
        long room = DailyRoom(fixture.World, fixture.Route);
        fixture.Target.Stock[ware] = room * 2;
        fixture.Source.Stock[ware] = 0;
        fixture.Target.Desired[ware] = fixture.Source.Desired[ware] = room;
        fixture.Target.Price[ware] = 100;
        fixture.Source.Price[ware] = 10_000;

        int index = fixture.World.TradeRoutes.ToList().IndexOf(fixture.Route);
        int period = CampaignWorld.CityStride;
        int day = period + (period - index % period) % period;
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(fixture.World, day * CampaignWorld.TicksPerDay);
        foreach (TradeRoute route in fixture.World.TradeRoutes)
        {
            route.LastDay = day;
        }
        fixture.Route.LastDay = day - period;

        Assert.Equal(0, fixture.World.EmergencyStapleImports(fixture.Target, new[] { fixture.Grain }, rules));
        Assert.True(fixture.World.TollBlocksFoodSupply(0, fixture.Way, 1));

        Trade(fixture.World, attended: false);
        Assert.Equal(0, fixture.Target.Stock[fixture.Grain]);
        fixture.Way.Toll = 0;
        fixture.Way.TollBy = -1;
        fixture.Route.LastDay = day - period;
        fixture.Target.Stock[ware] = room * 2;
        fixture.Source.Stock[ware] = 0;
        Trade(fixture.World, attended: false);
        Assert.True(fixture.Target.Stock[fixture.Grain] > 0);
    }

    [Fact]
    public void NeighbouringRoutesDoNotBothReserveTheSameLuxuryOrders()
    {
        var fixture = Setup(importPrice: 125, rate: 0, twoSuppliers: true);
        TradeRoute second = fixture.World.TradeRoutes.First(r => !r.BySea && r != fixture.Route
            && (r.A == fixture.Target.Region || r.B == fixture.Target.Region));
        int region = second.A == fixture.Target.Region ? second.B : second.A;
        City supplier = fixture.World.CityAt(region)!;
        fixture.World.Regions[region].Owner = 1;
        supplier.Peril = 0;
        fixture.Source.Stock.CopyTo(supplier.Stock, 0);
        fixture.Source.Desired.CopyTo(supplier.Desired, 0);
        fixture.Source.Price.CopyTo(supplier.Price, 0);
        fixture.Source.Premium.CopyTo(supplier.Premium, 0);
        second.LastDay = fixture.World.Day - 1;

        var rules = new CityRules(fixture.World);
        int ware = Enumerable.Range(0, fixture.World.CommodityList.Count)
            .First(c => rules.Kind[c] != (int)CommodityKind.Staple);
        long luxuryOrders = Math.Max(DailyRoom(fixture.World, fixture.Route), DailyRoom(fixture.World, second));
        fixture.Target.Stock[ware] = 0;
        fixture.Target.Desired[ware] = luxuryOrders;
        fixture.Target.Price[ware] = 10_000;
        foreach (City source in new[] { fixture.Source, supplier })
        {
            source.Stock[ware] = luxuryOrders * 3;
            source.Price[ware] = 100;
        }

        long forecast = fixture.World.EmergencyStapleImports(fixture.Target, new[] { fixture.Grain }, rules);
        Assert.True(forecast > 0);
        Assert.Equal(0, fixture.Target.Stock[ware]);
        Trade(fixture.World);
        Assert.Equal(forecast, fixture.Target.Stock[fixture.Grain]);
        Assert.Equal(luxuryOrders, fixture.Target.Stock[ware]);
    }

    [Fact]
    public void ACourtLowOnSilverFindsTheHighestRateThatKeepsTheGrainComing()
    {
        var fixture = Setup(importPrice: 120, rate: 2);
        fixture.World.Factions[0].Silver = 20;
        typeof(SimWorld).GetProperty(nameof(SimWorld.Tick))!.SetValue(fixture.World,
            CampaignAi.CourtHour * CampaignWorld.TicksPerHour);
        Assert.True(fixture.World.TollBlocksFoodSupply(0, fixture.Way, 2));
        Assert.False(fixture.World.TollBlocksFoodSupply(0, fixture.Way, 1));

        var ai = new CampaignAi(0, 0);
        SetTollCommand relief = Assert.Single(ai.Think(fixture.World).OfType<SetTollCommand>(),
            command => command.Way == fixture.Index);
        Assert.Equal(1, relief.Rate);
        fixture.World.Advance(new SimCommand[] { relief });
        Assert.Equal(1, fixture.Way.Toll);
        Trade(fixture.World);
        Assert.True(fixture.Target.Stock[fixture.Grain] > 0);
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

    private static (CampaignWorld World, TradeRoute Route, Way Way, int Index, City Source, City Target, int Grain) Setup(int importPrice, int rate, int priceScale = 20, bool twoSuppliers = false)
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 3, Hanmoe, Cheonwon));
        TradeRoute route = world.TradeRoutes.First(r => !r.BySea && world.RouteOpen(r) && world.WayBetween(r.A, r.B) >= 0
            && (!twoSuppliers || world.TradeRoutes.Any(next => next != r && !next.BySea && (next.A == r.A || next.B == r.A))));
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

    private static long DailyRoom(CampaignWorld world, TradeRoute route) =>
        (world.RouteCapacity(route) + (world.HousesAt(route.A).Sum(house => house.Carts)
            + world.HousesAt(route.B).Sum(house => house.Carts)) * CampaignWorld.CartLoad) * 1000L;

    private static void Trade(CampaignWorld world, bool attended = true)
    {
        bool[] all = Enumerable.Repeat(attended, world.RegionCount).ToArray();
        typeof(CampaignWorld).GetMethod("TradeDaily", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(world, new object[] { all });
    }
}
