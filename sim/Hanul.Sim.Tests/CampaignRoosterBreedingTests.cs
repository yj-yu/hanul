using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// Breeding fighting cocks: two seasoned winners give a chick whose cap comes from theirs and the lineage behind
/// them; green birds, resting parents and full pens are refused; chicks survive save and load. Every test runs the
/// world invariants.
/// </summary>
public sealed class CampaignRoosterBreedingTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void TwoWinnersHatchAChickOfTheirLine()
    {
        Simulation<CampaignWorld> simulation = Border(161);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        (Rooster a, Rooster b) = Pair(world, hero);
        int cap = world.ChickCap(a, b, world.Day);
        Assert.True(cap >= ((a.Cap + b.Cap) / 2) && cap <= CampaignWorld.BreedCapLimit);

        simulation.Submit(new BreedRoostersCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1, A = a.Id, B = b.Id });
        simulation.Step();
        CampaignEvent hatched = Assert.Single(world.Events, e => e.Kind == CampaignEventKind.RoosterHatched && e.CharacterA == hero.Id);
        Rooster chick = world.RoosterById(hatched.ArmyA)!;
        Assert.Equal(world.ChickLine(a, b), chick.Fowl);
        Assert.Equal(world.FowlDefs[chick.Fowl].Power, chick.Power);
        Assert.Equal(1, chick.Lineage);
        Assert.Equal("rest", world.BreedRoostersObstacle(hero, a.Id, b.Id));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void GreenBirdsAndFullPensAreRefused()
    {
        Simulation<CampaignWorld> simulation = Border(162);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        (Rooster a, Rooster b) = Pair(world, hero);
        a.Wins = CampaignWorld.BreedWins - 1;
        Assert.Equal("green", world.BreedRoostersObstacle(hero, a.Id, b.Id));
        a.Wins = CampaignWorld.BreedWins;
        Assert.Equal("same", world.BreedRoostersObstacle(hero, a.Id, a.Id));
        world.BuyRooster(hero, a.Fowl);
        Assert.Equal("full", world.BreedRoostersObstacle(hero, a.Id, b.Id));
        Assert.Equal("none", world.BreedRoostersObstacle(hero, a.Id, 9999));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void LineageRaisesTheCapButNeverPastTheLimit()
    {
        Simulation<CampaignWorld> simulation = Border(163);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        (Rooster a, Rooster b) = Pair(world, hero);
        a.Cap = CampaignWorld.BreedCapLimit;
        b.Cap = CampaignWorld.BreedCapLimit;
        a.Lineage = CampaignWorld.LineageBonusMax;
        Rooster chick = world.BreedRoosters(hero, a, b);
        Assert.Equal(CampaignWorld.BreedCapLimit, chick.Cap);
        Assert.Equal(CampaignWorld.LineageBonusMax, chick.Lineage);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ChicksAreDeterministicAndSurviveSaveLoad()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 164, Hanmoe, Cheonwon);
        var one = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        var two = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        foreach (var simulation in new[] { one, two })
        {
            Character hero = Claim(simulation);
            (Rooster a, Rooster b) = Pair(simulation.World, hero);
            simulation.Submit(new BreedRoostersCommand { Tick = simulation.World.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1, A = a.Id, B = b.Id });
            StepDays(simulation, 1);
        }

        Assert.Equal(Hash(one.World), Hash(two.World));
        Assert.Contains(one.World.Events, e => e.Kind == CampaignEventKind.RoosterHatched);
        var writer = new SimWriter();
        one.World.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(one.World), Hash(restored));
        Assert.Equal(one.World.Roosters.Select(r => (r.Id, r.Cap, r.Lineage, r.BredDay)), restored.Roosters.Select(r => (r.Id, r.Cap, r.Lineage, r.BredDay)));
        WorldInvariants.Check(one.World, one.World.Day);
    }

    /// <summary>Buys the hero two birds and gives each enough wins to breed.</summary>
    private static (Rooster A, Rooster B) Pair(CampaignWorld world, Character hero)
    {
        hero.Silver = 1000;
        int line = world.FowlToBuy(hero, -1);
        Rooster a = world.BuyRooster(hero, line);
        Rooster b = world.BuyRooster(hero, line);
        a.Wins = CampaignWorld.BreedWins;
        b.Wins = CampaignWorld.BreedWins + 1;
        b.Cap += 4;
        return (a, b);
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
