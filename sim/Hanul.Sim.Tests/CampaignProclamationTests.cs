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
/// War proclamations: a general whose court is at war reads a proclamation to the army they lead, which lifts morale
/// (never past full) and draws volunteers in a town the court holds (never past its cap), once every few days; at peace
/// or without an army there is nothing to proclaim; the record survives save and load. Every test runs the world
/// invariants.
/// </summary>
public sealed class CampaignProclamationTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");

    [Fact]
    public void AProclamationLiftsAWarArmyAndDrawsVolunteers()
    {
        Simulation<CampaignWorld> simulation = Border(181);
        CampaignWorld world = simulation.World;
        Character general = ClaimGeneral(simulation);
        Army army = world.ArmyLedBy(general.Id)!;
        army.Morale = Fix64.FromInt(40);
        general.Silver = 200;
        int text = world.ProclamationsFor(army).First(p => world.ProclamationDefs[p].Recruits > 0);
        ProclamationDef def = world.ProclamationDefs[text];
        int region = army.Node;
        world.Regions[region].Recruits = 0;
        int lift = world.ProclamationLift(general, text);
        Assert.Null(world.ProclaimObstacle(general, text));
        world.Proclaim(general, text);
        Assert.Equal(Fix64.FromInt(40 + lift), army.Morale);
        Assert.Equal(200 - def.Cost, general.Silver);
        CampaignEvent read = Assert.Single(world.Events, e => e.Kind == CampaignEventKind.ProclamationRead && e.CharacterA == general.Id);
        Assert.Equal(lift, read.Amount);
        if (world.Regions[region].Owner == army.Faction)
        {
            Assert.Equal(Math.Min(def.Recruits, world.RecruitCap(region)), world.Regions[region].Recruits);
            Assert.Equal(world.Regions[region].Recruits, read.ArmyB);
        }

        Assert.Equal("soon", world.ProclaimObstacle(general, text));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void MoraleAndVolunteersStayInsideTheirBounds()
    {
        Simulation<CampaignWorld> simulation = Border(182);
        CampaignWorld world = simulation.World;
        Character general = ClaimGeneral(simulation);
        Army army = world.ArmyLedBy(general.Id)!;
        army.Morale = Fix64.FromInt(CampaignWorld.MaxMorale - 1);
        general.Silver = 200;
        int region = army.Node;
        int full = Math.Max(world.Regions[region].Recruits, world.RecruitCap(region));
        world.Regions[region].Recruits = full;
        world.Proclaim(general, world.ProclamationsFor(army)[0]);
        Assert.Equal(Fix64.FromInt(CampaignWorld.MaxMorale), army.Morale);
        Assert.Equal(full, world.Regions[region].Recruits);
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void NothingIsProclaimedAtPeaceOrWithoutAnArmy()
    {
        Simulation<CampaignWorld> simulation = Border(183);
        CampaignWorld world = simulation.World;
        Character general = ClaimGeneral(simulation);
        Army army = world.ArmyLedBy(general.Id)!;
        general.Silver = 200;
        int text = world.ProclamationsFor(army)[0];
        for (int f = 0; f < world.Factions.Count; f++)
        {
            if (f != army.Faction && world.AtWar(army.Faction, f))
            {
                world.SetStance(army.Faction, f, Stance.Peace);
            }
        }

        Assert.Equal("peace", world.ProclaimObstacle(general, text));
        Character drifter = world.People.First(p => p.IsAlive && p.Post == CharacterPost.Drifter && p.IsAdultAt(world.Day, world.DaysPerYear));
        Assert.Equal("army", world.ProclaimObstacle(drifter, text));
        WorldInvariants.Check(world, world.Day);
    }

    [Fact]
    public void ProclamationsAreDeterministicAndSurviveSaveLoad()
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, 184, Hanmoe, Cheonwon);
        var one = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        var two = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        foreach (var simulation in new[] { one, two })
        {
            Character general = ClaimGeneral(simulation);
            Army army = simulation.World.ArmyLedBy(general.Id)!;
            army.Morale = Fix64.FromInt(30);
            general.Silver = 200;
            int text = simulation.World.ProclamationsFor(army)[0];
            simulation.Submit(new ProclaimCommand { Tick = simulation.World.Tick, PlayerId = CampaignWorld.HeroPlayerId(general.Id), Sequence = 1, Proclamation = text });
            simulation.Step();
        }

        Assert.Equal(Hash(one.World), Hash(two.World));
        Assert.Single(one.World.ProclamationDays);
        var writer = new SimWriter();
        one.World.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(one.World), Hash(restored));
        Assert.Equal(one.World.ProclamationDays, restored.ProclamationDays);
        WorldInvariants.Check(one.World, one.World.Day);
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
