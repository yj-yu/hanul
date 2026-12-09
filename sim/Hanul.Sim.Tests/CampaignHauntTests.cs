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

    [Theory]
    [InlineData(214UL, false)]
    [InlineData(219UL, false)]
    [InlineData(215UL, true)]
    public void TheDedicationChangesWitnessesOpinionsAndCanBeRememberedAfterLoading(ulong seed, bool ownArmyOnly)
    {
        CampaignSetup setup = CampaignSetup.BorderWar(Content.Value, seed, Hanmoe, Cheonwon);
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        Character general = ClaimGeneral(simulation);
        Army army = world.ArmyLedBy(general.Id)!;
        int region = army.Node;
        int opposingCourt = general.Faction == 0 ? 1 : 0;
        Character[] allies = CourtMembers(general.Faction);
        Character[] foes = CourtMembers(opposingCourt);
        Character alliedMourner = allies[0];
        Character enemyMourner = foes[0];
        Character absentMourner = foes[2];
        Place(alliedMourner, region);
        Place(enemyMourner, region);
        int nearbyHome = world.LinksOf(region).First(town => world.HasTown(town) && world.IsRoad(region, town));
        Place(absentMourner, nearbyHome);

        RememberLoss(alliedMourner, allies[1]);
        RememberLoss(enemyMourner, foes[1]);
        RememberLoss(absentMourner, foes[1]);
        Army foe = Foe(world, army);
        while (!world.IsHaunted(region))
            world.HauntAfterBattle(foe, region);

        int rite = world.RitesAt(region)[0];
        general.Silver = 500;
        army.Morale = Fix64.FromInt(40);
        int cost = world.RiteCost(region, rite);
        Assert.Contains(world.MemorialWitnesses(general, ownArmyOnly),
            witness => witness.Person == alliedMourner.Id && witness.Fallen == allies[1].Id && witness.Included);
        Assert.Contains(world.MemorialWitnesses(general, ownArmyOnly),
            witness => witness.Person == enemyMourner.Id && witness.Fallen == foes[1].Id && witness.Included == !ownArmyOnly);
        Assert.DoesNotContain(world.MemorialWitnesses(general, ownArmyOnly), witness => witness.Person == absentMourner.Id);

        int elsewhere = world.LandRegions.First(place => place != region);
        OrderRite(elsewhere, 1);
        Assert.Equal(500, general.Silver);
        Assert.True(world.IsHaunted(region));
        OrderRite(region, 2);
        Assert.Equal(500 - cost, general.Silver);
        Assert.Equal(ownArmyOnly ? 0 : CampaignWorld.SharedMemorialRepute, world.ReputeIn(general.Id, region));
        Assert.Equal(Fix64.FromInt(40 + (ownArmyOnly ? CampaignWorld.OwnArmyMemorialMorale : 0)), army.Morale);
        Assert.True(world.IsBlooming(region));

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(world), Hash(restored));
        Assert.Null(restored.RememberedMemorial(absentMourner.Id, general.Id));
        Assert.Equal(new Memory(world.Day, MemoryKind.HonoredMyFallen, general.Id, region, allies[1].Id),
            restored.RememberedMemorial(alliedMourner.Id, general.Id));
        MemoryKind expected = ownArmyOnly ? MemoryKind.PassedOverMyFallen : MemoryKind.HonoredMyFallen;
        Assert.Equal(new Memory(world.Day, expected, general.Id, region, foes[1].Id),
            restored.RememberedMemorial(enemyMourner.Id, general.Id));
        Assert.Contains(new OpinionPart(OpinionReason.MemorialRite, ownArmyOnly ? -6 : 8),
            restored.OpinionParts(restored.CharacterById(enemyMourner.Id)!, restored.CharacterById(general.Id)!));

        if (ownArmyOnly)
        {
            Assert.DoesNotContain(restored.RumoursHeardAt(region), r => r.Kind == RumourKind.SharedMemorial);
        }
        else
        {
            Rumour news = Assert.Single(restored.RumoursHeardAt(region), r => r.Kind == RumourKind.SharedMemorial);
            Assert.Equal(general.Id, news.Subject);
            Assert.Equal("rumour_own_memorial", restored.RumourInquiryObstacle(
                restored.CharacterById(general.Id)!, news, RumourInquiryAction.Investigate));
            int nearby = restored.LinksOf(region).First(town => restored.HasTown(town) && restored.IsRoad(region, town));
            Assert.Null(restored.SharedMemorialHeardAt(general.Id, nearby));
            Assert.Equal(0, restored.ReputeIn(general.Id, nearby));
            var continued = new Simulation<CampaignWorld>(restored);
            // The daily ring spreads at the end of the day on which the news reaches that age.
            StepDays(continued, CampaignWorld.RumourSpreadDays + 1);
            Assert.Equal(news.Id, restored.SharedMemorialHeardAt(general.Id, nearby)?.Id);
            Assert.Equal(3, restored.ReputeIn(general.Id, nearby));
            Character absent = restored.CharacterById(absentMourner.Id)!;
            Memory heard = Assert.IsType<Memory>(restored.RememberedMemorial(absent.Id, general.Id));
            Assert.Equal(MemoryKind.HeardMyFallenHonored, heard.Kind);
            Assert.Equal(foes[1].Id, heard.Value);
            Assert.True(heard.Day > news.Day);
            Assert.Contains(new OpinionPart(OpinionReason.MemorialRite, 5),
                restored.OpinionParts(absent, restored.CharacterById(general.Id)!));
            Assert.Null(restored.SharedMemorialHeardAt(general.Id, region));
            StepDays(continued, 2 * CampaignWorld.RumourSpreadDays);
            Assert.Equal(3, restored.ReputeIn(general.Id, nearby));
            Assert.Equal(CampaignWorld.SharedMemorialRepute, restored.ReputeIn(general.Id, region));
            WorldInvariants.Check(restored, restored.Day);
        }

        Assert.DoesNotContain(world.MemorialWitnesses(general, ownArmyOnly), witness => witness.Person == enemyMourner.Id);
        if (ownArmyOnly)
        {
            Assert.Contains(world.MemorialWitnesses(general, ownArmyOnly: false),
                witness => witness.Person == enemyMourner.Id && witness.Fallen == foes[1].Id && witness.Included);
            while (!world.IsHaunted(region))
                world.HauntAfterBattle(foe, region);
            OrderRite(region, 3, includeEveryone: true);
            Assert.Equal(MemoryKind.HonoredMyFallen, world.RememberedMemorial(enemyMourner.Id, general.Id)?.Kind);
            Assert.Contains(new OpinionPart(OpinionReason.MemorialRite, 8), world.OpinionParts(enemyMourner, general));
        }

        Character[] CourtMembers(int faction) => world.People.Where(person => person.IsAlive && person.Faction == faction
            && person.Post == CharacterPost.Courtier && person.Army < 0 && person.IsAdultAt(world.Day, world.DaysPerYear)).Take(3).ToArray();

        static void Place(Character person, int place)
        {
            person.Region = place;
            person.TravelTo = -1;
        }

        void RememberLoss(Character mourner, Character dead)
        {
            Place(dead, region);
            mourner.ChangeRelation(dead.Id, 100);
            if (dead.IsAlive)
                world.Die(dead, world.Day, CampaignEventKind.CharacterFell, dead.Faction);
            else
                world.SoulOf(mourner.Id)!.Remember(new Memory(world.Day, MemoryKind.MournedBattleDead, dead.Id, region, (int)BondKind.Friend));
        }

        void OrderRite(int expectedRegion, int sequence, bool includeEveryone = false)
        {
            simulation.Submit(new MournFieldCommand
            {
                Tick = world.Tick, PlayerId = CampaignWorld.HeroPlayerId(general.Id), Sequence = sequence,
                Rite = rite, ExpectedRegion = expectedRegion, OwnArmyOnly = ownArmyOnly && !includeEveryone,
            });
            simulation.Step();
        }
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
