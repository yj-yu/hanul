using Hanul.Sim.Campaign;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignConsignmentWorksTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Stone = ContentId.Parse("core:ware/stone");

    [Fact]
    public void DeliveredStoneAdvancesTheExistingWorkLikeOrdinaryMarketStock()
    {
        var shipped = SetUp();
        var without = SetUp();
        var market = SetUp();
        Start(shipped);
        Arrive(shipped);
        Arrive(without);
        Arrive(market);

        CampaignWorld world = shipped.World;
        ManorConsignment sold = Assert.IsType<ManorConsignment>(world.ConsignmentOf(shipped.Source));
        Assert.Equal(ConsignmentStatus.Sold, sold.Status);
        Assert.Equal(5000L, shipped.City.Stock[shipped.Material]);
        Assert.Equal(0L, without.City.Stock[without.Material]);

        market.City.Stock[market.Material] += 5000;
        market.City.Carried[market.Material] += 5000;
        var seenAfterDelivery = world.CurrentCityWorkNeed(shipped.City.Region, shipped.Material);
        Assert.Equal(0L, seenAfterDelivery?.Shortage);
        Assert.Equal(1000L, seenAfterDelivery?.DaysRemaining);
        Assert.True(without.World.CurrentCityWorkNeed(without.City.Region, without.Material)?.Shortage > 0);

        Reckon(shipped);
        Reckon(without);
        Reckon(market);

        Assert.Equal(2, shipped.Workshop.Level);
        Assert.Equal(1, without.Workshop.Level);
        Assert.Equal(shipped.Workshop.Level, market.Workshop.Level);
        Assert.Equal(shipped.City.Stock[shipped.Material], market.City.Stock[market.Material]);
        Assert.InRange(shipped.City.Stock[shipped.Material], 1L, 4999L);
        Assert.Equal(shipped.City.Used[shipped.Material], market.City.Used[market.Material]);
        Assert.Equal(shipped.City.Moved[shipped.Material], market.City.Moved[market.Material]);
        Assert.Equal(0L, without.City.Used[without.Material]);
        Assert.Null(shipped.World.CurrentCityWorkNeed(shipped.City.Region, shipped.Material));
        Assert.Null(market.World.CurrentCityWorkNeed(market.City.Region, market.Material));
        Assert.Equal(750L, without.World.CurrentCityWorkNeed(without.City.Region, without.Material)?.DaysRemaining);

        CampaignEvent completed = Assert.Single(shipped.Rules.TakeEvents(shipped.City), IsCompletion);
        Assert.Equal(shipped.Workshop.Def, completed.Value);
        Assert.Equal((int)CityWorkKind.Level, completed.Amount);
        Assert.Single(market.Rules.TakeEvents(market.City), IsCompletion);
        Assert.DoesNotContain(without.Rules.TakeEvents(without.City), IsCompletion);

        Reckon(shipped);
        Assert.DoesNotContain(shipped.Rules.TakeEvents(shipped.City), IsCompletion);
    }

    [Theory]
    [InlineData(false, ConsignmentReturn.PriceBelowLimit)]
    [InlineData(true, ConsignmentReturn.RouteClosed)]
    public void FailedOrCapturedDeliveryDoesNotChangeTheWork(bool capture, ConsignmentReturn reason)
    {
        var fixture = SetUp();
        Start(fixture, minimum: fixture.World.SellPrice(fixture.Ware) * 2);
        Arrive(fixture, capture);
        ManorConsignment order = Assert.IsType<ManorConsignment>(fixture.World.ConsignmentOf(fixture.Source));
        Assert.Equal(ConsignmentStatus.Returning, order.Status);
        Assert.Equal(reason, order.Reason);
        Assert.Equal(0L, fixture.City.Stock[fixture.Material]);

        if (capture)
        {
            Assert.Empty(fixture.City.Projects);
            Assert.Null(fixture.World.CurrentCityWorkNeed(fixture.City.Region, fixture.Material));
        }

        Reckon(fixture);
        Assert.Equal(1, fixture.Workshop.Level);
        Assert.DoesNotContain(fixture.Rules.TakeEvents(fixture.City), IsCompletion);
    }

    [Fact]
    public void OnlyTheActualFirstWorkCanShowAMaterialNeed()
    {
        var fixture = SetUp();
        CampaignWorld world = fixture.World;
        City city = fixture.City;
        var first = Assert.Single(city.Projects);
        var need = Assert.IsType<CityWorkMaterialNeed>(world.CurrentCityWorkNeed(city.Region, fixture.Material));
        Assert.Equal(CityWorkKind.Level, need.Kind);
        Assert.Equal(fixture.Workshop.Def, need.Definition);
        Assert.Equal(2, need.WorkshopLevel);
        Assert.Equal(1000L, need.DaysRemaining);
        Assert.Equal(need.RequiredPerDay, need.Shortage);
        int ore = world.CommodityIndexOf(ContentId.Parse("core:commodity/ore"));
        Assert.Null(world.CurrentCityWorkNeed(city.Region, ore));

        city.Projects.Insert(0, new CityProject
        {
            Kind = CityWorkKind.Workshop,
            Def = world.WorkshopIndexOf(ContentId.Parse("core:workshop/barley_field")),
            Days = 1,
            DaysLeft = 1,
        });
        // When a different project consumes the same material, the answer still has to be the first project.
        var other = world.CurrentCityWorkNeed(city.Region, fixture.Material);
        Assert.True(other is null || other.Value.Kind == CityWorkKind.Workshop);
        Assert.Same(first, city.Projects[1]);
    }

    private static bool IsCompletion(CampaignEvent item) => item.Kind == CampaignEventKind.CityWorkDone;

    private sealed record WorkFixture(Simulation<CampaignWorld> Run, Manor Source, City City, CityRules Rules, CityWorkshop Workshop, int Ware,
        int Material, int Arrival)
    {
        public CampaignWorld World => Run.World;
    }

    private static WorkFixture SetUp()
    {
        var content = Content.Value;
        var world = CampaignWorld.Create(CampaignSetup.BorderWar(content, 87,
            ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon")));
        var run = new Simulation<CampaignWorld>(world);
        Manor source = world.ManorAt(world.CapitalOf(0))!;
        source.Steward = false;
        int market = world.EstateIndexOf(ContentId.Parse("core:estate/market"));
        var site = (from y in Enumerable.Range(0, Manor.GridHeight)
                    from x in Enumerable.Range(0, world.UsableWidth(source))
                    where world.FitObstacle(source, market, x, y) is null
                    select (X: x, Y: y)).First();
        var stall = new ManorBuilding(source.NextBuilding++, market, site.X, site.Y);
        source.Buildings.Add(stall);
        source.People.First(c => c.Job == CommonerJob.Worker).Work = stall.Id;

        int ware = world.WareIndexOf(Stone);
        int material = world.TownCommodityOf(ware);
        source.Stores[ware] = 10;
        ManorConsignmentQuote quote = world.ConsignmentQuotes(source, ware, 5).First(q => q.Open && q.Capacity >= 5
            && world.Regions[q.Destination].Owner == 0);
        City city = world.CityAt(quote.Destination)!;
        city.Coffer = 100_000;
        city.Steward = false;
        var rules = new CityRules(world);
        int smelter = world.WorkshopIndexOf(ContentId.Parse("core:workshop/smelter"));
        int target = city.Workshops.FindIndex(w => w.Def == smelter);
        Assert.True(target >= 0);
        CityWorkshop workshop = city.Workshops[target];
        workshop.Level = 1;
        foreach (CityWorkshop standing in city.Workshops)
        {
            if (rules.Outputs[standing.Def].Any(output => output.Commodity == material)
                || rules.Inputs[standing.Def].Any(input => input.Commodity == material))
            {
                standing.Level = 0;
            }
        }
        city.People[rules.BuildClass] = 800;
        city.Projects.Clear();
        Assert.Null(world.WorkObstacle(city, CityWorkKind.Level, -1, target));
        world.QueueWork(city, CityWorkKind.Level, -1, target);
        Assert.Single(city.Projects).DaysLeft = 1;
        city.Stock[material] = 0;
        return new WorkFixture(run, source, city, rules, workshop, ware, material, quote.ArrivalDay * CampaignWorld.TicksPerDay);
    }

    private static void Start(WorkFixture fixture, int minimum = 1)
    {
        fixture.Run.Submit(new DispatchManorConsignmentCommand
        {
            Tick = 0, PlayerId = 0, Sequence = 0, Manor = fixture.Source.Id, Ware = Stone,
            Destination = fixture.City.Region, Quantity = 5, MinimumUnitPrice = minimum,
        });
        fixture.Run.Advance();
        Assert.Equal(ConsignmentStatus.Outbound, fixture.World.ConsignmentOf(fixture.Source)?.Status);
    }

    private static void Arrive(WorkFixture fixture, bool capture = false)
    {
        CampaignWorld world = fixture.World;
        while (world.Tick < fixture.Arrival - 1)
        {
            fixture.Run.Advance();
        }
        City city = fixture.City;
        if (capture)
        {
            world.ForceCapture(city.Region, 1);
            Assert.Null(world.CurrentCityWorkNeed(city.Region, fixture.Material));
        }
        // Keep the market pass stable until the comparison can run the normal reckoning for all worlds.
        city.LastStepDay = world.Day;
        foreach (TradeRoute route in world.TradeRoutes)
        {
            route.LastDay = world.Day;
        }
        city.Stock[fixture.Material] = 0;
        city.Desired[fixture.Material] = 100_000;
        city.Price[fixture.Material] = 100;
        city.Peril = capture ? 2 : 0;
        world.CityAt(fixture.Source.Region)!.Peril = 0;
        fixture.Run.Advance();
    }

    private static void Reckon(WorkFixture fixture)
    {
        CampaignWorld world = fixture.World;
        City city = fixture.City;
        city.Steward = false;
        for (int c = 0; c < city.Stock.Length; c++)
        {
            if (c != fixture.Material)
            {
                city.Stock[c] = 500_000;
            }
        }
        var day = new CampaignWorld.CityDay(world.Day, world.Tick, world.DaysPerYear, 50, 0,
            world.Regions[city.Region].Owner, Attended: true, world.CurrentSeason?.Id);
        fixture.Rules.Reckon(city, 1, day, stockOnly: false);
    }
}
