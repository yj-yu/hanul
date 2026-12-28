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
    private static readonly ContentId Dolgol = ContentId.Parse("core:region/dolgol");
    private static readonly ContentId Huinmoe = ContentId.Parse("core:region/huinmoe");
    private static readonly ContentId Baramjae = ContentId.Parse("core:region/baramjae");

    [Fact]
    public void TheContinentLoadsSixtyRegionsWithSymmetricLinksAndOneCapitalPerCulture()
    {
        ContentDatabase content = Content.Value;
        var hanul = content.RegionsOf(content.GetScenario(CampaignSetup.WorldWarScenario));
        Assert.Equal(60, hanul.Count);
        Assert.Equal(318, content.Regions.Count());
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

        foreach (Culture culture in content.Cultures)
        {
            if (culture.Id != ContentId.Parse("core:culture/untamed"))
            {
                Assert.Single(content.Regions, r => r.Capital && r.Culture == culture.Id);
            }
        }

        Assert.DoesNotContain(content.Regions, r => r.Capital && r.Culture == ContentId.Parse("core:culture/untamed"));
        Assert.Equal(14, content.Regions.Count(r => r.Culture == Cheonwon));
        Assert.Equal(8, content.Regions.Count(r => r.Culture == Hanmoe));
    }

    [Fact]
    public void TheBorderWarPlaysOnTheTenBorderRegionsAlone()
    {
        ContentDatabase content = Content.Value;
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.BorderWar(content, 1, Hanmoe, Cheonwon));
        Assert.Equal(10, world.RegionCount);
        for (int r = 0; r < world.RegionCount; r++)
        {
            Region region = world.RegionData(r);
            Assert.True(region.Culture == Hanmoe || region.Culture == Cheonwon);
            Assert.True(world.Regions[r].Owner is 0 or 1);
        }

        // Taegyeong links to five regions on the continent but only two of them lie on the border board.
        int taegyeong = world.RegionIndexOf(Taegyeong);
        Assert.Equal(5, world.RegionData(taegyeong).Neighbours.Count);
        Assert.True(world.IsRoad(taegyeong, world.RegionIndexOf(Nakunseong)));
        Assert.Null(world.TryGetRegionIndex(ContentId.Parse("core:region/pyeongyangjin"), out int outside) ? outside : null);
        Assert.Equal(4, world.Armies.Count);
    }

    [Fact]
    public void TheWorldWarSeatsSevenFactionsWithThreeArmiesEach()
    {
        ContentDatabase content = Content.Value;
        CampaignSetup setup = CampaignSetup.WorldWar(content, 1);
        CampaignWorld world = CampaignWorld.Create(setup);
        Assert.Equal(60, world.RegionCount);
        Assert.Equal(7, world.Factions.Count);
        Assert.Equal(21, world.Armies.Count);
        for (int f = 0; f < world.Factions.Count; f++)
        {
            Assert.Equal(3, world.Armies.Count(a => a.Faction == f));
            Assert.Equal(world.Armies.Where(a => a.Faction == f).Max(a => a.Strength), world.Armies.First(a => a.Faction == f).Strength);
        }

        for (int r = 0; r < world.RegionCount; r++)
        {
            Assert.Equal(world.RegionData(r).Culture, world.Factions[world.Regions[r].Owner].Culture);
        }

        Assert.Equal(3, CampaignSetup.FactionOf(setup, Hanmoe));
        Assert.Equal(-1, CampaignSetup.FactionOf(setup, ContentId.Parse("core:culture/nobody")));
    }

    [Fact]
    public void TheLongRoadLinksLoengardAndKasuminoByRoadsAloneThroughTheCapitals()
    {
        ContentDatabase content = Content.Value;
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.WorldWar(content, 1));
        int loengard = world.RegionIndexOf(ContentId.Parse("core:region/loengard"));
        int kasumino = world.RegionIndexOf(ContentId.Parse("core:region/kasumino"));

        // Walk the roads only, as a caravan would, and note what the long road reaches.
        var reached = new HashSet<int> { loengard };
        var queue = new Queue<int>();
        queue.Enqueue(loengard);
        while (queue.Count > 0)
        {
            int at = queue.Dequeue();
            foreach (RegionLink link in world.RegionData(at).Neighbours)
            {
                if (!world.TryGetRegionIndex(link.Region, out int next))
                {
                    // A sea lane off the continent: no road.
                    continue;
                }

                if (link.Road && reached.Add(next))
                {
                    queue.Enqueue(next);
                }
            }
        }

        Assert.Contains(kasumino, reached);
        foreach (string name in new[] { "mirzavan", "taegyeong", "baramjae", "tarapura", "white_barrow", "maenaru" })
        {
            Assert.Contains(world.RegionIndexOf(ContentId.Parse("core:region/" + name)), reached);
        }

        Assert.DoesNotContain(world.RegionIndexOf(ContentId.Parse("core:region/sky_lake")), reached);

        // The quickest march across the continent takes an army about a week and a half.
        Army army = world.Armies[0];
        Fix64 days = world.MarchCost(army, loengard, kasumino)!.Value / Fix64.FromInt(CampaignWorld.TicksPerDay);
        Assert.InRange(days.ToDouble(), 7, 14);
    }

    [Fact]
    public void ScenariosComeFromContentAndNameTheirRegionsAndFactions()
    {
        ContentDatabase content = Content.Value;
        Scenario border = content.GetScenario(CampaignSetup.BorderWarScenario);
        Assert.Equal(10, border.Regions!.Count);
        Assert.Equal(new[] { Hanmoe, Cheonwon }, border.Factions);
        Assert.Equal(1, border.FrontierArmies);
        Scenario worldWar = content.GetScenario(CampaignSetup.WorldWarScenario);
        Assert.Null(worldWar.Regions);
        Assert.Null(worldWar.Factions);
        Assert.Equal(2, worldWar.FrontierArmies);
        Assert.Equal(CampaignSetup.WorldWarScenario, CampaignSetup.ScenarioId("world"));
        Assert.Equal(CampaignSetup.BorderWarScenario, CampaignSetup.ScenarioId("border"));
        Assert.Equal(CampaignSetup.BorderWarScenario, CampaignSetup.ScenarioId("core:scenario/border_war"));
        Assert.Equal(ContentId.Parse("core:scenario/five_continents"), CampaignSetup.ScenarioId("five_continents"));

        // The border war can be fought by any two cultures with a capital on the board, and refuses one without.
        CampaignSetup swapped = CampaignSetup.BorderWar(content, 1, Cheonwon, Hanmoe);
        Assert.Equal(Cheonwon, swapped.Factions[0].Culture);
        Assert.Throws<ArgumentException>(() => CampaignSetup.BorderWar(content, 1, Hanmoe, ContentId.Parse("core:culture/jargai")));
    }

    [Fact]
    public void AnUndefendedRegionRaisesItsMilitiaAgainstAnIntruder()
    {
        ContentDatabase content = Content.Value;
        var setup = new CampaignSetup(
            content,
            seed: 12,
            TwoFactions(content),
            new[] { new ArmyPlacement(0, Nakunseong, CampaignSetup.StandardArmy(content, Hanmoe, 1)) },
            BorderRegions(content),
            levyPercent: 50);
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        int nakunseong = world.RegionIndexOf(Nakunseong);
        Assert.Equal(20, world.Regions[nakunseong].Recruits);

        simulation.Step();
        Army militia = Assert.Single(world.Armies, a => a.Militia);
        Assert.Equal(1, militia.Faction);
        Assert.Equal(Cheonwon, militia.Culture);
        Assert.Equal(20, militia.Strength);
        Assert.Equal(nakunseong, militia.Node);
        Assert.Equal(0, world.Regions[nakunseong].Recruits);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.MilitiaRaised && e.ArmyA == militia.Id && e.Region == nakunseong);
        PendingBattle battle = Assert.Single(world.PendingBattles);
        Assert.Equal(militia.Id, battle.ArmyB);
        Assert.Equal(0, world.Regions[nakunseong].CaptureTicks);

        // Militia takes no orders, and when beaten its survivors go back to the fields instead of retreating.
        simulation.Submit(Move(militia.Id, 1, Taegyeong, tick: world.Tick));
        simulation.Submit(new BattleResultCommand
        {
            Tick = world.Tick,
            PlayerId = -1,
            Sequence = 1,
            BattleId = battle.Id,
            Winner = 0,
            SurvivorsA = world.Armies[0].Squads.Select(s => s.Count - 2).ToArray(),
            SurvivorsB = militia.Squads.Select(s => s.Count / 4).ToArray(),
        });
        simulation.Step();
        Assert.False(militia.IsAlive);
        Assert.Equal(5, world.Regions[nakunseong].Recruits);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.ArmyDisbanded && e.ArmyA == militia.Id && e.Amount == 5);
        Assert.Equal(ArmyState.Idle, world.Armies[0].State);

        // Too few recruits remain to rise again, so the capture now runs its course.
        simulation.Run(world.CaptureTicksRequired(nakunseong) + 1);
        Assert.Equal(0, world.Regions[nakunseong].Owner);
        Assert.Single(world.Armies, a => a.Militia);
    }

    [Fact]
    public void TheGuardReturnsToTheCapitalWhenNothingThreatensItsGround()
    {
        ContentDatabase content = Content.Value;
        CampaignSetup setup = BorderSetup(
            content,
            seed: 13,
            new[]
            {
                new ArmyPlacement(0, Solbeol, CampaignSetup.StandardArmy(content, Hanmoe, 1)),
                new ArmyPlacement(0, Dolgol, CampaignSetup.StandardArmy(content, Hanmoe, 2)),
                new ArmyPlacement(1, Taegyeong, CampaignSetup.StandardArmy(content, Cheonwon, 1)),
            });
        CampaignWorld world = CampaignWorld.Create(setup);
        var ai = new CampaignAi(0, 0);
        Assert.Equal(0, ai.Guard(world));
        List<ArmyMoveCommand> orders = ai.Think(world).Cast<ArmyMoveCommand>().ToList();
        Assert.Equal(Baramjae, Assert.Single(orders, o => o.ArmyId == 0).Target);
        Assert.Equal(1, Assert.Single(orders, o => o.ArmyId != 0).ArmyId);
    }

    [Fact]
    public void TheAiKeepsAGuardAtTheCapitalWhileAnotherArmyCarriesTheWar()
    {
        ContentDatabase content = Content.Value;
        CampaignSetup setup = CampaignSetup.BorderWar(content, 3, Hanmoe, Cheonwon);
        CampaignWorld world = CampaignWorld.Create(setup);
        var hanmoe = new CampaignAi(0, 0);
        var cheonwon = new CampaignAi(1, 1);
        Assert.Equal(0, hanmoe.Guard(world));
        Assert.Equal(2, cheonwon.Guard(world));

        // Only the frontier armies march; both full armies stay in their capitals.
        List<SimCommand> orders = hanmoe.Think(world).Concat(cheonwon.Think(world)).ToList();
        Assert.Equal(new[] { 1, 3 }, orders.Cast<ArmyMoveCommand>().Select(o => o.ArmyId));

        // An enemy marching on a region next to the capital draws the guard out; an enemy far away does not.
        var simulation = new Simulation<CampaignWorld>(world);
        simulation.Submit(Move(3, 1, Solbeol, tick: 0));
        simulation.Step();
        ArmyMoveCommand sally = Assert.IsType<ArmyMoveCommand>(Assert.Single(hanmoe.Think(world), c => ((ArmyMoveCommand)c).ArmyId == 0));
        Assert.Equal(Solbeol, sally.Target);
    }

    [Fact]
    public void TheMarchTableAgreesWithTheSingleTargetSearch()
    {
        ContentDatabase content = Content.Value;
        CampaignWorld world = CampaignWorld.Create(CampaignSetup.WorldWar(content, 1));
        Army army = world.Armies[0];
        int from = world.RegionIndexOf(Taegyeong);
        MarchTable table = world.MarchTable(army, from);
        for (int r = 0; r < world.RegionCount; r++)
        {
            Assert.True(table.Reaches(r));
            Assert.Equal(world.MarchCost(army, from, r), table.Cost[r]);
            Assert.Equal(world.FindPath(army, from, r), table.PathTo(r));
        }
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
        var setup = BorderSetup(
            content,
            seed: 5,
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
        CampaignEvent resolved = Assert.Single(world.Events, e => e.Kind == CampaignEventKind.BattleResolved);
        Assert.Equal(0, resolved.Faction);
        Assert.Equal(new LandBattleResolution(battle.Id, hanmoe.Id, survivorsA.Sum(), survivorsB.Sum(),
            world.RegionIndexOf(Baeksugwan)), resolved.LandBattle);
    }

    [Theory]
    [InlineData(5UL, false)]
    [InlineData(17UL, true)]
    [InlineData(41UL, true)]
    public void ADefeatedArmyCanStopAtItsFirstRefugeOrContinueToAnAlliedTown(ulong seed, bool withdrawFarther)
    {
        ContentDatabase content = Content.Value;
        var setup = BorderSetup(content, seed,
        [
            new ArmyPlacement(0, Solbeol, CampaignSetup.StandardArmy(content, Hanmoe, 1)),
            new ArmyPlacement(1, Bukgwan, CampaignSetup.StandardArmy(content, Cheonwon, 2)),
        ]);
        var sim = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = sim.World;
        Army winner = world.Armies[0];
        Army beaten = world.Armies[1];
        sim.Submit(Move(winner.Id, 0, Bukgwan, world.Tick));
        for (int step = 0; step < 20000 && world.PendingBattles.Count == 0; step++)
            sim.Step();

        PendingBattle battle = Assert.Single(world.PendingBattles);
        sim.Submit(new BattleResultCommand
        {
            Tick = world.Tick, PlayerId = -1, Sequence = 1, BattleId = battle.Id, Winner = 0,
            SurvivorsA = winner.Squads.Select(squad => squad.Count - 2).ToArray(),
            SurvivorsB = beaten.Squads.Select(squad => squad.Count / 2).ToArray(),
        });
        sim.Step();

        int rally = Assert.Single(world.Events, e => e.Kind == CampaignEventKind.BattleResolved).LandBattle!.Value.RetreatTo;
        Assert.True(world.CanRedirectWithdrawal(beaten, rally));
        int next = world.LinksOf(rally).First(region => region != battle.Region && world.CityAt(region) is { Peril: < 2 });
        world.Regions[next].Owner = beaten.Faction;
        world.Regions[next].Food = 7;
        beaten.Food = Fix64.Zero;
        if (withdrawFarther)
        {
            for (int step = 0; step < CampaignWorld.TicksPerHour && beaten.Node >= 0; step++)
                sim.Step();
            Assert.Equal(rally, beaten.EdgeTo);
        }

        ArmyWithdrawalRefuge[] offers = world.WithdrawalRefuges(beaten, rally, battle.Region).ToArray();
        ArmyWithdrawalRefuge stop = Assert.Single(offers, offer => offer.Region == rally);
        ArmyWithdrawalRefuge deeper = Assert.Single(offers, offer => offer.Region == next);
        Assert.True(stop.March.ArrivalTick < deeper.March.ArrivalTick);
        Assert.Equal(world.WallsOf(next), deeper.Walls);
        Assert.Equal(Fix64.FromInt(7), deeper.Stores);
        Assert.DoesNotContain(offers, offer => offer.Region == battle.Region);
        world.Regions[next].Owner = winner.Faction;
        Assert.DoesNotContain(world.WithdrawalRefuges(beaten, rally, battle.Region), offer => offer.Region == next);
        world.Regions[next].Owner = beaten.Faction;

        ArmyWithdrawalRefuge chosen = withdrawFarther ? deeper : stop;
        sim.Submit(new ArmyMoveCommand
        {
            Tick = world.Tick, PlayerId = beaten.Faction, Sequence = 2, ArmyId = beaten.Id,
            Target = world.RegionData(chosen.Region).Id, Via = world.RegionData(rally).Id,
        });
        sim.Step();
        Assert.Equal(rally, beaten.EdgeTo);
        while (world.Tick <= chosen.March.ArrivalTick && beaten.Node != chosen.Region)
            sim.Step();

        Assert.Equal(chosen.Region, beaten.Node);
        Assert.Empty(beaten.Path);
        if (beaten.GraceTicks > 0)
            sim.Run(beaten.GraceTicks);
        Assert.Empty(world.WithdrawalRefuges(beaten, rally, battle.Region));
    }

    [Theory]
    [InlineData(31UL)]
    [InlineData(73UL)]
    public void InlandWithdrawalQuotesExposureAndUsesTheShownFriendlyRoad(ulong seed)
    {
        ContentDatabase content = Content.Value;
        var setup = BorderSetup(content, seed,
        [
            new ArmyPlacement(1, Baeksugwan, CampaignSetup.StandardArmy(content, Cheonwon, 1)),
        ]);
        var sim = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = sim.World;
        Army army = Assert.Single(world.Armies);
        int rally = world.RegionIndexOf(Baeksugwan);
        int intermediate = world.RegionIndexOf(ContentId.Parse("core:region/cheonghahyeon"));
        int inland = world.RegionIndexOf(ContentId.Parse("core:region/taegyeong"));
        int battlefield = world.RegionIndexOf(Bukgwan);
        Assert.DoesNotContain(inland, world.LinksOf(rally));
        world.Regions[intermediate].Owner = army.Faction;
        world.Regions[inland].Owner = army.Faction;
        world.Regions[inland].Food = 9;
        army.GraceTicks = CampaignWorld.RetreatGraceTicks;
        army.Food = Fix64.Zero;

        var refuges = world.WithdrawalRefuges(army, rally, battlefield).ToArray();
        ArmyWithdrawalRefuge near = Assert.Single(refuges, refuge => refuge.Region == rally);
        ArmyWithdrawalRefuge far = Assert.Single(refuges, refuge => refuge.Region == inland);
        Assert.Equal(0, near.UnprotectedTicks);
        Assert.Equal(2, far.LegsPastRally);
        Assert.Equal(Math.Max(0, far.March.ArrivalTick - world.Tick - army.GraceTicks), far.UnprotectedTicks);
        Assert.Equal(Fix64.FromInt(9), far.Stores);
        Assert.True(far.March.ArrivalFatigue > near.March.ArrivalFatigue);
        Assert.True(far.March.ArrivalTick > near.March.ArrivalTick);
        Assert.Equal(new[] { intermediate, inland }, world.MarchThrough(army, rally, rally, inland)!.Value.Path);

        world.Regions[intermediate].Owner = 0;
        Assert.DoesNotContain(world.WithdrawalRefuges(army, rally, battlefield), refuge => refuge.Region == inland);
        world.Regions[intermediate].Owner = army.Faction;
        army.GraceTicks = 1;
        Assert.True(Assert.Single(world.WithdrawalRefuges(army, rally, battlefield), refuge => refuge.Region == inland).UnprotectedTicks > 0);
        sim.Submit(Move(army.Id, army.Faction, world.RegionData(inland).Id, world.Tick) with { Via = Baeksugwan });
        sim.Step();
        Assert.Equal(intermediate, army.EdgeTo);
        Assert.Equal(new[] { intermediate, inland }, army.Path);
    }

    [Theory]
    [InlineData(97UL, 0, false, false, true)]
    [InlineData(103UL, 3, true, false, true)]
    [InlineData(107UL, 3, false, false, false)]
    [InlineData(109UL, 0, true, true, false)]
    public void TheAiRedirectsADefeatedArmyOnlyForDangerOrSupplies(
        ulong seed, int carried, bool enemyApproaches, bool draw, bool reroutes)
    {
        ContentDatabase content = Content.Value;
        var setup = BorderSetup(content, seed,
        [
            new ArmyPlacement(0, Bukgwan, CampaignSetup.StandardArmy(content, Hanmoe, 2)),
            new ArmyPlacement(1, Bukgwan, CampaignSetup.StandardArmy(content, Cheonwon, 1)),
        ]);
        CampaignWorld world = CampaignWorld.Create(setup);
        Army enemy = world.Armies[0];
        Army army = world.Armies[1];
        int battlefield = world.RegionIndexOf(Bukgwan);
        var pending = new PendingBattle(901, enemy.Id, army.Id, battlefield, world.Tick);
        ((List<PendingBattle>)world.PendingBattles).Add(pending);
        world.ResolveBattle(pending.Id, new BattleOutcome(draw ? -1 : 0,
            enemy.Squads.Select(squad => squad.Count).ToArray(), army.Squads.Select(squad => squad.Count / 2).ToArray()));

        if (draw)
        {
            Assert.Null(world.WithdrawalOf(army));
            Assert.DoesNotContain(new CampaignAi(1, 1).Think(world),
                order => order is ArmyMoveCommand { Via: not null } move && move.ArmyId == army.Id);
            return;
        }

        var withdrawal = Assert.IsType<ArmyWithdrawal>(world.WithdrawalOf(army));
        int rally = withdrawal.Rally;
        world.Regions[rally].Food = carried == 0 ? 0 : 8;
        army.Food = Fix64.FromInt(carried);
        foreach (int next in world.LinksOf(rally).Where(region => region != battlefield && world.CityAt(region) is not null))
        {
            world.Regions[next].Owner = army.Faction;
            world.Regions[next].Food = 8;
            world.CityAt(next)!.Peril = 0;
        }
        if (enemyApproaches)
        {
            enemy.Path.Clear();
            enemy.Node = -1;
            enemy.EdgeFrom = battlefield;
            enemy.EdgeTo = rally;
            enemy.Progress = Fix64.Zero;
            enemy.State = ArmyState.Marching;
        }

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld loaded = CampaignWorld.Create(setup);
        loaded.Load(new SimReader(writer.WrittenMemory));
        var checksum = new StateHasher();
        var restoredHash = new StateHasher();
        world.WriteHash(checksum);
        loaded.WriteHash(restoredHash);
        Assert.Equal(checksum.Finish(), restoredHash.Finish());

        Army savedArmy = loaded.ArmyById(army.Id)!;
        Assert.Equal(withdrawal, loaded.WithdrawalOf(savedArmy));
        Assert.DoesNotContain(CampaignAi.ForDelegated(1, 1).Think(loaded),
            command => command is ArmyMoveCommand move && move.ArmyId == savedArmy.Id);
        Assert.DoesNotContain(new CampaignAi(1, 1).Think(loaded, new HashSet<int> { savedArmy.Id }),
            command => command is ArmyMoveCommand move && move.ArmyId == savedArmy.Id);
        ArmyMoveCommand[] orders = new CampaignAi(1, 1).Think(loaded).OfType<ArmyMoveCommand>()
            .Where(command => command.ArmyId == savedArmy.Id).ToArray();
        if (!reroutes)
        {
            Assert.Empty(orders);
            return;
        }

        ArmyMoveCommand order = Assert.Single(orders);
        Assert.Equal(loaded.RegionData(rally).Id, order.Via);
        int target = loaded.RegionIndexOf(order.Target);
        Assert.NotEqual(rally, target);
        Assert.NotEqual(battlefield, target);
        Assert.Equal(savedArmy.Faction, loaded.Regions[target].Owner);
        loaded.Advance([order]);
        Assert.Equal(rally, savedArmy.EdgeTo);
        Assert.Equal(target, savedArmy.Path[^1]);
        Assert.Null(loaded.WithdrawalOf(savedArmy));
    }

    [Fact]
    public void APlannedWaypointSurvivesSavingAndIsVisitedBeforeTheDestination()
    {
        CampaignWorld Boot() => OneArmyWorld(Hanmoe, Baramjae, foodDays: 10);
        CampaignWorld world = Boot();
        var sim = new Simulation<CampaignWorld>(world);
        Army army = world.Armies[0];
        int waypoint = world.RegionIndexOf(Dolgol);
        int destination = world.RegionIndexOf(Bukgwan);
        Assert.DoesNotContain(waypoint, world.FindPath(army, army.Node, destination)!);
        var route = world.MarchThrough(army, army.Node, waypoint, destination)!.Value;
        Assert.Contains(waypoint, route.Path);
        Assert.Equal(destination, route.Path[^1]);

        sim.Submit(Move(army.Id, 0, Bukgwan, world.Tick) with { Via = Dolgol });
        sim.Step();
        Assert.Equal(route.Path, army.Path);

        // An invalid waypoint leaves the issued order in place.
        sim.Submit(Move(army.Id, 0, Bukgwan, world.Tick) with { Via = ContentId.Parse("core:region/unknown_waypoint") });
        sim.Step();
        Assert.Equal(route.Path, army.Path);

        var writer = new SimWriter();
        world.Save(writer);
        CampaignWorld restored = Boot();
        restored.Load(new SimReader(writer.WrittenMemory));
        var replay = new Simulation<CampaignWorld>(restored);
        Army copy = restored.Armies[0];
        Assert.Equal(HashOf(world), HashOf(restored));
        Assert.Equal(route.Path, copy.Path);

        bool visited = false;
        int maximum = Fix64.Ceiling(route.Cost).FloorToInt() + route.Path.Count;
        for (int elapsed = 0; elapsed < maximum && (army.Node != destination || army.State != ArmyState.Idle); elapsed++)
        {
            sim.Step();
            replay.Step();
            visited |= army.Node == waypoint;
        }
        Assert.True(visited);
        Assert.Equal(destination, army.Node);
        Assert.Equal(ArmyState.Idle, army.State);
        Assert.Equal(HashOf(world), HashOf(restored));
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
            new[] { new ArmyPlacement(0, Baramjae, new[] { new ArmySquad(infantry, 30, 60) }) },
            BorderRegions(content));
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        int baramjae = world.RegionIndexOf(Baramjae);
        int taegyeong = world.RegionIndexOf(Taegyeong);
        // A court's traditions may raise its levy above the plain three a day; the rules below hold for any rate.
        int rate = world.RecruitsPerDay(baramjae);
        Assert.InRange(rate, 3, 6);
        Assert.Equal(45, world.RecruitCap(baramjae));

        simulation.Run(CampaignWorld.TicksPerDay);
        Assert.Equal(0, world.Regions[baramjae].Recruits);
        Assert.Equal(30 + rate, world.Armies[0].Squads[0].Count);
        Assert.Equal(60, world.Armies[0].Squads[0].Full);
        Assert.Equal(0, world.Regions[taegyeong].Recruits);

        // The army takes the recruits first; only what it has no room for gathers in the town.
        simulation.Run(CampaignWorld.TicksPerDay * 9);
        Assert.Equal(60, world.Armies[0].Squads[0].Count);
        Assert.InRange(world.Regions[baramjae].Recruits, 0, 10 * rate - 30);
        simulation.Run(CampaignWorld.TicksPerDay * 20);
        Assert.Equal(45, world.Regions[baramjae].Recruits);
    }

    [Fact]
    public void TheAiKeepsAWeakArmyHomeAndAvoidsAStrongerGarrison()
    {
        ContentDatabase content = Content.Value;
        ContentId infantry = content.UnitsOf(Hanmoe)[0].Id;
        var setup = BorderSetup(
            content,
            seed: 5,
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
        var setup = BorderSetup(
            content,
            seed: 6,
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
        var setup = BorderSetup(
            content,
            seed: 8,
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
    public void AnUncontestedArmyTakesARegionAfterFourHoursPerWallLevel()
    {
        ContentDatabase content = Content.Value;
        var setup = BorderSetup(
            content,
            seed: 9,
            new[] { new ArmyPlacement(0, Bukgwan, CampaignSetup.StandardArmy(content, Hanmoe, 1)) });
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        int bukgwan = world.RegionIndexOf(Bukgwan);
        int required = world.CaptureTicksRequired(bukgwan);
        Assert.Equal(2 * CampaignWorld.CaptureHoursPerWall * CampaignWorld.TicksPerHour, required);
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
        var setup = BorderSetup(content, seed: 9, new[] { new ArmyPlacement(0, Bukgwan, remnant) });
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
        var setup = BorderSetup(
            content,
            seed: 3,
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

        // Not every battle ends with men running off the field (a trapped squad fights to the last), so take the
        // first seed from 7 on whose battle does; the point is how the flown are counted, not which seed runs.
        BattleSetup setup = BattleSetup.Skirmish(content, seed: 7, Hanmoe, Cheonwon);
        BattleWorld field = BattleWorld.Create(setup);
        int fled = 0;
        for (ulong seed = 7; seed < 27 && fled == 0; seed++)
        {
            setup = BattleSetup.Skirmish(content, seed, Hanmoe, Cheonwon);
            field = BattleWorld.Create(setup);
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
            fled = field.Squads.Sum(s => s.Fled);
        }

        Assert.True(fled > 0, "twenty decided skirmishes should see some soldiers run off the field");
        BattleOutcome outcome = CampaignBattles.Outcome(field, setup.Armies[0].Squads.Count);
        Assert.Equal(field.Squads.Where(s => s.Side == 0).Select(s => s.Alive + s.Fled), outcome.SurvivorsA);
        Assert.Equal(field.Squads.Where(s => s.Side == 1).Select(s => s.Alive + s.Fled), outcome.SurvivorsB);
        Assert.True(outcome.SurvivorsA.Sum() + outcome.SurvivorsB.Sum() > field.AliveCount(0) + field.AliveCount(1));
    }

    [Fact]
    public void TheHandOffCanPutArmyBOnTheLeftAndStillReportsSurvivorsByArmy()
    {
        ContentDatabase content = Content.Value;
        var setup = BorderSetup(
            content,
            seed: 3,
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
    public void TheCalendarTurnsFourSeasonsAndEachScenarioOpensInItsOwn()
    {
        ContentDatabase content = Content.Value;
        Calendar calendar = Assert.Single(content.Calendars);
        Assert.Equal(4, calendar.Seasons.Count);
        Assert.Equal(96, calendar.YearDays);
        Assert.Equal(3, calendar.IndexOf("winter"));
        Assert.Equal(-1, calendar.IndexOf("monsoon"));

        CampaignWorld border = CampaignWorld.Create(CampaignSetup.BorderWar(content, 1, Hanmoe, Cheonwon));
        Assert.Equal("autumn", border.CurrentSeason!.Id);
        Assert.Equal(1, border.DayOfSeason);
        Assert.Equal("winter", border.SeasonOf(24).Season!.Id);

        CampaignWorld world = CampaignWorld.Create(CampaignSetup.WorldWar(content, 1));
        Assert.Equal("spring", world.CurrentSeason!.Id);
        Assert.Equal(("summer", 0), (world.SeasonOf(24).Season!.Id, world.SeasonOf(24).Day));
        Assert.Equal(("winter", 23), (world.SeasonOf(95).Season!.Id, world.SeasonOf(95).Day));
        Assert.Equal("spring", world.SeasonOf(96).Season!.Id);
        Assert.Equal("winter", world.SeasonAt(80 * CampaignWorld.TicksPerDay).Season!.Id);
        Assert.Equal(96, world.DaysPerYear);

        // Without a calendar the seasons never turn.
        Assert.Null(OneArmyWorld(Hanmoe, Huinmoe, foodDays: 5).CurrentSeason);
    }

    [Fact]
    public void WinterSlowsTheMarchAndEatsMoreFood()
    {
        ContentDatabase content = Content.Value;
        Calendar calendar = content.Calendars.Single();
        CampaignWorld spring = SeasonWorld(content, calendar, calendar.IndexOf("spring"));
        CampaignWorld winter = SeasonWorld(content, calendar, calendar.IndexOf("winter"));
        int huinmoe = spring.RegionIndexOf(Huinmoe);
        int baramjae = spring.RegionIndexOf(Baramjae);
        Fix64 springPace = spring.MarchPerTick(spring.Armies[0], huinmoe, baramjae);
        Fix64 winterPace = winter.MarchPerTick(winter.Armies[0], huinmoe, baramjae);
        Assert.InRange((winterPace / springPace).ToDouble(), 0.749, 0.751);

        var marchSpring = new Simulation<CampaignWorld>(spring);
        var marchWinter = new Simulation<CampaignWorld>(winter);
        marchSpring.Submit(Move(0, 0, Baramjae, tick: 0));
        marchWinter.Submit(Move(0, 0, Baramjae, tick: 0));
        marchSpring.Run(CampaignWorld.TicksPerHour);
        marchWinter.Run(CampaignWorld.TicksPerHour);
        Assert.True(winter.Armies[0].Progress < spring.Armies[0].Progress);

        int untilMidnight = CampaignWorld.TicksPerDay - CampaignWorld.TicksPerHour;
        Assert.Equal(Fix64.Zero, spring.MarchRationsNeeded(untilMidnight - 1));
        Assert.Equal(Fix64.Zero, winter.MarchRationsNeeded(untilMidnight - 1));
        Fix64 springRations = spring.MarchRationsNeeded(untilMidnight);
        Fix64 winterRations = winter.MarchRationsNeeded(untilMidnight);
        Assert.Equal(Fix64.One, springRations);
        Assert.Equal(Fix64.FromFraction(3, 2), winterRations);
        Fix64 springFood = spring.Armies[0].Food;
        Fix64 winterFood = winter.Armies[0].Food;

        marchSpring.Run(untilMidnight);
        marchWinter.Run(untilMidnight);
        Assert.Equal(springRations, springFood - spring.Armies[0].Food);
        Assert.Equal(winterRations, winterFood - winter.Armies[0].Food);
    }

    [Fact]
    public void ARouteForecastTracksMidnightAndAChangeOfSeasonDuringTheMarch()
    {
        ContentDatabase content = Content.Value;
        Calendar standard = content.Calendars.Single();
        Calendar shortSpring = standard with
        {
            Seasons = [standard.Seasons.Single(season => season.Id == "spring") with { Days = 1 },
                standard.Seasons.Single(season => season.Id == "winter")],
        };
        CampaignWorld world = SeasonWorld(content, shortSpring, 0);
        var simulation = new Simulation<CampaignWorld>(world);
        simulation.Run(CampaignWorld.TicksPerDay - 8);
        Army army = world.Armies[0];
        army.Food = Fix64.Half;
        army.GraceTicks = 16;
        int destination = world.RegionIndexOf(Taegyeong);
        List<int> path = world.FindPath(army, army.Node, destination)!;
        Assert.True(path.Count > 1);
        ArmyMarchForecast forecast = Assert.IsType<ArmyMarchForecast>(world.ForecastMarch(army, path, newOrder: true));
        Assert.Equal(CampaignWorld.TicksPerDay, forecast.FirstShortfallTick);
        Assert.Equal(world.MarchRationsNeeded(forecast.ArrivalTick - world.Tick), forecast.RationsNeeded);

        // Feed the army so the first shortage does not begin changing its strength.
        army.Food = Fix64.FromInt(10);
        simulation.Submit(Move(army.Id, 0, Taegyeong, world.Tick));
        while (world.Tick < forecast.ArrivalTick - 1)
            simulation.Advance();

        Assert.NotEqual(destination, army.Node);
        simulation.Advance();
        Assert.Equal(destination, army.Node);
        Assert.Equal(forecast.ArrivalFatigue, army.Fatigue);
    }

    [Theory]
    [InlineData(90, 2, 86, 2, true)]
    [InlineData(90, 6, 78, 6, true)]
    [InlineData(5, 2, 1, 2, false)]
    [InlineData(5, 6, 0, 3, false)]
    public void ArmyRestForecastUsesHourlyRecoveryAndStopsAtZero(
        int initialFatigue, int hours, int expectedFatigue, int remainingHours, bool crossesMidnight)
    {
        CampaignWorld world = OneArmyWorld(Hanmoe, Huinmoe, foodDays: 3);
        var simulation = new Simulation<CampaignWorld>(world);
        int hour = CampaignWorld.TicksPerHour;
        simulation.Run(crossesMidnight ? CampaignWorld.TicksPerDay - hour / 2 : hour / 2);
        Army army = world.Armies[0];
        army.Fatigue = Fix64.FromInt(initialFatigue);
        army.Food = Fix64.Zero;

        int expectedEnd = (world.Tick / hour + remainingHours) * hour;
        ArmyCampRest forecast = Assert.IsType<ArmyCampRest>(world.ForecastArmyRest(army, hours));
        Assert.Equal(expectedEnd, forecast.UntilTick);
        Assert.Equal(crossesMidnight ? CampaignWorld.TicksPerDay : (int?)null, forecast.FirstShortfallTick);

        int camp = army.Node;
        simulation.Run(forecast.UntilTick - world.Tick);
        Assert.Equal(camp, army.Node);
        Assert.Equal(Fix64.FromInt(expectedFatigue), army.Fatigue);
        Assert.Equal(forecast.FatigueAfter, army.Fatigue);
        if (expectedFatigue == 0)
            Assert.Null(world.ForecastArmyRest(army, hours));

        simulation.Submit(Move(army.Id, 0, Baramjae, world.Tick));
        simulation.Step();
        Assert.Equal(ArmyState.Marching, army.State);
        Assert.Null(world.ForecastArmyRest(army, hours));
    }

    [Fact]
    public void ReversingMidwayUsesTheDistanceAlreadyMarched()
    {
        CampaignWorld world = OneArmyWorld(Hanmoe, Huinmoe, foodDays: 10);
        var simulation = new Simulation<CampaignWorld>(world);
        Army army = world.Armies[0];
        int home = army.Node;
        simulation.Submit(Move(army.Id, 0, Baramjae, world.Tick));
        simulation.Run(CampaignWorld.TicksPerHour);
        Assert.Equal(-1, army.Node);

        ArmyMarchForecast onward = Assert.IsType<ArmyMarchForecast>(world.ForecastMarch(army, army.Path));
        ArmyMarchForecast back = Assert.IsType<ArmyMarchForecast>(world.ForecastMarch(army, [home], newOrder: true));
        Assert.True(back.ArrivalTick < onward.ArrivalTick);
        simulation.Submit(Move(army.Id, 0, Huinmoe, world.Tick));
        while (world.Tick < back.ArrivalTick - 1)
            simulation.Advance();

        Assert.NotEqual(home, army.Node);
        simulation.Advance();
        Assert.Equal(home, army.Node);
        Assert.Equal(back.ArrivalFatigue, army.Fatigue);
    }

    [Fact]
    public void APursuerFollowsItsQuarryAndCatchesItWhereItStops()
    {
        ContentDatabase content = Content.Value;
        CampaignSetup setup = BorderSetup(
            content,
            seed: 7,
            new[]
            {
                new ArmyPlacement(0, Bukgwan, CampaignSetup.StandardArmy(content, Hanmoe, 1)),
                new ArmyPlacement(1, Nakunseong, CampaignSetup.StandardArmy(content, Cheonwon, 2)),
            });
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        Army hunter = world.Armies[0];
        Army quarry = world.Armies[1];
        int nakunseong = world.RegionIndexOf(Nakunseong);
        int taegyeong = world.RegionIndexOf(Taegyeong);

        // The quarry leaves for its capital; the hunter is told to follow it rather than march to a place.
        simulation.Submit(Move(quarry.Id, 1, Taegyeong, tick: 0));
        simulation.Submit(new ArmyPursueCommand { Tick = 0, PlayerId = 0, Sequence = 0, ArmyId = hunter.Id, TargetArmyId = quarry.Id });
        simulation.Step();
        Assert.Equal(quarry.Id, hunter.Pursuing);
        Assert.Equal(ArmyState.Marching, hunter.State);
        Assert.Equal(nakunseong, hunter.Path[^1]);

        bool replanned = false;
        int guard = 0;
        while (world.PendingBattles.Count == 0 && guard++ < 40 * CampaignWorld.TicksPerDay)
        {
            simulation.Step();
            replanned |= hunter.Path.Count > 0 && hunter.Path[^1] == taegyeong;
        }

        Assert.True(replanned, "the chase never re-planned toward the quarry's destination");
        PendingBattle battle = Assert.Single(world.PendingBattles);
        Assert.Equal(taegyeong, battle.Region);
        Assert.Equal(hunter.Id, battle.ArmyA);
        Assert.Equal(quarry.Id, battle.ArmyB);

        // A halt ends the chase; chasing a friend or a ghost is ignored.
        simulation.Submit(new BattleResultCommand
        {
            Tick = world.Tick,
            PlayerId = -1,
            Sequence = 0,
            BattleId = battle.Id,
            Winner = 0,
            SurvivorsA = hunter.Squads.Select(s => s.Count).ToArray(),
            SurvivorsB = quarry.Squads.Select(s => s.Count / 2).ToArray(),
        });
        simulation.Step();
        Assert.Equal(quarry.Id, hunter.Pursuing);
        Assert.Equal(-1, quarry.Pursuing);
        simulation.Submit(new ArmyHaltCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, ArmyId = hunter.Id });
        simulation.Step();
        Assert.Equal(-1, hunter.Pursuing);
        simulation.Submit(new ArmyPursueCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, ArmyId = hunter.Id, TargetArmyId = hunter.Id });
        simulation.Submit(new ArmyPursueCommand { Tick = world.Tick, PlayerId = 0, Sequence = 1, ArmyId = hunter.Id, TargetArmyId = 99 });
        simulation.Step();
        Assert.Equal(-1, hunter.Pursuing);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10 * CampaignWorld.TicksPerDay)]
    public void AForceCanAdvanceToTheRallyPointWithoutFollowingTheQuarry(int grace)
    {
        ContentDatabase content = Content.Value;
        CampaignSetup setup = BorderSetup(
            content,
            seed: 7,
            new[]
            {
                new ArmyPlacement(0, Bukgwan, CampaignSetup.StandardArmy(content, Hanmoe, 1)),
                new ArmyPlacement(1, Nakunseong, CampaignSetup.StandardArmy(content, Cheonwon, 2)),
            });
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        Army hunter = world.Armies[0];
        Army quarry = world.Armies[1];
        int rally = world.RegionIndexOf(Nakunseong);
        quarry.GraceTicks = grace;

        var forecast = Assert.IsType<ArmyPursuitForecast>(world.ForecastPursuit(hunter, quarry));
        Assert.Equal(rally, forecast.Rally);
        Assert.Equal(forecast.Chase, forecast.AdvanceToRally);
        var chase = Assert.IsType<ArmyMarchForecast>(forecast.Chase);
        Assert.True(chase.ArrivalTick > world.Tick);
        Assert.Equal(Math.Max(chase.ArrivalTick, world.Tick + grace), forecast.EarliestClash);

        simulation.Submit(Move(hunter.Id, 0, Nakunseong, tick: 0));
        simulation.Submit(Move(quarry.Id, 1, Taegyeong, tick: 0));
        for (int step = 0; step < chase.ArrivalTick + CampaignWorld.TicksPerDay; step++)
            simulation.Step();

        Assert.Equal(rally, hunter.Node);
        Assert.Empty(hunter.Path);
        Assert.Equal(-1, hunter.Pursuing);
        Assert.DoesNotContain(world.PendingBattles, battle => battle.ArmyA == hunter.Id || battle.ArmyB == hunter.Id);
    }

    [Fact]
    public void PursuitShowsTheNextRoadWithoutMovingThePointWhereTheArmyCanStop()
    {
        ContentDatabase content = Content.Value;
        var setup = BorderSetup(content, 67,
        [
            new ArmyPlacement(0, Bukgwan, CampaignSetup.StandardArmy(content, Hanmoe, 1), FoodDays: 0),
            new ArmyPlacement(1, Nakunseong, CampaignSetup.StandardArmy(content, Cheonwon, 2)),
        ]);
        CampaignWorld world = CampaignWorld.Create(setup);
        Army hunter = world.Armies[0];
        Army quarry = world.Armies[1];
        int rally = world.RegionIndexOf(Nakunseong);
        int next = world.RegionIndexOf(Taegyeong);
        int farther = world.LinksOf(next).First(region => region != rally && !world.IsSea(region));
        quarry.Path.AddRange([next, farther]);
        quarry.State = ArmyState.Marching;

        var beforeDeparture = Assert.IsType<ArmyPursuitForecast>(world.ForecastPursuit(hunter, quarry, rally));
        Assert.Equal(rally, beforeDeparture.Rally);
        Assert.Equal(next, beforeDeparture.ChaseRegion);
        var chase = Assert.IsType<ArmyMarchForecast>(beforeDeparture.Chase);
        var advance = Assert.IsType<ArmyMarchForecast>(beforeDeparture.AdvanceToRally);
        Assert.True(chase.ArrivalTick > advance.ArrivalTick);
        Assert.True(chase.ArrivalFatigue > advance.ArrivalFatigue);
        Assert.Equal(chase.RationsNeeded > hunter.Food, chase.FirstShortfallTick.HasValue);
        Assert.True(beforeDeparture.EarliestClash >= chase.ArrivalTick);

        world.Advance([Move(hunter.Id, 0, Taegyeong, world.Tick) with { Via = Nakunseong }]);
        Assert.Equal(rally, hunter.EdgeTo);
        Assert.Equal(next, quarry.EdgeTo);
        var departed = Assert.IsType<ArmyPursuitForecast>(world.ForecastPursuit(hunter, quarry, rally));
        Assert.Equal(next, departed.ChaseRegion);
        Assert.Equal(rally, departed.Rally);
        Assert.NotNull(departed.AdvanceToRally);

        world.Advance([Move(hunter.Id, 0, Nakunseong, world.Tick)]);
        Assert.Equal(rally, hunter.EdgeTo);
        Assert.Empty(hunter.Path);
        Assert.Equal(-1, hunter.Pursuing);
        Assert.Null(world.ForecastPursuit(hunter, quarry, farther));
    }

    [Theory]
    [InlineData(73UL, false, false)]
    [InlineData(89UL, true, false)]
    [InlineData(103UL, false, true)]
    [InlineData(119UL, true, true)]
    public void RestingBeforePursuitTradesTimeForFatigueAndAccountsForRations(ulong seed, bool crossesMidnight, bool recoveringWounds)
    {
        ContentDatabase content = Content.Value;
        CampaignWorld world = CampaignWorld.Create(BorderSetup(content, seed,
        [
            new ArmyPlacement(0, Bukgwan, CampaignSetup.StandardArmy(content, Hanmoe, 1), FoodDays: 10),
            new ArmyPlacement(1, Nakunseong, CampaignSetup.StandardArmy(content, Cheonwon, 2), FoodDays: 10),
        ]));
        var simulation = new Simulation<CampaignWorld>(world);
        int hour = CampaignWorld.TicksPerHour;
        if (crossesMidnight)
            simulation.Run(CampaignWorld.TicksPerDay - hour / 2);
        Army hunter = world.Armies[0];
        Army quarry = world.Armies[1];
        int rally = world.RegionIndexOf(Nakunseong);
        int next = world.RegionIndexOf(Taegyeong);
        int[] route = world.MarchThrough(hunter, hunter.Node, rally, next)!.Value.Path.ToArray();
        quarry.Path.Add(next);
        quarry.State = ArmyState.Marching;
        Assert.Null(world.ForecastPursuitAfterRest(hunter, quarry, rally, 2));

        hunter.Fatigue = Fix64.FromInt(30);
        hunter.GraceTicks = hour + hour / 3;
        if (crossesMidnight)
        {
            hunter.Food = Fix64.Zero;
            var lowFood = Assert.IsType<ArmyPursuitRestForecast>(world.ForecastPursuitAfterRest(hunter, quarry, rally, 2));
            Assert.Equal(CampaignWorld.TicksPerDay, lowFood.Rest.FirstShortfallTick);
            Assert.True(lowFood.AfterRest?.Chase?.FirstShortfallTick is not int shortage || shortage > lowFood.Rest.UntilTick);
        }

        hunter.Food = Fix64.FromInt(10);
        var now = Assert.IsType<ArmyPursuitForecast>(world.ForecastPursuit(hunter, quarry, rally));
        var nowChase = Assert.IsType<ArmyMarchForecast>(now.Chase);
        int quotedAt = world.Tick;
        var brief = Assert.IsType<ArmyPursuitRestForecast>(world.ForecastPursuitAfterRest(hunter, quarry, rally, 2));
        var rested = brief;
        if (recoveringWounds)
        {
            var recovery = Assert.IsType<BattleRecoveryRest>(
                world.ForecastBattleRecovery(hunter, new BattleWoundImpact(30, 4, 25, 5)));
            rested = Assert.IsType<ArmyPursuitRestForecast>(world.ForecastPursuitAfterRest(hunter, quarry, rally, recovery.Hours));
            Assert.Equal(recovery.Camp, rested.Rest);
            Assert.True(rested.Rest.UntilTick > brief.Rest.UntilTick);
            Assert.True(rested.AfterRest?.EarliestClash > brief.AfterRest?.EarliestClash);
            Assert.True(rested.AfterRest?.Chase?.ArrivalFatigue < brief.AfterRest?.Chase?.ArrivalFatigue);
        }
        var after = Assert.IsType<ArmyPursuitForecast>(rested.AfterRest);
        var afterChase = Assert.IsType<ArmyMarchForecast>(after.Chase);
        Assert.Equal(next, after.ChaseRegion);
        Assert.Equal(quotedAt, world.Tick);
        Assert.Empty(hunter.Path);
        Assert.True(afterChase.ArrivalTick > nowChase.ArrivalTick);
        Assert.True(afterChase.ArrivalFatigue < nowChase.ArrivalFatigue);

        simulation.Run(rested.Rest.UntilTick - world.Tick);
        Assert.Equal(rested.Rest.FatigueAfter, hunter.Fatigue);
        Assert.Equal(afterChase, world.ForecastMarch(hunter, route, newOrder: true));

        // The arrival estimate describes a march without interception.
        quarry.GraceTicks = int.MaxValue;
        foreach (int stop in route)
            world.Regions[stop].Owner = hunter.Faction;
        simulation.Submit(Move(hunter.Id, 0, Taegyeong, world.Tick) with { Via = Nakunseong });
        simulation.Run(afterChase.ArrivalTick - world.Tick);
        Assert.Equal(afterChase.ArrivalTick, world.Tick);
        Assert.True(hunter.Node == next,
            $"Army at {hunter.Node}, {hunter.State}, crossing {hunter.EdgeFrom} to {hunter.EdgeTo}; path [{string.Join(", ", hunter.Path)}].");
        Assert.Equal(afterChase.ArrivalFatigue, hunter.Fatigue);
    }

    [Fact]
    public void PursuitStopsAnExistingMarchBeyondTheQuarry()
    {
        ContentDatabase content = Content.Value;
        var setup = BorderSetup(content, 71,
        [
            new ArmyPlacement(0, Bukgwan, CampaignSetup.StandardArmy(content, Hanmoe, 1)),
            new ArmyPlacement(1, Nakunseong, CampaignSetup.StandardArmy(content, Cheonwon, 2)),
        ]);
        CampaignWorld world = CampaignWorld.Create(setup);
        Army hunter = world.Armies[0];
        Army quarry = world.Armies[1];
        world.Advance([Move(hunter.Id, 0, Taegyeong, world.Tick) with { Via = Nakunseong }]);
        Assert.Equal(quarry.Node, hunter.EdgeTo);
        Assert.Equal(world.RegionIndexOf(Taegyeong), hunter.Path[^1]);

        world.Advance([new ArmyPursueCommand
        {
            Tick = world.Tick, PlayerId = 0, Sequence = 0, ArmyId = hunter.Id, TargetArmyId = quarry.Id,
        }]);

        Assert.Equal(quarry.Node, hunter.EdgeTo);
        Assert.Empty(hunter.Path);
        Assert.Equal(quarry.Id, hunter.Pursuing);
        Assert.Equal(ArmyState.Marching, hunter.State);
    }

    [Fact]
    public void ARaidCarriesOffFoodAndRecruitsButTakesNoGround()
    {
        ContentDatabase content = Content.Value;
        CampaignSetup setup = BorderSetup(
            content,
            seed: 9,
            new[] { new ArmyPlacement(0, Nakunseong, CampaignSetup.StandardArmy(content, Hanmoe, 1), FoodDays: 2) });
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        Army army = world.Armies[0];
        int nakunseong = world.RegionIndexOf(Nakunseong);
        RegionState region = world.Regions[nakunseong];
        int stock = region.Food;
        Assert.True(stock >= 2 * CampaignWorld.RaidFoodPerHour);

        simulation.Submit(new ArmyRaidCommand { Tick = 0, PlayerId = 0, Sequence = 0, ArmyId = army.Id });
        simulation.Step();
        Assert.True(army.Raiding);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.RaidBegun && e.ArmyA == army.Id && e.Region == nakunseong);

        simulation.Run(CampaignWorld.TicksPerHour);
        Assert.Equal(stock - CampaignWorld.RaidFoodPerHour, region.Food);
        Assert.Equal(Fix64.FromInt(2 + CampaignWorld.RaidFoodPerHour), army.Food);
        Assert.Equal(1, region.CapturingFaction < 0 ? 1 : 0);

        // The raider stands long enough to have taken the region, and has not.
        simulation.Run(world.CaptureTicksRequired(nakunseong) + 1);
        Assert.Equal(1, region.Owner);
        Assert.Equal(-1, region.CapturingFaction);

        // A snapshot taken mid-raid restores the raid.
        var writer = new SimWriter();
        world.Save(writer);
        var restored = CampaignWorld.Create(setup);
        restored.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(HashOf(world), HashOf(restored));
        Assert.True(restored.Armies[0].Raiding);

        simulation.Run(2 * CampaignWorld.TicksPerDay);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.RegionPlundered && e.ArmyA == army.Id);
        Assert.False(army.Raiding);
        Assert.InRange(army.Food.ToDouble(), 8, CampaignWorld.MaxFoodDays);

        // Raiding one's own ground is refused.
        simulation.Submit(Move(army.Id, 0, Solbeol, tick: world.Tick));
        simulation.Run(20 * CampaignWorld.TicksPerDay);
        Assert.Equal(world.RegionIndexOf(Solbeol), army.Node);
        simulation.Submit(new ArmyRaidCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, ArmyId = army.Id });
        simulation.Step();
        Assert.False(army.Raiding);
    }

    [Fact]
    public void TwoArmiesInOneRegionMergeIntoOneWithBlocksFilledFirst()
    {
        ContentDatabase content = Content.Value;
        CampaignSetup setup = BorderSetup(
            content,
            seed: 4,
            new[]
            {
                new ArmyPlacement(0, Baramjae, CampaignSetup.StandardArmy(content, Hanmoe, 1)),
                new ArmyPlacement(0, Baramjae, CampaignSetup.StandardArmy(content, Hanmoe, 2), FoodDays: 4),
                new ArmyPlacement(0, Solbeol, CampaignSetup.StandardArmy(content, Hanmoe, 2)),
            });
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        Army host = world.Armies[0];
        Army joiner = world.Armies[1];
        host.Squads[0] = host.Squads[0] with { Count = 50 };
        int before = host.Strength + joiner.Strength;
        int blocks = host.Squads.Count;

        // Armies apart cannot merge; the one across the road is ignored.
        simulation.Submit(new ArmyMergeCommand { Tick = 0, PlayerId = 0, Sequence = 0, ArmyId = 2, IntoArmyId = host.Id });
        simulation.Submit(new ArmyMergeCommand { Tick = 0, PlayerId = 0, Sequence = 1, ArmyId = joiner.Id, IntoArmyId = host.Id });
        simulation.Step();

        Assert.True(world.Armies[2].IsAlive);
        Assert.False(joiner.IsAlive);
        Assert.Empty(joiner.Squads);
        Assert.Equal(before, host.Strength);
        Assert.Equal(blocks * 2, host.Squads.Count);
        Assert.Equal(60, host.Squads[0].Count);
        Assert.Equal(60, host.Squads[0].Full);
        Assert.Equal(20, host.Squads[blocks].Count);
        Assert.Equal(host.Squads[0].Unit, host.Squads[blocks].Unit);
        Assert.InRange(host.Food.ToDouble(), 7.9, 7.95);
        Assert.Equal(Fix64.FromInt(70), host.Morale);
        Assert.Contains(world.Events, e => e.Kind == CampaignEventKind.ArmyMerged && e.ArmyA == joiner.Id && e.ArmyB == host.Id);
    }

    [Fact]
    public void TheLastArmySalliesFromTheCapitalToCrushASmallForceNextDoorButNotALargeOne()
    {
        ContentDatabase content = Content.Value;
        CampaignSetup setup = BorderSetup(
            content,
            seed: 8,
            new[]
            {
                new ArmyPlacement(0, Baramjae, CampaignSetup.StandardArmy(content, Hanmoe, 1)),
                new ArmyPlacement(1, Huinmoe, CampaignSetup.StandardArmy(content, Cheonwon, 4)),
                new ArmyPlacement(1, Dolgol, CampaignSetup.StandardArmy(content, Cheonwon, 1)),
            });
        CampaignWorld world = CampaignWorld.Create(setup);
        var ai = new CampaignAi(0, 0);

        // A full enemy army sits at Dolgol and a quarter army at Huinmoe, both next to the capital: the guard goes for the weak one.
        ArmyMoveCommand sally = Assert.IsType<ArmyMoveCommand>(Assert.Single(ai.Think(world)));
        Assert.Equal(0, sally.ArmyId);
        Assert.Equal(Huinmoe, sally.Target);

        // Facing only the full army, it stays behind its walls.
        world.Armies[1].Squads.Clear();
        world.Armies[1].State = ArmyState.Destroyed;
        Assert.Empty(ai.Think(world));
    }

    [Fact]
    public void TheAiMergesARemnantIntoTheArmyBesideIt()
    {
        ContentDatabase content = Content.Value;
        CampaignSetup setup = BorderSetup(
            content,
            seed: 6,
            new[]
            {
                new ArmyPlacement(0, Baramjae, CampaignSetup.StandardArmy(content, Hanmoe, 1)),
                new ArmyPlacement(0, Baramjae, CampaignSetup.StandardArmy(content, Hanmoe, 2)),
                new ArmyPlacement(1, Taegyeong, CampaignSetup.StandardArmy(content, Cheonwon, 1)),
            });
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        CampaignWorld world = simulation.World;
        Army remnant = world.Armies[1];
        for (int s = 0; s < remnant.Squads.Count; s++)
        {
            remnant.Squads[s] = remnant.Squads[s] with { Count = remnant.Squads[s].Full / 3 };
        }

        int men = remnant.Strength;
        var ai = new CampaignAi(0, 0);
        List<SimCommand> orders = ai.Think(world).ToList();
        ArmyMergeCommand merge = Assert.Single(orders.OfType<ArmyMergeCommand>());
        Assert.Equal(remnant.Id, merge.ArmyId);
        Assert.Equal(0, merge.IntoArmyId);
        foreach (SimCommand order in orders)
        {
            simulation.Submit(order);
        }

        simulation.Step();
        Assert.False(remnant.IsAlive);
        Assert.Equal(190 + men, world.Armies[0].Strength);
        Assert.Empty(ai.Think(world).OfType<ArmyMergeCommand>());
    }

    [Fact]
    public void TheWorldWarIsDeterministicAndSurvivesSaveAndLoad()
    {
        ContentDatabase content = Content.Value;
        const int days = 6;
        CampaignSetup setup = CampaignSetup.WorldWar(content, 21);
        (ulong hashA, List<string> chronicleA) = RunWar(setup, days, snapshotAtDay: -1);
        (ulong hashB, List<string> chronicleB) = RunWar(setup, days, snapshotAtDay: 3);
        Assert.Equal(hashA, hashB);
        Assert.Equal(chronicleA, chronicleB);
        Assert.Contains(chronicleA, line => line.Contains("BattleResolved", StringComparison.Ordinal));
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
    private static (ulong Hash, List<string> Chronicle) RunBorderWar(ContentDatabase content, ulong seed, int days, int snapshotAtDay) =>
        RunWar(CampaignSetup.BorderWar(content, seed, Hanmoe, Cheonwon), days, snapshotAtDay);

    private static (ulong Hash, List<string> Chronicle) RunWar(CampaignSetup setup, int days, int snapshotAtDay)
    {
        var simulation = new Simulation<CampaignWorld>(CampaignWorld.Create(setup));
        var commanders = new CampaignAi[setup.Factions.Count];
        for (int f = 0; f < commanders.Length; f++)
        {
            commanders[f] = new CampaignAi(f, f);
        }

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
                chronicle.Add($"{e.Tick} {e.Kind} r{e.Region} a{e.ArmyA} b{e.ArmyB} f{e.Faction} c{e.CharacterA} d{e.CharacterB}");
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
            new[] { new ArmyPlacement(0, region, CampaignSetup.StandardArmy(content, culture, 1), foodDays) },
            BorderRegions(content));
        return CampaignWorld.Create(setup);
    }

    /// <summary>One Hanmoe army at Huinmoe on the border board, with the seasons turning from <paramref name="season"/>.</summary>
    private static CampaignWorld SeasonWorld(ContentDatabase content, Calendar calendar, int season)
    {
        var setup = new CampaignSetup(
            content,
            seed: 1,
            new[] { new FactionSetup(Hanmoe, content.GetCulture(Hanmoe).Names) },
            new[] { new ArmyPlacement(0, Huinmoe, CampaignSetup.StandardArmy(content, Hanmoe, 1)) },
            BorderRegions(content),
            levyPercent: 0,
            calendar,
            season);
        return CampaignWorld.Create(setup);
    }

    /// <summary>The ten regions of the border board, so hand-built setups play where the border war does.</summary>
    private static List<Region> BorderRegions(ContentDatabase content) =>
        content.GetScenario(CampaignSetup.BorderWarScenario).Regions!.Select(content.GetRegion).ToList();

    private static CampaignSetup BorderSetup(ContentDatabase content, ulong seed, IReadOnlyList<ArmyPlacement> armies) =>
        new(content, seed, TwoFactions(content), armies, BorderRegions(content));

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
