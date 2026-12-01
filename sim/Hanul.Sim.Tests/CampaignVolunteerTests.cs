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
/// Gratitude and volunteers: good turns build a town's gratitude to the hero (capped, once every few days), a grateful
/// town sends volunteers and heart to the hero's army in war (bounded) and half the gratitude is spent, there is
/// nothing to call at peace or in a town that owes nothing, and the ledger survives save and load. Every test runs the
/// world invariants.
/// </summary>
public sealed class CampaignVolunteerTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void GoodTurnsBuildGratitudeUpToItsCap()
    {
        Simulation<CampaignWorld> simulation = Border(201);
        CampaignWorld world = simulation.World;
        Character general = ClaimGeneral(simulation);
        general.Silver = 5000;
        int region = world.LocationOf(general);
        int turn = world.KindnessesAt(region)[0];
        Assert.Null(world.KindnessObstacle(general, turn));
        int silver = general.Silver;
        world.DoKindness(general, turn);
        Assert.Equal(world.KindnessDefs[turn].Gratitude, world.GratitudeOf(general.Id, region));
        Assert.Equal(silver - world.KindnessDefs[turn].Cost, general.Silver);
        Assert.Equal("soon", world.KindnessObstacle(general, turn));
        for (int i = 0; i < 40; i++)
        {
            world.DoKindness(general, turn);
        }

        Assert.Equal(CampaignWorld.MaxGratitude, world.GratitudeOf(general.Id, region));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AGratefulTownSendsVolunteersToTheHerosWar()
    {
        Simulation<CampaignWorld> simulation = Border(202);
        CampaignWorld world = simulation.World;
        Character general = ClaimGeneral(simulation);
        general.Silver = 5000;
        Army army = world.ArmyLedBy(general.Id)!;
        int region = army.Node;
        Assert.Equal(region, world.LocationOf(general));
        Assert.Equal("grateful", world.VolunteerObstacle(general));
        int turn = world.KindnessesAt(region)[0];
        while (world.GratitudeOf(general.Id, region) < 60)
        {
            world.DoKindness(general, turn);
        }

        int owed = world.GratitudeOf(general.Id, region);
        world.Regions[region].Recruits = 3;
        army.Morale = Fix64.FromInt(CampaignWorld.MaxMorale - 2);
        Assert.Null(world.VolunteerObstacle(general));
        world.CallVolunteers(general);
        Assert.Equal(3 + CampaignWorld.VolunteersFor(owed), world.Regions[region].Recruits);
        Assert.Equal(owed / 2, world.GratitudeOf(general.Id, region));
        Assert.Equal(Fix64.FromInt(CampaignWorld.MaxMorale), army.Morale);
        Assert.Single(world.Events, e => e.Kind == CampaignEventKind.VolunteersCame && e.CharacterA == general.Id);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void NoVolunteersComeAtPeace()
    {
        Simulation<CampaignWorld> simulation = Border(203);
        CampaignWorld world = simulation.World;
        Character general = ClaimGeneral(simulation);
        general.Silver = 5000;
        Army army = world.ArmyLedBy(general.Id)!;
        int turn = world.KindnessesAt(army.Node)[0];
        for (int i = 0; i < 10; i++)
        {
            world.DoKindness(general, turn);
        }

        for (int f = 0; f < world.Factions.Count; f++)
        {
            if (f != army.Faction && world.AtWar(army.Faction, f))
            {
                world.SetStance(army.Faction, f, Stance.Peace);
            }
        }

        Assert.Equal("peace", world.VolunteerObstacle(general));
        Character drifter = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.IsAdultAt(world.Day, world.DaysPerYear));
        Assert.Equal("army", world.VolunteerObstacle(drifter));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void GratitudeIsDeterministicAndSurvivesSaveLoad()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 204, Hanmoe, Cheonwon);
        var one = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        var two = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        foreach (var simulation in new[] { one, two })
        {
            Character general = ClaimGeneral(simulation);
            general.Silver = 5000;
            int region = simulation.World.LocationOf(general);
            int turn = simulation.World.KindnessesAt(region)[0];
            for (int i = 0; i < 8; i++)
            {
                simulation.World.DoKindness(general, turn);
            }

            simulation.Submit(new CallVolunteersCommand { Tick = simulation.World.Tick, PlayerId = CampaignWorld.HeroPlayerId(general.Id), Sequence = 1 });
            simulation.Submit(new DoKindnessCommand { Tick = simulation.World.Tick, PlayerId = CampaignWorld.HeroPlayerId(general.Id), Sequence = 2, Kindness = turn });
            simulation.Step();
        }

        Assert.Equal(Hash(one.World), Hash(two.World));
        Assert.NotEmpty(one.World.GratitudeLedger);
        var writer = new SimWriter();
        one.World.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(one.World), Hash(restored));
        Assert.Equal(one.World.GratitudeLedger, restored.GratitudeLedger);
        WorldInvariants.Check(one.World, one.World.Day);
    }

    [Fact]
    public void AGratefulRegionSurveysOnlyTheBenefactorsFieldBattle()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 206, Hanmoe, Cheonwon);
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        Character general = ClaimGeneral(simulation);
        Army army = world.ArmyLedBy(general.Id)!;
        Army enemy = world.Armies.First(a => a.IsAlive && a.Faction != army.Faction && !a.Militia);
        int river = Enumerable.Range(0, world.Regions.Count).First(r => world.RegionData(r).Terrain == Terrain.River
            && world.WallsOf(r) < CampaignBattles.TownSiegeWalls);
        army.Node = river;
        enemy.Node = river;
        var battle = new PendingBattle(91, army.Id, enemy.Id, river, world.Tick);
        Assert.Null(CampaignBattles.LocalSurveyOf(world, battle, general.Id));

        StandForAndHelp(world, general, river);
        ulong savedHash = Hash(world);
        Battlefield survey = Assert.IsType<Battlefield>(CampaignBattles.LocalSurveyOf(world, battle, general.Id));
        Assert.True(survey.Count(Ground.Ford) > 0);
        ulong seed = CampaignBattles.SeedFor(world.Seed, battle);
        Assert.Equal(CampaignBattles.Setup(world, battle, seed).Field.Checksum, survey.Checksum);
        Assert.Equal(CampaignBattles.Setup(world, battle, seed, armyBOnLeft: true).Field.Checksum, survey.Checksum);
        Assert.Equal(savedHash, Hash(world));
        Assert.Null(CampaignBattles.LocalSurveyOf(world, battle, enemy.General));
        Assert.Null(CampaignBattles.LocalSurveyOf(world, battle with { ArmyA = enemy.Id }, general.Id));
        Assert.Null(CampaignBattles.LocalSurveyOf(world, battle with { Region = (river + 1) % world.Regions.Count }, general.Id));

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(savedHash, Hash(restored));
        Assert.Equal(survey.Checksum, CampaignBattles.LocalSurveyOf(restored, battle, general.Id)?.Checksum);
    }

    [Fact]
    public void AGratefulWalledTownKeepsTheSiegeBrief()
    {
        Simulation<CampaignWorld> simulation = Border(207);
        CampaignWorld world = simulation.World;
        Character general = ClaimGeneral(simulation);
        Army army = world.ArmyLedBy(general.Id)!;
        Army enemy = world.Armies.First(a => a.IsAlive && a.Faction != army.Faction && !a.Militia);
        int town = Enumerable.Range(0, world.Regions.Count).First(r => world.Regions[r].Owner == army.Faction
            && world.WallsOf(r) >= CampaignBattles.TownSiegeWalls);
        army.Node = town;
        enemy.Node = town;
        StandForAndHelp(world, general, town);
        var battle = new PendingBattle(92, enemy.Id, army.Id, town, world.Tick);
        Assert.NotNull(CampaignBattles.AssaultOf(world, battle));
        Assert.Null(CampaignBattles.LocalSurveyOf(world, battle, general.Id));
    }

    private static void StandForAndHelp(CampaignWorld world, Character person, int region)
    {
        Assert.Equal(region, world.LocationOf(person));
        person.Silver = 5000;
        int kindness = world.KindnessesAt(region)[0];
        while (world.GratitudeOf(person.Id, region) < CampaignBattles.LocalSurveyGratitude)
        {
            world.DoKindness(person, kindness);
        }
    }

    /// <summary>Claims a court general who leads an army, with the court at war.</summary>
    private static Character ClaimGeneral(Simulation<CampaignWorld> simulation)
    {
        CampaignWorld world = simulation.World;
        Character general = world.People.First(p => p.IsAlive && p.Post == CharacterPost.General && p.Faction >= 0
            && world.ArmyLedBy(p.Id) is { State: not ArmyState.InBattle });
        if (!world.AtWarWithAnyone(general.Faction))
        {
            world.SetStance(general.Faction, general.Faction == 0 ? 1 : 0, Stance.War);
        }

        simulation.Submit(new ClaimHeroCommand { Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(general.Id), Sequence = 0, CharacterId = general.Id });
        simulation.Step();
        Assert.True(world.AtWarWithAnyone(general.Faction));
        return general;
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
