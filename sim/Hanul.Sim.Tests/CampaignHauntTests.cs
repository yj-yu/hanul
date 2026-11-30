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
/// Haunted battlefields: decisive battles leave spirits (capped) that drain the morale of armies resting there, a
/// memorial rite lays them to rest and leaves flowers that lift resting armies instead (morale bounded at 0..100), new
/// blood tramples the flowers, and the fields survive save and load. Every test runs the world invariants.
/// </summary>
public sealed class CampaignHauntTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void BattlesLeaveSpiritsThatDrainARestingArmy()
    {
        Simulation<CampaignWorld> simulation = Border(211);
        CampaignWorld world = simulation.World;
        Character general = ClaimGeneral(simulation);
        Army army = world.ArmyLedBy(general.Id)!;
        int region = army.Node;
        Army foe = Foe(world, army);
        while (!world.IsHaunted(region))
        {
            world.HauntAfterBattle(foe, region);
        }

        Assert.Single(world.Events, e => e.Kind == CampaignEventKind.FieldHaunted && e.Region == region);
        world.HauntAfterBattle(foe, region);
        army.Morale = Fix64.FromInt(50);
        world.HauntsDaily();
        Assert.Equal(Fix64.FromInt(49), army.Morale);
        army.Morale = Fix64.Zero;
        world.HauntsDaily();
        Assert.Equal(Fix64.Zero, army.Morale);
        for (int i = 0; i < 30; i++)
        {
            world.HauntAfterBattle(foe, region);
        }

        Assert.Equal(CampaignWorld.MaxSpirits, world.HauntOf(region)!.Spirits);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ARiteLaysTheDeadToRestAndTheFlowersLiftTheArmy()
    {
        Simulation<CampaignWorld> simulation = Border(212);
        CampaignWorld world = simulation.World;
        Character general = ClaimGeneral(simulation);
        Army army = world.ArmyLedBy(general.Id)!;
        int region = army.Node;
        Army foe = Foe(world, army);
        int rite = world.RitesAt(region)[0];
        Assert.Equal("calm", world.RiteObstacle(general, rite));
        while (!world.IsHaunted(region))
        {
            world.HauntAfterBattle(foe, region);
        }

        general.Silver = 500;
        int cost = world.RiteCost(region, rite);
        Assert.Null(world.RiteObstacle(general, rite));
        world.LayDeadToRest(general, rite);
        Assert.Equal(500 - cost, general.Silver);
        Assert.Equal(new Haunt(region, 0, world.RiteDefs[rite].Bloom), world.HauntOf(region));
        Assert.Equal("calm", world.RiteObstacle(general, rite));
        army.Morale = Fix64.FromInt(CampaignWorld.MaxMorale - 1);
        world.HauntsDaily();
        world.HauntsDaily();
        Assert.Equal(Fix64.FromInt(CampaignWorld.MaxMorale), army.Morale);
        world.HauntAfterBattle(foe, region);
        Assert.False(world.IsBlooming(region));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void HauntsAreDeterministicAndSurviveSaveLoad()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 213, Hanmoe, Cheonwon);
        var one = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        var two = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        foreach (var simulation in new[] { one, two })
        {
            Character general = ClaimGeneral(simulation);
            Army army = simulation.World.ArmyLedBy(general.Id)!;
            Army foe = Foe(simulation.World, army);
            for (int i = 0; i < 4; i++)
            {
                simulation.World.HauntAfterBattle(foe, army.Node);
                simulation.World.HauntAfterBattle(army, foe.Node);
            }

            general.Silver = 500;
            simulation.Submit(new MournFieldCommand { Tick = simulation.World.Tick, PlayerId = CampaignWorld.HeroPlayerId(general.Id), Sequence = 1, Rite = simulation.World.RitesAt(army.Node)[0] });
            StepDays(simulation, 2);
        }

        Assert.Equal(Hash(one.World), Hash(two.World));
        Assert.NotEmpty(one.World.Haunts);
        var writer = new SimWriter();
        one.World.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(one.World), Hash(restored));
        Assert.Equal(one.World.Haunts, restored.Haunts);
        WorldInvariants.Check(one.World, one.World.Day);
    }

    private static Army Foe(CampaignWorld world, Army army) =>
        world.Armies.First(a => a.IsAlive && a.Id != army.Id && a.Squads.Count > 0);

    /// <summary>Claims a court general who leads an army, with the court at war.</summary>
    private static Character ClaimGeneral(Simulation<CampaignWorld> simulation)
    {
        CampaignWorld world = simulation.World;
        Character general = world.People.First(p => p.IsAlive && p.Post == CharacterPost.General && p.Faction >= 0
            && world.ArmyLedBy(p.Id) is { State: ArmyState.Idle });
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
