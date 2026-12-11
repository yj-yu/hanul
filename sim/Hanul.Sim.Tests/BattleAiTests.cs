using Hanul.Shared.Command;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Battle;
using Hanul.Sim.Battle.Ai;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;
using Xunit;

namespace Hanul.Sim.Tests;

public class BattleAiTests
{
    private const ulong Seed = 99;
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Fact]
    public void AiVersusAiIsDeterministicAndFinishes()
    {
        List<ulong> a = RunAiBattle(Seed, 4000);
        List<ulong> b = RunAiBattle(Seed, 4000);
        Assert.Equal(a, b);
    }

    [Fact]
    public void AiAdvancesTheFrontAndCommitsTheReserveToAThreatenedSector()
    {
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(BattleSetup.Skirmish(Content.Value, Seed, Hanmoe, Cheonwon)));
        var ai = new BattleAi(1, playerId: 1, Seed);
        General general = sim.World.Generals[1];
        var start = general.Position;

        for (int tick = 0; tick < BattleAi.StaggerTicks + 2 * SimClock.BattleTicksPerSecond; tick++)
        {
            foreach (SimCommand command in ai.Think(sim.World))
            {
                sim.Submit(command);
            }

            sim.Step();
        }

        Squad reserve = Assert.Single(sim.World.Squads, s => s.Side == 1 && s.Order == SquadOrderKind.Hold);
        Assert.All(sim.World.Squads.Where(s => s.Side == 1 && s.Id != reserve.Id),
            squad => Assert.Equal(SquadOrderKind.Attack, squad.Order));

        Assert.NotEqual(start, general.Position);

        // The player's side received no orders and still holds.
        foreach (Squad squad in sim.World.Squads)
        {
            if (squad.Side == 0)
            {
                Assert.Equal(SquadOrderKind.Hold, squad.Order);
            }
        }

        AdvanceToDecision(sim.World);
        Squad pressed = sim.World.Squads.First(s => s.Side == 1 && s.Id != reserve.Id);
        Squad foe = sim.World.Squads.First(s => s.Side == 0);
        foe.Anchor = pressed.Anchor - FixVec2.FromInts(6, 0);
        pressed.Morale = Fix64.FromInt(30);
        var orders = ai.Think(sim.World).OfType<SquadOrderCommand>().ToList();
        Assert.Contains(orders, command => command.SquadId == reserve.Id && command.Order == SquadOrderKind.Attack && command.TargetSquadId == foe.Id);
        Assert.Contains(orders, command => command.SquadId == pressed.Id && command.Order == SquadOrderKind.Retreat);
    }

    [Fact]
    public void AReserveDoesNotCommitToAFrontItCannotReach()
    {
        const int size = 200;
        byte[] ground = Battlefield.Flat(size).Cells.ToArray();
        for (int y = 0; y < size; y++)
            ground[y * size + 95] = (byte)Ground.Cliff;

        ContentId own = ContentId.Parse("core:unit/hanmoe_infantry");
        var defenders = new ArmySetup(0, Hanmoe, [
            new(own, 36, FixVec2.FromInts(75, 100), Fix64.Zero),
            new(own, 22, FixVec2.FromInts(110, 100), Fix64.Zero),
            new(own, 22, FixVec2.FromInts(105, 108), Fix64.Zero),
            new(own, 22, FixVec2.FromInts(105, 88), Fix64.Zero),
        ]);
        var attackers = new ArmySetup(1, Cheonwon, [
            new(ContentId.Parse("core:unit/cheonwon_infantry"), 30, FixVec2.FromInts(150, 100), Fix64.Pi),
        ]);
        BattleWorld world = BattleWorld.Create(new BattleSetup(Content.Value, Seed, defenders, attackers,
            field: Battlefield.FromCells(size, Terrain.Hills, ground)));
        var ai = new BattleAi(0, 0, Seed);
        ai.Think(world);
        while (world.Tick < BattleAi.StaggerTicks)
            world.Advance([]);
        Squad reserve = world.Squads[0], pressed = world.Squads[1], enemy = world.Squads[^1];
        pressed.Morale = Fix64.FromInt(27);
        enemy.Anchor = pressed.Anchor + FixVec2.FromInts(6, 0);

        Assert.DoesNotContain(ai.Think(world).OfType<SquadOrderCommand>(), order => order.SquadId == reserve.Id);
        Assert.Equal(SquadOrderKind.Hold, reserve.Order);

        enemy.Anchor = FixVec2.FromInts(150, 100);
        while (world.Tick < SimClock.BattleTicks(22))
            world.Advance([]);
        enemy.Anchor = pressed.Anchor + FixVec2.FromInts(6, 0);
        pressed.Morale = Fix64.FromInt(27);
        Assert.DoesNotContain(ai.Think(world).OfType<SquadOrderCommand>(), order => order.SquadId == reserve.Id);

        reserve.Anchor = FixVec2.FromInts(100, 102);
        world.Advance([]);
        AdvanceToDecision(world);
        pressed.Morale = Fix64.FromInt(27);
        Assert.Contains(ai.Think(world).OfType<SquadOrderCommand>(), order => order.SquadId == reserve.Id
            && order.Order == SquadOrderKind.Attack && order.TargetSquadId == enemy.Id);
    }

    [Theory]
    [InlineData("flank")]
    [InlineData("hidden")]
    [InlineData("front")]
    [InlineData("river")]
    public void AFieldReserveScreensOnlyAReachableVisibleFlankAndReturnsWhenTheThreatTurns(string situation)
    {
        const int size = 200;
        byte[] cells = Battlefield.Flat(size).Cells.ToArray();
        if (situation == "river")
        {
            for (int y = 0; y < size; y++)
            {
                cells[y * size + 107] = (byte)Ground.Water;
            }
        }

        var riders = new ArmySetup(0, Hanmoe, new[]
        {
            new SquadSetup(ContentId.Parse("core:unit/hanmoe_cavalry"), 16, FixVec2.FromInts(60, 80), Fix64.Zero),
        });
        var defenders = new ArmySetup(1, Cheonwon, new[]
        {
            new SquadSetup(ContentId.Parse("core:unit/cheonwon_spear"), 24, FixVec2.FromInts(110, 96), Fix64.Pi),
            new SquadSetup(ContentId.Parse(situation == "front" ? "core:unit/cheonwon_infantry" : "core:unit/cheonwon_archer"),
                20, FixVec2.FromInts(104, 100), Fix64.Pi),
            new SquadSetup(ContentId.Parse("core:unit/cheonwon_infantry"), 20, FixVec2.FromInts(115, 108), Fix64.Pi),
            new SquadSetup(ContentId.Parse("core:unit/cheonwon_infantry"), 20, FixVec2.FromInts(123, 106), Fix64.Pi),
        });
        BattleWorld world = BattleWorld.Create(new BattleSetup(Content.Value, Seed, riders, defenders,
            field: Battlefield.FromCells(size, Terrain.Plain, cells)));
        var ai = new BattleAi(1, 1, Seed);
        ai.Think(world);
        for (int tick = 0; tick < BattleAi.StaggerTicks; tick++)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
        AdvanceToDecision(world);

        Squad horse = world.Squads[0];
        Squad reserve = world.Squads[1];
        FixVec2 home = reserve.Anchor;
        horse.Anchor = situation == "front" ? FixVec2.FromInts(84, 100) : FixVec2.FromInts(104, 80);
        horse.Facing = situation == "front" ? Fix64.Zero : Fix64.Pi / 2;
        horse.Order = SquadOrderKind.MoveTo;
        horse.TargetPosition = world.Squads[2].Anchor;
        horse.Hidden = situation == "hidden";

        Squad guarded = world.Squads[2];
        FieldScreenPlan? playerPlan = BattlePlanner.PlanFieldScreen(world, guarded, id => id == reserve.Id);
        if (situation is "front" or "hidden")
        {
            Assert.Null(playerPlan);
            Assert.Null(world.FirstFieldScreenThreat(guarded));
        }
        else
        {
            var quote = Assert.IsType<FieldScreenPlan>(playerPlan);
            Assert.Equal(quote.Approach, world.FirstFieldScreenThreat(guarded));
            Assert.Equal(horse.Id, quote.Approach.Attacker);
            Assert.Equal(guarded.Id, quote.Approach.Guarded);
            Assert.Equal(situation == "flank", quote.CanDispatch);
            Assert.False(BattlePlanner.PlanFieldScreen(world, guarded, _ => false)!.CanDispatch);
        }

        List<SquadOrderCommand> response = ai.Think(world).OfType<SquadOrderCommand>().Where(o => o.SquadId == reserve.Id).ToList();
        if (situation != "flank")
        {
            Assert.Empty(response);
            return;
        }

        SquadOrderCommand screen = Assert.Single(response);
        Assert.Equal(SquadOrderKind.MoveTo, screen.Order);
        Assert.InRange(screen.TargetPosition.Y.FloorToInt(), 94, 96);
        Assert.Equal(screen.TargetPosition, playerPlan!.Route[^1]);
        Assert.True(playerPlan.MarchSeconds <= playerPlan.Approach.EnemySeconds);
        world.Advance(new SimCommand[] { screen });
        Assert.Equal(SquadOrderKind.MoveTo, reserve.Order);

        Squad previous = world.Squads[3];
        FixVec2 original = previous.Anchor;
        var currentApproach = Assert.IsType<FieldScreenApproach>(world.FieldScreenAgainst(horse, guarded));
        Assert.Null(BattlePlanner.PlanFieldScreenTransfer(world, reserve, currentApproach, guarded));
        previous.Anchor = guarded.Anchor;
        var transfer = Assert.IsType<FieldScreenTransfer>(BattlePlanner.PlanFieldScreenTransfer(world, reserve, currentApproach, previous));
        Assert.True(transfer.LeavesThreatenedSquad);
        Assert.Equal(currentApproach.Post, transfer.Plan.Route[^1]);
        Assert.Equal(reserve.Id, transfer.Plan.Reserve);
        previous.Anchor = original;
        var safe = Assert.IsType<FieldScreenTransfer>(BattlePlanner.PlanFieldScreenTransfer(world, reserve, currentApproach, previous));
        Assert.False(safe.LeavesThreatenedSquad);
        reserve.State = SquadState.Wavering;
        Assert.Null(BattlePlanner.PlanFieldScreenTransfer(world, reserve, currentApproach, previous));
        reserve.State = SquadState.Steady;

        // The horsemen break off during the march. Keep reserve control in the real battle loop.
        horse.Anchor = FixVec2.FromInts(104, 78);
        horse.TargetPosition = FixVec2.FromInts(104, 52);
        horse.Facing = -Fix64.Pi / 2;
        bool recalled = false;
        for (int tick = 0; tick < SimClock.BattleTicks(9); tick++)
        {
            SimCommand[] orders = ai.Think(world).OfType<SquadOrderCommand>().Where(o => o.SquadId == reserve.Id).ToArray();
            Assert.DoesNotContain(orders, order => ((SquadOrderCommand)order).Order == SquadOrderKind.Attack);
            recalled |= orders.OfType<SquadOrderCommand>().Any(order => order.Order == SquadOrderKind.MoveTo && order.TargetPosition == home);
            world.Advance(orders);
        }

        Assert.True(recalled);
        Assert.Equal(SquadOrderKind.Hold, reserve.Order);
        Assert.True(FixVec2.DistanceSquared(home, reserve.Anchor) < Fix64.One);
    }

    [Fact]
    public void AWithdrawnSquadHoldsInSafetyAndReturnsWhenReady()
    {
        BattleWorld world = BattleWorld.Create(BattleSetup.Skirmish(Content.Value, Seed, Hanmoe, Cheonwon));
        var ai = new BattleAi(0, 0, Seed, keepReserve: false);
        ai.Think(world);
        for (int tick = 0; tick < BattleAi.StaggerTicks; tick++)
        {
            world.Advance(Array.Empty<SimCommand>());
        }

        Squad tired = world.Squads[0];
        Squad foe = world.Squads.First(s => s.Side == 1);
        FixVec2 distant = foe.Anchor;
        foe.Anchor = tired.Anchor + FixVec2.FromInts(6, 0);
        tired.Morale = Fix64.FromInt(30);
        Assert.Contains(ai.Think(world).OfType<SquadOrderCommand>(), c => c.SquadId == tired.Id && c.Order == SquadOrderKind.Retreat);
        foe.Anchor = distant;
        tired.Order = SquadOrderKind.Retreat;
        world.Advance(Array.Empty<SimCommand>());
        AdvanceToDecision(world);
        Assert.Contains(ai.Think(world).OfType<SquadOrderCommand>(), c => c.SquadId == tired.Id && c.Order == SquadOrderKind.Hold);
        tired.Morale = Fix64.FromInt(60);
        world.Advance(Array.Empty<SimCommand>());
        AdvanceToDecision(world);
        Assert.Contains(ai.Think(world).OfType<SquadOrderCommand>(), c => c.SquadId == tired.Id && c.Order == SquadOrderKind.Attack);
    }

    [Theory]
    [InlineData(BattleWeather.Clear, false)]
    [InlineData(BattleWeather.Rain, false)]
    [InlineData(BattleWeather.Clear, true)]
    public void APressedWithdrawalHeadsBehindAReachableSteadyLine(BattleWeather weather, bool blocked)
    {
        const int size = 200;
        byte[] ground = Battlefield.Flat(size).Cells.ToArray();
        if (blocked)
            for (int y = 0; y < size; y++)
                ground[y * size + 84] = (byte)Ground.Cliff;

        ContentId own = ContentId.Parse("core:unit/hanmoe_infantry");
        var defenders = new ArmySetup(0, Hanmoe, [
            new(own, 28, FixVec2.FromInts(90, 100), Fix64.Zero),
            new(own, 32, FixVec2.FromInts(86, 102), Fix64.Zero),
        ]);
        var pursuers = new ArmySetup(1, Cheonwon, [
            new(ContentId.Parse("core:unit/cheonwon_infantry"), 28, FixVec2.FromInts(150, 100), Fix64.Pi),
        ]);
        BattleWorld world = BattleWorld.Create(new BattleSetup(Content.Value, Seed, defenders, pursuers,
            field: Battlefield.FromCells(size, Terrain.Plain, ground), weather: weather));
        var ai = new BattleAi(0, 0, Seed, keepReserve: false);
        ai.Think(world);
        while (world.Tick < BattleAi.StaggerTicks)
            world.Advance([]);
        Squad tired = world.Squads[0], cover = world.Squads[1], enemy = world.Squads[2];
        tired.Morale = Fix64.FromInt(27);
        enemy.Anchor = tired.Anchor + FixVec2.FromInts(6, 0);
        SquadOrderCommand retreat = Assert.Single(ai.Think(world).OfType<SquadOrderCommand>(), order => order.SquadId == tired.Id);
        Assert.Equal(SquadOrderKind.Retreat, retreat.Order);
        world.Advance([retreat]);
        AdvanceToDecision(world);
        enemy.Anchor = tired.Anchor + FixVec2.FromInts(6, 0);
        tired.Morale = Fix64.FromInt(27);
        var orders = ai.Think(world).OfType<SquadOrderCommand>().Where(order => order.SquadId == tired.Id).ToArray();

        if (blocked)
        {
            Assert.DoesNotContain(orders, order => order.Order is SquadOrderKind.MoveTo or SquadOrderKind.Attack);
            Assert.Equal(SquadOrderKind.Retreat, tired.Order);
            return;
        }

        SquadOrderCommand shelter = Assert.Single(orders);
        Assert.Equal(SquadOrderKind.MoveTo, shelter.Order);
        Assert.True(shelter.TargetPosition.X < cover.Anchor.X);
        Assert.True(FixVec2.DistanceSquared(shelter.TargetPosition, enemy.Anchor) > Fix64.FromInt(13 * 13));
        world.Advance([shelter]);
        Assert.Equal(shelter.TargetPosition, tired.PathGoal);

        enemy.Anchor = FixVec2.FromInts(150, 100);
        tired.Morale = Fix64.FromInt(60);
        AdvanceToDecision(world);
        Assert.Contains(ai.Think(world).OfType<SquadOrderCommand>(), order => order.SquadId == tired.Id && order.Order == SquadOrderKind.Attack);
    }

    [Fact]
    public void AppointedOfficersChooseDifferentlyAtTheSameMoraleAndExplainTheirOrder()
    {
        BattleWorld world = BattleWorld.Create(BattleSetup.Skirmish(Content.Value, Seed, Hanmoe, Cheonwon));
        var careful = new BattleAi(0, 0, Seed, keepReserve: false) { Advisor = new AdvisorProfile(55, -14, 88) };
        var bold = new BattleAi(0, 0, Seed, keepReserve: false) { Advisor = new AdvisorProfile(82, 14, 49) };
        careful.Think(world);
        bold.Think(world);
        for (int tick = 0; tick < BattleAi.StaggerTicks; tick++)
            world.Advance(Array.Empty<SimCommand>());

        Squad front = world.Squads[0];
        Squad foe = world.Squads.First(s => s.Side == 1);
        foe.Anchor = front.Anchor + FixVec2.FromInts(6, 0);
        front.Morale = Fix64.FromInt(36);
        SquadOrderCommand retreat = Assert.Single(careful.Think(world).OfType<SquadOrderCommand>(),
            order => order.SquadId == front.Id && order.Order == SquadOrderKind.Retreat);
        Assert.True(careful.TryGetAdvice(retreat.Sequence, out BattleAdvice explanation));
        Assert.Equal(BattleAdviceKind.Withdraw, explanation.Kind);
        Assert.Equal(36, explanation.Morale);
        Assert.Equal(careful.Advisor.Value.RetreatMorale, explanation.Threshold);

        SquadOrderCommand advance = Assert.Single(bold.Think(world).OfType<SquadOrderCommand>(),
            order => order.SquadId == front.Id && order.Order == SquadOrderKind.Attack);
        Assert.True(bold.TryGetAdvice(advance.Sequence, out BattleAdvice fighting));
        Assert.Equal(BattleAdviceKind.Advance, fighting.Kind);
        Assert.True(fighting.Morale > fighting.Threshold);
    }

    [Fact]
    public void CavalryKeepsAnOpenFlankOrderWhenTheOtherApproachIsWooded()
    {
        const int size = 200;
        byte[] cells = new byte[size * size];
        Array.Fill(cells, (byte)Ground.Forest, 0, 99 * size);
        var left = new ArmySetup(0, Hanmoe, new[]
        {
            new SquadSetup(ContentId.Parse("core:unit/hanmoe_infantry"), 20, FixVec2.FromInts(95, 100), Fix64.Zero),
            new SquadSetup(ContentId.Parse("core:unit/hanmoe_cavalry"), 12, FixVec2.FromInts(75, 100), Fix64.Zero),
        });
        var right = new ArmySetup(1, Cheonwon, new[]
        {
            new SquadSetup(ContentId.Parse("core:unit/cheonwon_infantry"), 20, FixVec2.FromInts(101, 100), Fix64.Pi),
        });
        BattleWorld world = BattleWorld.Create(new BattleSetup(Content.Value, Seed, left, right,
            field: Battlefield.FromCells(size, Terrain.Forest, cells)));
        var ai = new BattleAi(0, 0, Seed);
        ai.Think(world);
        for (int tick = 0; tick < BattleAi.StaggerTicks; tick++)
        {
            world.Advance(Array.Empty<SimCommand>());
        }

        Squad rider = world.Squads[1];
        SquadOrderCommand wing = Assert.Single(ai.Think(world).OfType<SquadOrderCommand>(), c => c.SquadId == rider.Id);
        Assert.Equal(SquadOrderKind.MoveTo, wing.Order);
        Assert.True(wing.TargetPosition.Y > Fix64.FromInt(100));
        Assert.Equal(Ground.Open, world.GroundAt(wing.TargetPosition));
        world.Advance(new SimCommand[] { wing });
        AdvanceToDecision(world);
        Assert.DoesNotContain(ai.Think(world).OfType<SquadOrderCommand>(), c => c.SquadId == rider.Id && c.Order == SquadOrderKind.Attack);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void CavalryAvoidsAnObservedPikeScreen(bool hidden, bool takeNearWing)
    {
        (BattleWorld world, BattleAi ai) = FlankArena(riderCount: 1, withScreen: true);
        world.Squads[^1].Hidden = hidden;

        SquadOrderCommand flank = Assert.Single(ai.Think(world).OfType<SquadOrderCommand>(), order => order.SquadId == 1);
        Assert.Equal(SquadOrderKind.MoveTo, flank.Order);
        Assert.Equal(takeNearWing, flank.TargetPosition.Y < Fix64.FromInt(100));
    }

    [Fact]
    public void CavalryReconsidersAnAssignedWingWhenPikesComeIntoView()
    {
        (BattleWorld world, BattleAi ai) = FlankArena(riderCount: 1, withScreen: true);
        Squad pikes = world.Squads[^1];
        pikes.Hidden = true;
        SquadOrderCommand initial = Assert.Single(ai.Think(world).OfType<SquadOrderCommand>(), order => order.SquadId == 1);
        Assert.True(initial.TargetPosition.Y < Fix64.FromInt(100));

        world.Advance(new SimCommand[] { initial });
        AdvanceToDecision(world);
        pikes.Hidden = false;
        SquadOrderCommand revised = Assert.Single(ai.Think(world).OfType<SquadOrderCommand>(), order => order.SquadId == 1);
        Assert.Equal(SquadOrderKind.MoveTo, revised.Order);
        Assert.True(revised.TargetPosition.Y > Fix64.FromInt(100));
    }

    [Theory]
    [InlineData(2, false)]
    [InlineData(2, true)]
    [InlineData(4, false)]
    [InlineData(4, true)]
    public void FlankingSquadsSpreadOutWhenBothRoutesAreGoodAndShareASafeRouteWhenOneIsScreened(int riders, bool withScreen)
    {
        (BattleWorld world, BattleAi ai) = FlankArena(riders, withScreen);
        SquadOrderCommand[] wings = ai.Think(world).OfType<SquadOrderCommand>()
            .Where(order => order.SquadId >= 1 && order.SquadId <= riders).ToArray();
        Assert.Equal(riders, wings.Length);
        Assert.All(wings, order => Assert.Equal(SquadOrderKind.MoveTo, order.Order));
        if (withScreen)
        {
            Assert.All(wings, order => Assert.True(order.TargetPosition.Y > Fix64.FromInt(100)));
        }
        else
        {
            Assert.Equal(riders / 2, wings.Count(order => order.TargetPosition.Y < Fix64.FromInt(100)));
            Assert.Equal(riders / 2, wings.Count(order => order.TargetPosition.Y > Fix64.FromInt(100)));
        }
    }

    private static (BattleWorld World, BattleAi Ai) FlankArena(int riderCount, bool withScreen)
    {
        ContentId infantry = ContentId.Parse("core:unit/hanmoe_infantry");
        ContentId cavalry = ContentId.Parse("core:unit/hanmoe_cavalry");
        var left = new List<SquadSetup> { new(infantry, 24, FixVec2.FromInts(95, 100), Fix64.Zero) };
        for (int i = 0; i < riderCount; i++)
        {
            left.Add(new SquadSetup(cavalry, 12, FixVec2.FromInts(74 - i, 98), Fix64.Zero));
        }

        var right = new List<SquadSetup>
        {
            new(ContentId.Parse("core:unit/cheonwon_infantry"), 24, FixVec2.FromInts(101, 100), Fix64.Pi),
        };
        if (withScreen)
        {
            right.Add(new SquadSetup(ContentId.Parse("core:unit/cheonwon_spear"), 40, FixVec2.FromInts(116, 70), Fix64.Pi));
        }

        BattleWorld world = BattleWorld.Create(new BattleSetup(Content.Value, Seed,
            new ArmySetup(0, Hanmoe, left), new ArmySetup(1, Cheonwon, right)));
        var ai = new BattleAi(0, 0, Seed, keepReserve: false);
        ai.Think(world);
        for (int tick = 0; tick < BattleAi.StaggerTicks; tick++)
        {
            world.Advance(Array.Empty<SimCommand>());
        }

        if (withScreen)
        {
            world.Squads[^1].Anchor = FixVec2.FromInts(91, 92);
        }

        return (world, ai);
    }

    [Fact]
    public void FootArchersMoveBehindPikesThenResumeFireFromCover()
    {
        (BattleWorld world, BattleAi ai) = ArcherScreenArena();
        Squad archers = world.Squads[0];
        Squad pikes = world.Squads[1];
        Squad riders = world.Squads[2];

        SquadOrderCommand takeCover = ArcherOrder(world, ai);
        Assert.Equal(SquadOrderKind.MoveTo, takeCover.Order);
        Assert.True(takeCover.TargetPosition.X > pikes.Anchor.X);
        Assert.True(takeCover.TargetPosition.Y > archers.Anchor.Y);

        FixVec2 original = archers.Anchor;
        world.Advance(new SimCommand[] { takeCover });
        AdvanceToDecision(world);
        Assert.True(archers.Anchor.Y > original.Y);
        SquadOrderCommand hold = ArcherOrder(world, ai);
        Assert.Equal(SquadOrderKind.Hold, hold.Order);

        world.Advance(new SimCommand[] { hold });
        AdvanceToDecision(world);
        riders.Facing = Fix64.Pi;
        Assert.Equal(SquadOrderKind.Attack, ArcherOrder(world, ai).Order);
    }

    [Theory]
    [InlineData("hidden")]
    [InlineData("turning away")]
    [InlineData("passing to one side")]
    [InlineData("routed pikes")]
    [InlineData("distant pikes")]
    [InlineData("separated by water")]
    public void ArchersStandWhenTheyCannotUseAVisibleAndReachableScreen(string condition)
    {
        (BattleWorld world, BattleAi ai) = ArcherScreenArena(water: condition == "separated by water");
        Squad pikes = world.Squads[1];
        Squad riders = world.Squads[2];
        switch (condition)
        {
            case "hidden":
                riders.Hidden = true;
                break;
            case "turning away":
                riders.Facing = Fix64.Pi;
                break;
            case "passing to one side":
                riders.Facing = Fix64.Half;
                break;
            case "routed pikes":
                pikes.State = SquadState.Routing;
                break;
            case "distant pikes":
                pikes.Anchor = FixVec2.FromInts(117, 126);
                break;
        }

        Assert.Equal(SquadOrderKind.Attack, ArcherOrder(world, ai).Order);
    }

    [Fact]
    public void ArchersCanMoveBehindAnInfantrySquare()
    {
        (BattleWorld world, BattleAi ai) = ArcherScreenArena(square: true);
        SquadOrderCommand order = ArcherOrder(world, ai);
        Assert.Equal(SquadOrderKind.MoveTo, order.Order);
        Assert.True(order.TargetPosition.X > world.Squads[1].Anchor.X);
    }

    [Fact]
    public void ArchersAlreadyScreenedByPikesDoNotStepOutToChaseCavalry()
    {
        (BattleWorld world, BattleAi ai) = ArcherScreenArena();
        world.Squads[1].Anchor = FixVec2.FromInts(98, 100);
        world.Squads[0].Order = SquadOrderKind.Attack;
        Assert.Equal(SquadOrderKind.Hold, ArcherOrder(world, ai).Order);
    }

    [Theory]
    [InlineData(false, SquadOrderKind.MoveTo)]
    [InlineData(true, SquadOrderKind.Hold)]
    public void ArchersRepositionWhenTheirCurrentScreenOnlyBlocksOneChargeLane(bool twoScreens, SquadOrderKind expected)
    {
        (BattleWorld world, BattleAi ai) = ArcherScreenArena(twoLanes: true, twoScreens: twoScreens);
        world.Squads[1].Anchor = FixVec2.FromInts(98, 100);
        world.Squads[0].Order = SquadOrderKind.Attack;
        if (twoScreens)
            world.Squads[2].Anchor = FixVec2.FromInts(102, 93);

        SquadOrderCommand order = ArcherOrder(world, ai);
        Assert.Equal(expected, order.Order);
        if (!twoScreens)
            Assert.True(order.TargetPosition.Y > world.Squads[0].Anchor.Y);
    }

    [Fact]
    public void ArchersReadWhereMovingRidersAreHeadedBeforeTheyTurn()
    {
        (BattleWorld world, BattleAi ai) = ArcherScreenArena();
        Squad riders = world.Squads[2];
        riders.Order = SquadOrderKind.MoveTo;
        riders.TargetPosition = world.Squads[0].Anchor;
        riders.Facing = Fix64.Pi;
        Assert.Equal(SquadOrderKind.MoveTo, ArcherOrder(world, ai).Order);

        riders.TargetPosition = FixVec2.FromInts(60, 100);
        riders.Facing = Fix64.Zero;
        Assert.Equal(SquadOrderKind.Attack, ArcherOrder(world, ai).Order);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ArchersReactOnlyWhenMovingRidersHaveAChargeLane(bool detour)
    {
        (BattleWorld world, BattleAi ai) = ArcherScreenArena();
        Squad archers = world.Squads[0];
        Squad riders = world.Squads[2];
        riders.Order = SquadOrderKind.MoveTo;
        riders.TargetPosition = detour ? archers.Anchor : FixVec2.FromInts(94, 100);
        if (detour)
        {
            riders.PathGoal = riders.TargetPosition;
            riders.Path.Add(FixVec2.FromInts(89, 90));
            riders.Path.Add(archers.Anchor);
        }

        Assert.Equal(SquadOrderKind.Attack, ArcherOrder(world, ai).Order);

        if (detour)
        {
            riders.Anchor = riders.Path[0];
            riders.PathIndex++;
            world.Squads[1].Anchor = FixVec2.FromInts(96, 95);
            archers.Order = SquadOrderKind.Attack;
        }
        else
        {
            riders.TargetPosition = archers.Anchor;
        }

        Assert.Equal(detour ? SquadOrderKind.Hold : SquadOrderKind.MoveTo, ArcherOrder(world, ai).Order);
    }

    [Fact]
    public void ArchersReachAndHoldADefensibleWoodlineWithoutPikes()
    {
        (BattleWorld world, BattleAi ai) = ArcherScreenArena(woodEdge: 109);
        Squad archers = world.Squads[0];
        world.Squads[1].State = SquadState.Routing;
        Squad riders = world.Squads[2];
        archers.Order = SquadOrderKind.MoveTo;
        archers.TargetPosition = FixVec2.FromInts(104, 100);

        SquadOrderCommand cover = ArcherOrder(world, ai);
        Assert.Equal(SquadOrderKind.MoveTo, cover.Order);
        Assert.True(cover.TargetPosition.X >= Fix64.FromInt(106));
        Assert.Equal(Ground.Forest, world.GroundAt(cover.TargetPosition));

        world.Advance(new SimCommand[] { cover });
        for (int i = 0; i < 4 * SimClock.BattleTicksPerSecond; i++)
            world.Advance(Array.Empty<SimCommand>());
        AdvanceToDecision(world);

        Assert.Equal(Ground.Forest, world.GroundAt(archers.Anchor));
        Assert.Equal(SquadOrderKind.Hold, archers.Order);
        riders.Anchor = FixVec2.FromInts(96, 100);
        riders.Order = SquadOrderKind.Attack;
        riders.TargetSquadId = 0;
        riders.Facing = Fix64.Zero;
        Assert.DoesNotContain(ai.Think(world).OfType<SquadOrderCommand>(), order => order.SquadId == archers.Id);
    }

    [Theory]
    [InlineData(104, false, 86)]
    [InlineData(109, true, 86)]
    [InlineData(109, false, 96)]
    public void ArchersDoNotChaseThinCutOffOrUnreachableWoods(int woodEdge, bool water, int horseX)
    {
        (BattleWorld world, BattleAi ai) = ArcherScreenArena(woodEdge: woodEdge, floodedWoodline: water);
        world.Squads[1].State = SquadState.Routing;
        world.Squads[2].Anchor = FixVec2.FromInts(horseX, 100);

        Assert.Equal(SquadOrderKind.Attack, ArcherOrder(world, ai).Order);
    }

    private static SquadOrderCommand ArcherOrder(BattleWorld world, BattleAi ai) =>
        Assert.Single(ai.Think(world).OfType<SquadOrderCommand>(), order => order.SquadId == 0);

    private static (BattleWorld World, BattleAi Ai) ArcherScreenArena(
        bool water = false, bool square = false, bool twoLanes = false, bool twoScreens = false,
        int woodEdge = 0, bool floodedWoodline = false)
    {
        Battlefield field = Battlefield.Flat(200);
        if (water)
        {
            byte[] cells = field.Cells.ToArray();
            Array.Fill(cells, (byte)Ground.Water, 103 * 200, 8 * 200);
            field = Battlefield.FromCells(200, Terrain.River, cells);
        }
        if (woodEdge >= 104)
        {
            byte[] cells = field.Cells.ToArray();
            for (int y = 90; y <= 110; y++)
            {
                Array.Fill(cells, (byte)Ground.Forest, y * 200 + 104, woodEdge - 103);
                if (floodedWoodline)
                    cells[y * 200 + 103] = (byte)Ground.Water;
            }
            field = Battlefield.FromCells(200, Terrain.Forest, cells);
        }

        var allies = new List<SquadSetup>
        {
            new(ContentId.Parse("core:unit/hanmoe_archer"), 24, FixVec2.FromInts(102, 100), Fix64.Pi),
            new(ContentId.Parse(square ? "core:unit/cheonwon_infantry" : "core:unit/cheonwon_spear"),
                26, FixVec2.FromInts(100, 106), Fix64.Pi, square ? FormationKind.Square : FormationKind.Line),
        };
        if (twoScreens)
            allies.Add(new SquadSetup(ContentId.Parse("core:unit/cheonwon_spear"), 26,
                FixVec2.FromInts(102, 93), -Fix64.Pi / 2));

        ContentId cavalry = ContentId.Parse("core:unit/hanmoe_cavalry");
        var enemies = new List<SquadSetup> { new(cavalry, 22, FixVec2.FromInts(58, 100), Fix64.Zero) };
        if (twoLanes)
            enemies.Add(new SquadSetup(cavalry, 22, FixVec2.FromInts(102, 60), Fix64.Pi / 2));
        var arrows = new ArmySetup(0, Hanmoe, allies.ToArray());
        var horses = new ArmySetup(1, Cheonwon, enemies.ToArray());
        var world = BattleWorld.Create(new BattleSetup(Content.Value, Seed, arrows, horses, field: field));
        var ai = new BattleAi(0, 0, Seed, keepReserve: false);
        ai.Think(world);
        for (int tick = 0; tick < BattleAi.StaggerTicks; tick++)
        {
            world.Advance(Array.Empty<SimCommand>());
        }

        Squad west = world.Squads[allies.Count];
        west.Anchor = FixVec2.FromInts(86, 100);
        west.Order = SquadOrderKind.Attack;
        west.TargetSquadId = 0;
        if (twoLanes)
        {
            Squad north = world.Squads[^1];
            north.Anchor = FixVec2.FromInts(102, 86);
            north.Order = SquadOrderKind.MoveTo;
            north.TargetPosition = world.Squads[0].Anchor;
        }
        return (world, ai);
    }

    private static void AdvanceToDecision(BattleWorld world)
    {
        while (world.Tick % SimClock.BattleTicksPerSecond != 0)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
    }

    [Fact]
    public void AiStopsIssuingCommandsWhenTheBattleIsOver()
    {
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(BattleSetup.Skirmish(Content.Value, Seed, Hanmoe, Cheonwon)));
        var left = new BattleAi(0, 0, Seed);
        var right = new BattleAi(1, 1, Seed + 1);
        int ticks = 0;
        while (!sim.World.IsOver && ticks < SimClock.BattleTicks(900))
        {
            foreach (SimCommand c in left.Think(sim.World))
            {
                sim.Submit(c);
            }

            foreach (SimCommand c in right.Think(sim.World))
            {
                sim.Submit(c);
            }

            sim.Step();
            ticks++;
        }

        Assert.True(sim.World.IsOver, "AI battle did not finish within 15 minutes of game time");
        Assert.Empty(left.Think(sim.World));
        Assert.Empty(right.Think(sim.World));
    }

    private static List<ulong> RunAiBattle(ulong seed, int ticks)
    {
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(BattleSetup.Skirmish(Content.Value, seed, Hanmoe, Cheonwon)));
        var ais = new[] { new BattleAi(0, 0, seed), new BattleAi(1, 1, seed + 1) };
        var hashes = new List<ulong>(ticks);
        for (int tick = 0; tick < ticks; tick++)
        {
            foreach (BattleAi ai in ais)
            {
                foreach (SimCommand command in ai.Think(sim.World))
                {
                    sim.Submit(command);
                }
            }

            hashes.Add(sim.Step());
        }

        return hashes;
    }
}
