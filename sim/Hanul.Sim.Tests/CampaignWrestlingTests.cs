using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;
using Hanul.Sim.Battle;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// Market wrestling: on market days a town's champion keeps the ring; a strong hero wins the ox and fame, a won bout
/// lifts the morale of the army the hero leads (bounded), three wins crown a grand champion once, the ring is closed
/// off market day, and the record survives save and load. Every test runs the world invariants.
/// </summary>
public sealed class CampaignWrestlingTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void AStrongHeroThrowsTheChampionAndTakesTheOx()
    {
        Simulation<CampaignWorld> simulation = Border(171);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        ToMarketDay(simulation, hero);
        hero.Set(Ability.Valour, 100);
        int champion = world.ChampionOf(world.LocationOf(hero));
        Assert.True(champion >= 0);
        int silver = hero.Silver;
        int fame = hero.Fame;
        Assert.Null(world.WrestleObstacle(hero));
        Assert.True(world.Wrestle(hero));
        Assert.Equal(silver + world.WrestlerDefs[champion].Prize, hero.Silver);
        Assert.Equal(fame + CampaignWorld.WrestleFame, hero.Fame);
        Assert.Equal("done", world.WrestleObstacle(hero));
        CampaignEvent won = Assert.Single(world.Events, e => e.Kind == CampaignEventKind.WrestlingWon && e.CharacterA == hero.Id);
        Assert.Equal(champion, won.Value);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ATravellerCannotWrestleAtTheDepartureMarketUntilReturning()
    {
        Simulation<CampaignWorld> simulation = Border(171);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        ToMarketDay(simulation, hero);
        hero.Set(Ability.Valour, 100);
        int origin = world.LocationOf(hero);
        Assert.Null(world.WrestleObstacle(hero));

        // Hold the rider in transit without introducing unrelated tolls or road encounters.
        hero.TravelTo = world.LinksOf(origin)[0];
        hero.ArriveTick = world.Tick + CampaignWorld.TicksPerDay;
        Assert.Equal(origin, world.LocationOf(hero));
        Assert.Equal("travel", world.WrestleObstacle(hero));

        int silver = hero.Silver;
        int fame = hero.Fame;
        int stress = hero.Stress;
        int player = CampaignWorld.HeroPlayerId(hero.Id);
        world.ClearEvents();
        simulation.Submit(new WrestleCommand { Tick = world.Tick, PlayerId = player, Sequence = 1 });
        simulation.Step();

        Assert.Null(world.WrestlingOf(hero.Id));
        Assert.Equal(silver, hero.Silver);
        Assert.Equal(fame, hero.Fame);
        Assert.Equal(stress, hero.Stress);
        Assert.DoesNotContain(world.Events, e => e.Kind is CampaignEventKind.WrestlingWon or CampaignEventKind.WrestlingLost);

        // Cancelling the trip returns the rider to the market; a real bout is then allowed.
        simulation.Submit(new TravelCommand { Tick = world.Tick, PlayerId = player, Sequence = 2, Region = origin });
        simulation.Step();
        Assert.Equal(-1, hero.TravelTo);
        Assert.Null(world.WrestleObstacle(hero));
        simulation.Submit(new WrestleCommand { Tick = world.Tick, PlayerId = player, Sequence = 3 });
        simulation.Step();

        Assert.NotNull(world.WrestlingOf(hero.Id));
        Assert.Single(world.Events, e => e.Kind == CampaignEventKind.WrestlingWon && e.CharacterA == hero.Id);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AWonBoutLiftsTheArmyButNotPastItsBound()
    {
        Simulation<CampaignWorld> simulation = Border(172);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        Army army = Lead(simulation, hero);
        hero.Set(Ability.Valour, 100);
        army.Morale = Fix64.FromInt(50);
        Assert.True(world.Wrestle(hero));
        Assert.Equal(Fix64.FromInt(50 + CampaignWorld.WrestleMorale), army.Morale);
        army.Morale = Fix64.FromInt(CampaignWorld.MaxMorale - 1);
        Assert.True(world.Wrestle(hero));
        Assert.Equal(Fix64.FromInt(CampaignWorld.MaxMorale), army.Morale);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ThreeWinsCrownAGrandChampionOnce()
    {
        Simulation<CampaignWorld> simulation = Border(173);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        hero.Set(Ability.Valour, 100);
        int fame = hero.Fame;
        for (int i = 0; i < CampaignWorld.GrandChampionWins + 1; i++)
        {
            Assert.True(world.Wrestle(hero));
        }

        WrestlingRecord record = world.WrestlingOf(hero.Id)!;
        Assert.True(record.Grand);
        Assert.Equal(CampaignWorld.GrandChampionWins + 1, record.Wins);
        Assert.Equal(fame + (CampaignWorld.WrestleFame * (CampaignWorld.GrandChampionWins + 1)) + CampaignWorld.GrandChampionFame, hero.Fame);
        Assert.Single(world.Events, e => e.Kind == CampaignEventKind.WrestlingWon && e.CharacterA == hero.Id && e.ArmyB == 1);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AWeakHeroIsThrownAndTheRingClosesOffMarketDay()
    {
        Simulation<CampaignWorld> simulation = Border(174);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        hero.Set(Ability.Valour, 1);
        int silver = hero.Silver;
        Assert.False(world.Wrestle(hero));
        Assert.Equal(silver, hero.Silver);
        Assert.Single(world.Events, e => e.Kind == CampaignEventKind.WrestlingLost && e.CharacterA == hero.Id);
        ToMarketDay(simulation, hero);
        StepDays(simulation, 1);
        Assert.Equal("closed", world.WrestleObstacle(hero));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void WrestlingIsDeterministicAndSurvivesSaveLoad()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 175, Hanmoe, Cheonwon);
        var one = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        var two = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        foreach (var simulation in new[] { one, two })
        {
            Character hero = Claim(simulation);
            ToMarketDay(simulation, hero);
            hero.Set(Ability.Valour, 100);
            simulation.Submit(new WrestleCommand { Tick = simulation.World.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1 });
            simulation.Step();
        }

        Assert.Equal(Hash(one.World), Hash(two.World));
        Assert.Single(one.World.WrestlingRecords);
        var writer = new SimWriter();
        one.World.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(one.World), Hash(restored));
        Assert.Equal(one.World.WrestlingRecords, restored.WrestlingRecords);
        WorldInvariants.Check(one.World, one.World.Day);
    }

    private static void ToMarketDay(Simulation<CampaignWorld> simulation, Character hero)
    {
        while (!simulation.World.IsCockpitDay(simulation.World.LocationOf(hero), simulation.World.Day))
        {
            StepDays(simulation, 1);
        }
    }

    private static Army Lead(Simulation<CampaignWorld> simulation, Character hero)
    {
        CampaignWorld world = simulation.World;
        int region = hero.Region;
        UnitType unit = world.RecruitsOf(region).OrderBy(u => u.Stats.Cost).ThenBy(u => u.Id.Value).First();
        hero.Silver = Math.Max(hero.Silver, (CampaignWorld.RecruitPrice(unit) * 10) + 60);
        world.Regions[region].Recruits = Math.Max(world.Regions[region].Recruits, 10);
        simulation.Submit(new RaiseBandCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 50, CharacterId = hero.Id, Unit = unit.Id, Count = 10 });
        simulation.Step();
        Army army = world.ArmyById(hero.Army)!;
        Assert.Equal(army, world.ArmyLedBy(hero.Id));
        Assert.Equal(ArmyState.Idle, army.State);
        return army;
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
