using System.Diagnostics;
using System.Text;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;
using Xunit;
using Xunit.Abstractions;

namespace Hanul.Sim.Tests;

/// <summary>The town economy: founding, the day's reckoning, markets and trade, orders, tiers, and that it is deterministic on any number of cores.</summary>
public sealed class CampaignCityTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private static readonly ContentId FiveContinents = ContentId.Parse("core:scenario/five_continents");
    private readonly ITestOutputHelper _output;
    private static int _seq;

    public CampaignCityTests(ITestOutputHelper output)
    {
        _output = output;
    }

    private static Simulation<CampaignWorld> Border(ulong seed = 7) =>
        new(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon)));

    private static void Days(Simulation<CampaignWorld> simulation, int days)
    {
        for (int t = 0; t < days * CampaignWorld.TicksPerDay; t++)
        {
            simulation.Step();
        }
    }

    private static T Cmd<T>(CampaignWorld world, int player, T command)
        where T : SimCommand => command with { Tick = world.Tick, PlayerId = player, Sequence = _seq++ };

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        world.WriteHash(hasher);
        return hasher.Finish();
    }

    private string Report(CampaignWorld world, City city)
    {
        var text = new StringBuilder();
        text.AppendLine($"{world.RegionData(city.Region).Id} tier {city.Tier} people {city.Population} coffer {city.Coffer / 100} taxes/day {city.LastTaxes} upkeep/day {city.LastUpkeep} skim {city.LastSkimmed} order+ {city.OrderBonus} works {city.Projects.Count} districts {city.Districts.Count} workshops {city.Workshops.Count}");
        for (int k = 0; k < city.People.Length; k++)
        {
            text.AppendLine($"  {world.ClassList[k].Id.Value,-22} {city.People[k],7} homes {city.Housing[k],7} approval {city.Approval[k],3} basic {city.Basic[k],4} comfort {city.Comfort[k],4} luxury {city.Luxury[k],4}");
        }

        for (int c = 0; c < city.Stock.Length; c++)
        {
            if (city.Stock[c] > 0 || city.Desired[c] > 0 || city.Made[c] > 0)
            {
                text.AppendLine($"  {world.CommodityList[c].Id.Value,-26} stock {city.Stock[c] / 1000,7} want {city.Desired[c] / 1000,7} made {city.Made[c] / 1000,5} used {city.Used[c] / 1000,5} moved {city.Moved[c] / 1000,5} price {city.Price[c],3}%");
            }
        }

        foreach (CityWorkshop w in city.Workshops)
        {
            text.Append($"{world.WorkshopList[w.Def].Id.Value.Split('/')[1]}:{w.Level}@{w.Running} ");
        }

        text.AppendLine();
        return text.ToString();
    }

    [Fact]
    public void EveryLandRegionFoundsAFedTown()
    {
        CampaignWorld world = Border().World;
        int towns = 0;
        for (int r = 0; r < world.Regions.Count; r++)
        {
            City? city = world.CityAt(r);
            Assert.Equal(world.RegionData(r).Kind == RegionKind.Land, city is not null);
            if (city is null)
            {
                continue;
            }

            towns++;
            Assert.True(city.Population > 1000);
            Assert.True(city.Workshops.Count > 3);
            Assert.True(world.DistrictCount(city) < world.TierDistricts(city.Tier), $"{world.RegionData(r).Id} has {world.DistrictCount(city)} districts and room for {world.TierDistricts(city.Tier)}");
            for (int k = 0; k < city.People.Length; k++)
            {
                Assert.True(city.Housing[k] >= city.People[k], $"{world.RegionData(r).Id} class {k} has {city.People[k]} people and {city.Housing[k]} homes");
            }
        }

        Assert.True(towns >= 8);
    }

    [Fact]
    public void TownsLiveThroughASeasonAndReport()
    {
        Simulation<CampaignWorld> simulation = Border();
        CampaignWorld world = simulation.World;
        int seat = world.CapitalOf(0);
        int start = world.CityAt(seat)!.Population;
        Days(simulation, 120);
        City city = world.CityAt(seat)!;
        _output.WriteLine(Report(world, city));
        int hungry = 0;
        int total = 0;
        foreach (City town in world.Cities)
        {
            total++;
            hungry += town.Basic.Min() < 600 ? 1 : 0;
        }

        _output.WriteLine($"start {start} now {city.Population}; hungry towns {hungry}/{total}; routes {world.TradeRoutes.Count}");
        Assert.True(hungry * 4 < total, $"{hungry} of {total} towns are hungry");
        Assert.True(city.Population > start * 9 / 10);
        Assert.True(world.CitySilverOf(0) >= 0);
    }

    [Fact]
    public void TownsReckonedOnManyCoresMatchOneCore()
    {
        CampaignWorld many = CampaignWorld.Create(CampaignSetup.FromScenario(Content.Value, FiveContinents, 11));
        CampaignWorld one = CampaignWorld.Create(CampaignSetup.FromScenario(Content.Value, FiveContinents, 11));
        many.CityThreads = 8;
        one.CityThreads = 1;
        var a = new Simulation<CampaignWorld>(many);
        var b = new Simulation<CampaignWorld>(one);
        for (int t = 0; t < 9 * CampaignWorld.TicksPerDay; t++)
        {
            ulong ha = a.Step();
            ulong hb = b.Step();
            if (t % CampaignWorld.TicksPerDay == CampaignWorld.TicksPerDay - 1)
            {
                Assert.Equal(hb, ha);
            }

            many.ClearEvents();
            one.ClearEvents();
        }
    }

    [Fact]
    public void SavedTownsLoadExactlyAndGoOnTheSame()
    {
        Simulation<CampaignWorld> first = Border(5);
        Days(first, 9);
        var writer = new SimWriter();
        first.World.Save(writer);
        CampaignWorld copy = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 5, Hanmoe, Cheonwon));
        copy.Load(new SimReader(writer.ToArray()));
        Assert.Equal(Hash(first.World), Hash(copy));
        var second = new Simulation<CampaignWorld>(copy);
        Days(first, 6);
        Days(second, 6);
        Assert.Equal(Hash(first.World), Hash(second.World));
    }

    [Fact]
    public void QueuedMaterialForecastAccountsForEarlierWorkAndWorkshopLevels()
    {
        CampaignWorld world = Border(3).World;
        City city = world.CityAt(world.CapitalOf(0))!;
        int definition = Enumerable.Range(0, world.WorkshopList.Count).First(i => world.WorkshopList[i].Materials.Count > 0);
        var material = world.WorkshopList[definition].Materials.First();
        int commodity = world.CommodityIndexOf(material.Commodity);
        int district = world.DistrictIndexOf(world.WorkshopList[definition].District);
        city.Districts.Add(new CityDistrict(district));
        var workshop = new CityWorkshop(definition, city.Districts.Count - 1) { Level = 1 };
        int target = city.Workshops.Count;
        city.Workshops.Add(workshop);
        var first = new CityProject { Kind = CityWorkKind.Level, Def = definition, Target = target, Days = 10, DaysLeft = 2, Done = 500 };
        var second = new CityProject { Kind = CityWorkKind.Level, Def = definition, Target = target, Days = 10, DaysLeft = 10 };
        city.Projects.Clear();
        city.Projects.AddRange([first, second]);

        long previousDay = (long)material.Amount * 1000 * 3 / 2 / 10;
        long previousRemaining = previousDay * 1500 / 1000;
        long nextDay = (long)material.Amount * 1000 * 4 / 2 / 10;
        long stock = previousRemaining + nextDay / 2;
        city.Stock[commodity] = stock;
        CityWorkStockNeed forecast = Assert.Single(world.CityWorkStockNeeds(city, second), need => need.Commodity == commodity);
        Assert.Equal(previousRemaining, forecast.EarlierWork);
        Assert.Equal(nextDay, forecast.RequiredPerDay);
        Assert.Equal(nextDay - nextDay / 2, forecast.Shortage);
        Assert.Equal(stock, city.Stock[commodity]);
        var beforeEarlierWork = forecast with { OnHand = 0 };
        Assert.Equal(nextDay, beforeEarlierWork.ShortageAfter(previousRemaining));
        Assert.Equal(0, beforeEarlierWork.ShortageAfter(previousRemaining + nextDay));

        city.Projects.Remove(first);
        workshop.Level++;
        CityWorkStockNeed active = Assert.Single(world.CityWorkStockNeeds(city, second), need => need.Commodity == commodity);
        Assert.Equal(0, active.EarlierWork);
        Assert.Equal(nextDay, active.RequiredPerDay);
        Assert.Equal(nextDay, world.CurrentCityWorkNeed(city.Region, commodity)!.Value.RequiredPerDay);
    }

    [Fact]
    public void CityOrderReceiptDistinguishesAnAcceptedCommandFromARejectedOne()
    {
        var simulation = Border(3);
        CampaignWorld world = simulation.World;
        int seat = world.CapitalOf(0);
        var accepted = new CityRunCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, Region = seat, Remit = 80 };
        var rejected = accepted with { PlayerId = 1, Remit = 0 };

        simulation.Submit(accepted);
        simulation.Submit(rejected);
        Assert.False(world.CityOrderApplied(accepted));
        simulation.Step();
        Assert.True(world.CityOrderApplied(accepted));
        Assert.False(world.CityOrderApplied(rejected));
        Assert.Equal(80, world.CityAt(seat)!.Remit);
        simulation.Step();
        Assert.False(world.CityOrderApplied(accepted));
    }

    [Fact]
    public void TheCourtRunsItsSeatTown()
    {
        Simulation<CampaignWorld> simulation = Border(3);
        CampaignWorld world = simulation.World;
        int seat = world.CapitalOf(0);
        City city = world.CityAt(seat)!;
        Assert.True(world.MayGovern(0, seat));
        Assert.False(world.MayGovern(1, seat));
        int treasury = world.Factions[0].Silver;
        simulation.Submit(Cmd(world, 0, new CityFundCommand { Tick = 0, PlayerId = 0, Sequence = 0, Region = seat, Silver = 400 }));
        simulation.Submit(Cmd(world, 0, new CityRunCommand { Tick = 0, PlayerId = 0, Sequence = 0, Region = seat, Steward = false, Remit = 80 }));
        int tax = world.TaxIndexOf(ContentId.Parse("core:tax/household"));
        simulation.Submit(Cmd(world, 0, new CityTaxCommand { Tick = 0, PlayerId = 0, Sequence = 0, Region = seat, Tax = ContentId.Parse("core:tax/household"), Level = 4 }));
        simulation.Submit(Cmd(world, 0, new CityPolicyCommand { Tick = 0, PlayerId = 0, Sequence = 0, Region = seat, Policy = ContentId.Parse("core:policy/relief"), On = true }));
        simulation.Submit(Cmd(world, 0, new CityPolicyCommand { Tick = 0, PlayerId = 0, Sequence = 0, Region = seat, Policy = ContentId.Parse("core:policy/ever_normal"), On = true }));
        simulation.Submit(Cmd(world, 1, new CityRunCommand { Tick = 0, PlayerId = 0, Sequence = 0, Region = seat, Remit = 0 }));
        simulation.Step();
        Assert.Equal(treasury - 400 + world.CitySilverOf(0), world.Factions[0].Silver);
        Assert.False(city.Steward);
        Assert.Equal(80, city.Remit);
        Assert.Equal(4, city.TaxLevels[tax]);
        Assert.False(city.Policies[world.PolicyIndexOf(ContentId.Parse("core:policy/relief"))]);
        Assert.True(city.Policies[world.PolicyIndexOf(ContentId.Parse("core:policy/ever_normal"))] || city.Tier < 2);

        int level = 0;
        while (level < city.Workshops.Count && world.WorkObstacle(city, CityWorkKind.Level, -1, level) is not null)
        {
            level++;
        }

        Assert.True(level < city.Workshops.Count, "some workshop can be raised");
        int before = city.Workshops[level].Level;
        long coffer = city.Coffer;
        simulation.Submit(Cmd(world, 0, new CityBuildCommand { Tick = 0, PlayerId = 0, Sequence = 0, Region = seat, Kind = CityWorkKind.Level, Target = level }));
        simulation.Step();
        Assert.Single(city.Projects);
        Assert.True(city.Coffer < coffer);
        Days(simulation, 60);
        Assert.Equal(before + 1, city.Workshops[level].Level);
        Assert.Empty(city.Projects);

        int office = 0;
        simulation.Submit(Cmd(world, 0, new CityAppointCommand { Tick = 0, PlayerId = 0, Sequence = 0, Region = seat, Office = world.OfficeList[office].Id }));
        simulation.Step();
        Assert.True(city.Offices[office].IsEmpty);
        simulation.Submit(Cmd(world, 0, new CityAppointCommand { Tick = 0, PlayerId = 0, Sequence = 0, Region = seat, Office = world.OfficeList[office].Id, HireClerk = true }));
        simulation.Step();
        Assert.True(city.Offices[office].IsClerk);
    }

    [Fact]
    public void TiersGoOnPastTheListedOnes()
    {
        CampaignWorld world = Border().World;
        int listed = world.TierList.Count;
        long last = world.TierList[^1].Population;
        Assert.Equal(last * CampaignWorld.TierStepTenths / 10, world.TierPopulation(listed));
        Assert.True(world.TierPopulation(listed + 5) > world.TierPopulation(listed + 4));
        int room = world.TierList[^1].Districts;
        for (int step = 0; step < 3; step++)
        {
            room = room * CampaignWorld.TierStepTenths / 10;
        }

        Assert.Equal(room, world.TierDistricts(listed + 2));
        (CityTierDef? tier, int beyond) = world.TierOf(listed + 2);
        Assert.Equal(world.TierList[^1], tier);
        Assert.Equal(3, beyond);
    }

    [Fact]
    public void SeaRoadsJoinHarboursOfDifferentContinents()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.FromScenario(Content.Value, FiveContinents, 4));
        int land = 0;
        int sea = 0;
        int across = 0;
        foreach (TradeRoute route in world.TradeRoutes)
        {
            if (!route.BySea)
            {
                land++;
                continue;
            }

            sea++;
            Assert.All(route.Seas, s => Assert.Equal(RegionKind.Sea, world.RegionData(s).Kind));
            across += world.RegionData(route.A).Continent != world.RegionData(route.B).Continent ? 1 : 0;
        }

        _output.WriteLine($"{land} land roads, {sea} sea roads, {across} between continents");
        Assert.True(land > 100);
        Assert.True(sea > 20);
        Assert.True(across > 0);
    }

    [Fact]
    public void MerchantsCarryGoodsAndTheBigWorldStaysQuick()
    {
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.FromScenario(Content.Value, FiveContinents, 6));
        var simulation = new Simulation<CampaignWorld>(world);
        var clock = Stopwatch.StartNew();
        Days(simulation, 16);
        clock.Stop();
        long carried = 0;
        int towns = 0;
        foreach (City city in world.Cities)
        {
            towns++;
            for (int c = 0; c < city.Moved.Length; c++)
            {
                carried += Math.Abs(city.Moved[c]);
            }
        }

        long trade = world.TradeRoutes.Sum(r => r.LastValue);
        _output.WriteLine($"{towns} towns, 16 days in {clock.ElapsedMilliseconds} ms; carried {carried / 1000} units a day; last trade worth {trade / 100} silver");
        Assert.True(carried > 0);
        Assert.True(trade > 0);
    }

    private static int[] Staples(CampaignWorld world) =>
        Enumerable.Range(0, world.CommodityList.Count).Where(c => world.CommodityList[c].Kind == CommodityKind.Staple).ToArray();

    private static void SetHarvest(CampaignWorld world, int harvest)
    {
        foreach (City city in world.Cities)
        {
            city.Harvest = harvest;
            city.HarvestYear = world.Day / world.DaysPerYear;
        }
    }

    [Fact]
    public void EachTownDrawsItsHarvestOnceAYear()
    {
        Simulation<CampaignWorld> simulation = Border(11);
        Days(simulation, 9);
        var harvests = new List<int>();
        foreach (City city in simulation.World.Cities)
        {
            Assert.Equal(0, city.HarvestYear);
            Assert.InRange(city.Harvest, 40, 124);
            harvests.Add(city.Harvest);
        }

        Assert.True(harvests.Distinct().Count() > 3, "harvests should differ from town to town");
        Days(simulation, 9);
        Assert.Equal(harvests, simulation.World.Cities.Select(c => c.Harvest).ToList());
    }

    [Fact]
    public void ALeanYearMakesGrainDear()
    {
        Simulation<CampaignWorld> lean = Border(4);
        Simulation<CampaignWorld> rich = Border(4);
        SetHarvest(lean.World, 45);
        SetHarvest(rich.World, 120);
        Days(lean, 24);
        Days(rich, 24);
        int[] staples = Staples(lean.World);
        long Mean(CampaignWorld w) => w.Cities.Sum(c => staples.Sum(s => (long)c.Price[s])) / Math.Max(1, w.Cities.Count());
        _output.WriteLine($"staple price index lean {Mean(lean.World)} rich {Mean(rich.World)}");
        Assert.True(Mean(lean.World) > Mean(rich.World) + 10);
    }

    [Fact]
    public void HousesHoardGrainInALeanYearAndABanMakesThemSell()
    {
        Simulation<CampaignWorld> simulation = Border(3);
        CampaignWorld world = simulation.World;
        int seat = world.CapitalOf(0);
        City city = world.CityAt(seat)!;
        MerchantHouse house = world.FoundHouse(city);
        house.Capital = 2_000_000;
        SetHarvest(world, 60);
        int[] staples = Staples(world);
        foreach (int s in staples)
        {
            city.Price[s] = 140;
        }

        Days(simulation, 6);
        _output.WriteLine($"hoard {house.Hoarded / 1000} capital {house.Capital / 100} speculation {world.SpeculationOf(city)}");
        Assert.True(house.Hoarded > 0, "a house should buy up grain in a lean year");

        simulation.Submit(Cmd(world, 0, new CityPolicyCommand { Tick = 0, PlayerId = 0, Sequence = 0, Region = seat, Policy = ContentId.Parse("core:policy/forbid_hoarding"), On = true }));
        Days(simulation, 2);
        Assert.Equal(0, world.SpeculationOf(city));
        Assert.Equal(0, house.Hoarded);
    }

    [Theory]
    [InlineData("hoard", "forbid_hoarding")]
    [InlineData("supplier", "free_market")]
    [InlineData("switch", "free_market")]
    [InlineData("stock", "ever_normal")]
    [InlineData("blockade", null)]
    [InlineData("manual", null)]
    public void StewardsRespondToWhatCanActuallyEaseALocalFoodShortage(string situation, string? expected)
    {
        CampaignWorld world = Border(3).World;
        TradeRoute route = world.TradeRoutes.First(r => !r.BySea && world.RouteOpen(r));
        City city = world.CityAt(route.A)!;
        City supplier = world.CityAt(route.B)!;
        int[] staples = Staples(world);
        foreach (City town in world.Cities)
        {
            foreach (int c in staples)
            {
                town.Desired[c] = 100_000;
                town.Stock[c] = 0;
                town.Price[c] = 100;
            }
        }

        city.Tier = 2;
        city.Coffer = 20_000;
        city.Harvest = 65;
        foreach (int c in staples)
        {
            city.Price[c] = 210;
            if (situation == "stock")
            {
                city.Stock[c] = 32_000;
            }

            if (situation is "supplier" or "blockade" or "switch")
            {
                supplier.Stock[c] = 250_000;
            }
        }

        if (situation is "hoard" or "manual")
        {
            MerchantHouse house = world.FoundHouse(city);
            foreach (int c in staples)
            {
                house.Hoard[c] = 75_000;
            }
        }

        city.Peril = situation == "blockade" ? 2 : 0;
        city.Steward = situation != "manual";
        int ban = world.PolicyIndexOf(ContentId.Parse("core:policy/forbid_hoarding"));
        if (situation == "switch")
        {
            world.Enact(city, ban);
            city.EmergencyFoodPolicy = ban;
        }

        CityStewardship.RespondToFoodCrisis(world, new CityRules(world), city);
        if (situation == "switch")
        {
            Assert.False(city.Policies[ban]);
            Assert.Contains(city.News, e => e.Kind == CampaignEventKind.CityFoodPolicyChanged && e.Value == ban && e.Amount == 0);
        }

        if (expected is null)
        {
            Assert.Equal(-1, city.EmergencyFoodPolicy);
            Assert.DoesNotContain(city.News, e => e.Kind == CampaignEventKind.CityFoodPolicyChanged);
        }
        else
        {
            int policy = world.PolicyIndexOf(ContentId.Parse("core:policy/" + expected));
            Assert.Equal(policy, city.EmergencyFoodPolicy);
            Assert.True(city.Policies[policy]);
            Assert.Contains(city.News, e => e.Kind == CampaignEventKind.CityFoodPolicyChanged && e.Value == policy && e.Amount == 1);
        }
    }

    [Theory]
    [InlineData(3)]
    [InlineData(11)]
    public void AnAutomaticBanReturnsHoardedStaplesToTheLiveMarket(int seed)
    {
        Simulation<CampaignWorld> simulation = Border((ulong)seed);
        CampaignWorld world = simulation.World;
        City city = world.CityAt(world.CapitalOf(0))!;
        city.Tier = 2;
        city.Coffer = 200_000;
        MerchantHouse house = world.FoundHouse(city);
        int freeTrade = world.LawIndexOf(ContentId.Parse("core:law/free_trade"));
        world.StateOf(0).Laws[world.GroupOfLaw(freeTrade)] = freeTrade;
        Assert.True(world.SpeculationOf(city) > 100);
        SetHarvest(world, 65);
        foreach (int c in Staples(world))
        {
            city.Desired[c] = 100_000;
            city.Stock[c] = 0;
            city.Price[c] = 195;
            house.Hoard[c] = 500_000;
        }

        CityStewardship.RespondToFoodCrisis(world, new CityRules(world), city);
        Assert.Equal(0, world.SpeculationOf(city));
        Assert.True(house.Hoarded > 0);
        bool released = false;
        for (int tick = 0; tick < CampaignWorld.TicksPerDay && !released; tick++)
        {
            simulation.Advance();
            released = world.Events.Any(e => e.Kind == CampaignEventKind.HoardReleased && e.Value == house.Id);
        }

        Assert.True(released);
        Assert.Equal(0, house.Hoarded);
        Assert.All(Staples(world), c => Assert.True(city.Stock[c] >= 500_000));
    }

    [Fact]
    public void MultipleImportRoutesCannotEachCountTheSameStapleShortage()
    {
        CampaignWorld world = Border(3).World;
        City city = world.Cities.First(town => world.TradeRoutes.Count(r =>
            (r.A == town.Region || r.B == town.Region) && world.RouteOpen(r)) > 1);
        var routes = world.TradeRoutes.Where(r => (r.A == city.Region || r.B == city.Region) && world.RouteOpen(r)).Take(2);
        int[] staples = Staples(world);
        foreach (City town in world.Cities)
        {
            foreach (int commodity in staples)
            {
                town.Stock[commodity] = 0;
                town.Desired[commodity] = 10_000;
                town.Price[commodity] = town.Region == city.Region ? 210 : 100;
            }
        }

        int firstStaple = staples[0];
        foreach (TradeRoute route in routes)
        {
            City supplier = world.CityAt(route.A == city.Region ? route.B : route.A)!;
            supplier.Stock[firstStaple] = 200_000;
            Assert.True(world.RouteCapacity(route) > 10);
        }

        Assert.Equal(10_000, world.EmergencyStapleImports(city, staples, new CityRules(world)));
    }

    [Fact]
    public void ARecoveredMarketEndsOnlyTheTemporaryPolicyEvenAfterReloading()
    {
        Simulation<CampaignWorld> simulation = Border(3);
        CampaignWorld world = simulation.World;
        int seat = world.CapitalOf(0);
        City city = world.CityAt(seat)!;
        int permanent = world.PolicyIndexOf(ContentId.Parse("core:policy/relief"));
        int temporary = world.PolicyIndexOf(ContentId.Parse("core:policy/forbid_hoarding"));
        world.Enact(city, permanent);
        world.Enact(city, temporary);
        city.EmergencyFoodPolicy = temporary;

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = Border(3).World;
        restored.Load(new SimReader(writer.ToArray()));
        city = restored.CityAt(seat)!;
        Assert.Equal(temporary, city.EmergencyFoodPolicy);
        Assert.True(city.Policies[permanent] && city.Policies[temporary]);

        foreach (int c in Staples(restored))
        {
            city.Desired[c] = 100_000;
            city.Stock[c] = 65_000;
            city.Price[c] = 160;
        }

        var rules = new CityRules(restored);
        CityStewardship.RespondToFoodCrisis(restored, rules, city);
        Assert.Equal(temporary, city.EmergencyFoodPolicy);

        foreach (int c in Staples(restored))
        {
            city.Stock[c] = 88_000;
            city.Price[c] = 140;
        }

        CityStewardship.RespondToFoodCrisis(restored, rules, city);
        Assert.Equal(-1, city.EmergencyFoodPolicy);
        Assert.True(city.Policies[permanent]);
        Assert.False(city.Policies[temporary]);
        Assert.Contains(city.News, e => e.Kind == CampaignEventKind.CityFoodPolicyChanged && e.Value == temporary && e.Amount == 0);
    }

    [Fact]
    public void AGovernorMaySeizeAHoardAndLevyAHouseOnceASeason()
    {
        Simulation<CampaignWorld> simulation = Border(3);
        CampaignWorld world = simulation.World;
        int seat = world.CapitalOf(0);
        City city = world.CityAt(seat)!;
        Days(simulation, 1);
        MerchantHouse house = world.FoundHouse(city);
        house.Capital = 100_000;
        int grain = Staples(world)[0];
        house.Hoard[grain] = 50_000;
        long stock = city.Stock[grain];
        simulation.Submit(Cmd(world, 1, new CityHouseCommand { Tick = 0, PlayerId = 0, Sequence = 0, Region = seat, House = house.Id, Action = HouseAction.Seize }));
        simulation.Step();
        Assert.Equal(50_000, house.Hoard[grain]);
        simulation.Submit(Cmd(world, 0, new CityHouseCommand { Tick = 0, PlayerId = 0, Sequence = 0, Region = seat, House = house.Id, Action = HouseAction.Seize }));
        simulation.Step();
        Assert.Equal(0, house.Hoarded);
        Assert.True(city.Stock[grain] >= stock + 50_000 - 5_000);

        int lastLevy = house.LastLevyDay;
        house.Capital = 4;
        simulation.Submit(Cmd(world, 0, new CityHouseCommand { Tick = 0, PlayerId = 0, Sequence = 0, Region = seat, House = house.Id, Action = HouseAction.Levy }));
        simulation.Step();
        Assert.Equal(4, house.Capital);
        Assert.Equal(lastLevy, house.LastLevyDay);

        house.Capital = 100_000;
        long capital = house.Capital;
        long coffer = city.Coffer;
        simulation.Submit(Cmd(world, 0, new CityHouseCommand { Tick = 0, PlayerId = 0, Sequence = 0, Region = seat, House = house.Id, Action = HouseAction.Levy }));
        simulation.Step();
        Assert.Equal(capital - capital / 5, house.Capital);
        Assert.Equal(coffer + capital / 5, city.Coffer);
        simulation.Submit(Cmd(world, 0, new CityHouseCommand { Tick = 0, PlayerId = 0, Sequence = 0, Region = seat, House = house.Id, Action = HouseAction.Levy }));
        simulation.Step();
        Assert.Equal(capital - capital / 5, house.Capital);
    }

    [Fact]
    public void HousesRunCartsOnTheRoadsAndEarn()
    {
        Simulation<CampaignWorld> simulation = Border(6);
        CampaignWorld world = simulation.World;
        Days(simulation, 1);
        foreach (int r in world.TradeRoutes.Select(t => t.A).Distinct().Take(6).ToList())
        {
            world.FoundHouse(world.CityAt(r)!);
        }

        Days(simulation, 30);
        _output.WriteLine($"{world.MerchantHouses.Count} houses on {world.TradeRoutes.Count} roads");
        foreach (MerchantHouse house in world.MerchantHouses)
        {
            _output.WriteLine($"{house.Family} at {world.RegionData(house.Home).Id} capital {house.Capital / 100} carts {house.Carts} earned {house.Earned / 100}");
        }

        Assert.Contains(world.MerchantHouses, h => h.Earned > 0);
    }

    [Fact]
    public void HousesAndHarvestsSaveAndLoadExactly()
    {
        Simulation<CampaignWorld> first = Border(5);
        Days(first, 3);
        City city = first.World.CityAt(first.World.CapitalOf(0))!;
        MerchantHouse house = first.World.FoundHouse(city);
        house.Hoard[Staples(first.World)[0]] = 12_345;
        house.HoardCost = 678;
        house.LastLevyDay = 2;
        Days(first, 2);
        var writer = new SimWriter();
        first.World.Save(writer);
        CampaignWorld copy = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 5, Hanmoe, Cheonwon));
        copy.Load(new SimReader(writer.ToArray()));
        Assert.Equal(Hash(first.World), Hash(copy));
        MerchantHouse loaded = copy.MerchantHouseById(house.Id)!;
        Assert.Equal(house.Family, loaded.Family);
        Assert.Equal(house.Hoarded, loaded.Hoarded);
        Assert.Equal(city.Harvest, copy.CityAt(city.Region)!.Harvest);
        var second = new Simulation<CampaignWorld>(copy);
        Days(first, 5);
        Days(second, 5);
        Assert.Equal(Hash(first.World), Hash(second.World));
    }

    [Fact]
    public void GarrisonsBuyTheirWantsAtTheMarketAndTheirCourtPays()
    {
        Simulation<CampaignWorld> simulation = Border(3);
        CampaignWorld world = simulation.World;
        Days(simulation, 1);
        int arms = Enumerable.Range(0, world.CommodityList.Count).First(c => world.CommodityList[c].Army > 0 && world.CommodityList[c].Kind == CommodityKind.Arms);
        City? town = world.Cities.FirstOrDefault(c => c.Garrison > 0);
        Assert.NotNull(town);
        town!.Stock[arms] += 500_000;
        int owner = world.Regions[town.Region].Owner;
        long bought = 0;
        int paid = 0;
        for (int d = 0; d < 12; d++)
        {
            Days(simulation, 1);
            bought += town.Used[arms];
            paid += town.LastArmyPaid;
        }

        _output.WriteLine($"garrison {town.Garrison} provisioned {town.Provisioned} arms used/day {town.Used[arms]} paid {paid} owner {owner}");
        Assert.True(bought > 0, "the garrison should wear out and buy arms");
        Assert.True(paid > 0, "the court should pay the town for its garrison");
        Assert.InRange(town.Provisioned, 0, 1000);
    }

    [Fact]
    public void WhatAManorSellsComesOntoTheTownMarketAtTheTownsPrice()
    {
        Simulation<CampaignWorld> simulation = Border(3);
        CampaignWorld world = simulation.World;
        Days(simulation, 1);
        Manor? manor = world.Manors.FirstOrDefault(m => world.CityAt(m.Region) is not null);
        Assert.NotNull(manor);
        int grain = Enumerable.Range(0, world.WareList.Count).First(w => world.TownCommodityOf(w) >= 0 && world.CommodityList[world.TownCommodityOf(w)].Kind == CommodityKind.Staple);
        int rice = world.TownCommodityOf(grain);
        City city = world.CityAt(manor!.Region)!;
        city.Price[rice] = 200;
        Assert.Equal(world.SellPrice(grain) * 2, world.SellPrice(manor, grain));
        city.Price[rice] = 40;
        Assert.Equal(world.SellPrice(grain) / 2, world.SellPrice(manor, grain));
        manor.Stores[grain] += 30;
        long stock = city.Stock[rice];
        world.Trade(manor, grain, -30);
        Assert.Equal(stock + 30_000, city.Stock[rice]);
        world.Trade(manor, grain, 10);
        Assert.Equal(stock + 20_000, city.Stock[rice]);
    }

    [Fact]
    public void WorksBurnTimberAndStoneAndCrawlWithoutThem()
    {
        long Left(bool supplied)
        {
            Simulation<CampaignWorld> simulation = Border(3);
            CampaignWorld world = simulation.World;
            City city = world.CityAt(world.CapitalOf(0))!;
            city.Projects.Clear();
            int district = Enumerable.Range(0, world.DistrictList.Count).First(d => world.DistrictFits(city.Region, d) && world.DistrictList[d].Materials.Count > 0);
            city.Coffer += 1_000_000;
            world.QueueWork(city, CityWorkKind.District, district, -1);
            CityProject work = city.Projects[0];
            int[] materials = world.DistrictList[district].Materials.Select(m => world.CommodityIndexOf(m.Commodity)).ToArray();
            if (!supplied)
            {
                // No lumber camp or quarry of its own: only what the market holds.
                city.Workshops.RemoveAll(w => world.WorkshopList[w.Def].Outputs.Any(o => materials.Contains(world.CommodityIndexOf(o.Commodity))));
            }

            for (int d = 0; d < 10; d++)
            {
                foreach (int c in materials)
                {
                    city.Stock[c] = supplied ? 1_000_000 : 0;
                }

                Days(simulation, 1);
            }

            _output.WriteLine($"supplied {supplied}: days left {work.DaysLeft} of {work.Days}, lacking {work.Lacking}");
            if (!supplied)
            {
                Assert.Contains(work.Lacking, materials);
            }

            return work.DaysLeft * 1000L - work.Done;
        }

        Assert.True(Left(false) > Left(true) + 3000, "a work short of materials should fall behind one that has them");
    }

    [Fact]
    public void TheCourtsTradeLawReachesItsTowns()
    {
        Simulation<CampaignWorld> simulation = Border(3);
        CampaignWorld world = simulation.World;
        City city = world.CityAt(world.CapitalOf(0))!;
        int group = Enumerable.Range(0, world.LawGroupList.Count).First(g => world.LawsOfGroup(g).Any(l => world.LawList[l].Id.Value == "core:law/free_trade"));
        int free = world.LawIndexOf(ContentId.Parse("core:law/free_trade"));
        int restrain = world.LawIndexOf(ContentId.Parse("core:law/restrain_trade"));
        world.StateOf(0).Laws[group] = free;
        int freeTrade = world.CityStatOf(city, CityStat.Trade);
        int freeHoard = world.SpeculationOf(city);
        world.StateOf(0).Laws[group] = restrain;
        Assert.True(world.CityStatOf(city, CityStat.Trade) < freeTrade);
        Assert.True(world.SpeculationOf(city) < freeHoard);
    }

    [Fact]
    public void SeaPatrolsCutPiracyAndLettersOfMarqueRaiseIt()
    {
        Simulation<CampaignWorld> simulation = new(CampaignWorld.Create(CampaignSetup.FromScenario(Content.Value, FiveContinents, 7)));
        CampaignWorld world = simulation.World;
        TradeRoute route = world.TradeRoutes.First(r => r.BySea);
        int plain = world.PiracyOf(route);
        Assert.True(plain > 0);
        int patrol = world.PolicyIndexOf(ContentId.Parse("core:policy/sea_patrol"));
        int marque = world.PolicyIndexOf(ContentId.Parse("core:policy/letters_of_marque"));
        world.CityAt(route.A)!.Policies[patrol] = true;
        world.CityAt(route.B)!.Policies[patrol] = true;
        Assert.True(world.PiracyOf(route) < plain);
        world.CityAt(route.A)!.Policies[patrol] = false;
        world.CityAt(route.B)!.Policies[patrol] = false;
        world.CityAt(route.A)!.Policies[marque] = true;
        Assert.True(world.PiracyOf(route) > plain);
        Assert.Equal(0, world.PiracyOf(world.TradeRoutes.First(r => !r.BySea)));
    }

    [Fact]
    public void MarketShocksStrikeNowAndThenAndPassAgain()
    {
        Simulation<CampaignWorld> simulation = Border(8);
        CampaignWorld world = simulation.World;
        var seen = new HashSet<(int, int)>();
        for (int t = 0; t < 90 * CampaignWorld.TicksPerDay; t++)
        {
            simulation.Step();
            foreach (CampaignEvent e in world.Events.Where(e => e.Kind == CampaignEventKind.CityShock))
            {
                seen.Add((e.Region, e.Tick));
            }
        }

        int struck = seen.Count;

        _output.WriteLine($"{struck} shocks in 90 days over {world.Cities.Count()} towns");
        Assert.True(struck > 0);
        Assert.All(world.Cities.Where(c => c.Shock >= 0), c => Assert.True(c.ShockUntil > world.Day - 8));
    }

    private static int CommodityOf(CampaignWorld world, string name) =>
        Enumerable.Range(0, world.CommodityList.Count).First(c => world.CommodityList[c].Id.Value == "core:commodity/" + name);

    /// <summary>Reckons one day of the town's market with the given season and peril, on a world of its own, and returns what it then wants of each good.</summary>
    private static long[] WantsUnder(string season, int peril, int hard = 0, int holy = 0)
    {
        CampaignWorld world = Border(5).World;
        City town = world.Cities.First(c => c.Population > 0);
        town.Peril = peril;
        town.Hard = hard;
        town.Holy = holy;
        var rules = new CityRules(world);
        rules.Reckon(town, 1, new CampaignWorld.CityDay(world.Day, world.Tick, world.DaysPerYear, 50, 0, world.Regions[town.Region].Owner, true, season), stockOnly: false);
        return town.Desired.ToArray();
    }

    [Fact]
    public void WinterWantsFirewoodAndFursAndAutumnWantsSaltForThePickling()
    {
        Simulation<CampaignWorld> probe = Border(5);
        int timber = CommodityOf(probe.World, "timber");
        int furs = CommodityOf(probe.World, "furs");
        int salt = CommodityOf(probe.World, "salt");
        long[] winter = WantsUnder("winter", 0);
        long[] summer = WantsUnder("summer", 0);
        long[] autumn = WantsUnder("autumn", 0);
        _output.WriteLine($"timber {winter[timber]}/{summer[timber]} furs {winter[furs]}/{summer[furs]} salt {autumn[salt]}/{summer[salt]}");
        Assert.True(winter[timber] > summer[timber]);
        Assert.True(winter[furs] > summer[furs]);
        Assert.True(autumn[salt] > summer[salt]);
    }

    [Fact]
    public void AnEnemyAtTheGatesSetsTheTownBuyingArmsAndShunningFinery()
    {
        Simulation<CampaignWorld> probe = Border(5);
        int arms = CommodityOf(probe.World, "arms");
        int rice = CommodityOf(probe.World, "rice");
        int jewels = CommodityOf(probe.World, "jewels");
        long[] calm = WantsUnder("spring", 0);
        long[] near = WantsUnder("spring", 1);
        long[] gates = WantsUnder("spring", 2);
        _output.WriteLine($"arms {calm[arms]}/{near[arms]}/{gates[arms]} rice {calm[rice]}/{gates[rice]} jewels {calm[jewels]}/{gates[jewels]}");
        Assert.True(near[arms] >= calm[arms] && gates[arms] > calm[arms]);
        Assert.True(gates[rice] > calm[rice]);
        Assert.True(gates[jewels] <= calm[jewels]);
    }

    [Fact]
    public void HardTimesSetTheTownSeekingMedicineAndShunningFinery()
    {
        Simulation<CampaignWorld> probe = Border(5);
        int medicine = CommodityOf(probe.World, "medicine");
        int rice = CommodityOf(probe.World, "rice");
        int jewels = CommodityOf(probe.World, "jewels");
        long[] calm = WantsUnder("summer", 0);
        long[] hard = WantsUnder("summer", 0, hard: 1);
        _output.WriteLine($"medicine {calm[medicine]}/{hard[medicine]} rice {calm[rice]}/{hard[rice]} jewels {calm[jewels]}/{hard[jewels]}");
        Assert.True(hard[medicine] > calm[medicine]);
        Assert.True(hard[rice] > calm[rice]);
        Assert.True(hard[jewels] <= calm[jewels]);
    }

    [Fact]
    public void AHolyTownSellsIncenseAndMoreWithPilgrimsOnTheRoad()
    {
        Simulation<CampaignWorld> probe = Border(5);
        int incense = CommodityOf(probe.World, "incense");
        long[] plain = WantsUnder("summer", 0);
        long[] holy = WantsUnder("summer", 0, holy: 1);
        long[] pilgrims = WantsUnder("summer", 0, holy: 2);
        _output.WriteLine($"incense {plain[incense]}/{holy[incense]}/{pilgrims[incense]}");
        Assert.True(holy[incense] > plain[incense]);
        Assert.True(pilgrims[incense] > holy[incense]);
    }

    [Fact]
    public void TownsKnowTheirHardTimesAndTheirHolySites()
    {
        Simulation<CampaignWorld> simulation = Border(5);
        CampaignWorld world = simulation.World;
        City town = world.Cities.First(c => c.Population > 0 && world.Regions[c.Region].Owner >= 0);
        world.BreakOut(town.Region, FamineIndex(world));
        Days(simulation, 1);
        Assert.True(town.Hard > 0);
        int[] sites = Enumerable.Range(0, world.FaithList.Count).SelectMany(f => world.HolySitesOf(f)).Where(r => world.CityAt(r) is not null).ToArray();
        Assert.All(sites, r => Assert.True(world.CityAt(r)!.Holy >= 1));
        Assert.All(world.Cities.Where(c => !sites.Contains(c.Region)), c => Assert.Equal(0, c.Holy));
    }

    [Fact]
    public void ReliefBuysGrainAndMedicineAtTheTownsOwnMarket()
    {
        Simulation<CampaignWorld> simulation = Border(5);
        CampaignWorld world = simulation.World;
        Days(simulation, 1);
        City town = world.Cities.First(c => c.Population > 0 && world.Regions[c.Region].Owner == 0);
        world.BreakOut(town.Region, FamineIndex(world));
        int rice = CommodityOf(world, "rice");
        int medicine = CommodityOf(world, "medicine");
        town.Stock[rice] = town.Desired[rice] * 4 + 1_000_000;
        town.Stock[medicine] = town.Desired[medicine] * 4 + 100_000;
        int[] staples = Enumerable.Range(0, world.CommodityList.Count).Where(c => world.CommodityList[c].Kind == CommodityKind.Staple).ToArray();
        long grainBefore = staples.Sum(c => town.Stock[c]);
        long medicineBefore = town.Stock[medicine];
        long coffer = town.Coffer;
        world.Factions[0].Silver = 5000;
        int price = world.ReliefPrice(town.Region);
        int until = world.HardshipsIn(town.Region).First().Until;
        simulation.Submit(new ReliefCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, Region = town.Region });
        simulation.Step();
        CampaignEvent relief = world.Events.Last(e => e.Kind == CampaignEventKind.ReliefGiven);
        _output.WriteLine($"price {price} bought {relief.Value} grain {grainBefore}->{staples.Sum(c => town.Stock[c])} medicine {medicineBefore}->{town.Stock[medicine]} coffer {coffer}->{town.Coffer}");
        Assert.True(staples.Sum(c => town.Stock[c]) < grainBefore);
        Assert.True(town.Stock[medicine] < medicineBefore);
        Assert.True(town.Coffer > coffer);
        Assert.True(relief.Value > 0 && relief.Value <= price / CampaignWorld.ReliefMarketShare);
        Assert.Equal(Math.Max(world.Day, until - CampaignWorld.ReliefDays - CampaignWorld.ReliefGranaryDays), world.HardshipsIn(town.Region).First().Until);
    }

    [Fact]
    public void ABeatenWayCarriesMoreTradeAndAWildOneLessAndCostsMore()
    {
        CampaignWorld world = Border(5).World;
        TradeRoute route = world.TradeRoutes.First(r => !r.BySea && world.WayBetween(r.A, r.B) >= 0);
        Way way = world.Ways[world.WayBetween(route.A, route.B)];
        way.Worn = 450;
        int usual = world.RouteCapacity(route);
        way.Worn = 900;
        int beaten = world.RouteCapacity(route);
        way.Worn = 100;
        int wild = world.RouteCapacity(route);
        _output.WriteLine($"capacity wild {wild} usual {usual} beaten {beaten}");
        Assert.True(beaten > usual && usual > wild);
        Assert.Equal(CampaignWorld.WildTradeCost, world.WayTradeCost(route));
        way.Worn = 450;
        Assert.Equal(0, world.WayTradeCost(route));
    }

    [Fact]
    public void TradeWearsTheWayItTravelsUpToACap()
    {
        CampaignWorld world = Border(5).World;
        TradeRoute route = world.TradeRoutes.First(r => !r.BySea && world.WayBetween(r.A, r.B) >= 0);
        Way way = world.Ways[world.WayBetween(route.A, route.B)];
        int before = way.Traffic;
        world.WearByTrade(route, 100L * CampaignWorld.TradeSilverPerWear * 5, 1);
        Assert.Equal(before + 5, way.Traffic);
        world.WearByTrade(route, long.MaxValue / 2, 1);
        Assert.Equal(before + 5 + CampaignWorld.TradeWearCap, way.Traffic);
    }

    [Fact]
    public void AWarArmyInATownsLandsShutsItsRoads()
    {
        Simulation<CampaignWorld> simulation = Border(4);
        CampaignWorld world = simulation.World;
        City? threatened = null;
        for (int d = 0; d < 60 && threatened is null; d++)
        {
            Days(simulation, 1);
            threatened = world.Cities.FirstOrDefault(c => c.Peril >= 2);
        }

        Assert.NotNull(threatened);
        Army enemy = world.Armies.First(a => a.IsAlive && a.Node == threatened!.Region && world.HostileToLand(a, world.Regions[threatened.Region].Owner));
        _output.WriteLine($"day {world.Day}: army {enemy.Id} in {world.RegionData(threatened!.Region).Id}");
        Assert.All(world.TradeRoutes.Where(r => r.A == threatened.Region || r.B == threatened.Region), r => Assert.False(world.RouteOpen(r)));
        foreach (int n in world.LinksOf(threatened.Region))
        {
            if (world.CityAt(n) is City near && world.Regions[n].Owner == world.Regions[threatened.Region].Owner)
            {
                Assert.True(near.Peril >= 1, "the towns next door should hear of the enemy");
            }
        }
    }

    [Fact]
    public void ATakenTownIsSackedAndItsCaptorCarriesOffTheStrongroom()
    {
        Simulation<CampaignWorld> simulation = Border(6);
        CampaignWorld world = simulation.World;
        Days(simulation, 2);
        int captor = world.Regions[world.Cities.First().Region].Owner;
        City town = world.Cities.First(c => world.Regions[c.Region].Owner >= 0 && world.Regions[c.Region].Owner != captor && !world.IsSeat(c.Region));
        town.Coffer = 50_000;
        long[] before = town.Stock.ToArray();
        int silver = world.Factions[captor].Silver;
        world.ForceCapture(town.Region, captor);
        CampaignEvent sacked = world.Events.Last(e => e.Kind == CampaignEventKind.CitySacked);
        _output.WriteLine($"loot {sacked.Amount} silver, coffer left {town.Coffer}");
        Assert.Equal(town.Region, sacked.Region);
        Assert.Equal(200, sacked.Amount);
        Assert.Equal(silver + 200, world.Factions[captor].Silver);
        Assert.Equal(30_000, town.Coffer);
        for (int c = 0; c < before.Length; c++)
        {
            Assert.Equal(before[c] - (before[c] * CampaignWorld.SackPerMille / 1000), town.Stock[c]);
        }
    }

    [Fact]
    public void NewsOfAShockRunsDownTheRoadAtHalfThePull()
    {
        Simulation<CampaignWorld> simulation = Border(8);
        CampaignWorld world = simulation.World;
        City? echoed = null;
        for (int t = 0; t < 120 * CampaignWorld.TicksPerDay && echoed is null; t++)
        {
            simulation.Step();
            echoed = world.Cities.FirstOrDefault(c => c.ShockEcho && c.Shock >= 0);
        }

        Assert.NotNull(echoed);
        TradeRoute road = world.TradeRoutes.First(r => (r.A == echoed!.Region || r.B == echoed.Region)
            && world.CityAt(r.A == echoed.Region ? r.B : r.A) is { Shock: >= 0, ShockEcho: false } source && source.Shock == echoed.Shock);
        City origin = world.CityAt(road.A == echoed!.Region ? road.B : road.A)!;
        _output.WriteLine($"day {world.Day}: {world.ShockList[origin.Shock].Id} in {world.RegionData(origin.Region).Id} heard in {world.RegionData(echoed.Region).Id} until {echoed.ShockUntil} (origin {origin.ShockUntil})");
        Assert.True(echoed.ShockUntil <= origin.ShockUntil);

        // The echo saves and loads with the rest.
        ulong hash = Hash(world);
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld copy = CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 8, Hanmoe, Cheonwon));
        copy.Load(new SimReader(writer.ToArray()));
        Assert.Equal(hash, Hash(copy));
    }

    /// <summary>A living court army set down in a foreign region next to its own land, with the region it borders.</summary>
    private static (Army Army, int Abroad, int Home) ArmyAbroad(CampaignWorld world)
    {
        foreach (Army army in world.Armies.Where(a => a.IsAlive && !a.Outlaw && a.Faction >= 0 && a.Strength > 0))
        {
            for (int r = 0; r < world.RegionCount; r++)
            {
                if (world.Regions[r].Owner < 0 || world.Regions[r].Owner == army.Faction || world.RegionData(r).IsSea)
                {
                    continue;
                }

                int home = world.LinksOf(r).Where(n => world.Regions[n].Owner == army.Faction && world.CityAt(n) is not null).DefaultIfEmpty(-1).Min();
                if (home >= 0)
                {
                    army.Node = r;
                    return (army, r, home);
                }
            }
        }

        throw new InvalidOperationException("no border to stand over");
    }

    [Fact]
    public void AnArmyOverTheBorderEatsGrainBoughtAtItsNearestOwnTown()
    {
        Simulation<CampaignWorld> simulation = Border(5);
        CampaignWorld world = simulation.World;
        Days(simulation, 2);
        (Army army, int abroad, int home) = ArmyAbroad(world);
        City depot = world.SupplyDepotOf(army)!;
        Assert.Equal(home, depot.Region);
        int[] staples = Staples(world);
        foreach (int c in staples)
        {
            depot.Stock[c] += 5_000_000;
        }

        ArmyCampSupply market = Assert.IsType<ArmyCampSupply>(world.SupplyAtArmyCamp(army, abroad));
        long saleable = staples.Sum(c => Math.Max(0, depot.Stock[c] - depot.Desired[c] / 4));
        Assert.Equal(new ArmyCampSupply(home, IsLocal: false,
            Fix64.FromFraction(saleable, (long)army.Strength * CampaignWorld.SoldierGrain)), market);
        world.Regions[home].Food = 4;
        Assert.Equal(new ArmyCampSupply(home, IsLocal: true, Fix64.FromInt(4)), world.SupplyAtArmyCamp(army, home));

        long before = staples.Sum(c => depot.Stock[c]);
        long owed = depot.ArmyBought;
        army.Food = Fix64.FromInt(1);
        world.SupplyFromTown(army);
        _output.WriteLine($"{army.Strength} men: food {army.Food.ToDouble():F2} days, grain {before - staples.Sum(c => depot.Stock[c])} bought for {depot.ArmyBought - owed} pun");
        Assert.True(army.Food >= Fix64.FromInt(CampaignWorld.MaxFoodDays - 2), "the camp should be stocked from the town");
        Assert.True(staples.Sum(c => depot.Stock[c]) < before);
        Assert.True(depot.ArmyBought > owed, "the court owes the town for the grain");

        // An enemy in the depot's lands cuts the line.
        depot.Peril = 2;
        Assert.Null(world.SupplyDepotOf(army));
        Assert.Null(world.SupplyAtArmyCamp(army, abroad));
    }

    [Fact]
    public void RaidersEmptyTheTownStallsAndCarryTheSilverHome()
    {
        Simulation<CampaignWorld> simulation = Border(5);
        CampaignWorld world = simulation.World;
        Days(simulation, 2);
        (Army army, int abroad, _) = ArmyAbroad(world);
        City town = world.CityAt(abroad)!;
        long before = town.Stock.Sum();
        int silver = world.Factions[army.Faction].Silver;
        for (int hour = 0; hour < 24; hour++)
        {
            world.PlunderMarket(army);
        }

        _output.WriteLine($"plundered {army.Plundered} silver; stock {before} -> {town.Stock.Sum()}");
        Assert.True(army.Plundered > 0);
        Assert.True(town.Stock.Sum() < before);
        Assert.Equal(silver + army.Plundered, world.Factions[army.Faction].Silver);
    }

    [Theory]
    [InlineData(200, 199)]
    [InlineData(199, 199)]
    public void MarketRaidBelowOneSilverRetainsItsHashAcrossReload(long stock, long expectedStock)
    {
        var setup = CampaignSetup.BorderWar(Content.Value, 5, Hanmoe, Cheonwon);
        CampaignWorld live = CampaignWorld.Create(setup);
        while (live.Tick < CampaignWorld.TicksPerHour - 1)
        {
            live.Advance(Array.Empty<SimCommand>());
        }

        (Army army, int abroad, _) = ArmyAbroad(live);
        City town = live.CityAt(abroad)!;
        Array.Clear(town.Stock);
        town.Stock[0] = stock;
        army.PlunderCarry = 0;
        int silver = live.Factions[army.Faction].Silver;
        int plundered = army.Plundered;
        CampaignWorld resumed = Restore(live);
        Assert.Equal(Hash(live), Hash(resumed));

        var raid = new ArmyRaidCommand { Tick = live.Tick, PlayerId = army.Faction, Sequence = 0, ArmyId = army.Id };
        live.Advance(new SimCommand[] { raid });
        resumed.Advance(new SimCommand[] { raid });

        Assert.Equal(expectedStock, town.Stock[0]);
        Assert.Equal(expectedStock, resumed.CityAt(abroad)!.Stock[0]);
        Assert.Equal(silver, live.Factions[army.Faction].Silver);
        Assert.Equal(plundered, army.Plundered);
        Assert.Equal(Hash(live), Hash(resumed));
        Assert.Equal(Hash(live), Hash(Restore(live)));

        CampaignWorld Restore(CampaignWorld source)
        {
            var writer = new SimWriter();
            source.Save(writer);
            CampaignWorld restored = CampaignWorld.Create(setup);
            restored.Load(new SimReader(writer.WrittenMemory));
            return restored;
        }
    }

    [Fact]
    public void SwordsForHireCostMoreWhenArmsAreDearAtTheSeat()
    {
        Simulation<CampaignWorld> simulation = Border(5);
        CampaignWorld world = simulation.World;
        Days(simulation, 1);
        Army band = world.Armies.First(a => a.IsAlive && a.Strength > 0);
        City seat = world.CityAt(world.CapitalOf(0))!;
        int[] arms = Enumerable.Range(0, world.CommodityList.Count).Where(c => world.CommodityList[c].Kind == CommodityKind.Arms).ToArray();
        foreach (int c in arms)
        {
            seat.Price[c] = 60;
        }

        Assert.Equal(CampaignWorld.ContractPay(band), world.ContractPayFor(band, 0));
        seat.Price[arms[0]] = 150;
        Assert.Equal(CampaignWorld.ContractPay(band) * 150 / 100, world.ContractPayFor(band, 0));
        seat.Price[arms[0]] = 400;
        Assert.Equal(CampaignWorld.ContractPay(band) * 2, world.ContractPayFor(band, 0));
    }

    [Fact]
    public void ACourtAtWarShortOfSilverBorrowsFromItsHousesAndPaysThemBack()
    {
        Simulation<CampaignWorld> simulation = Border(5);
        CampaignWorld world = simulation.World;
        Days(simulation, 1);
        Assert.True(world.AtWarWithAnyone(0));
        City town = world.Cities.First(c => world.Regions[c.Region].Owner == 0 && !world.IsSeat(c.Region));
        MerchantHouse house = world.FoundHouse(town);
        house.Capital = 100_000;
        world.Factions[0].Silver = 0;
        world.WarLoans();
        Assert.Equal(0, house.LentTo);
        Assert.Equal(300, world.Factions[0].Silver);
        Assert.Equal(70_000, house.Capital);
        Assert.Equal(36_000, house.Lent);
        Assert.Equal(36_000, world.DebtOf(0));

        // A full treasury pays the house back with its interest.
        world.Factions[0].Silver = 10_000;
        world.WarLoans();
        Assert.Equal(-1, house.LentTo);
        Assert.Equal(106_000, house.Capital);
        Assert.Equal(10_000 - 360, world.Factions[0].Silver);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.WarLoanRepaid && e.Value == house.Id);
    }

    [Fact]
    public void AWarLoanDiesWithItsTermAndSoursTheMerchants()
    {
        Simulation<CampaignWorld> simulation = Border(5);
        CampaignWorld world = simulation.World;
        Days(simulation, 1);
        City town = world.Cities.First(c => world.Regions[c.Region].Owner == 0 && !world.IsSeat(c.Region));
        MerchantHouse house = world.FoundHouse(town);
        house.Capital = 100_000;
        world.Factions[0].Silver = 0;
        world.WarLoans();
        Assert.Equal(0, house.LentTo);
        int merchant = Enumerable.Range(0, world.ClassList.Count).First(k => world.ClassList[k].Trades);
        town.Approval[merchant] = 60;
        world.Factions[0].Silver = 0;
        house.LentDay = world.Day - CampaignWorld.LoanTermDays - 1;
        world.WarLoans();
        Assert.Equal(-1, house.LentTo);
        Assert.Equal(0, house.Lent);
        Assert.Equal(60 - CampaignWorld.LoanTrust, town.Approval[merchant]);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.WarLoanBroken && e.Value == house.Id);

        world.WarLoans();
        Assert.Equal(25, world.LoanShareOf(house));
        Assert.Equal(175, world.Factions[0].Silver);
    }

    [Fact]
    public void ALevyLowersNewWarCreditEvenIfMerchantApprovalHasRecovered()
    {
        Simulation<CampaignWorld> simulation = Border(5);
        CampaignWorld world = simulation.World;
        Days(simulation, 1);
        int seat = world.CapitalOf(0);
        City city = world.CityAt(seat)!;
        MerchantHouse house = world.FoundHouse(city);
        house.Capital = 100_000;
        int merchant = Enumerable.Range(0, world.ClassList.Count).First(c => world.ClassList[c].Trades);
        city.Approval[merchant] = 60;
        Assert.Equal(CampaignWorld.LoanShare, world.LoanShareOf(house));

        simulation.Submit(Cmd(world, 0, new CityHouseCommand
        {
            Tick = 0, PlayerId = 0, Sequence = 0, Region = seat, House = house.Id, Action = HouseAction.Levy,
        }));
        simulation.Step();
        Assert.Equal(80_000, house.Capital);
        city.Approval[merchant] = 60;
        Assert.Equal(20, world.LoanShareOf(house));

        world.Factions[0].Silver = 0;
        world.WarLoans();
        Assert.Equal(160, world.Factions[0].Silver);
        Assert.Equal(19_200, world.DebtOf(0));

        house.LastLevyDay = world.Day - CampaignWorld.LevyDays;
        Assert.Equal(CampaignWorld.LoanShare, world.LoanShareOf(house));
        Assert.Equal(19_200, world.DebtOf(0));

        city.Approval[merchant] = 100;
        Assert.Equal(40, world.LoanShareOf(house));
    }

    [Fact]
    public void NewSoldiersTakeArmsOffTheStallsAndCostMoreWhenArmsAreDear()
    {
        Simulation<CampaignWorld> simulation = Border(5);
        CampaignWorld world = simulation.World;
        Days(simulation, 1);
        int seat = world.CapitalOf(0);
        City town = world.CityAt(seat)!;
        int[] arms = Enumerable.Range(0, world.CommodityList.Count).Where(c => world.CommodityList[c].Kind == CommodityKind.Arms).ToArray();
        foreach (int c in arms)
        {
            town.Price[c] = 80;
        }

        int cheap = world.RaisePrice(0, seat);
        town.Price[arms[0]] = 200;
        int dear = world.RaisePrice(0, seat);
        _output.WriteLine($"raise price {cheap} -> {dear}");
        Assert.True(cheap > 0);
        Assert.InRange(dear, cheap * 2 - 1, cheap * 2 + 1);

        town.Stock[arms[0]] = 50_000;
        world.TakeArmsForRecruits(seat, 300);
        Assert.Equal(20_000, town.Stock[arms[0]]);
    }

    [Fact]
    public void DearBreadSoursTheCommonersAndCrownDebtsSourTheMerchants()
    {
        Simulation<CampaignWorld> simulation = Border(5);
        CampaignWorld world = simulation.World;
        Days(simulation, 1);
        int Bloc(string name) => Enumerable.Range(0, world.BlocList.Count).First(b => world.BlocList[b].Id.Name == name);
        int commoners = Bloc("commoners");
        int nobles = Bloc("nobles");
        int merchants = Bloc("merchants");
        int[] staples = Staples(world);
        foreach (City town in world.Cities.Where(c => world.Regions[c.Region].Owner == 0))
        {
            foreach (int c in staples)
            {
                town.Price[c] = 100;
            }
        }

        Assert.Equal(100, world.BreadPriceOf(0));
        Assert.Equal(0, world.BlocBreakdownOf(0, commoners).Market);
        foreach (City town in world.Cities.Where(c => world.Regions[c.Region].Owner == 0))
        {
            foreach (int c in staples)
            {
                town.Price[c] = 160;
            }
        }

        Assert.Equal(160, world.BreadPriceOf(0));
        Assert.Equal(-12, world.BlocBreakdownOf(0, commoners).Market);
        Assert.Equal(6, world.BlocBreakdownOf(0, nobles).Market);

        City lender = world.Cities.First(c => world.Regions[c.Region].Owner == 0);
        MerchantHouse house = world.FoundHouse(lender);
        house.LentTo = 0;
        house.Lent = 50_000;
        Assert.Equal(-15, world.BlocBreakdownOf(0, merchants).Market);
    }

    /// <summary>The famine's place in the world's list of hard and good times (index 0 may be a good time).</summary>
    private static int FamineIndex(CampaignWorld world)
    {
        for (int i = 0; i < world.HardshipList.Count; i++)
        {
            if (world.HardshipList[i].Id.Value == "core:hardship/famine")
            {
                return i;
            }
        }

        throw new KeyNotFoundException("core:hardship/famine");
    }
}
