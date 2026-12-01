using Hanul.Sim.Campaign;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignConsignmentTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Timber = ContentId.Parse("core:ware/wood");

    private static CampaignWorld NewWorld() => CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 87,
        ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon")));

    private static (Simulation<CampaignWorld> Run, Manor Manor, int Ware, ManorConsignmentQuote Quote) SetUp()
    {
        CampaignWorld world = NewWorld();
        var run = new Simulation<CampaignWorld>(world);
        Manor manor = world.ManorAt(world.CapitalOf(0))!;
        manor.Steward = false;
        int estate = world.EstateIndexOf(ContentId.Parse("core:estate/market"));
        var spot = (from y in Enumerable.Range(0, Manor.GridHeight)
                          from x in Enumerable.Range(0, world.UsableWidth(manor))
                          where world.FitObstacle(manor, estate, x, y) is null
                          select (X: x, Y: y)).First();
        var market = new ManorBuilding(manor.NextBuilding++, estate, spot.X, spot.Y);
        manor.Buildings.Add(market);
        Commoner worker = manor.People.First(c => c.Job == CommonerJob.Worker);
        worker.Work = market.Id;
        int ware = world.WareIndexOf(Timber);
        manor.Stores[ware] = 28;
        ManorConsignmentQuote quote = world.ConsignmentQuotes(manor, ware, 5).First(route => route.Open && route.Capacity >= 5);
        Assert.True(world.MayManage(0, manor));
        Assert.Null(world.ConsignmentObstacle(manor, ware, quote.Destination, 5, 1));
        return (run, manor, ware, quote);
    }

    private static DispatchManorConsignmentCommand Order(CampaignWorld world, Manor manor, int destination, int minimum, int sequence, int player = 0) =>
        new()
        {
            Tick = world.Tick, PlayerId = player, Sequence = sequence, Manor = manor.Id, Ware = Timber,
            Destination = destination, Quantity = 5, MinimumUnitPrice = minimum,
        };

    private static CollectManorConsignmentCommand Collect(CampaignWorld world, Manor manor, int sequence) =>
        new() { Tick = world.Tick, PlayerId = 0, Sequence = sequence, Manor = manor.Id };

    private static void Reach(Simulation<CampaignWorld> run, int tick)
    {
        while (run.World.Tick < tick)
        {
            run.Advance();
        }
    }

    private static byte[] Save(CampaignWorld world)
    {
        var writer = new SimWriter();
        world.Save(writer);
        return writer.ToArray();
    }

    private static Simulation<CampaignWorld> Load(byte[] snapshot)
    {
        CampaignWorld world = NewWorld();
        var reader = new SimReader(snapshot);
        world.Load(reader);
        Assert.True(reader.EndOfData);
        return new Simulation<CampaignWorld>(world);
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        world.WriteHash(hasher);
        return hasher.Finish();
    }

    [Fact]
    public void ConsignmentWithoutOrdersUsesTheOriginalSnapshotShapeAndReplaysIdentically()
    {
        var (run, manor, _, _) = SetUp();
        byte[] oldShape = Save(run.World);
        var copy = Load(oldShape);
        Assert.Null(copy.World.ConsignmentOf(copy.World.ManorById(manor.Id)!));
        Assert.Equal(oldShape, Save(copy.World));
        Assert.Equal(Hash(run.World), Hash(copy.World));
        Reach(run, CampaignWorld.TicksPerDay * 4);
        Reach(copy, CampaignWorld.TicksPerDay * 4);
        Assert.Equal(Hash(run.World), Hash(copy.World));
    }

    [Fact]
    public void ChildhoodAndAnOutboundConsignmentCanBeSavedAndLoadedTogether()
    {
        var (run, manor, _, quote) = SetUp();
        CampaignWorld world = run.World;
        var rulers = Enumerable.Range(0, world.Factions.Count).Select(faction => world.RulerOf(faction)!).ToArray();
        var child = world.People.First(person => world.ChildhoodStageOf(person) == 0
            && rulers.Any(parent => person.Father == parent.Id || person.Mother == parent.Id));
        var protector = rulers.First(parent => child.Father == parent.Id || child.Mother == parent.Id);
        int region = world.CapitalOf(protector.Faction);
        protector.Region = region;
        child.Region = region;
        world.Factions[protector.Faction].Silver = 5000;
        List<Hardship> hardships = Assert.IsType<List<Hardship>>(world.Hardships);
        int famine = Enumerable.Range(0, world.HardshipList.Count).First(i => world.HardshipList[i].Id.Name == "famine");
        hardships.RemoveAll(h => h.Region == region);
        hardships.Add(new Hardship(famine, region, world.Day, world.Day + 50));
        run.Submit(new ReliefCommand { Tick = world.Tick, PlayerId = protector.Faction, Sequence = 0, Region = region });
        run.Advance();
        ChildhoodEpisode memory = Assert.Single(world.ChildhoodOf(child.Id));
        byte[] childhoodOnly = Save(world);
        Simulation<CampaignWorld> childhoodCopy = Load(childhoodOnly);
        Assert.Equal(memory, Assert.Single(childhoodCopy.World.ChildhoodOf(child.Id)));
        Assert.Null(childhoodCopy.World.ConsignmentOf(childhoodCopy.World.ManorById(manor.Id)!));
        Assert.Equal(childhoodOnly, Save(childhoodCopy.World));

        run.Submit(Order(world, manor, quote.Destination, 1, 1));
        run.Advance();
        ManorConsignment shipment = Assert.IsType<ManorConsignment>(world.ConsignmentOf(manor));
        byte[] combined = Save(world);
        Simulation<CampaignWorld> restored = Load(combined);
        Assert.Equal(memory, Assert.Single(restored.World.ChildhoodOf(child.Id)));
        Assert.Equal(shipment, restored.World.ConsignmentOf(restored.World.ManorById(manor.Id)!));
        Assert.Equal(Hash(world), Hash(restored.World));
        Assert.Equal(combined, Save(restored.World));
        Assert.Throws<InvalidDataException>(() => Load(combined.Append((byte)0xFF).ToArray()));
    }

    [Fact]
    public void ConsignmentSellsAtTheArrivalPriceOnceAndDeterministicallyResumesAnOutboundLot()
    {
        var (run, manor, ware, quote) = SetUp();
        CampaignWorld world = run.World;
        var (reject, rejectManor, _, _) = SetUp();
        int highFloor = world.SellPrice(ware) * 2;
        int silver = world.PurseOf(manor);
        int initial = manor.Stores[ware];
        run.Submit(Order(world, manor, quote.Destination, 1, 0, player: 1));
        run.Advance();
        Assert.Null(world.ConsignmentOf(manor));
        Assert.Equal(initial, manor.Stores[ware]);

        Reach(reject, world.Tick);
        run.Submit(Order(world, manor, quote.Destination, 1, 0));
        run.Submit(Order(world, manor, quote.Destination, 1, 1));
        reject.Submit(Order(reject.World, rejectManor, quote.Destination, highFloor, 0));
        run.Advance();
        reject.Advance();
        ManorConsignment outbound = Assert.IsType<ManorConsignment>(world.ConsignmentOf(manor));
        Assert.Equal(ConsignmentStatus.Outbound, outbound.Status);
        Assert.Equal(initial - 5, manor.Stores[ware]);
        Assert.Equal(silver - outbound.Fee, world.PurseOf(manor));

        byte[] midpoint = Save(world);
        var resumed = Load(midpoint);
        Manor resumedManor = resumed.World.ManorById(manor.Id)!;
        Assert.Equal(outbound, resumed.World.ConsignmentOf(resumedManor));
        Assert.Equal(Hash(world), Hash(resumed.World));

        int settlement = outbound.DueDay * CampaignWorld.TicksPerDay;
        foreach (Simulation<CampaignWorld> branch in new[] { run, resumed, reject })
        {
            Reach(branch, settlement - 1);
            City buyer = branch.World.CityAt(quote.Destination)!;
            int commodity = branch.World.TownCommodityOf(ware);
            buyer.Price[commodity] = 150;
            buyer.Desired[commodity] = 100_000;
            buyer.Stock[commodity] = 10_000;
            buyer.Peril = 0;
            branch.World.CityAt(manor.Region)!.Peril = 0;
            branch.Advance();
        }

        ManorConsignment sold = Assert.IsType<ManorConsignment>(world.ConsignmentOf(manor));
        ManorConsignment returned = Assert.IsType<ManorConsignment>(reject.World.ConsignmentOf(rejectManor));
        Assert.Equal(ConsignmentStatus.Sold, sold.Status);
        Assert.Equal(world.SellPrice(ware) * 150 / 100, sold.SoldUnitPrice);
        Assert.Equal(sold.SoldUnitPrice * sold.Quantity, manor.LastSilver - rejectManor.LastSilver);
        Assert.Equal(ConsignmentStatus.Returning, returned.Status);
        Assert.Equal(ConsignmentReturn.PriceBelowLimit, returned.Reason);
        Assert.Equal(sold, resumed.World.ConsignmentOf(resumedManor));
        Assert.Equal(Hash(world), Hash(resumed.World));

        Reach(run, settlement + CampaignWorld.TicksPerDay);
        Reach(resumed, settlement + CampaignWorld.TicksPerDay);
        Assert.Equal(sold, world.ConsignmentOf(manor));
        Assert.Equal(Hash(world), Hash(resumed.World));
    }

    [Theory]
    [InlineData(ConsignmentReturn.RouteClosed)]
    [InlineData(ConsignmentReturn.BuyerFull)]
    [InlineData(ConsignmentReturn.ControlChanged)]
    public void ConsignmentReturnsAndCanOnlyBeCollectedOnceWithSpace(ConsignmentReturn reason)
    {
        var (run, manor, ware, quote) = SetUp();
        CampaignWorld world = run.World;
        run.Submit(Order(world, manor, quote.Destination, 1, 0));
        run.Advance();
        ManorConsignment outbound = Assert.IsType<ManorConsignment>(world.ConsignmentOf(manor));
        Reach(run, outbound.DueDay * CampaignWorld.TicksPerDay - 1);
        City buyer = world.CityAt(quote.Destination)!;
        City origin = world.CityAt(manor.Region)!;
        int commodity = world.TownCommodityOf(ware);
        buyer.Peril = reason == ConsignmentReturn.RouteClosed ? 2 : 0;
        origin.Peril = 0;
        buyer.Desired[commodity] = 100_000;
        buyer.Stock[commodity] = reason == ConsignmentReturn.BuyerFull ? 100_000 : 10_000;
        if (reason == ConsignmentReturn.ControlChanged)
        {
            world.Regions[manor.Region].Owner = 1;
        }
        run.Advance();

        ManorConsignment returning = Assert.IsType<ManorConsignment>(world.ConsignmentOf(manor));
        Assert.Equal(ConsignmentStatus.Returning, returning.Status);
        Assert.Equal(reason, returning.Reason);
        Assert.Equal(0, returning.SoldUnitPrice);

        world.Regions[manor.Region].Owner = 0;
        Reach(run, returning.DueDay * CampaignWorld.TicksPerDay);
        Assert.Equal(ConsignmentStatus.AwaitingCollection, world.ConsignmentOf(manor)?.Status);

        WareStore store = world.WareList[ware].Store;
        for (int w = 0; w < manor.Stores.Length; w++)
        {
            if (world.WareList[w].Store == store)
            {
                manor.Stores[w] = 0;
            }
        }
        manor.Stores[ware] = world.StoreCapOf(manor, store);
        Assert.Equal(ManorObstacle.Store, world.CollectConsignmentObstacle(manor));
        run.Submit(Collect(world, manor, 1));
        run.Advance();
        Assert.Equal(ConsignmentStatus.AwaitingCollection, world.ConsignmentOf(manor)?.Status);

        manor.Stores[ware] -= 5;
        int before = manor.Stores[ware];
        run.Submit(Collect(world, manor, 2));
        run.Submit(Collect(world, manor, 3));
        run.Advance();
        Assert.Equal(before + 5, manor.Stores[ware]);
        Assert.Equal(ConsignmentStatus.Reclaimed, world.ConsignmentOf(manor)?.Status);
    }
}
