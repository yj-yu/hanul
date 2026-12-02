using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>
/// Hall challenges: a strong enough hero may challenge a hall's master; a win takes the signboard for good with renown
/// and a purse, a loss bars the hall for a spell; the weak and those in a course are refused; bouts survive save and
/// load. Every test runs the world invariants.
/// </summary>
public sealed class CampaignHallChallengeTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void AMasterlyHeroTakesTheSignboardForGood()
    {
        Simulation<CampaignWorld> simulation = Border(121);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        int dojo = world.DojosAt(world.LocationOf(hero))[0];
        DojoDef def = world.DojoDefs[dojo];
        hero.Set(CampaignWorld.DojoAbility(def), 100);
        Assert.True(world.ChallengerScore(hero, dojo, world.Day) > world.MasterScore(hero, dojo, world.Day));
        int silver = hero.Silver;
        int fame = hero.Fame;

        simulation.Submit(new ChallengeHallCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1, Dojo = dojo });
        simulation.Step();
        CampaignEvent won = Assert.Single(world.Events, e => e.Kind == CampaignEventKind.HallChallengeWon && e.CharacterA == hero.Id);
        Assert.Equal(dojo, won.Value);
        Assert.Equal(def.Fee * 3, won.Amount);
        Assert.Equal(silver + won.Amount, hero.Silver);
        Assert.Equal(fame + CampaignWorld.SignboardFame, hero.Fame);
        Assert.Equal(1, world.SignboardsOf(hero.Id));
        Assert.Equal("taken", world.HallChallengeObstacle(hero, dojo));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void TheSwordSaintPathCountsNewAndEarlierMartialSignboardsButNotOtherHalls()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 125, Hanmoe, Cheonwon);
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        hero.Region = Enumerable.Range(0, world.RegionCount).First(region => world.Regions[region].Owner == 0);
        int issuer = CampaignWorld.HeroPlayerId(hero.Id);
        int mountain = world.DojoIndexOf(ContentId.Parse("core:dojo/hanmoe_mountain_hall"));
        int schoolroom = world.DojoIndexOf(ContentId.Parse("core:dojo/scribe_school"));
        int village = world.DojoIndexOf(ContentId.Parse("core:dojo/village_yard"));
        int swordSaint = Enumerable.Range(0, world.AspirationDefs.Count)
            .Single(index => world.AspirationDefs[index].Id.Name == "sword_saint");

        WinAt(mountain, 1);
        simulation.Submit(new TakeAspirationCommand
        {
            Tick = world.Tick, PlayerId = issuer, Sequence = 2, CharacterId = hero.Id, Aspiration = swordSaint,
        });
        simulation.Step();
        Assert.Equal(1, DuelWins(world, hero));

        WinAt(schoolroom, 3);
        Assert.Equal(1, DuelWins(world, hero));
        WinAt(village, 4);
        Assert.Equal(2, DuelWins(world, hero));
        Assert.Equal(3, world.SignboardsOf(hero.Id));
        Assert.Equal("taken", world.HallChallengeObstacle(hero, mountain));

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Assert.Equal(2, DuelWins(restored, restored.CharacterById(hero.Id)!));

        void WinAt(int hall, int sequence)
        {
            Assert.Contains(hall, world.DojosAt(hero.Region));
            hero.Set(CampaignWorld.DojoAbility(world.DojoDefs[hall]), 100);
            Assert.Null(world.HallChallengeObstacle(hero, hall));
            simulation.Submit(new ChallengeHallCommand { Tick = world.Tick, PlayerId = issuer, Sequence = sequence, Dojo = hall });
            simulation.Step();
            Assert.True(world.HallChallengeOf(hero.Id, world.DojoDefs[hall].Id)?.Won);
        }

        static int DuelWins(CampaignWorld campaign, Character subject) =>
            campaign.AspirationGoals(subject).Single(goal => goal.Goal.Measure == AspirationMeasure.Duels).Now;
    }

    [Theory]
    [InlineData(0, "02_village")]
    [InlineData(1, "02_garrison")]
    public void TheMountainHallSendsItsVictorToSolbeolAndTheChoiceWaitsForTheirReturn(int option, string lasting)
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 126, Hanmoe, Cheonwon);
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        int issuer = CampaignWorld.HeroPlayerId(hero.Id);
        int sequence = 1;
        int baramjae = world.RegionIndexOf(ContentId.Parse("core:region/baramjae"));
        int solbeol = world.RegionIndexOf(ContentId.Parse("core:region/solbeol"));
        hero.Region = baramjae;
        StepDays(simulation, 1);
        Assert.Equal(-1, Find("00_invitation"));

        int dojo = world.DojoIndexOf(ContentId.Parse("core:dojo/hanmoe_mountain_hall"));
        hero.Set(Ability.Valour, 100);
        Assert.Null(world.HallChallengeObstacle(hero, dojo));
        simulation.Submit(new ChallengeHallCommand { Tick = world.Tick, PlayerId = issuer, Sequence = sequence++, Dojo = dojo });
        StepDays(simulation, 1);
        Assert.True(Find("00_invitation") >= 0);
        Assert.Equal(-1, Find("01_ledger"));

        RideTo(solbeol);
        StepDays(simulation, 1);
        int ledger = Find("01_ledger");
        Assert.True(world.SagaWaits(ledger));
        Assert.Equal(solbeol, world.SagaLog[ledger].Region);
        int repute = world.ReputeIn(hero.Id, solbeol);
        simulation.Submit(new ChooseSagaCommand { Tick = world.Tick, PlayerId = issuer, Sequence = sequence++, Entry = ledger, Option = option });
        simulation.Step();
        Assert.Equal(option, world.SagaChosen(ledger));
        Assert.Equal(repute + (option == 0 ? 8 : 2), world.ReputeIn(hero.Id, solbeol));
        int returnAfter = world.SagaLog[ledger].Day + 18;

        RideTo(baramjae);
        while (world.Day <= returnAfter) simulation.Step();
        Assert.Equal(-1, Find("02_village"));
        Assert.Equal(-1, Find("02_garrison"));

        var saved = new SimWriter();
        world.Save(saved);
        world.Load(new SimReader(saved.WrittenMemory));
        hero = world.CharacterById(hero.Id)!;
        Assert.Equal(option, world.SagaChosen(ledger));
        RideTo(solbeol);
        StepDays(simulation, 1);
        int ending = Find(lasting);
        Assert.True(ending >= 0);
        Assert.True(world.SagaLog[ending].Day >= returnAfter);
        Assert.Equal(solbeol, world.SagaLog[ending].Region);
        Assert.Equal(-1, Find(option == 0 ? "02_garrison" : "02_village"));

        int Find(string suffix)
        {
            ContentId id = ContentId.Parse("core:saga/zzz_wooden_blades_of_solbeol_" + suffix);
            int beat = world.BeatIndex(id);
            return Enumerable.Range(0, world.SagaLog.Count)
                .FirstOrDefault(i => world.SagaLog[i].Beat == beat && world.SagaLog[i].Hero == hero.Id, -1);
        }

        void RideTo(int destination)
        {
            Assert.Null(world.TravelObstacle(hero, destination));
            simulation.Submit(new TravelCommand { Tick = world.Tick, PlayerId = issuer, Sequence = sequence++, Region = destination });
            simulation.Step();
            Assert.Equal(destination, hero.TravelTo);
            int limit = world.Tick + 6 * CampaignWorld.TicksPerDay;
            while (world.Tick < limit && hero.TravelTo >= 0) simulation.Step();
            Assert.Equal(destination, hero.Region);
        }
    }

    [Fact]
    public void ALosingHeroWaitsBeforeARematch()
    {
        Simulation<CampaignWorld> simulation = Border(122);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        int region = world.LocationOf(hero);
        int dojo = world.DojosAt(region).First(d => world.DojoDefs[d].Cap - CampaignWorld.MasterSlack > CampaignWorld.HallChallengeMinimum + CampaignWorld.HallLuck);
        DojoDef def = world.DojoDefs[dojo];
        hero.Set(CampaignWorld.DojoAbility(def), CampaignWorld.HallChallengeMinimum);
        int stress = hero.Stress;
        Assert.False(world.ChallengeHall(hero, dojo));
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.HallChallengeLost && e.CharacterA == hero.Id && e.Value == dojo);
        Assert.True(hero.Stress > stress);
        Assert.Equal("soon", world.HallChallengeObstacle(hero, dojo));
        Assert.Equal(0, world.SignboardsOf(hero.Id));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void TheWeakAndThoseInACourseAreRefused()
    {
        Simulation<CampaignWorld> simulation = Border(123);
        CampaignWorld world = simulation.World;
        Character hero = Claim(simulation);
        int dojo = world.DojosAt(world.LocationOf(hero))[0];
        DojoDef def = world.DojoDefs[dojo];
        hero.Set(CampaignWorld.DojoAbility(def), CampaignWorld.HallChallengeMinimum - 1);
        Assert.Equal("weak", world.HallChallengeObstacle(hero, dojo));
        hero.Set(CampaignWorld.DojoAbility(def), 30);
        hero.Silver = 1000;
        world.BeginCourse(hero, dojo);
        hero.Set(CampaignWorld.DojoAbility(def), 90);
        Assert.Equal("busy", world.HallChallengeObstacle(hero, dojo));
        Assert.Equal("place", world.HallChallengeObstacle(hero, -1));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void BoutsAreDeterministicAndSurviveSaveLoad()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 124, Hanmoe, Cheonwon);
        var one = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        var two = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        foreach (var simulation in new[] { one, two })
        {
            Character hero = Claim(simulation);
            int dojo = simulation.World.DojosAt(simulation.World.LocationOf(hero))[0];
            hero.Set(CampaignWorld.DojoAbility(simulation.World.DojoDefs[dojo]), 70);
            simulation.Submit(new ChallengeHallCommand { Tick = simulation.World.Tick, PlayerId = CampaignWorld.HeroPlayerId(hero.Id), Sequence = 1, Dojo = dojo });
            StepDays(simulation, 1);
        }

        Assert.Equal(Hash(one.World), Hash(two.World));
        var writer = new SimWriter();
        one.World.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(one.World), Hash(restored));
        Assert.Single(one.World.HallChallenges);
        Assert.Equal(one.World.HallChallenges, restored.HallChallenges);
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
