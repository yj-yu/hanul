using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignCampProvisionTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Fact]
    public void PreparingOrderShipsOnceAndMovesTheThreeLedgersInTheSameTick()
    {
        var (setup, run, hero, quote) = ReadyCamp();
        CampaignWorld world = run.World;
        byte[] before = Save(world);
        var control = Load(setup, before);
        Assert.Null(control.World.CampProvisionsOf(hero));
        Assert.Equal(before, Save(control.World));
        Assert.Equal(Hash(world), Hash(control.World));

        Submit(run, hero, quote, 1);
        Submit(run, hero, quote, 2);
        run.Step();
        control.Step();
        Assert.Equal(CampProvisionStatus.Preparing, world.CampProvisionsOf(hero)?.Status);
        Assert.Equal(Ledgers(control.World, hero, quote), Ledgers(world, hero, quote));
        Assert.Equal(CampProvisionBlock.Pending, world.QuoteCampProvisions(world.CharacterById(hero)!, quote.Army, quote.Source).Block);

        byte[] preparing = Save(world);
        var replay = Load(setup, preparing);
        Assert.Equal(Hash(world), Hash(replay.World));
        Assert.Equal(world.CampProvisionsOf(hero), replay.World.CampProvisionsOf(hero));
        AdvanceToDelivery(run, quote);
        AdvanceToDelivery(control, quote);
        AdvanceToDelivery(replay, quote);
        Assert.Equal(Ledgers(control.World, hero, quote), Ledgers(world, hero, quote));

        StabilizeSale(world, quote);
        StabilizeSale(control.World, quote);
        StabilizeSale(replay.World, quote);
        var beforeArrival = Ledgers(control.World, hero, quote);
        int strength = world.ArmyById(quote.Army)!.Strength;
        run.Step();
        control.Step();
        replay.Step();
        Assert.Equal(Hash(world), Hash(replay.World));
        var receipt = world.CampProvisionsOf(hero)!;
        Assert.Equal(CampProvisionStatus.Delivered, receipt.Status);
        Assert.InRange(receipt.PaidSilver, 1, quote.MaxSilver);
        var afterArrival = Ledgers(world, hero, quote);
        Assert.Equal(beforeArrival.Silver - receipt.PaidSilver, afterArrival.Silver);
        Assert.Equal(beforeArrival.Stock - quote.Grain, afterArrival.Stock);
        Assert.Equal(beforeArrival.Coffer + receipt.PaidSilver * 100L, afterArrival.Coffer);
        Assert.Equal(beforeArrival.Food + Fix64.FromFraction(quote.Grain, strength * (long)CampaignWorld.SoldierGrain), afterArrival.Food);
        Assert.Equal(beforeArrival.FactionSilver, afterArrival.FactionSilver);
        Assert.Equal(beforeArrival.ArmyBill, afterArrival.ArmyBill);

        run.Step();
        Assert.Equal(afterArrival, Ledgers(world, hero, quote));
        Assert.Equal(Hash(world), Hash(Load(setup, Save(world)).World));

        Army campArmy = world.ArmyById(quote.Army)!;
        Assert.Null(world.SupplyDepotOf(campArmy));
        int nextDay = (world.Day + 1) * CampaignWorld.TicksPerDay;
        run.Run(nextDay - world.Tick);
        Assert.Equal(afterArrival.Food - Fix64.One, campArmy.Food);
    }

    [Theory]
    [InlineData(CampProvisionBlock.Alliance)]
    [InlineData(CampProvisionBlock.Ownership)]
    [InlineData(CampProvisionBlock.Camp)]
    [InlineData(CampProvisionBlock.Stock)]
    [InlineData(CampProvisionBlock.Silver)]
    [InlineData(CampProvisionBlock.Price)]
    public void ChangedConditionsCancelAtArrivalWithoutTakingAnything(CampProvisionBlock block)
    {
        var (_, run, hero, quote) = ReadyCamp();
        CampaignWorld world = run.World;
        Submit(run, hero, quote, 1);
        run.Step();
        AdvanceToDelivery(run, quote);
        StabilizeSale(world, quote);
        City town = world.CityAt(quote.Source)!;
        switch (block)
        {
            case CampProvisionBlock.Alliance:
                world.SetStance(world.ArmyById(quote.Army)!.Faction, quote.SourceFaction, Stance.Peace);
                break;
            case CampProvisionBlock.Ownership:
                world.Regions[quote.Source].Owner = 2;
                break;
            case CampProvisionBlock.Camp:
                world.ArmyById(quote.Army)!.Node = world.CapitalOf(0);
                break;
            case CampProvisionBlock.Stock:
                town.Stock[quote.Commodity] = town.Desired[quote.Commodity] + quote.Grain - 1;
                break;
            case CampProvisionBlock.Silver:
                world.CharacterById(hero)!.Silver = 0;
                break;
            case CampProvisionBlock.Price:
                town.Price[quote.Commodity] = 10000;
                break;
        }

        var prior = Ledgers(world, hero, quote);
        run.Step();
        var order = world.CampProvisionsOf(hero)!;
        Assert.Equal(CampProvisionStatus.Cancelled, order.Status);
        Assert.Equal(block, order.Block);
        Assert.Equal(0, order.PaidSilver);
        Assert.Equal(prior, Ledgers(world, hero, quote));
    }

    [Fact]
    public void APlayerCannotOrderForAnotherGeneralOrForageTheirOwnMarket()
    {
        var (_, run, hero, quote) = ReadyCamp();
        CampaignWorld world = run.World;
        var person = world.CharacterById(hero)!;
        int owner = world.Regions[quote.Source].Owner;
        world.Regions[quote.Source].Owner = 0;
        Assert.Equal(CampProvisionBlock.Alliance, world.QuoteCampProvisions(person, quote.Army, quote.Source).Block);
        world.Regions[quote.Source].Owner = owner;
        var prior = Ledgers(world, hero, quote);
        run.Submit(new RequestCampProvisionsCommand { Tick = world.Tick, PlayerId = 0, Sequence = 1, Quote = quote });
        run.Step();
        Assert.Null(world.CampProvisionsOf(hero));
        Assert.Equal(prior, Ledgers(world, hero, quote));
    }

    private static (CampaignSetup Setup, Simulation<CampaignWorld> Run, int Hero, CampProvisionQuote Quote) ReadyCamp()
    {
        ContentDatabase content = Content.Value;
        ContentId hanmoe = ContentId.Parse("core:culture/hanmoe");
        ContentId cheonwon = ContentId.Parse("core:culture/cheonwon");
        ContentId amanagi = ContentId.Parse("core:culture/amanagi");
        CampaignSetup border = CampaignSetup.BorderWar(content, 811, hanmoe, cheonwon);
        Region amanagiSeat = content.Regions.First(region => region.Culture == amanagi && region.Capital);
        var faction = new FactionSetup(amanagi, content.GetCulture(amanagi).Names);
        var setup = new CampaignSetup(content, border.Seed, border.Factions.Append(faction).ToArray(),
            [border.Armies.First(a => a.Faction == 0), border.Armies.First(a => a.Faction == 1)],
            border.Regions.Append(amanagiSeat).ToArray());
        var run = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = run.World;
        world.SetStance(0, 1, Stance.Alliance);
        world.SetStance(0, 2, Stance.War);
        Army army = world.Armies.Single(a => a.IsAlive && a.Faction == 0 && !a.Militia);
        var hero = world.CharacterById(army.General)!;
        int source = Enumerable.Range(0, world.Regions.Count).Single(r => world.RegionData(r).Id.Name == "cheonghahyeon");
        int camp = world.CapitalOf(1);
        world.Armies.First(a => a.IsAlive && a.Faction == 1).Node = camp;

        army.Node = source;
        army.Food = Fix64.FromInt(4);
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        run.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = player, Sequence = 0, CharacterId = hero.Id });
        run.Step();
        Assert.Equal(CampProvisionBlock.Gratitude, GetBlockBeforeHelping());
        hero.Silver = 5000;
        int kindness = world.KindnessesAt(source)[0];
        while (world.GratitudeOf(hero.Id, source) < CampaignWorld.CampProvisionGratitude)
        {
            world.DoKindness(hero, kindness);
        }

        army.Node = camp;
        City city = world.CityAt(source)!;
        city.Peril = 0;
        for (int commodity = 0; commodity < city.Stock.Length; commodity++)
        {
            city.Stock[commodity] = city.Desired[commodity] + 200000;
            city.Price[commodity] = 100;
        }
        var (offer, block) = world.QuoteCampProvisions(hero, army.Id, source);
        Assert.Equal(CampProvisionBlock.None, block);
        CampProvisionQuote quote = Assert.IsType<CampProvisionQuote>(offer);
        Assert.Equal(army.Strength * (long)CampaignWorld.SoldierGrain, quote.Grain);
        return (setup, Load(setup, Save(world)), hero.Id, quote);

        CampProvisionBlock GetBlockBeforeHelping()
        {
            army.Node = camp;
            var current = world.QuoteCampProvisions(hero, army.Id, source).Block;
            army.Node = source;
            return current;
        }
    }

    private static void Submit(Simulation<CampaignWorld> run, int hero, CampProvisionQuote quote, int sequence) =>
        run.Submit(new RequestCampProvisionsCommand
        {
            Tick = run.World.Tick,
            PlayerId = CampaignWorld.HeroPlayerId(hero),
            Sequence = sequence,
            Quote = quote,
        });

    private static void AdvanceToDelivery(Simulation<CampaignWorld> run, CampProvisionQuote quote)
    {
        Assert.True(run.World.Tick < quote.DueTick);
        run.Run(quote.DueTick - run.World.Tick - 1);
    }

    private static void StabilizeSale(CampaignWorld world, CampProvisionQuote quote)
    {
        City city = world.CityAt(quote.Source)!;
        city.Stock[quote.Commodity] = city.Desired[quote.Commodity] + quote.Grain + 500L;
        city.Price[quote.Commodity] = 100;
        city.Peril = 0;
    }

    private static (int Silver, long Stock, long Coffer, Fix64 Food, int FactionSilver, long ArmyBill) Ledgers(
        CampaignWorld world, int hero, CampProvisionQuote quote)
    {
        City city = world.CityAt(quote.Source)!;
        Army army = world.ArmyById(quote.Army)!;
        return (world.CharacterById(hero)!.Silver, city.Stock[quote.Commodity], city.Coffer, army.Food,
            world.Factions[quote.SourceFaction].Silver, city.ArmyBought);
    }

    private static byte[] Save(CampaignWorld world)
    {
        var writer = new SimWriter();
        world.Save(writer);
        return writer.ToArray();
    }

    private static Simulation<CampaignWorld> Load(CampaignSetup setup, byte[] snapshot)
    {
        CampaignWorld world = CampaignWorld.Create(setup);
        var reader = new SimReader(snapshot);
        world.Load(reader);
        Assert.True(reader.EndOfData);
        return new Simulation<CampaignWorld>(world);
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hash = new StateHasher();
        world.WriteHash(hash);
        return hash.Finish();
    }
}
