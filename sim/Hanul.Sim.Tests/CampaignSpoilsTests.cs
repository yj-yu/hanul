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
/// Spoils of victory: a won battle fills the general's pool of spoils (capped), the played hero shares it by a custom
/// that trades kept silver against the army's heart (bounded at 0..100), unshared spoils go stale, and the pools survive
/// save and load. Every test runs the world invariants.
/// </summary>
public sealed class CampaignSpoilsTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void AWonBattleBringsSpoilsAndAnEvenShareLiftsTheArmy()
    {
        Simulation<CampaignWorld> simulation = Border(191);
        CampaignWorld world = simulation.World;
        Character general = ClaimGeneral(simulation);
        Army army = world.ArmyLedBy(general.Id)!;
        Army foe = Foe(world, army);
        army.Morale = Fix64.FromInt(50);
        world.SpoilsAfterBattle(army, foe, army.Node);
        SpoilsPool pool = world.SpoilsOf(army.Id)!;
        Assert.Equal(CampaignWorld.SpoilsBase + (CampaignWorld.SpoilsPerSquad * Math.Min(10, foe.Squads.Count)), pool.Silver);
        int even = Custom(world, army, 10);
        int silver = general.Silver;
        Assert.Null(world.ShareSpoilsObstacle(general, even));
        world.ShareSpoils(general, even);
        Assert.Equal(silver + (pool.Silver * 10 / 100), general.Silver);
        Assert.Equal(Fix64.FromInt(50 + world.RevelDefs[even].Morale), army.Morale);
        Assert.Null(world.SpoilsOf(army.Id));
        Assert.Equal("spoils", world.ShareSpoilsObstacle(general, even));
        Assert.Single(world.Events, e => e.Kind == CampaignEventKind.SpoilsShared && e.CharacterA == general.Id);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void AGreedyShareFillsThePurseButTheArmyGrumbles()
    {
        Simulation<CampaignWorld> simulation = Border(192);
        CampaignWorld world = simulation.World;
        Character general = ClaimGeneral(simulation);
        Army army = world.ArmyLedBy(general.Id)!;
        world.SpoilsAfterBattle(army, Foe(world, army), army.Node);
        int pool = world.SpoilsOf(army.Id)!.Silver;
        army.Morale = Fix64.FromInt(3);
        int greedy = Custom(world, army, 90);
        Assert.True(world.RevelDefs[greedy].Morale < 0);
        int silver = general.Silver;
        world.ShareSpoils(general, greedy);
        Assert.Equal(silver + (pool * 90 / 100), general.Silver);
        Assert.Equal(Fix64.Zero, army.Morale);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void SpoilsAreCappedAndGoStale()
    {
        Simulation<CampaignWorld> simulation = Border(193);
        CampaignWorld world = simulation.World;
        Character general = ClaimGeneral(simulation);
        Army army = world.ArmyLedBy(general.Id)!;
        Army foe = Foe(world, army);
        for (int i = 0; i < 10; i++)
        {
            world.SpoilsAfterBattle(army, foe, army.Node);
        }

        Assert.Equal(CampaignWorld.SpoilsCap, world.SpoilsOf(army.Id)!.Silver);
        StepDays(simulation, CampaignWorld.SpoilsDays + 1);
        if (world.ArmyLedBy(general.Id) is { } still && still.State != ArmyState.InBattle)
        {
            Assert.Equal("spoils", world.ShareSpoilsObstacle(general, world.RevelsFor(still)[0]));
        }

        Assert.Null(world.SpoilsOf(army.Id));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void SpoilsAreDeterministicAndSurviveSaveLoad()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 194, Hanmoe, Cheonwon);
        var one = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        var two = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        foreach (var simulation in new[] { one, two })
        {
            Character general = ClaimGeneral(simulation);
            Army army = simulation.World.ArmyLedBy(general.Id)!;
            Army foe = Foe(simulation.World, army);
            simulation.World.SpoilsAfterBattle(army, foe, army.Node);
            simulation.World.SpoilsAfterBattle(foe, army, foe.Node);
            simulation.Submit(new ShareSpoilsCommand { Tick = simulation.World.Tick, PlayerId = CampaignWorld.HeroPlayerId(general.Id), Sequence = 1, Revel = Custom(simulation.World, army, 50) });
            simulation.Step();
        }

        Assert.Equal(Hash(one.World), Hash(two.World));
        Assert.Single(one.World.Spoils);
        var writer = new SimWriter();
        one.World.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(one.World), Hash(restored));
        Assert.Equal(one.World.Spoils, restored.Spoils);
        WorldInvariants.Check(one.World, one.World.Day);
    }

    private static Army Foe(CampaignWorld world, Army army) =>
        world.Armies.First(a => a.IsAlive && a.Id != army.Id && a.General >= 0 && a.Squads.Count > 0);

    private static int Custom(CampaignWorld world, Army army, int keep) =>
        world.RevelsFor(army).First(r => world.RevelDefs[r].Keep == keep && world.RevelDefs[r].Cultures.Count == 0);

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
