using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CompanionReleaseTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Fact]
    public void ASecondOrderPaysNothingAndTheCompanySurvivesReload()
    {
        var (world, hero, captive) = AtPrison();
        int total = world.RansomPrice(captive) / 2;
        Assert.Equal(total, world.CompanionReleaseTotal(captive));
        int reserve = 7 * world.WageOf(hero, captive);
        captive.Silver = reserve + 9;
        hero.Silver = total * 2;
        int treasury = world.Factions[captive.HeldBy].Silver;
        ulong before = Hash(world);
        var order = Order(world, hero, captive);
        Assert.Equal(total - 9, order.Price);
        Assert.Equal(before, Hash(world));

        CampaignWorld replay = Reload(world);
        world.Advance([order, order with { Sequence = 2 }]);
        replay.Advance([order]);
        Assert.Equal(Hash(replay), Hash(world));
        Assert.Equal(replay.Events.ToArray(), world.Events.ToArray());
        Assert.Equal(total * 2 - order.Price, hero.Silver);
        Assert.Equal(reserve, captive.Silver);
        Assert.Equal(treasury + total, world.Factions[order.Captor].Silver);
        Assert.Equal((CharacterPost.Companion, hero.Id, -1, -1), (captive.Post, captive.Follows, captive.HeldBy, captive.Faction));
        Assert.Equal(53, captive.Loyalty);
        Assert.Equal(-1, world.CompanionReleasePrice(hero, captive));
        Assert.Collection(world.Events.Where(e => e.CharacterA == captive.Id),
            freed => Assert.Equal((CampaignEventKind.CharacterReleased, order.Captor, total), (freed.Kind, freed.Faction, freed.Amount)),
            joined => Assert.Equal((CampaignEventKind.CompanionJoined, hero.Id, order.Price), (joined.Kind, joined.CharacterB, joined.Amount)));

        CampaignWorld saved = Reload(world);
        Character returned = saved.CharacterById(captive.Id)!;
        Assert.Equal(hero.Id, returned.Follows);
        Assert.Contains(new Deed(world.Day, DeedKind.Freed, order.Captor), returned.Deeds);
        Assert.Contains(new Deed(world.Day, DeedKind.JoinedCompany, hero.Id), returned.Deeds);
        Assert.Contains(new Deed(world.Day, DeedKind.TookCompanion, captive.Id), saved.CharacterById(hero.Id)!.Deeds);
        WorldInvariants.Check(saved, saved.Day);
    }

    [Fact]
    public void AWealthyCaptivePaysAtMostTwoThirdsAndTheHeroCanSeeAnUnaffordablePrice()
    {
        var (world, hero, captive) = AtPrison();
        int total = world.RansomPrice(captive) / 2;
        int contribution = total * 2 / 3;
        captive.Silver = 2 * total;
        hero.Silver = total - contribution - 1;
        var order = Order(world, hero, captive);
        Assert.Equal(hero.Silver + 1, order.Price);
        AssertRefused(world, hero, captive, order);

        hero.Silver++;
        world.Advance([order with { Tick = world.Tick }]);
        Assert.Equal(0, hero.Silver);
        Assert.Equal(2 * total - contribution, captive.Silver);
        Assert.Equal(hero.Id, captive.Follows);
    }

    [Fact]
    public void TheOrderRequiresTheSameCaptorAndPriceAndTheHeroMustStillBeHere()
    {
        var (world, hero, captive) = AtPrison();
        captive.Silver = 7 * world.WageOf(hero, captive) + 1;
        var order = Order(world, hero, captive);
        Assert.True(order.Price > 0);
        AssertRefused(world, hero, captive, order with { Captor = 1 });

        captive.Silver--;
        Assert.Equal(order.Price + 1, world.CompanionReleasePrice(hero, captive));
        AssertRefused(world, hero, captive, order with { Tick = world.Tick });

        var current = Order(world, hero, captive);
        hero.TravelTo = world.LinksOf(hero.Region)[0];
        hero.ArriveTick = world.Tick + CampaignWorld.TicksPerDay;
        Assert.Equal(-1, world.CompanionReleasePrice(hero, captive));
        AssertRefused(world, hero, captive, current);
    }

    [Fact]
    public void OnlyTheCaptivesOwnMemoryOfTheDefeatThatLedToThisCaptureCounts()
    {
        var (world, hero, captive) = AtPrison(sharedDefeat: false);
        var battle = new Memory(world.Day, MemoryKind.FoughtBeside, hero.Id, hero.Region, 0);
        world.SoulOf(captive.Id)!.Remember(battle with { Value = 1 });
        world.SoulOf(hero.Id)!.Remember(battle with { Other = captive.Id });
        Assert.Equal(-1, world.CompanionReleasePrice(hero, captive));
        AssertRefused(world, hero, captive, Order(world, hero, captive));

        world.SoulOf(captive.Id)!.Remember(battle);
        var order = Order(world, hero, captive);
        Assert.True(order.Price > 0);
        captive.Faction = 1;
        Assert.Equal(-1, world.CompanionReleasePrice(hero, captive));
        AssertRefused(world, hero, captive, order);
        captive.Faction = -1;

        // A later capture by the same court in the same place and on the same day is a different captivity.
        world.Advance([new PrisonerCommand
        {
            Tick = world.Tick, PlayerId = order.Captor, Sequence = 0, CharacterId = captive.Id, Fate = PrisonerFate.Release,
        }]);
        Assert.Equal(CharacterPost.Drifter, captive.Post);
        world.Capture(captive, order.Captor, hero.Region);
        world.ClearEvents();
        Assert.Equal(-1, world.CompanionReleasePrice(hero, captive));
        AssertRefused(world, hero, captive, order with { Tick = world.Tick });
    }

    [Fact]
    public void ARescueCostsOnlyTheSurvivorAndBothRememberItAcrossReloads()
    {
        var (world, hero, survivor, accept) = AfterRout();
        int reserve = 7 * world.WageOf(hero, survivor);
        int treasury = world.Factions[accept.Captor].Silver;
        ulong before = Hash(world);
        Assert.Equal(accept.Price, world.CompanionRescuePrice(hero, survivor));
        Assert.Equal(before, Hash(world));

        CampaignWorld replay = Reload(world);
        CampaignWorld waiting = Reload(world);
        waiting.Advance([]);
        world.Advance([accept, accept with { Sequence = 2 }]);
        replay.Advance([accept]);
        Assert.Equal(Hash(replay), Hash(world));
        Assert.Equal(waiting.Random.State, world.Random.State);
        Assert.Equal((4, reserve, treasury + accept.Price), (hero.Silver, survivor.Silver, world.Factions[accept.Captor].Silver));
        Assert.Equal((CharacterPost.Drifter, -1, -1), (hero.Post, hero.HeldBy, hero.Faction));
        Assert.Equal((CharacterPost.Companion, hero.Id, world.StartingLoyaltyOf(survivor)), (survivor.Post, survivor.Follows, survivor.Loyalty));
        Assert.Equal(-1, world.CompanionRescuePrice(hero, survivor));
        Assert.Single(world.Events, e => e.Kind == CampaignEventKind.CharacterReleased && e.CharacterA == hero.Id && e.Amount == accept.Price);
        Assert.Single(world.Events, e => e.Kind == CampaignEventKind.CompanionJoined && e.CharacterA == survivor.Id && e.Amount == 0);

        CampaignWorld saved = Reload(world);
        Assert.Contains(new Memory(world.Day, MemoryKind.RescuedByCompanion, survivor.Id, hero.Region, accept.Price), saved.SoulOf(hero.Id)!.Memories);
        Assert.Contains(new Memory(world.Day, MemoryKind.RescuedLeader, hero.Id, hero.Region, accept.Price), saved.SoulOf(survivor.Id)!.Memories);
        WorldInvariants.Check(saved, saved.Day);
    }

    [Fact]
    public void TheSurvivorCanDeclineAndTheOrderCannotOverrideTheirDecision()
    {
        var (world, hero, survivor, accept) = AfterRout();
        survivor.TraitA = CharacterTrait.Charming;
        survivor.TraitB = CharacterTrait.Cruel;
        Assert.Equal(0, world.CompanionRescuePrice(hero, survivor));
        survivor.ChangeRelation(hero.Id, 30);
        Assert.Equal(accept.Price, world.CompanionRescuePrice(hero, survivor));
        survivor.Silver--;
        Assert.Equal(0, world.CompanionRescuePrice(hero, survivor));
        int purse = survivor.Silver;
        world.Advance([accept, accept with { Sequence = 2, Price = 0 }]);
        Assert.Equal((CharacterPost.Prisoner, accept.Captor, purse), (hero.Post, hero.HeldBy, survivor.Silver));
    }

    [Fact]
    public void OnlyTheCapturedHeroCanAcceptTheCurrentSurvivorsOffer()
    {
        var (world, hero, survivor, accept) = AfterRout();
        CampaignWorld waiting = Reload(world);
        waiting.Advance([]);
        world.Advance([accept with { PlayerId = -1 }, accept with { PlayerId = 0 },
            accept with { Captor = 1 }, accept with { Price = accept.Price - 1, Sequence = 2 },
            accept with { PlayerId = CampaignWorld.HeroPlayerId(survivor.Id) }]);
        Assert.Equal(Hash(waiting), Hash(world));

        hero.Faction = 1;
        Assert.Equal(-1, world.CompanionRescuePrice(hero, survivor));
        hero.Faction = -1;
        survivor.TravelTo = world.LinksOf(hero.Region)[0];
        Assert.Equal(-1, world.CompanionRescuePrice(hero, survivor));
        survivor.TravelTo = -1;
        Soul soul = world.SoulOf(survivor.Id)!;
        Memory battle = soul.Memories[^1];
        soul.Memories[^1] = battle with { Other = -1 };
        Assert.Equal(-1, world.CompanionRescuePrice(hero, survivor));
        soul.Memories[^1] = battle;
        Assert.Equal(accept.Price, world.CompanionRescuePrice(hero, survivor));
        world.Record(survivor, DeedKind.JoinedCompany, hero.Id);
        world.Record(survivor, DeedKind.PartedWays, hero.Id);
        Assert.Equal(-1, world.CompanionRescuePrice(hero, survivor));
        world.Advance([accept with { Tick = world.Tick }]);
        Assert.Equal(CharacterPost.Prisoner, hero.Post);
    }

    private static CampaignWorld Border() => CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, 100,
        ContentId.Parse("core:culture/hanmoe"), ContentId.Parse("core:culture/cheonwon")));

    private static (CampaignWorld World, Character Hero, Character Other) AtCamp()
    {
        CampaignWorld world = Border();
        var drifters = world.People.Where(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.IsAdultAt(world.Day, world.DaysPerYear));
        Character hero = drifters.First();
        Character captive = drifters.First(p => p.Id != hero.Id);
        hero.Region = world.CapitalOf(0);
        hero.Silver = 1000;
        world.Advance([new ClaimHeroCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id,
        }]);
        return (world, hero, captive);
    }

    private static (CampaignWorld, Character, Character, AcceptCompanionRescueCommand) AfterRout()
    {
        var (world, hero, survivor) = AtCamp();
        hero.Silver = 4;
        survivor.Post = CharacterPost.Companion;
        survivor.Follows = hero.Id;
        survivor.TraitA = CharacterTrait.Cautious;
        survivor.TraitB = CharacterTrait.Kind;
        survivor.ChangeRelation(hero.Id, 10 - survivor.RelationWith(hero.Id));
        world.Record(hero, DeedKind.Defeat, hero.Region);
        world.Record(survivor, DeedKind.Defeat, hero.Region);
        world.SoulOf(survivor.Id)!.Remember(new Memory(world.Day, MemoryKind.FoughtBeside, hero.Id, hero.Region, 0));
        world.Capture(hero, 0, hero.Region);
        world.ClearEvents();
        int price = world.CompanionReleaseTotal(hero);
        survivor.Silver = price + 7 * world.WageOf(hero, survivor);
        return (world, hero, survivor, new AcceptCompanionRescueCommand
        {
            Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1,
            CharacterId = survivor.Id, Captor = hero.HeldBy, Price = price,
        });
    }

    private static (CampaignWorld World, Character Hero, Character Captive) AtPrison(bool sharedDefeat = true)
    {
        var (world, hero, captive) = AtCamp();

        // A starting companion can fall into captivity without ever having a JoinedCompany deed.
        world.Record(captive, DeedKind.Defeat, hero.Region);
        if (sharedDefeat)
        {
            captive.Post = CharacterPost.Companion;
            captive.Follows = hero.Id;
            captive.Loyalty = 53;
            world.SoulOf(captive.Id)!.Remember(new Memory(world.Day, MemoryKind.FoughtBeside, hero.Id, hero.Region, 0));
        }

        world.Capture(captive, 0, hero.Region);
        world.ClearEvents();
        return (world, hero, captive);
    }

    private static RedeemCompanionCommand Order(CampaignWorld world, Character hero, Character captive) => new()
    {
        Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1, CharacterId = captive.Id,
        Captor = captive.HeldBy, Price = world.CompanionReleasePrice(hero, captive),
    };

    private static void AssertRefused(CampaignWorld world, Character hero, Character captive, RedeemCompanionCommand order)
    {
        int captor = captive.HeldBy;
        var balances = (hero.Silver, captive.Silver, world.Factions[captor].Silver);
        world.Advance([order]);
        Assert.Equal(balances, (hero.Silver, captive.Silver, world.Factions[captor].Silver));
        Assert.Equal((CharacterPost.Prisoner, captor, -1), (captive.Post, captive.HeldBy, captive.Follows));
        Assert.DoesNotContain(world.Events, e => e.Kind is CampaignEventKind.CharacterReleased or CampaignEventKind.CompanionJoined);
    }

    private static CampaignWorld Reload(CampaignWorld world)
    {
        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld saved = Border();
        var reader = new SimReader(writer.WrittenMemory);
        saved.Load(reader);
        Assert.True(reader.EndOfData);
        Assert.Equal(Hash(world), Hash(saved));
        return saved;
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hash = new StateHasher();
        hash.Add(world.Tick);
        world.WriteHash(hash);
        return hash.Finish();
    }
}
