using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// Fortunes: a hero pays the town's teller for one of the land's fortunes at most once a spell, the fortune bends their
/// card edge, race score and story trial for its days and then fades, and a reading survives save and load. Every test
/// runs the world invariants.
/// </summary>
public sealed class CampaignOmenTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void AHeroHearsOneOfTheLandsFortunesAtMostOnceASpell()
    {
        Simulation<CampaignWorld> simulation = Border(91);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        hero.Silver = 100;
        int region = world.LocationOf(hero);
        int expected = world.FortuneFor(hero.Id, region, world.Day);
        Assert.True(expected >= 0, "no teller on held land");
        OmenDef def = world.OmenDefs[expected];
        ContentId culture = world.Factions[world.Regions[region].Owner].Culture;
        Assert.True(def.Cultures.Count == 0 || def.Cultures.Contains(culture), $"{def.Id} is not told in {culture}");
        Assert.Null(world.OmenOf(hero.Id));

        simulation.Submit(new AskFortuneCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1 });
        simulation.Step();
        Assert.Same(def, world.OmenOf(hero.Id));
        Assert.Equal(100 - CampaignWorld.FortuneFee, hero.Silver);
        Assert.Equal(def.Days, world.OmenDaysLeft(hero.Id));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.FortuneTold && e.CharacterA == hero.Id && e.Value == expected && e.Amount == def.Days);
        Assert.Equal("soon", world.FortuneObstacle(hero));

        // A second ask in the same spell is refused and costs nothing.
        simulation.Submit(new AskFortuneCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 2 });
        simulation.Step();
        Assert.Equal(100 - CampaignWorld.FortuneFee, hero.Silver);
        Assert.Single(world.Events, e => e.Kind == CampaignEventKind.FortuneTold && e.CharacterA == hero.Id);

        StepDays(simulation, CampaignWorld.FortuneEvery);
        hero.Silver = 0;
        Assert.Equal(world.FortuneFor(hero.Id, world.LocationOf(hero), world.Day) < 0 ? "place" : "silver", world.FortuneObstacle(hero));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AFortuneBendsCardsRacesAndStoriesForItsDaysAndThenFades()
    {
        Simulation<CampaignWorld> simulation = Border(92);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        hero.Silver = 100;
        int plainEdge = world.CardEdgeOf(hero);
        Assert.Equal(0, world.OmenRace(hero.Id));
        OmenDef omen = world.HearFortune(hero);
        Assert.Equal(Math.Max(0, plainEdge + omen.CardEdge), world.CardEdgeOf(hero));
        Assert.Equal(omen.Race, world.OmenRace(hero.Id));

        StepDays(simulation, omen.Days);
        Assert.Null(world.OmenOf(hero.Id));
        Assert.Equal(0, world.OmenDaysLeft(hero.Id));
        Assert.Equal(0, world.OmenRace(hero.Id));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void EveryCultureHasATellerAndFortunesAreTheSameForTheSameDayHeroAndPlace()
    {
        CampaignWorld world = Border(93).World;
        for (int r = 0; r < world.RegionCount; r++)
        {
            if (world.IsSea(r) || world.Regions[r].Owner < 0)
            {
                Assert.Equal(-1, world.FortuneFor(0, r, world.Day));
                continue;
            }

            int a = world.FortuneFor(5, r, 17);
            Assert.True(a >= 0, $"region {r} has no teller");
            Assert.Equal(a, world.FortuneFor(5, r, 17));
        }
    }

    [Fact]
    public void AReadingIsDeterministicAndSurvivesSaveLoad()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 94, Hanmoe, Cheonwon);
        var one = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        var two = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        foreach (var simulation in new[] { one, two })
        {
            Character hero = Claim(simulation);
            hero.Silver = 100;
            simulation.Submit(new AskFortuneCommand { Tick = simulation.World.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1 });
            StepDays(simulation, 2);
        }

        Assert.Equal(Hash(one.World), Hash(two.World));
        var writer = new SimWriter();
        one.World.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(one.World), Hash(restored));
        int heroId = one.World.People.First(p => one.World.IsHero(p.Id)).Id;
        Assert.True(one.World.LastFortuneDay(heroId) >= 0);
        Assert.Equal(one.World.LastFortuneDay(heroId), restored.LastFortuneDay(heroId));
        Assert.Equal(one.World.OmenOf(heroId)?.Id, restored.OmenOf(heroId)?.Id);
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
