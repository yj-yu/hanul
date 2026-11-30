using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// Court poetry gatherings: a hero in a court's seat on its gathering day recites on a theme once; a fine poem wins
/// renown and a purse, a war poem stirs the army the poet leads, a theme cannot be used twice, the gathering is shut
/// on other days, and the record survives save and load. Every test runs the world invariants.
/// </summary>
public sealed class CampaignPoetryTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void AFinePoemWinsRenownAndAPurse()
    {
        Simulation<CampaignWorld> simulation = Border(151);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        int court = ToCourt(simulation, hero);
        hero.Set(Ability.Wisdom, 100);
        hero.Set(Ability.Charm, 100);
        world.Factions[court].Silver = Math.Max(world.Factions[court].Silver, 500);
        int poem = world.PoemsSetBy(court).First(p => world.PoemDefs[p].Mood is "nature" or "love");
        Assert.True(world.PoetScore(hero, poem, world.Day) > world.CourtPoetScore(court, poem, world.Day));
        int fame = hero.Fame;
        int silver = hero.Silver;

        Assert.True(world.ComposePoem(hero, poem));
        CampaignEvent won = Assert.Single(world.Events, e => e.Kind == CampaignEventKind.PoemWon && e.CharacterA == hero.Id);
        Assert.Equal(poem, won.Value);
        Assert.Equal(fame + CampaignWorld.PoemFame, hero.Fame);
        Assert.Equal(silver + CampaignWorld.PoemPurse, hero.Silver);
        Assert.Equal(1, world.WinningPoemsOf(hero.Id));
        Assert.Equal("done", world.PoemObstacle(hero, poem));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AWarPoemStirsThePoetsArmy()
    {
        Simulation<CampaignWorld> simulation = Border(152);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        int court = ToCourt(simulation, hero);
        Army army = RaiseBand(simulation, hero);
        army.Morale = Fix64.FromInt(50);
        hero.Set(Ability.Wisdom, 100);
        hero.Set(Ability.Charm, 100);
        StepToPoetry(simulation, court);
        int poem = world.PoemsSetBy(court).First(p => world.PoemDefs[p].Mood == "war");
        Assert.Null(world.PoemObstacle(hero, poem));
        Assert.True(world.ComposePoem(hero, poem));
        Assert.Equal(Fix64.FromInt(50 + CampaignWorld.WarPoemMorale), army.Morale);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void TheGatheringIsShutOnOtherDaysAndAThemeServesOnce()
    {
        Simulation<CampaignWorld> simulation = Border(153);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        int court = ToCourt(simulation, hero);
        hero.Set(Ability.Wisdom, 1);
        hero.Set(Ability.Charm, 1);
        int poem = world.PoemsSetBy(court)[0];
        int stress = hero.Stress;
        Assert.False(world.ComposePoem(hero, poem));
        Assert.True(hero.Stress >= stress);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.PoemLost && e.CharacterA == hero.Id);
        StepDays(simulation, 1);
        Assert.Equal("closed", world.PoemObstacle(hero, poem));
        StepToPoetry(simulation, court);
        Assert.Equal("used", world.PoemObstacle(hero, poem));
        Assert.Equal("theme", world.PoemObstacle(hero, -1));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void PoemsAreDeterministicAndSurviveSaveLoad()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 154, Hanmoe, Cheonwon);
        var one = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        var two = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        foreach (var simulation in new[] { one, two })
        {
            Character hero = Claim(simulation);
            int court = ToCourt(simulation, hero);
            int poem = simulation.World.PoemsSetBy(court)[0];
            simulation.Submit(new ComposePoemCommand { Tick = simulation.World.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1, Poem = poem });
            simulation.Step();
        }

        Assert.Equal(Hash(one.World), Hash(two.World));
        Assert.Single(one.World.PoemsRecited);
        var writer = new SimWriter();
        one.World.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(one.World), Hash(restored));
        Assert.Equal(one.World.PoemsRecited, restored.PoemsRecited);
        WorldInvariants.Check(one.World, one.World.Day);
    }

    /// <summary>Puts the hero in the seat of a court at peace with them and steps to its gathering day; returns the court.</summary>
    private static int ToCourt(Simulation<CampaignWorld> simulation, Character hero)
    {
        CampaignWorld world = simulation.World;
        int court = Enumerable.Range(0, world.Factions.Count).First(f => world.CapitalOf(f) >= 0 && world.RulerOf(f) is not null
            && (hero.Faction < 0 || hero.Faction == f || !world.AtWar(hero.Faction, f)));
        hero.Region = world.CapitalOf(court);
        StepToPoetry(simulation, court);
        Assert.Equal(court, world.CourtSeatedAt(world.LocationOf(hero)));
        return court;
    }

    private static void StepToPoetry(Simulation<CampaignWorld> simulation, int court)
    {
        while (!simulation.World.IsPoetryDay(court, simulation.World.Day))
        {
            StepDays(simulation, 1);
        }
    }

    private static Army RaiseBand(Simulation<CampaignWorld> simulation, Character hero)
    {
        CampaignWorld world = simulation.World;
        int region = hero.Region;
        var unit = world.RecruitsOf(region).OrderBy(u => u.Stats.Cost).ThenBy(u => u.Id.Value).First();
        hero.Silver = Math.Max(hero.Silver, (CampaignWorld.RecruitPrice(unit) * 10) + 60);
        world.Regions[region].Recruits = Math.Max(world.Regions[region].Recruits, 10);
        simulation.Submit(new RaiseBandCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 50, CharacterId = hero.Id, Unit = unit.Id, Count = 10 });
        simulation.Step();
        return world.ArmyLedBy(hero.Id)!;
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
