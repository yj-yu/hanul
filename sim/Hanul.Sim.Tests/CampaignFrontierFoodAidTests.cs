using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignFrontierFoodAidTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Fish = ContentId.Parse("core:commodity/fish");

    [Fact]
    public void ALocalDonationMovesOnlyWholeUnitsTheWarShortMarketStillNeeds()
    {
        var (world, setup, hero, town, _, food) = Start();
        var quote = Assert.IsType<FrontierFoodAidQuote>(world.FrontierFoodAidOf(hero, town.Region, food));
        Assert.Equal(4, quote.Units);
        int purse = hero.Silver;
        long coffer = town.Coffer;
        long[] others = (long[])town.Stock.Clone();
        var bag = world.WayfarerOf(hero.Id)!;
        world.Advance(new SimCommand[] { Aid(world, hero, quote), Aid(world, hero, quote, 1) });

        Assert.Equal(4, bag.Satchel[food]);
        Assert.Equal(7_999, town.Stock[food]);
        CampaignEvent receipt = Assert.Single(world.Events, e => e.Kind == CampaignEventKind.MarketFoodDonated);
        Assert.Equal((town.Region, hero.Id, food, 4, world.MarketFoodAt(town.Region).Coverage),
            (receipt.Region, receipt.CharacterA, receipt.Value, receipt.Amount, receipt.People));
        Assert.Equal(purse, hero.Silver);
        Assert.Equal(coffer, town.Coffer);
        foreach (int c in Enumerable.Range(0, others.Length).Where(c => c != food))
        {
            Assert.Equal(others[c], town.Stock[c]);
        }

        Assert.Null(world.FrontierFoodAidOf(hero, town.Region, food));
        Assert.Equal(Hash(world), Hash(Restore(world, setup)));
    }

    [Fact]
    public void PartialAidKeepsTheRestAndRejectsARepeatedQuote()
    {
        var (world, setup, hero, town, _, food) = Start();
        var quote = Assert.IsType<FrontierFoodAidQuote>(world.FrontierFoodAidOf(hero, town.Region, food));
        var partial = Aid(world, hero, quote) with { Quantity = 1 };
        world.Advance(new SimCommand[] { partial, partial with { Sequence = 1 } });

        Assert.Equal(7, world.WayfarerOf(hero.Id)!.Satchel[food]);
        Assert.Equal(4_999, town.Stock[food]);
        Assert.Equal(Hash(world), Hash(Restore(world, setup)));

        var remaining = Assert.IsType<FrontierFoodAidQuote>(world.FrontierFoodAidOf(hero, town.Region, food));
        Assert.Equal(3, remaining.Units);
        world.Advance(new SimCommand[] { Aid(world, hero, remaining, 2) });
        Assert.Equal(4, world.WayfarerOf(hero.Id)!.Satchel[food]);
        Assert.Equal(7_999, town.Stock[food]);
    }

    [Theory]
    [InlineData("enemy")]
    [InlineData("wrong town")]
    [InlineData("departed")]
    [InlineData("no longer at war here")]
    [InlineData("changed stock")]
    [InlineData("subunit deficit")]
    [InlineData("more units")]
    [InlineData("no satchel")]
    [InlineData("invalid quantity")]
    [InlineData("other player")]
    public void InvalidOrStaleOffersChangeNeitherTheCashNorTheStocks(string mode)
    {
        var (world, setup, hero, town, army, food) = Start();
        var quote = Assert.IsType<FrontierFoodAidQuote>(world.FrontierFoodAidOf(hero, town.Region, food));
        int away = world.LinksOf(town.Region).First();
        switch (mode)
        {
            case "enemy": hero.Faction = army.Faction; break;
            case "wrong town": quote = quote with { Region = away }; break;
            case "departed": hero.TravelTo = away; hero.ArriveTick = world.Tick + 150; break;
            case "no longer at war here": army.Node = away; army.Raiding = false; break;
            case "changed stock": town.Stock[food]++; break;
            case "subunit deficit": town.Stock[food] = 600; town.Desired[food] = 1_300; break;
            case "more units": quote = quote with { Units = quote.Units + 1 }; break;
            case "no satchel": world.WayfarerOf(hero.Id)!.Satchel[food] = 0; break;
        }

        var control = Restore(world, setup);
        var transaction = Aid(world, hero, quote);
        world.Advance(new SimCommand[] { mode switch
        {
            "other player" => transaction with { PlayerId = 0 },
            "invalid quantity" => transaction with { Quantity = quote.Units + 1 },
            _ => transaction,
        } });
        control.Advance(Array.Empty<SimCommand>());
        Assert.Equal(Hash(control), Hash(world));
    }

    private static (CampaignWorld World, CampaignSetup Setup, Character Hero, City City, Army Raid, int Food) Start()
    {
        var setup = CampaignSetup.BorderWar(Content.Value, 211, ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon"));
        CampaignWorld world = CampaignWorld.Create(setup);
        Character hero = world.CharacterById(27)!;
        int region = 3;
        hero.Region = region;
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        world.Advance(new SimCommand[] { new ClaimHeroCommand { Tick = 0, PlayerId = player, Sequence = 0, CharacterId = hero.Id } });

        var source = (from way in Enumerable.Range(0, world.Ways.Count)
            where world.Ways[way].A == region || world.Ways[way].B == region
            let wild = world.WildOf(world.Ways[way])
            from i in Enumerable.Range(0, wild.Gathers.Count)
            where wild.Gathers[i].Commodity == Fish && world.GatherObstacle(hero, way, i) is null
            select (Way: way, Gather: i)).First();
        world.Advance(new SimCommand[] { new GatherWildCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, Way = source.Way, Gather = source.Gather } });
        while (world.IsBusy(hero))
        {
            world.Advance(Array.Empty<SimCommand>());
        }

        int food = world.CommodityIndexOf(Fish);
        world.WayfarerOf(hero.Id)!.Satchel[food] = 8;
        City town = world.CityAt(region)!;
        town.Stock[food] = 3_999;
        town.Desired[food] = 8_000;
        Army raid = world.Armies.First(a => a.IsAlive && a.Faction >= 0 && world.AtWar(a.Faction, world.Regions[region].Owner));
        raid.Node = region;
        raid.Raiding = true;
        raid.State = ArmyState.Idle;
        return (world, setup, hero, town, raid, food);
    }

    private static CampaignWorld Restore(CampaignWorld world, CampaignSetup setup)
    {
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld loaded = CampaignWorld.Create(setup);
        loaded.Load(new SimReader(writer.WrittenMemory));
        return loaded;
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        world.WriteHash(hasher);
        return hasher.Finish();
    }

    private static DonateFrontierFoodCommand Aid(CampaignWorld world, Character hero, FrontierFoodAidQuote offer, int sequence = 0) =>
        new() { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = sequence, Offer = offer };
}
