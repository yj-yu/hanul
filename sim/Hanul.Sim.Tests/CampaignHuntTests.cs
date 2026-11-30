using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// Royal hunts: a court hunts quarry of its culture on days of its own, the best rider takes the quarry when they reach
/// its difficulty and the worst of a dangerous hunt comes off with a fright, a court without silver stays home, and the
/// hunts keep the world deterministic across save and load. Every test runs the world invariants.
/// </summary>
public sealed class CampaignHuntTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void EachCourtHuntsQuarryOfItsCultureOnDaysOfItsOwn()
    {
        CampaignWorld world = Border(111).World;
        for (int f = 0; f < world.Factions.Count; f++)
        {
            int day = world.NextHuntDay(f, world.Day);
            Assert.True(world.IsHuntDay(f, day));
            Assert.Equal(day, world.NextHuntDay(f, day));
            QuarryDef quarry = world.QuarryDefs[world.QuarryFor(f, day)];
            Assert.True(quarry.Cultures.Count == 0 || quarry.Cultures.Contains(world.Factions[f].Culture), $"{quarry.Id} is not hunted by court {f}");
        }

        Assert.NotEqual(world.NextHuntDay(0, world.Day), world.NextHuntDay(1, world.Day));
    }

    [Fact]
    public void TheBestRiderTakesTheQuarryAndTheWorstOfADangerousHuntTakesAFright()
    {
        Simulation<CampaignWorld> simulation = Border(112);
        CampaignWorld world = simulation.World;
        int f = HomeCourt(world);
        int seat = world.CapitalOf(f);
        Character hero = Claim(simulation);
        hero.Region = seat;
        world.Factions[f].Silver = 20000;
        int day = world.Day;
        List<Character> riders = world.FeastGuests(f, day);
        Assert.Contains(riders, r => r.Id == hero.Id);
        Character best = riders.OrderByDescending(r => world.HuntScore(r, day)).ThenBy(r => r.Id).First();
        Character worst = riders.OrderBy(r => world.HuntScore(r, day)).ThenBy(r => r.Id).First();
        int kind = world.QuarryFor(f, day);
        QuarryDef quarry = world.QuarryDefs[kind];
        int purse = best.Silver;

        world.RideOut(f, day);
        CampaignEvent held = Assert.Single(world.Events, e => e.Kind == CampaignEventKind.RoyalHuntHeld);
        Assert.Equal(riders.Count, held.Amount);
        Assert.Equal(kind, held.Value);
        if (world.HuntScore(best, day) >= quarry.Difficulty)
        {
            CampaignEvent taken = Assert.Single(world.Events, e => e.Kind == CampaignEventKind.HuntQuarryTaken);
            Assert.Equal(best.Id, taken.CharacterA);
            Assert.Equal(purse + quarry.Silver, best.Silver);
        }
        else
        {
            Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.HuntQuarryTaken);
        }

        bool fright = quarry.Danger > 0 && riders.Count > 1 && worst.Id != best.Id;
        Assert.Equal(fright, world.Events.Any(e => e.Kind == CampaignEventKind.HuntAccident && e.CharacterA == worst.Id && e.Amount == quarry.Danger));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ACourtWithoutSilverToSpareStaysHome()
    {
        Simulation<CampaignWorld> simulation = Border(113);
        CampaignWorld world = simulation.World;
        int f = HomeCourt(world);
        Character hero = Claim(simulation);
        hero.Region = world.CapitalOf(f);
        world.Factions[f].Silver = CampaignWorld.HuntCost;
        world.RideOut(f, world.Day);
        Assert.DoesNotContain(world.Events, e => e.Kind == CampaignEventKind.RoyalHuntHeld);
        Assert.Equal(CampaignWorld.HuntCost, world.Factions[f].Silver);
    }

    [Fact]
    public void HuntsKeepTheWorldDeterministicAcrossSaveLoad()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 114, Hanmoe, Cheonwon);
        var one = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        var two = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        foreach (var simulation in new[] { one, two })
        {
            for (int f = 0; f < simulation.World.Factions.Count; f++)
            {
                simulation.World.Factions[f].Silver += 2000;
            }

            StepDays(simulation, CampaignWorld.FirstHuntDay + CampaignWorld.HuntInterval);
        }

        Assert.Equal(Hash(one.World), Hash(two.World));
        var writer = new SimWriter();
        one.World.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(one.World), Hash(restored));
        WorldInvariants.Check(one.World, one.World.Day);
    }

    /// <summary>A court whose ruler stands in their seat.</summary>
    private static int HomeCourt(CampaignWorld world) =>
        Enumerable.Range(0, world.Factions.Count).First(f => world.RulerOf(f) is { } ruler && world.CapitalOf(f) >= 0 && world.LocationOf(ruler) == world.CapitalOf(f));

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
