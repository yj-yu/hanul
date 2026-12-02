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

    private static CampaignSetup Setup() => CampaignSetup.BorderWar(Content.Value, 211,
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
