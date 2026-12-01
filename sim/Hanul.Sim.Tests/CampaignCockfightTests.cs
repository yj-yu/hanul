using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// Cockfights: a hero buys a bird at the town cockpit, feeds it toward its line's cap, and on market day sets it
/// against the champion for a stake; wins pay the stake, losses cost it and wound the bird; birds survive save and
/// load. Every test runs the world invariants.
/// </summary>
public sealed class CampaignCockfightTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void AHeroBuysAndFeedsABirdUpToItsCap()
    {
        Simulation<CampaignWorld> simulation = Border(131);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        hero.Silver = 500;
        Assert.NotEmpty(world.FowlsAt(world.LocationOf(hero)));
        int line = world.FowlToBuy(hero, -1);
        FowlDef def = world.FowlDefs[line];

        simulation.Submit(new BuyRoosterCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1 });
        simulation.Step();
        Rooster bird = Assert.Single(world.RoostersOf(hero.Id));
        Assert.Equal(def.Power, bird.Power);
        Assert.Equal(500 - def.Price, hero.Silver);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.RoosterBought && e.CharacterA == hero.Id && e.ArmyA == bird.Id);

        Assert.Null(world.FeedRoosterObstacle(hero, bird.Id));
        world.FeedRooster(hero, bird);
        Assert.Equal(def.Power + CampaignWorld.RoosterFeedGain, bird.Power);
        Assert.Equal("fed", world.FeedRoosterObstacle(hero, bird.Id));
        bird.Power = bird.Cap;
        bird.FedDay = -1;
        Assert.Equal("full", world.FeedRoosterObstacle(hero, bird.Id));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AStrongBirdWinsTheStakeOnMarketDay()
    {
        Simulation<CampaignWorld> simulation = Border(132);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        hero.Silver = 500;
        int region = world.LocationOf(hero);
        StepDays(simulation, world.DaysToCockpit(region, world.Day));
        Assert.True(world.IsCockpitDay(region, world.Day));
        Rooster bird = world.BuyRooster(hero, world.FowlToBuy(hero, -1));
        bird.Cap = 80;
        bird.Power = 80;
        int silver = hero.Silver;
        Assert.Null(world.FightRoosterObstacle(hero, bird.Id, 50));

        Assert.True(world.FightRooster(hero, bird, 50));
        Assert.Equal(silver + 50, hero.Silver);
        Assert.Equal(1, bird.Wins);
        Assert.Equal("fought", world.FightRoosterObstacle(hero, bird.Id, 50));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.CockfightWon && e.CharacterA == hero.Id && e.Amount == 50);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AWeakBirdLosesTheStakeAndIsWounded()
    {
        Simulation<CampaignWorld> simulation = Border(133);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        hero.Silver = 500;
        int region = world.LocationOf(hero);
        StepDays(simulation, world.DaysToCockpit(region, world.Day));
        Rooster bird = world.BuyRooster(hero, world.FowlToBuy(hero, -1));
        bird.Power = 10;
        int silver = hero.Silver;

        Assert.False(world.FightRooster(hero, bird, 20));
        Assert.Equal(silver - 20, hero.Silver);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.CockfightLost && e.CharacterA == hero.Id);
        Rooster? left = world.RoosterById(bird.Id);
        Assert.True(left is null || left.Power == 10 - CampaignWorld.CockWound);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ThePitIsClosedOffMarketDayAndStakesAreBounded()
    {
        Simulation<CampaignWorld> simulation = Border(134);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        hero.Silver = 500;
        int region = world.LocationOf(hero);
        Rooster bird = world.BuyRooster(hero, world.FowlToBuy(hero, -1));
        StepDays(simulation, world.DaysToCockpit(region, world.Day) + 1);
        Assert.Equal("closed", world.FightRoosterObstacle(hero, bird.Id, 20));
        StepDays(simulation, world.DaysToCockpit(region, world.Day));
        Assert.Equal("stake", world.FightRoosterObstacle(hero, bird.Id, CampaignWorld.CockStakeMin - 1));
        Assert.Equal("none", world.FightRoosterObstacle(hero, bird.Id + 99, 20));
        while (world.RoostersOf(hero.Id).Count < CampaignWorld.MaxRoosters)
        {
            world.BuyRooster(hero, world.FowlToBuy(hero, -1));
        }

        Assert.Equal("full", world.BuyRoosterObstacle(hero, -1));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ATravellerCannotBuyOrFightAtTheDepartureCockpitUntilReturning()
    {
        Simulation<CampaignWorld> simulation = Border(132);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        int origin = world.LocationOf(hero);
        StepDays(simulation, world.DaysToCockpit(origin, world.Day));
        hero.Silver = 1000;
        int line = world.FowlToBuy(hero, -1);
        Rooster bird = world.BuyRooster(hero, line);
        bird.Cap = 80;
        bird.Power = 80;
        int silver = hero.Silver;
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        Assert.Null(world.BuyRoosterObstacle(hero, line));
        Assert.Null(world.FightRoosterObstacle(hero, bird.Id, 20));

        // Keep the departure region while in transit, without unrelated road encounters.
        hero.TravelTo = world.LinksOf(origin)[0];
        hero.ArriveTick = world.Tick + CampaignWorld.TicksPerDay;
        Assert.Equal(origin, world.LocationOf(hero));
        Assert.Equal("place", world.BuyRoosterObstacle(hero, line));
        Assert.Equal("place", world.FightRoosterObstacle(hero, bird.Id, 20));

        world.ClearEvents();
        simulation.Submit(new BuyRoosterCommand { Tick = world.Tick, PlayerId = player, Sequence = 1, Fowl = line });
        simulation.Submit(new FightRoosterCommand { Tick = world.Tick, PlayerId = player, Sequence = 2, Rooster = bird.Id, Stake = 20 });
        simulation.Step();
        Assert.Equal(silver, hero.Silver);
        Assert.Same(bird, Assert.Single(world.RoostersOf(hero.Id)));
        Assert.Equal(-1, bird.FoughtDay);
        Assert.Equal(0, bird.Wins + bird.Losses);
        Assert.DoesNotContain(world.Events, e => e.CharacterA == hero.Id &&
            (e.Kind is CampaignEventKind.RoosterBought or CampaignEventKind.CockfightWon or CampaignEventKind.CockfightLost));

        simulation.Submit(new TravelCommand { Tick = world.Tick, PlayerId = player, Sequence = 3, Region = origin });
        simulation.Step();
        Assert.Equal(-1, hero.TravelTo);
        Assert.Null(world.BuyRoosterObstacle(hero, line));
        Assert.Null(world.FightRoosterObstacle(hero, bird.Id, 20));
        simulation.Submit(new BuyRoosterCommand { Tick = world.Tick, PlayerId = player, Sequence = 4, Fowl = line });
        simulation.Submit(new FightRoosterCommand { Tick = world.Tick, PlayerId = player, Sequence = 5, Rooster = bird.Id, Stake = 20 });
        simulation.Step();
        Assert.Equal(2, world.RoostersOf(hero.Id).Count);
        Assert.Equal(silver - world.FowlDefs[line].Price + 20, hero.Silver);
        Assert.Equal(1, bird.Wins);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void BirdsAreDeterministicAndSurviveSaveLoad()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 135, Hanmoe, Cheonwon);
        var one = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        var two = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        foreach (var simulation in new[] { one, two })
        {
            Character hero = Claim(simulation);
            hero.Silver = 400;
            simulation.Submit(new BuyRoosterCommand { Tick = simulation.World.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1 });
            StepDays(simulation, 1);
            Rooster bird = simulation.World.RoostersOf(hero.Id)[0];
            simulation.Submit(new FeedRoosterCommand { Tick = simulation.World.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 2, Rooster = bird.Id });
            StepDays(simulation, simulation.World.DaysToCockpit(simulation.World.LocationOf(hero), simulation.World.Day));
            simulation.Submit(new FightRoosterCommand { Tick = simulation.World.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 3, Rooster = bird.Id, Stake = 10 });
            StepDays(simulation, 1);
        }

        Assert.Equal(Hash(one.World), Hash(two.World));
        Assert.Contains(one.World.Events, e => e.Kind is CampaignEventKind.CockfightWon or CampaignEventKind.CockfightLost);
        var writer = new SimWriter();
        one.World.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(one.World), Hash(restored));
        Assert.Equal(one.World.Roosters.Count, restored.Roosters.Count);
        WorldInvariants.Check(one.World, one.World.Day);
    }

    private static Character Claim(Simulation<CampaignWorld> simulation)
    {
        CampaignWorld world = simulation.World;
        Character hero = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.Region >= 0 && !world.IsSea(p.Region)
            && world.Regions[p.Region].Owner >= 0 && p.IsAdultAt(world.Day, world.DaysPerYear));
        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 0, CharacterId = hero.Id });
        simulation.Step();
        return hero;
    }

    private static Simulation<CampaignWorld> Border(ulong seed) =>
        new(CampaignWorld.Create(CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon)));

    private static void StepDays(Simulation<CampaignWorld> simulation, int days)
    {
        for (int i = 0; i < days * CampaignWorld.TicksPerDay; i++)
        {
            simulation.Step();
        }
    }

    private static ulong Hash(CampaignWorld world)
    {
        var hasher = new StateHasher();
        hasher.Add(world.Tick);
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
