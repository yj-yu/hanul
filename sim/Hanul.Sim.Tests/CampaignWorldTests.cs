using Hanul.Sim.Battle;
using Hanul.Sim.Battle.Ai;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.Ai;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CampaignWorldTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private static readonly ContentId Taegyeong = ContentId.Parse("core:region/taegyeong");
    private static readonly ContentId Nakunseong = ContentId.Parse("core:region/nakunseong");
    private static readonly ContentId Cheonghahyeon = ContentId.Parse("core:region/cheonghahyeon");
    private static readonly ContentId Baeksugwan = ContentId.Parse("core:region/baeksugwan");
    private static readonly ContentId Bukgwan = ContentId.Parse("core:region/bukgwan");
    private static readonly ContentId Solbeol = ContentId.Parse("core:region/solbeol");
    private static readonly ContentId Huinmoe = ContentId.Parse("core:region/huinmoe");
    private static readonly ContentId Baramjae = ContentId.Parse("core:region/baramjae");

    [Fact]
    public void TheBorderMapLoadsTenRegionsWithSymmetricLinks()
    {
        ContentDatabase content = Content.Value;
        Assert.Equal(10, content.Regions.Count());
        foreach (Region region in content.Regions)
        {
            Assert.NotEmpty(region.Neighbours);
            foreach (RegionLink link in region.Neighbours)
            {
                Region other = content.GetRegion(link.Region);
                RegionLink back = Assert.Single(other.Neighbours, l => l.Region == region.Id);
                Assert.Equal(link.Road, back.Road);
            }
        }

        Assert.Equal(2, content.Regions.Count(r => r.Capital));
    }

    [Fact]
    public void AnArmyArrivesWhenTheLinkLengthDividedByItsPaceHasElapsed()
    {
        CampaignWorld world = OneArmyWorld(Hanmoe, Taegyeong, foodDays: 10);
        Army army = world.Armies[0];
        int from = world.RegionIndexOf(Taegyeong);
        int to = world.RegionIndexOf(Nakunseong);
        Fix64 perTick = world.MarchPerTick(army, from, to);
        int expected = (world.LinkLength(from, to) / perTick).FloorToInt() + 1;

        var simulation = new Simulation<CampaignWorld>(world);
        simulation.Submit(Move(army.Id, 0, Nakunseong, tick: 0));
        simulation.Run(expected - 1);
        Assert.Equal(ArmyState.Marching, army.State);
        Assert.Equal(-1, army.Node);
        simulation.Run(1);
        Assert.Equal(to, army.Node);
        Assert.Equal(ArmyState.Idle, army.State);
        Assert.Empty(army.Path);
    }

    [Fact]
    public void RoadsDoubleThePaceAndRoughGroundSlowsIt()
    {
        CampaignWorld world = OneArmyWorld(Hanmoe, Taegyeong, foodDays: 10);
        Army army = world.Armies[0];
        Fix64 roadHills = world.MarchPerTick(army, world.RegionIndexOf(Nakunseong), world.RegionIndexOf(Bukgwan));
        Fix64 trackHills = world.MarchPerTick(army, world.RegionIndexOf(Cheonghahyeon), world.RegionIndexOf(Baeksugwan));
        Fix64 roadPlain = world.MarchPerTick(army, world.RegionIndexOf(Taegyeong), world.RegionIndexOf(Nakunseong));
        Assert.Equal(trackHills * 2, roadHills);
        Assert.True(roadPlain > roadHills);
        Assert.True(roadPlain > Fix64.Zero);
    }

    [Fact]
    public void ThePathfinderPrefersTheRoadOverTheShortCut()
    {
        CampaignWorld world = OneArmyWorld(Hanmoe, Taegyeong, foodDays: 10);
        Army army = world.Armies[0];
        List<int>? path = world.FindPath(army, world.RegionIndexOf(Taegyeong), world.RegionIndexOf(Bukgwan));
        Assert.NotNull(path);
        Assert.Equal(new[] { world.RegionIndexOf(Nakunseong), world.RegionIndexOf(Bukgwan) }, path);
        Assert.Empty(world.FindPath(army, world.RegionIndexOf(Taegyeong), world.RegionIndexOf(Taegyeong))!);
    }

    [Fact]
    public void HostileArmiesMeetingOpensABattleAndTheResultSendsTheLoserHome()
    {
        ContentDatabase content = Content.Value;
        var setup = new CampaignSetup(
            content,
            seed: 5,
            TwoFactions(content),
            new[]
            {
                new ArmyPlacement(0, Solbeol, CampaignSetup.StandardArmy(content, Hanmoe, 1)),
                new ArmyPlacement(1, Bukgwan, CampaignSetup.StandardArmy(content, Cheonwon, 2)),
            });
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        Army hanmoe = world.Armies[0];
        Army cheonwon = world.Armies[1];
        simulation.Submit(Move(hanmoe.Id, 0, Bukgwan, tick: 0));

        int guard = 0;
        while (world.PendingBattles.Count == 0 && guard++ < 20000)
        {
            simulation.Step();
        }

        PendingBattle battle = Assert.Single(world.PendingBattles);
        Assert.Equal(hanmoe.Id, battle.ArmyA);
        Assert.Equal(cheonwon.Id, battle.ArmyB);
        Assert.Equal(world.RegionIndexOf(Bukgwan), battle.Region);
        Assert.Equal(ArmyState.InBattle, hanmoe.State);
        Assert.Equal(ArmyState.InBattle, cheonwon.State);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.BattleOpened);

        int[] survivorsA = hanmoe.Squads.Select(s => s.Count - 5).ToArray();
        int[] survivorsB = cheonwon.Squads.Select(s => s.Count / 2).ToArray();
        survivorsB[0] = 0;
        int cheonwonSquads = cheonwon.Squads.Count;
        Fix64 moraleBefore = cheonwon.Morale;
        simulation.Submit(new BattleResultCommand
        {
            Tick = world.Tick,
            PlayerId = -1,
            Sequence = 0,
            BattleId = battle.Id,
            Winner = 0,
            SurvivorsA = survivorsA,
            SurvivorsB = survivorsB,
        });
        simulation.Step();

        Assert.Empty(world.PendingBattles);
        Assert.Equal(1, hanmoe.Victories);
        Assert.Equal(1, cheonwon.Battles);
        Assert.Equal(cheonwonSquads - 1, cheonwon.Squads.Count);
        Assert.Equal(survivorsA, hanmoe.Squads.Select(s => s.Count));
        Assert.Equal(moraleBefore - Fix64.FromInt(20), cheonwon.Morale);
        Assert.Equal(ArmyState.Marching, cheonwon.State);
        Assert.Equal(world.RegionIndexOf(Baeksugwan), cheonwon.Path.Single());
        Assert.True(cheonwon.GraceTicks > 0);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.BattleResolved && e.Faction == 0);
    }

    [Fact]
    public void AnArmyWithoutFoodLosesMenAndHeartEachDay()
    {
        CampaignWorld world = OneArmyWorld(Hanmoe, Huinmoe, foodDays: 0);
        Army army = world.Armies[0];
        int infantryBefore = army.Squads[0].Count;
        var simulation = new Simulation<CampaignWorld>(world);
        simulation.Submit(Move(army.Id, 0, Baramjae, tick: 0));
        simulation.Run(CampaignWorld.TicksPerDay - 1);
        Assert.Equal(infantryBefore, army.Squads[0].Count);
        simulation.Run(1);

        Assert.Equal(ArmyState.Marching, army.State);
        Assert.Equal(infantryBefore - Math.Max(1, infantryBefore / 20), army.Squads[0].Count);
        Assert.Equal(Fix64.FromInt(60), army.Morale);
        Assert.Equal(Fix64.Zero, army.Food);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.ArmyStarving && e.ArmyA == army.Id);
    }

    [Fact]
    public void OwnedRegionsRaiseRecruitsDailyAndAnArmyRestingAtHomeFillsItsBlocks()
    {
        ContentDatabase content = Content.Value;
        ContentId infantry = content.UnitsOf(Hanmoe)[0].Id;
        var setup = new CampaignSetup(
            content,
            seed: 4,
            new[] { new FactionSetup(Hanmoe, content.GetCulture(Hanmoe).Names) },
            new[] { new ArmyPlacement(0, Baramjae, new[] { new ArmySquad(infantry, 30, 60) }) });
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        int baramjae = world.RegionIndexOf(Baramjae);
        int taegyeong = world.RegionIndexOf(Taegyeong);
        Assert.Equal(3, world.RecruitsPerDay(baramjae));
        Assert.Equal(45, world.RecruitCap(baramjae));

        simulation.Run(CampaignWorld.TicksPerDay);
        Assert.Equal(0, world.Regions[baramjae].Recruits);
        Assert.Equal(33, world.Armies[0].Squads[0].Count);
        Assert.Equal(60, world.Armies[0].Squads[0].Full);
        Assert.Equal(0, world.Regions[taegyeong].Recruits);

        simulation.Run(CampaignWorld.TicksPerDay * 9);
        Assert.Equal(60, world.Armies[0].Squads[0].Count);
        Assert.Equal(0, world.Regions[baramjae].Recruits);
        simulation.Run(CampaignWorld.TicksPerDay * 20);
        Assert.Equal(45, world.Regions[baramjae].Recruits);
    }

    [Fact]
    public void TheAiKeepsAWeakArmyHomeAndAvoidsAStrongerGarrison()
    {
        ContentDatabase content = Content.Value;
        ContentId infantry = content.UnitsOf(Hanmoe)[0].Id;
        var setup = new CampaignSetup(
            content,
            seed: 5,
            TwoFactions(content),
            new[]
            {
                new ArmyPlacement(0, Solbeol, new[] { new ArmySquad(infantry, 25, 60) }),
                new ArmyPlacement(0, Baramjae, CampaignSetup.StandardArmy(content, Hanmoe, 1)),
                new ArmyPlacement(1, Bukgwan, CampaignSetup.StandardArmy(content, Cheonwon, 1)),
                new ArmyPlacement(1, Baeksugwan, CampaignSetup.StandardArmy(content, Cheonwon, 2)),
            });
        CampaignWorld world = CampaignWorld.Create(setup);
        var ai = new CampaignAi(0, 0);

        List<SimCommand> orders = ai.Think(world).ToList();
        ArmyMoveCommand order = Assert.IsType<ArmyMoveCommand>(Assert.Single(orders));
        Assert.Equal(1, order.ArmyId);
        Assert.Equal(Baeksugwan, order.Target);
    }

    [Fact]
    public void TheAiPullsAnArmyBackFromAStrongerEnemyOnItsWay()
    {
        ContentDatabase content = Content.Value;
        ContentId infantry = content.UnitsOf(Hanmoe)[0].Id;
        var setup = new CampaignSetup(
            content,
            seed: 6,
            TwoFactions(content),
            new[]
            {
                new ArmyPlacement(0, Solbeol, new[] { new ArmySquad(infantry, 60, 60) }),
                new ArmyPlacement(1, Bukgwan, CampaignSetup.StandardArmy(content, Cheonwon, 1)),
            });
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        simulation.Submit(Move(1, 1, Solbeol, tick: 0));
        simulation.Step();
        Assert.Equal(-1, world.Armies[1].Node);

        var ai = new CampaignAi(0, 0);
        ArmyMoveCommand order = Assert.IsType<ArmyMoveCommand>(Assert.Single(ai.Think(world)));
        Assert.Equal(0, order.ArmyId);
        Assert.NotEqual(Solbeol, order.Target);
        Assert.Equal(0, world.Regions[world.RegionIndexOf(order.Target)].Owner);
    }

    [Fact]
    public void ARemnantRestingAtHomeDisbandsIntoRecruits()
    {
        ContentDatabase content = Content.Value;
        ContentId infantry = content.UnitsOf(Hanmoe)[0].Id;
        var setup = new CampaignSetup(
            content,
            seed: 8,
            TwoFactions(content),
            new[] { new ArmyPlacement(0, Solbeol, new[] { new ArmySquad(infantry, 7, 60) }) });
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        int solbeol = world.RegionIndexOf(Solbeol);

        simulation.Run(CampaignWorld.TicksPerHour);
        Assert.False(world.Armies[0].IsAlive);
        Assert.Equal(7, world.Regions[solbeol].Recruits);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.ArmyDisbanded && e.ArmyA == 0 && e.Region == solbeol);
    }

    [Fact]
    public void AnUncontestedArmyTakesARegionAfterOneHourPerWallLevel()
    {
        ContentDatabase content = Content.Value;
        var setup = new CampaignSetup(
            content,
            seed: 9,
            TwoFactions(content),
            new[] { new ArmyPlacement(0, Bukgwan, CampaignSetup.StandardArmy(content, Hanmoe, 1)) });
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        int bukgwan = world.RegionIndexOf(Bukgwan);
        int required = world.CaptureTicksRequired(bukgwan);
        Assert.Equal(2 * CampaignWorld.TicksPerHour, required);
        Assert.Equal(1, world.Regions[bukgwan].Owner);

        simulation.Run(required - 1);
        Assert.Equal(1, world.Regions[bukgwan].Owner);
        Assert.Equal(0, world.Regions[bukgwan].CapturingFaction);
        simulation.Run(1);
        Assert.Equal(0, world.Regions[bukgwan].Owner);
        Assert.Equal(-1, world.Regions[bukgwan].CapturingFaction);
        Assert.Equal(Fix64.FromInt(75), world.Armies[0].Morale);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.RegionCaptured && e.Region == bukgwan && e.Faction == 0);
    }

    [Fact]
    public void ARemnantBelowTwentyMenCannotTakeARegion()
    {
        ContentDatabase content = Content.Value;
        var remnant = new[] { new ArmySquad(content.UnitsOf(Hanmoe)[0].Id, CampaignWorld.MinCaptureStrength - 1) };
        var setup = new CampaignSetup(content, seed: 9, TwoFactions(content), new[] { new ArmyPlacement(0, Bukgwan, remnant) });
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        int bukgwan = world.RegionIndexOf(Bukgwan);

        simulation.Run(world.CaptureTicksRequired(bukgwan) * 2);
        Assert.Equal(1, world.Regions[bukgwan].Owner);
        Assert.Equal(-1, world.Regions[bukgwan].CapturingFaction);
    }

    [Fact]
    public void TheHandOffFieldsEveryBlockAndReadsSurvivorsBack()
    {
        ContentDatabase content = Content.Value;
        var setup = new CampaignSetup(
            content,
            seed: 3,
            TwoFactions(content),
            new[]
            {
                new ArmyPlacement(0, Bukgwan, CampaignSetup.StandardArmy(content, Hanmoe, 1)),
                new ArmyPlacement(1, Bukgwan, CampaignSetup.StandardArmy(content, Cheonwon, 3)),
            });
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        simulation.Step();
        PendingBattle battle = Assert.Single(world.PendingBattles);

        BattleSetup field = CampaignBattles.Setup(world, battle, CampaignBattles.SeedFor(world.Seed, battle));
        Assert.Equal(world.Armies[0].Squads.Count, field.Armies[0].Squads.Count);
        Assert.Equal(world.Armies[1].Squads.Count, field.Armies[1].Squads.Count);
        Assert.Equal(world.Armies[0].Squads.Select(s => s.Count), field.Armies[0].Squads.Select(s => s.Soldiers));
        Assert.Equal(world.Armies[1].Squads.Select(s => s.Count), field.Armies[1].Squads.Select(s => s.Soldiers));
        Assert.Equal(2, field.Generals.Count);

        BattleOutcome untouched = CampaignBattles.Outcome(BattleWorld.Create(field), field.Armies[0].Squads.Count);
        Assert.Equal(BattleOutcome.Draw, untouched.Winner);
        Assert.Equal(world.Armies[0].Squads.Select(s => s.Count), untouched.SurvivorsA);
        Assert.Equal(world.Armies[1].Squads.Select(s => s.Count), untouched.SurvivorsB);
    }

    [Fact]
    public void SoldiersWhoFledTheFieldComeBackToTheArmyAsSurvivors()
    {
        ContentDatabase content = Content.Value;
        BattleSetup setup = BattleSetup.Skirmish(content, seed: 7, Hanmoe, Cheonwon);
        BattleWorld field = BattleWorld.Create(setup);
        var simulation = new Simulation<BattleWorld>(field);
        var commanders = new[] { new BattleAi(0, 0, 0xA1), new BattleAi(1, 1, 0xB2) };
        for (int tick = 0; tick < 12000 && !field.IsOver; tick++)
        {
            foreach (BattleAi ai in commanders)
            {
                foreach (SimCommand command in ai.Think(field))
                {
                    simulation.Submit(command);
                }
            }

            simulation.Step();
        }

        Assert.True(field.IsOver);
        int fled = field.Squads.Sum(s => s.Fled);
        Assert.True(fled > 0, "a decided skirmish should see some soldiers run off the field");
        BattleOutcome outcome = CampaignBattles.Outcome(field, setup.Armies[0].Squads.Count);
        Assert.Equal(field.Squads.Where(s => s.Side == 0).Select(s => s.Alive + s.Fled), outcome.SurvivorsA);
        Assert.Equal(field.Squads.Where(s => s.Side == 1).Select(s => s.Alive + s.Fled), outcome.SurvivorsB);
        Assert.True(outcome.SurvivorsA.Sum() + outcome.SurvivorsB.Sum() > field.AliveCount(0) + field.AliveCount(1));
    }

    [Fact]
    public void TheHandOffCanPutArmyBOnTheLeftAndStillReportsSurvivorsByArmy()
    {
        ContentDatabase content = Content.Value;
        var setup = new CampaignSetup(
            content,
            seed: 3,
            TwoFactions(content),
            new[]
            {
                new ArmyPlacement(0, Bukgwan, CampaignSetup.StandardArmy(content, Hanmoe, 1)),
                new ArmyPlacement(1, Bukgwan, CampaignSetup.StandardArmy(content, Cheonwon, 3)),
            });
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        simulation.Step();
        PendingBattle battle = Assert.Single(world.PendingBattles);

        BattleSetup swapped = CampaignBattles.Setup(world, battle, seed: 1, armyBOnLeft: true);
        Assert.Equal(Cheonwon, swapped.Armies[0].Culture);
        Assert.Equal(world.Armies[1].Squads.Select(s => s.Count), swapped.Armies[0].Squads.Select(s => s.Soldiers));

        BattleWorld field = BattleWorld.Create(swapped);
        BattleOutcome outcome = CampaignBattles.Outcome(field, swapped.Armies[0].Squads.Count, armyBOnLeft: true);
        Assert.Equal(world.Armies[0].Squads.Select(s => s.Count), outcome.SurvivorsA);
        Assert.Equal(world.Armies[1].Squads.Select(s => s.Count), outcome.SurvivorsB);
        Assert.Equal(BattleOutcome.Draw, outcome.Winner);
    }

    [Fact]
    public void TheBorderWarIsDeterministicAndSurvivesSaveAndLoad()
    {
        ContentDatabase content = Content.Value;
        const int days = 4;
        (ulong hashA, List<string> chronicleA) = RunBorderWar(content, 11, days, snapshotAtDay: -1);
        (ulong hashB, List<string> chronicleB) = RunBorderWar(content, 11, days, snapshotAtDay: -1);
        (ulong hashC, List<string> chronicleC) = RunBorderWar(content, 11, days, snapshotAtDay: 2);

        Assert.Equal(hashA, hashB);
        Assert.Equal(chronicleA, chronicleB);
        Assert.Equal(hashA, hashC);
        Assert.Equal(chronicleA, chronicleC);
        Assert.Contains(chronicleA, line => line.Contains("BattleResolved", StringComparison.Ordinal));
        (ulong other, _) = RunBorderWar(content, 12, days, snapshotAtDay: -1);
        Assert.NotEqual(hashA, other);
    }

    /// <summary>Runs the border war with the campaign AI; at <paramref name="snapshotAtDay"/> the world is saved and reloaded into a fresh world.</summary>
    private static (ulong Hash, List<string> Chronicle) RunBorderWar(ContentDatabase content, ulong seed, int days, int snapshotAtDay)
    {
        CampaignSetup setup = CampaignSetup.BorderWar(content, seed, Hanmoe, Cheonwon);
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        var commanders = new[] { new CampaignAi(0, 0), new CampaignAi(1, 1) };
        var chronicle = new List<string>();
        int sequence = 0;
        int ticks = days * CampaignWorld.TicksPerDay;
        for (int ran = 0; ran < ticks; ran++)
        {
            CampaignWorld world = simulation.World;
            if (snapshotAtDay >= 0 && ran == snapshotAtDay * CampaignWorld.TicksPerDay)
            {
                var writer = new SimWriter();
                world.Save(writer);
                var restored = CampaignWorld.Create(setup);
                restored.Load(new SimReader(writer.WrittenMemory));
                var fresh = new Simulation<CampaignWorld>(restored);
                Assert.Equal(HashOf(world), HashOf(restored));
                simulation = fresh;
                world = restored;
            }

            IReadOnlyList<PendingBattle> pending = world.PendingBattles;
            for (int i = 0; i < pending.Count; i++)
            {
                simulation.Submit(CampaignBattles.FightHeadless(world, pending[i], maxTicks: 12000, playerId: -1, sequence++));
            }

            foreach (CampaignAi ai in commanders)
            {
                foreach (SimCommand command in ai.Think(world))
                {
                    simulation.Submit(command);
                }
            }

            simulation.Step();
            foreach (CampaignEvent e in world.Events)
            {
                chronicle.Add($"{e.Tick} {e.Kind} r{e.Region} a{e.ArmyA} b{e.ArmyB} f{e.Faction}");
            }

            world.ClearEvents();
        }

        return (simulation.LastHash, chronicle);
    }

    private static ulong HashOf(CampaignWorld world)
    {
        var hasher = new StateHasher();
        hasher.Add(world.Tick);
        world.WriteHash(hasher);
        return hasher.Finish();
    }

    private static CampaignWorld OneArmyWorld(ContentId culture, ContentId region, int foodDays)
    {
        ContentDatabase content = Content.Value;
        var setup = new CampaignSetup(
            content,
            seed: 1,
            new[] { new FactionSetup(culture, content.GetCulture(culture).Names) },
            new[] { new ArmyPlacement(0, region, CampaignSetup.StandardArmy(content, culture, 1), foodDays) });
        return CampaignWorld.Create(setup);
    }

    private static FactionSetup[] TwoFactions(ContentDatabase content) => new[]
    {
        new FactionSetup(Hanmoe, content.GetCulture(Hanmoe).Names),
        new FactionSetup(Cheonwon, content.GetCulture(Cheonwon).Names),
    };

    private static ArmyMoveCommand Move(int armyId, int playerId, ContentId target, int tick) => new()
    {
        Tick = tick,
        PlayerId = playerId,
        Sequence = 0,
        ArmyId = armyId,
        Target = target,
    };
}
