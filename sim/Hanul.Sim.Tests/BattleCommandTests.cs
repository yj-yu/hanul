using Hanul.Shared.Command;
using Hanul.Sim.Battle;
using Hanul.Sim.Battle.Ai;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>The easy battlefield orders: drawn lines, group moves, stratagems, queued steps and the lieutenant.</summary>
public sealed class BattleCommandTests
{
    private const ulong Seed = 31;
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    private static PlanSquad Foot(int id, int x, int y, int frontage = 4) =>
        new(id, FixVec2.FromInts(x, y), Fix64.FromInt(frontage), PlanGroup.Foot);

    [Fact]
    public void ADrawnLineGivesEachSquadASpotInTheOrderTheyStand()
    {
        // Squad 7 stands at the top, squad 3 at the bottom: dragging top to bottom keeps them so and nobody crosses.
        PlanSquad[] squads = { Foot(3, 10, 40), Foot(7, 10, 10), Foot(5, 10, 25) };
        IReadOnlyList<PlannedMove> moves = BattlePlanner.AlongLine(squads, FixVec2.FromInts(50, 0), FixVec2.FromInts(50, 60), FixVec2.FromInts(90, 30));

        Assert.Equal(new[] { 7, 5, 3 }, moves.Select(m => m.Id));
        Assert.All(moves, m => Assert.Equal(Fix64.FromInt(50), m.Target.X));
        Assert.True(moves[0].Target.Y < moves[1].Target.Y && moves[1].Target.Y < moves[2].Target.Y);

        // The line is longer than the squads need, so they spread to its ends.
        Assert.Equal(Fix64.FromInt(2), moves[0].Target.Y);
        Assert.Equal(Fix64.FromInt(58), moves[2].Target.Y);
    }

    [Fact]
    public void ADrawnLineFacesTheEnemySide()
    {
        PlanSquad[] squads = { Foot(0, 0, 0) };
        Fix64 east = BattlePlanner.AlongLine(squads, FixVec2.FromInts(50, 0), FixVec2.FromInts(50, 60), FixVec2.FromInts(90, 30))[0].Facing;
        Fix64 west = BattlePlanner.AlongLine(squads, FixVec2.FromInts(50, 0), FixVec2.FromInts(50, 60), FixVec2.FromInts(10, 30))[0].Facing;

        Assert.True(Fix64.Cos(east) > Fix64.FromFraction(99, 100));
        Assert.True(Fix64.Cos(west) < -Fix64.FromFraction(99, 100));
    }

    [Fact]
    public void AShortLinePacksTheSquadsShoulderToShoulderAboutItsMiddle()
    {
        PlanSquad[] squads = { Foot(0, 0, 0, 10), Foot(1, 0, 20, 10) };
        IReadOnlyList<PlannedMove> moves = BattlePlanner.AlongLine(squads, FixVec2.FromInts(30, 20), FixVec2.FromInts(30, 30), FixVec2.FromInts(60, 25));

        Fix64 apart = moves[1].Target.Y - moves[0].Target.Y;
        Assert.Equal(Fix64.FromInt(10) + BattlePlanner.Gap, apart);
        Assert.Equal(Fix64.FromInt(25), (moves[0].Target.Y + moves[1].Target.Y) / 2);
    }

    [Fact]
    public void AClickMovesTheGroupWithoutScramblingIt()
    {
        PlanSquad[] squads = { Foot(0, 10, 10), Foot(1, 14, 10), Foot(2, 12, 16) };
        IReadOnlyList<PlannedMove> moves = BattlePlanner.KeepShape(squads, FixVec2.FromInts(52, 52), FixVec2.FromInts(80, 52));

        FixVec2 shift = moves[0].Target - squads[0].Anchor;
        for (int i = 0; i < squads.Length; i++)
        {
            Assert.Equal(shift, moves[i].Target - squads[i].Anchor);
        }
    }

    [Fact]
    public void AHeldLinePutsFootInFrontArchersBehindAndRidersOnTheWings()
    {
        PlanSquad[] squads =
        {
            Foot(0, 20, 50),
            Foot(1, 20, 56),
            new(2, FixVec2.FromInts(15, 53), Fix64.FromInt(4), PlanGroup.Ranged),
            new(3, FixVec2.FromInts(18, 40), Fix64.FromInt(3), PlanGroup.Horse),
            new(4, FixVec2.FromInts(18, 66), Fix64.FromInt(3), PlanGroup.Horse),
        };

        // The enemy is due east: the line runs north to south.
        Dictionary<int, PlannedMove> plan = BattlePlanner.HoldLine(squads, FixVec2.FromInts(20, 53), FixVec2.FromInts(80, 53), Fix64.FromInt(3)).ToDictionary(m => m.Id);

        Assert.Equal(5, plan.Count);
        Assert.Equal(plan[0].Target.X, plan[1].Target.X);
        Assert.True(plan[2].Target.X < plan[0].Target.X, "archers stand behind the foot");
        Fix64 footTop = Fix64.Min(plan[0].Target.Y, plan[1].Target.Y);
        Fix64 footBottom = Fix64.Max(plan[0].Target.Y, plan[1].Target.Y);
        Assert.True(plan[3].Target.Y < footTop && plan[4].Target.Y > footBottom, "riders take both wings");
        Assert.All(plan.Values, m => Assert.True(Fix64.Cos(m.Facing) > Fix64.FromFraction(99, 100)));
    }

    [Fact]
    public void AFieldEnvelopmentTakesBothWingsAndGoesAroundTheFrontBeforeTurningIn()
    {
        BattleWorld battle = EnvelopmentArena(Battlefield.Flat(200), twoRiders: true);
        PlanSquad[] riders = EnvelopmentRiders(battle);
        FixVec2 enemy = FixVec2.FromInts(104, 100);
        FlankMarch[] plans = BattlePlanner.PlanFieldEnvelopment(battle, riders, FixVec2.FromInts(78, 100), enemy, Fix64.FromInt(16)).ToArray();

        Assert.Equal(2, plans.Length);
        Assert.Single(plans, plan => plan.Target.Y < enemy.Y);
        Assert.Single(plans, plan => plan.Target.Y > enemy.Y);
        foreach (FlankMarch plan in plans)
        {
            Assert.Equal(2, plan.Waypoints.Count);
            Assert.True(plan.Waypoints[0].X < enemy.X);
            Assert.True(plan.Target.X > enemy.X);
            Assert.Equal(plan.Waypoints[0].Y, plan.Target.Y);
            Assert.True(plan.Seconds > Fix64.Zero);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFieldEnvelopmentUsesTheFordAndDeclinesASealedWaterCrossing(bool flooded)
    {
        const int size = 200;
        byte[] cells = Battlefield.Flat(size).Cells.ToArray();
        for (int row = 0; row < size; row++)
        {
            Ground water = !flooded && row is >= 114 and <= 126 ? Ground.Ford : Ground.Water;
            Array.Fill(cells, (byte)water, row * size + 86, 5);
        }
        BattleWorld battle = EnvelopmentArena(Battlefield.FromCells(size, Terrain.River, cells), twoRiders: false);
        PlanSquad[] riders = EnvelopmentRiders(battle);
        FixVec2 enemy = FixVec2.FromInts(104, 100);
        var before = battle.Squads[0].Anchor;
        IReadOnlyList<FlankMarch> plans = BattlePlanner.PlanFieldEnvelopment(battle, riders, before, enemy, Fix64.FromInt(16));
        Assert.Equal(before, battle.Squads[0].Anchor);
        Assert.Equal(SquadOrderKind.Hold, battle.Squads[0].Order);
        Assert.Empty(battle.Squads[0].Path);
        if (flooded)
        {
            Assert.Empty(plans);
            return;
        }

        FlankMarch wing = Assert.Single(plans);
        Assert.True(wing.Target.Y > enemy.Y);
        FixVec2 previous = before;
        Fix64 midRiver = Fix64.FromInt(88);
        bool crossed = false;
        foreach (FixVec2 point in wing.Waypoints)
        {
            if (previous.X < midRiver && point.X >= midRiver)
            {
                Fix64 crossingY = previous.Y + (point.Y - previous.Y) * ((midRiver - previous.X) / (point.X - previous.X));
                Assert.Equal(Ground.Ford, battle.GroundAt(new FixVec2(midRiver, crossingY)));
                crossed = true;
            }

            previous = point;
        }
        Assert.True(crossed);
    }

    private static BattleWorld EnvelopmentArena(Battlefield field, bool twoRiders)
    {
        ContentId cavalry = ContentId.Parse("core:unit/hanmoe_cavalry");
        var riders = new List<SquadSetup> { new(cavalry, 16, FixVec2.FromInts(78, twoRiders ? 96 : 100), Fix64.Zero) };
        if (twoRiders)
        {
            riders.Add(new SquadSetup(cavalry, 16, FixVec2.FromInts(78, 104), Fix64.Zero));
        }

        var enemies = new[] { new SquadSetup(ContentId.Parse("core:unit/cheonwon_infantry"), 24, FixVec2.FromInts(104, 100), Fix64.Pi) };
        return BattleWorld.Create(new BattleSetup(Content.Value, Seed, new ArmySetup(0, Hanmoe, riders),
            new ArmySetup(1, Cheonwon, enemies), field: field));
    }

    private static PlanSquad[] EnvelopmentRiders(BattleWorld battle) => battle.Squads.Where(squad => squad.Side == 0)
        .Select(squad => new PlanSquad(squad.Id, squad.Anchor, Fix64.FromInt(7), PlanGroup.Horse)).ToArray();

    [Fact]
    public void AnEnvelopmentSendsTheRidersRoundBothEndsAndBehind()
    {
        PlanSquad[] squads =
        {
            Foot(0, 20, 50),
            new(1, FixVec2.FromInts(18, 40), Fix64.FromInt(3), PlanGroup.Horse),
            new(2, FixVec2.FromInts(18, 66), Fix64.FromInt(3), PlanGroup.Horse),
        };

        IReadOnlyList<PlannedMove> wings = BattlePlanner.Envelop(squads, FixVec2.FromInts(20, 53), FixVec2.FromInts(80, 53), Fix64.FromInt(20));

        Assert.Equal(new[] { 1, 2 }, wings.Select(w => w.Id));
        Assert.All(wings, w => Assert.True(w.Target.X > Fix64.FromInt(80), "they come round behind the enemy front"));
        Assert.True(wings[0].Target.Y < Fix64.FromInt(53 - 10) && wings[1].Target.Y > Fix64.FromInt(53 + 10));
    }

    [Fact]
    public void QueuedStepsRunOneAfterAnotherAndEndFacingTheWayAsked()
    {
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(BattleSetup.Skirmish(Content.Value, Seed, Hanmoe, Cheonwon)));
        Squad squad = sim.World.Squads.First(s => s.Side == 0);
        FixVec2 first = squad.Anchor + FixVec2.FromInts(0, -6);
        FixVec2 second = first + FixVec2.FromInts(-5, 0);
        Fix64 facing = Fix64.HalfPi;
        var queue = new OrderQueue();
        queue.Set(squad.Id, new[] { QueuedStep.MoveTo(first), QueuedStep.MoveTo(second), QueuedStep.FaceTo(facing) });

        bool reachedFirst = false;
        int sequence = 0;
        for (int tick = 0; tick < 40 * SimClock.BattleTicksPerSecond && queue.Has(squad.Id); tick++)
        {
            foreach (SimCommand command in queue.Pump(sim.World))
            {
                sim.Submit(CommandStamp(command, sim.World.Tick, sequence++));
            }

            sim.Step();
            reachedFirst |= squad.Anchor == first;
        }

        // Let the last command land.
        sim.Step();
        Assert.True(reachedFirst, "the squad went to the first waypoint before the second");
        Assert.False(queue.Has(squad.Id));
        Assert.Equal(second, squad.Anchor);
        Assert.Equal(facing, squad.Facing);
    }

    [Fact]
    public void WithdrawingPendingOrdersKeepsTheCurrentMoveAndItsFacing()
    {
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(BattleSetup.Skirmish(Content.Value, Seed, Hanmoe, Cheonwon)));
        Squad[] own = sim.World.Squads.Where(s => s.Side == 0).Take(2).ToArray();
        Squad squad = own[0];
        var queue = new OrderQueue();
        FixVec2 first = squad.Anchor + FixVec2.FromInts(0, -5);
        FixVec2 second = first + FixVec2.FromInts(-5, 0);
        Fix64 facing = Fix64.HalfPi;
        queue.Set(squad.Id, [QueuedStep.MoveTo(first), QueuedStep.FaceTo(facing), QueuedStep.MoveTo(second)]);
        queue.CoordinateAttacks(new Dictionary<int, int> { [squad.Id] = -1 }, SimClock.BattleTicks(50));
        QueuedStep otherMove = QueuedStep.MoveTo(own[1].Anchor + FixVec2.FromInts(0, 7));
        queue.Set(own[1].Id, [otherMove, QueuedStep.AttackSquad(-1), QueuedStep.MoveTo(second)]);

        Assert.Equal(new[] { QueuedStep.MoveTo(first), QueuedStep.MoveTo(second), QueuedStep.AttackSquad(-1) }, queue.PendingOrders(squad.Id));
        Assert.Equal(new[] { otherMove, QueuedStep.AttackSquad(-1) }, queue.PendingOrders(own[1].Id));
        Assert.True(queue.HasTerminalAttack(own[1].Id));

        int sequence = 0;
        Step();
        Assert.Equal(QueuedStep.MoveTo(first), queue.Running(squad.Id));
        Assert.Equal(SquadOrderKind.MoveTo, squad.Order);
        Assert.True(queue.CancelPendingOrders(squad.Id));
        Assert.False(queue.CancelPendingOrders(squad.Id));
        Assert.Equal((0, 0), queue.AssemblyProgress(sim.World));
        Assert.Single(queue.PendingOrders(own[1].Id));
        Assert.Equal(QueuedStep.FaceTo(facing), Assert.Single(queue.Waiting(squad.Id)));

        for (int tick = 0; tick < SimClock.BattleTicks(12) && queue.Has(squad.Id); tick++)
            Step();

        Assert.False(queue.Has(squad.Id));
        Assert.Equal(first, squad.Anchor);
        Assert.Equal(facing, squad.Facing);

        void Step()
        {
            foreach (SimCommand command in queue.Pump(sim.World))
                sim.Submit(CommandStamp(command, sim.World.Tick, sequence++));
            sim.Step();
        }
    }

    [Fact]
    public void CoordinatedAssaultHoldsForTheFlankAndDispatchesTogether()
    {
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(BattleSetup.Skirmish(Content.Value, Seed, Hanmoe, Cheonwon)));
        Squad[] own = sim.World.Squads.Where(s => s.Side == 0).Take(2).ToArray();
        var queue = new OrderQueue();
        FixVec2 flank = own[1].Anchor + FixVec2.FromInts(0, 6);
        queue.Set(own[0].Id, new[] { QueuedStep.StandFast() });
        queue.Set(own[1].Id, new[] { QueuedStep.MoveTo(flank), QueuedStep.FaceTo(Fix64.HalfPi) });
        queue.CoordinateAttacks(own.ToDictionary(s => s.Id, _ => -1), SimClock.BattleTicks(25));

        bool heldWhileMarching = false;
        int sequence = 0;
        for (int tick = 0; tick < SimClock.BattleTicks(24); tick++)
        {
            IReadOnlyList<SimCommand> commands = queue.Pump(sim.World);
            SquadOrderCommand[] attacks = commands.OfType<SquadOrderCommand>().Where(c => c.Order == SquadOrderKind.Attack).ToArray();
            if (attacks.Length > 0)
            {
                Assert.True(heldWhileMarching);
                Assert.Equal(flank, own[1].Anchor);
                Assert.Equal(own.Select(s => s.Id), attacks.Select(c => c.SquadId));
                Assert.Equal((0, 0), queue.AssemblyProgress(sim.World));
                return;
            }

            foreach (SimCommand order in commands)
            {
                sim.Submit(CommandStamp(order, sim.World.Tick, sequence++));
            }
            sim.Step();
            heldWhileMarching |= own[0].Order == SquadOrderKind.Hold && own[1].Order == SquadOrderKind.MoveTo;
        }

        Assert.Fail("No coordinated attack was released after the flank reached its post.");
    }

    [Fact]
    public void ReadySquadsCanAttackWhileTheFlankContinuesItsMarch()
    {
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(BattleSetup.Skirmish(Content.Value, Seed, Hanmoe, Cheonwon)));
        Squad[] own = sim.World.Squads.Where(s => s.Side == 0).Take(3).ToArray();
        int enemy = sim.World.Squads.First(s => s.Side == 1).Id;
        var queue = new OrderQueue();
        FixVec2 flank = own[1].Anchor + FixVec2.FromInts(0, 6);
        queue.Set(own[0].Id, [QueuedStep.StandFast()]);
        queue.Set(own[1].Id, [QueuedStep.MoveTo(flank), QueuedStep.FaceTo(Fix64.HalfPi)]);
        queue.CoordinateAttacks(own.ToDictionary(s => s.Id, _ => enemy), SimClock.BattleTicks(25));
        own[2].State = SquadState.Routing;

        int sequence = 0;
        Advance(queue.Pump(sim.World));
        Assert.Equal(1, queue.EarlyAttackCount(sim.World));
        Assert.Equal(1, queue.SignalReadyAttacks(sim.World));
        Assert.Equal(0, queue.SignalReadyAttacks(sim.World));

        var orders = queue.Pump(sim.World);
        var attack = Assert.Single(orders.OfType<SquadOrderCommand>(), order => order.Order == SquadOrderKind.Attack);
        Assert.Equal(own[0].Id, attack.SquadId);
        Assert.Equal(enemy, attack.TargetSquadId);
        Assert.Equal(QueuedStep.MoveTo(flank), queue.Running(own[1].Id));
        Assert.Equal((0, 1), queue.AssemblyProgress(sim.World));
        Assert.Equal(0, queue.EarlyAttackCount(sim.World));
        Advance(orders);

        for (int tick = 0; tick < SimClock.BattleTicks(23); tick++)
        {
            orders = queue.Pump(sim.World);
            if (orders.OfType<SquadOrderCommand>().FirstOrDefault(order => order.Order == SquadOrderKind.Attack) is { } late)
            {
                Assert.Equal(own[1].Id, late.SquadId);
                Assert.Equal(enemy, late.TargetSquadId);
                Assert.Equal(flank, own[1].Anchor);
                Assert.Equal((0, 0), queue.AssemblyProgress(sim.World));
                return;
            }

            Advance(orders);
        }

        Assert.Fail("The flank did not attack after reaching its position.");

        void Advance(IEnumerable<SimCommand> commands)
        {
            foreach (SimCommand order in commands)
                sim.Submit(CommandStamp(order, sim.World.Tick, sequence++));
            sim.Step();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATimeoutOrSignalReleasesOnlyThoseStillInTheAssembly(bool signal)
    {
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(BattleSetup.Skirmish(Content.Value, Seed, Hanmoe, Cheonwon)));
        Squad[] own = sim.World.Squads.Where(s => s.Side == 0).Take(4).ToArray();
        var queue = new OrderQueue();
        foreach (Squad squad in own)
        {
            queue.Set(squad.Id, new[] { QueuedStep.MoveTo(squad.Anchor + FixVec2.FromInts(0, 14)) });
        }
        queue.CoordinateAttacks(own.ToDictionary(s => s.Id, _ => -1), sim.World.Tick + 2);
        own[2].State = SquadState.Routing;
        queue.Set(own[3].Id, new[] { QueuedStep.StandFast() });

        var opening = queue.Pump(sim.World);
        Assert.DoesNotContain(opening.OfType<SquadOrderCommand>(), c => c.Order == SquadOrderKind.Attack);
        for (int i = 0; i < opening.Count; i++)
        {
            sim.Submit(CommandStamp(opening[i], sim.World.Tick, i));
        }
        sim.Step();
        int early = sim.World.Tick;
        if (signal)
        {
            queue.SignalAttacks();
        }
        else
        {
            Assert.Empty(queue.Pump(sim.World));
            sim.Step();
        }

        Assert.Equal(early + (signal ? 0 : 1), sim.World.Tick);
        var attacks = queue.Pump(sim.World).OfType<SquadOrderCommand>().ToArray();
        Assert.All(attacks, ack => Assert.Equal(SquadOrderKind.Attack, ack.Order));
        Assert.Equal(own.Take(2).Select(s => s.Id), attacks.Select(c => c.SquadId));
        Assert.Equal((0, 0), queue.AssemblyProgress(sim.World));
    }

    [Fact]
    public void AQueueIsDroppedWhenItsSquadBreaks()
    {
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(BattleSetup.Skirmish(Content.Value, Seed, Hanmoe, Cheonwon)));
        Squad squad = sim.World.Squads.First(s => s.Side == 0);
        var queue = new OrderQueue();
        queue.Set(squad.Id, new[] { QueuedStep.MoveTo(squad.Anchor + FixVec2.FromInts(0, 30)) });
        squad.State = SquadState.Routing;

        Assert.Empty(queue.Pump(sim.World));
        Assert.False(queue.Has(squad.Id));
    }

    [Theory]
    [InlineData(WithdrawalDepth.Near)]
    [InlineData(WithdrawalDepth.Deep)]
    public void CoveredWithdrawalCanLeaveAChosenSteadyInfantryFormationOnGuard(WithdrawalDepth depth)
    {
        ContentId foot = ContentId.Parse("core:unit/hanmoe_infantry");
        ContentId archer = ContentId.Parse("core:unit/hanmoe_archer");
        var setup = new BattleSetup(Content.Value, Seed,
            new ArmySetup(0, Hanmoe, [
                new SquadSetup(foot, 16, FixVec2.FromInts(85, 98), Fix64.Zero),
                new SquadSetup(foot, 16, FixVec2.FromInts(80, 102), Fix64.Zero),
                new SquadSetup(archer, 16, FixVec2.FromInts(77, 99), Fix64.Zero)]),
            new ArmySetup(1, Cheonwon, [
                new SquadSetup(foot, 16, FixVec2.FromInts(105, 100), Fix64.Pi)]),
            []);
        BattleWorld world = BattleWorld.Create(setup);
        PlanSquad[] units = world.Squads.Take(3).Select(squad =>
            new PlanSquad(squad.Id, squad.Anchor, Fix64.FromInt(4), squad.Id == 2 ? PlanGroup.Ranged : PlanGroup.Foot)).ToArray();
        FixVec2 enemy = world.Squads[3].Anchor;
        var automatic = Assert.IsType<WithdrawalPlan>(BattlePlanner.PlanCoveredWithdrawal(world, units, enemy, depth));
        Assert.Equal(0, Assert.Single(automatic.Guards).Id);

        var chosen = Assert.IsType<WithdrawalPlan>(BattlePlanner.PlanCoveredWithdrawal(world, units, enemy, depth, soloGuard: 1));
        Assert.Equal(1, Assert.Single(chosen.Guards).Id);
        Assert.Equal(new[] { 0, 2 }, chosen.FirstWave.Select(move => move.Id));
        Assert.All(chosen.FirstWave, move => Assert.True(move.Target.X < world.Squads[move.Id].Anchor.X));
        Assert.Null(BattlePlanner.PlanCoveredWithdrawal(world, units, enemy, depth, soloGuard: 2));
        Assert.Null(BattlePlanner.PlanCoveredWithdrawal(world, units, enemy, depth, soloGuard: 3));

        var queue = new OrderQueue();
        queue.CoverWithdrawal(chosen.Guards, chosen.FirstWave, SimClock.BattleTicks(24));
        var orders = queue.Pump(world).OfType<SquadOrderCommand>().ToDictionary(order => order.SquadId, order => order.Order);
        Assert.Equal(SquadOrderKind.Hold, orders[1]);
        Assert.Equal(SquadOrderKind.MoveTo, orders[0]);
        Assert.Equal(SquadOrderKind.MoveTo, orders[2]);

        world.Squads[1].State = SquadState.Wavering;
        Assert.Null(BattlePlanner.RecheckCoveredWithdrawal(world, chosen, enemy));
        Assert.Null(BattlePlanner.PlanCoveredWithdrawal(world, units, enemy, depth, soloGuard: 1));
    }

    [Theory]
    [InlineData("clear", true)]
    [InlineData("river", false)]
    [InlineData("occupied", false)]
    [InlineData("concealed", true)]
    [InlineData("burning", false)]
    public void AFieldScreenReserveCanReturnToAnAvailableOriginalPost(string situation, bool available)
    {
        const int size = 200;
        FixVec2 home = FixVec2.FromInts(64, 100);
        byte[] cells = Battlefield.Flat(size).Cells.ToArray();
        if (situation == "river")
        {
            for (int row = 0; row < size; row++)
                Array.Fill(cells, (byte)Ground.Water, row * size + 68, 5);
        }
        if (situation == "burning")
            cells[100 * size + 64] = (byte)Ground.Forest;

        BattleWorld world = BattleWorld.Create(new BattleSetup(Content.Value, Seed,
            new ArmySetup(0, Hanmoe, [new SquadSetup(ContentId.Parse("core:unit/hanmoe_infantry"),
                16, FixVec2.FromInts(82, 100), Fix64.Zero)]),
            new ArmySetup(1, Cheonwon, [new SquadSetup(ContentId.Parse("core:unit/cheonwon_infantry"),
                16, FixVec2.FromInts(108, 100), Fix64.Pi)]), [],
            field: Battlefield.FromCells(size, Terrain.Plain, cells)));
        Squad reserve = world.Squads[0];
        Squad enemy = world.Squads[1];
        if (situation is "occupied" or "concealed")
        {
            enemy.Anchor = home;
            enemy.Hidden = situation == "concealed";
        }
        if (situation == "burning")
        {
            var random = new DeterministicRandom(Seed);
            for (int attempt = 0; attempt < 20 && !world.Fires.IsBurning(home); attempt++)
                world.Fires.TryIgnite(world.Field, home, random);
            Assert.True(world.Fires.IsBurning(home));
        }

        FieldScreenReturn? quote = BattlePlanner.PlanFieldScreenReturn(world, reserve, home);
        Assert.Equal(available, quote is not null);
        Assert.Equal(SquadOrderKind.Hold, reserve.Order);
        if (quote is { } march)
        {
            Assert.Equal(home, march.Route[^1]);
            Assert.True(march.Seconds > Fix64.Zero);
        }
    }

    [Theory]
    [InlineData(BattleWeather.Clear, 31UL)]
    [InlineData(BattleWeather.Rain, 78UL)]
    [InlineData(BattleWeather.Snow, 144UL)]
    public void FieldScreenForecastUsesTheRemainingOrdersAndDropsAStalledOrCanceledMarch(BattleWeather weather, ulong seed)
    {
        FixVec2 origin = FixVec2.FromInts(80, 100);
        FixVec2 bend = FixVec2.FromInts(82, 111);
        FixVec2 post = FixVec2.FromInts(90, 100);
        BattleWorld world = BattleWorld.Create(new BattleSetup(Content.Value, seed,
            new ArmySetup(0, Hanmoe, [new SquadSetup(ContentId.Parse("core:unit/hanmoe_infantry"), 16, origin, Fix64.Zero)]),
            new ArmySetup(1, Cheonwon, [new SquadSetup(ContentId.Parse("core:unit/cheonwon_infantry"),
                16, FixVec2.FromInts(135, 100), Fix64.Pi)]), weather: weather));
        Squad reserve = world.Squads[0];
        var queue = new OrderQueue();
        queue.Set(reserve.Id, [QueuedStep.MoveTo(bend), QueuedStep.MoveTo(post), QueuedStep.StandFast()]);
        var before = Assert.IsType<FieldScreenReturn>(BattlePlanner.ForecastFieldScreenMarch(world, queue, reserve, post));
        Assert.Equal([bend, post], before.Route);
        Assert.True(world.TryPlotFieldMarch(reserve, origin, post, [], out Fix64 shortcut));
        Assert.True(before.Seconds > shortcut);

        for (int tick = 0; tick < SimClock.BattleTicksPerSecond; tick++)
            world.Advance(queue.Pump(world));

        var marching = Assert.IsType<FieldScreenReturn>(BattlePlanner.ForecastFieldScreenMarch(world, queue, reserve, post));
        Assert.Equal([bend, post], marching.Route);
        Assert.True(marching.Seconds < before.Seconds);
        reserve.State = SquadState.Wavering;
        Assert.Null(BattlePlanner.ForecastFieldScreenMarch(world, queue, reserve, post));
        reserve.State = SquadState.Steady;
        Assert.True(queue.CancelPendingOrders(reserve.Id));
        Assert.Null(BattlePlanner.ForecastFieldScreenMarch(world, queue, reserve, post));
        Assert.NotNull(BattlePlanner.ForecastFieldScreenMarch(world, queue, reserve, bend));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CoveredWithdrawalOffersADifferentDepthOnlyWhenTheWholeGroupCanReachIt(bool blocked)
    {
        const int size = 200;
        byte[] cells = Battlefield.Flat(size).Cells.ToArray();
        if (blocked)
        {
            for (int row = 0; row < size; row++)
                Array.Fill(cells, (byte)Ground.Water, row * size + 55, 14);
        }
        var setup = new BattleSetup(Content.Value, Seed,
            new ArmySetup(0, Hanmoe, [
                new SquadSetup(ContentId.Parse("core:unit/hanmoe_infantry"), 16, FixVec2.FromInts(80, 98), Fix64.Zero),
                new SquadSetup(ContentId.Parse("core:unit/hanmoe_archer"), 16, FixVec2.FromInts(78, 102), Fix64.Zero)]),
            new ArmySetup(1, Cheonwon, [
                new SquadSetup(ContentId.Parse("core:unit/cheonwon_infantry"), 16, FixVec2.FromInts(105, 100), Fix64.Pi)]),
            [], field: Battlefield.FromCells(size, Terrain.Plain, cells));
        BattleWorld world = BattleWorld.Create(setup);
        var squads = new[]
        {
            new PlanSquad(0, world.Squads[0].Anchor, Fix64.FromInt(4), PlanGroup.Foot),
            new PlanSquad(1, world.Squads[1].Anchor, Fix64.FromInt(4), PlanGroup.Ranged),
        };
        FixVec2 enemy = world.Squads[2].Anchor;
        WithdrawalPlan near = Assert.IsType<WithdrawalPlan>(BattlePlanner.PlanCoveredWithdrawal(world, squads, enemy, WithdrawalDepth.Near));
        Assert.Equal(0, Assert.Single(near.Guards).Id);
        PlannedMove nearMove = Assert.Single(near.FirstWave);
        Assert.True(nearMove.Target.X < squads[1].Anchor.X);
        Assert.True(world.TryPlotFieldMarch(world.Squads[1], squads[1].Anchor, nearMove.Target, [], out Fix64 seconds));
        Assert.Equal(Fix64.Ceiling(seconds).FloorToInt(), near.TravelSeconds);
        WithdrawalPlan? deep = BattlePlanner.PlanCoveredWithdrawal(world, squads, enemy, WithdrawalDepth.Deep);
        if (blocked)
        {
            Assert.Null(deep);
        }
        else
        {
            WithdrawalPlan usable = Assert.IsType<WithdrawalPlan>(deep);
            Assert.True(Assert.Single(usable.FirstWave).Target.X < nearMove.Target.X);
            Assert.True(usable.TravelSeconds > near.TravelSeconds);
        }
        Assert.All(world.Squads.Take(2), squad => Assert.Equal(SquadOrderKind.Hold, squad.Order));
        Assert.Equal(squads.Select(squad => squad.Anchor), world.Squads.Take(2).Select(squad => squad.Anchor));
        Assert.Equal(nearMove.Target, near.Routes[nearMove.Id][^1]);
        Assert.Equal(near.TravelSeconds, BattlePlanner.RecheckCoveredWithdrawal(world, near, enemy));

        world.Squads[0].State = SquadState.Wavering;
        Assert.Null(BattlePlanner.RecheckCoveredWithdrawal(world, near, enemy));
        world.Squads[0].State = SquadState.Steady;
        world.Squads[1].Anchor = nearMove.Target - FixVec2.UnitX * 2;
        Assert.Null(BattlePlanner.RecheckCoveredWithdrawal(world, near, enemy));
    }

    [Theory]
    [InlineData(97UL, Ground.Forest, Ground.Open, true)]
    [InlineData(219UL, Ground.Hill, Ground.Open, true)]
    [InlineData(521UL, Ground.Hill, Ground.Hill, false)]
    public void NearWithdrawalUsesNearbyUsableCoverWhereDeepWithdrawalKeepsItsDistance(
        ulong seed, Ground shelter, Ground enemyGround, bool expectedShelter)
    {
        const int size = 200;
        byte[] cells = Battlefield.Flat(size).Cells.ToArray();
        cells[97 * size + 71] = (byte)shelter;
        cells[100 * size + 105] = (byte)enemyGround;
        var setup = new BattleSetup(Content.Value, seed,
            new ArmySetup(0, Hanmoe, [
                new SquadSetup(ContentId.Parse("core:unit/hanmoe_infantry"), 16, FixVec2.FromInts(80, 106), Fix64.Zero),
                new SquadSetup(ContentId.Parse("core:unit/hanmoe_archer"), 16, FixVec2.FromInts(80, 94), Fix64.Zero)]),
            new ArmySetup(1, Cheonwon, [
                new SquadSetup(ContentId.Parse("core:unit/cheonwon_infantry"), 16, FixVec2.FromInts(105, 100), Fix64.Pi)]),
            [], field: Battlefield.FromCells(size, Terrain.Plain, cells));
        BattleWorld world = BattleWorld.Create(setup);
        PlanSquad[] squads = [
            new(0, world.Squads[0].Anchor, Fix64.FromInt(4), PlanGroup.Foot),
            new(1, world.Squads[1].Anchor, Fix64.FromInt(4), PlanGroup.Ranged),
        ];
        FixVec2 enemy = world.Squads[2].Anchor;
        var near = Assert.IsType<WithdrawalPlan>(BattlePlanner.PlanCoveredWithdrawal(world, squads, enemy, WithdrawalDepth.Near));
        var deep = Assert.IsType<WithdrawalPlan>(BattlePlanner.PlanCoveredWithdrawal(world, squads, enemy, WithdrawalDepth.Deep));
        Assert.Equal(FixVec2.FromInts(71, expectedShelter ? 97 : 94), Assert.Single(near.FirstWave).Target);
        Assert.Equal(expectedShelter ? 1 : 0, BattlePlanner.ShelteredWithdrawalPosts(world, near, enemy));
        Assert.Equal(FixVec2.FromInts(62, 94), Assert.Single(deep.FirstWave).Target);
        Assert.True(deep.TravelSeconds > near.TravelSeconds);

        if (shelter == Ground.Forest)
        {
            FixVec2 trees = near.FirstWave[0].Target;
            for (int i = 0; i < 100 && !world.Fires.IsBurning(trees); i++)
                world.Fires.TryIgnite(world.Field, trees, world.Random);
            Assert.True(world.Fires.IsBurning(trees));
            Assert.Null(BattlePlanner.RecheckCoveredWithdrawal(world, near, enemy));
            var rerouted = Assert.IsType<WithdrawalPlan>(BattlePlanner.PlanCoveredWithdrawal(world, squads, enemy, WithdrawalDepth.Near));
            Assert.Equal(FixVec2.FromInts(71, 94), Assert.Single(rerouted.FirstWave).Target);
            Assert.Equal(0, BattlePlanner.ShelteredWithdrawalPosts(world, rerouted, enemy));
        }
    }

    [Fact]
    public void CoverStaysInPlaceUntilTheFirstSquadReachesItsLine()
    {
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(BattleSetup.Skirmish(Content.Value, Seed, Hanmoe, Cheonwon)));
        Squad[] own = sim.World.Squads.Where(s => s.Side == 0).Take(2).ToArray();
        var queue = new OrderQueue();
        FixVec2 guardPost = own[0].Anchor;
        FixVec2 firstLine = own[1].Anchor + FixVec2.FromInts(0, 5);
        FixVec2 coverLine = guardPost + FixVec2.FromInts(0, 5);
        queue.CoverWithdrawal(
            new[] { new PlannedMove(own[0].Id, coverLine, Fix64.Zero) },
            new[] { new PlannedMove(own[1].Id, firstLine, Fix64.Zero) },
            SimClock.BattleTicks(24));
        queue.Append(own[0].Id, new[] { QueuedStep.FaceTo(Fix64.HalfPi) });

        int sequence = 0;
        for (int tick = 0; tick < SimClock.BattleTicks(23); tick++)
        {
            var commands = queue.Pump(sim.World);
            var guardMove = commands.OfType<SquadOrderCommand>().SingleOrDefault(c =>
                c.SquadId == own[0].Id && c.Order == SquadOrderKind.MoveTo);
            Assert.Equal(guardPost, own[0].Anchor);
            if (guardMove is not null)
            {
                Assert.Equal(firstLine, own[1].Anchor);
                Assert.Equal(coverLine, guardMove.TargetPosition);
                Assert.False(queue.IsWithdrawalGuard(own[0].Id));
                Assert.Equal(new[] { Fix64.Zero, Fix64.HalfPi }, queue.Waiting(own[0].Id).Select(step => step.Facing));
                return;
            }
            Assert.True(queue.IsWithdrawalGuard(own[0].Id));
            foreach (SimCommand command in commands)
            {
                sim.Submit(CommandStamp(command, sim.World.Tick, sequence++));
            }
            sim.Step();
        }
        Assert.Fail("The guard did not withdraw after the first group arrived.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AGuardLeavesOnTheSignalOrAtTheDeadlineUnlessReassigned(bool signal)
    {
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(BattleSetup.Skirmish(Content.Value, Seed, Hanmoe, Cheonwon)));
        Squad[] own = sim.World.Squads.Where(s => s.Side == 0).Take(3).ToArray();
        PlannedMove Plan(Squad squad) => new(squad.Id, squad.Anchor + FixVec2.FromInts(0, 9), Fix64.Zero);
        var queue = new OrderQueue();
        queue.CoverWithdrawal(own.Take(2).Select(Plan).ToArray(), new[] { Plan(own[2]) }, 2);
        queue.Set(own[1].Id, new[] { QueuedStep.AttackSquad(-1) });
        Assert.Equal((1, 1), queue.WithdrawalProgress);
        int sequence = 0;
        foreach (SimCommand command in queue.Pump(sim.World))
        {
            sim.Submit(CommandStamp(command, sim.World.Tick, sequence++));
        }
        sim.Step();
        if (signal)
        {
            own[0].State = SquadState.Wavering;
            Assert.Equal(1, queue.WaveringWithdrawalGuards(sim.World));
            queue.CallInGuards();
        }
        else
        {
            Assert.Empty(queue.Pump(sim.World));
            sim.Step();
        }
        SquadOrderCommand move = Assert.Single(queue.Pump(sim.World).OfType<SquadOrderCommand>());
        Assert.Equal(own[0].Id, move.SquadId);
        Assert.Equal(SquadOrderKind.MoveTo, move.Order);
        Assert.Equal(Plan(own[0]).Target, move.TargetPosition);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SteadyGuardsCanExtendCoverOnceUntilTheDeadlineOrArrival(bool firstWaveArrives)
    {
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(BattleSetup.Skirmish(Content.Value, Seed, Hanmoe, Cheonwon)));
        Squad[] own = sim.World.Squads.Where(squad => squad.Side == 0).Take(2).ToArray();
        var queue = new OrderQueue();
        int extension = SimClock.BattleTicks(OrderQueue.WithdrawalExtensionSeconds);
        int deadline = sim.World.Tick + extension + 1;
        var guard = new PlannedMove(own[0].Id, own[0].Anchor + FixVec2.FromInts(0, 5), Fix64.Zero);
        var first = new PlannedMove(own[1].Id, own[1].Anchor + FixVec2.FromInts(0, 60), Fix64.Zero);
        queue.CoverWithdrawal(new[] { guard }, new[] { first }, deadline);

        Assert.False(queue.ExtendWithdrawal(sim.World));
        int sequence = 0;
        List<SimCommand> Advance()
        {
            List<SimCommand> commands = queue.Pump(sim.World);
            foreach (SimCommand command in commands)
                sim.Submit(CommandStamp(command, sim.World.Tick, sequence++));
            sim.Step();
            return commands;
        }

        Advance();
        Assert.Equal(extension, queue.WithdrawalTicksLeft(sim.World));
        own[0].State = SquadState.Wavering;
        Assert.False(queue.ExtendWithdrawal(sim.World));
        own[0].State = SquadState.Steady;
        Assert.True(queue.ExtendWithdrawal(sim.World));
        Assert.Equal(extension * 2, queue.WithdrawalTicksLeft(sim.World));

        while (sim.World.Tick < deadline)
            Assert.DoesNotContain(Advance().OfType<SquadOrderCommand>(), order => order.SquadId == guard.Id);

        Assert.True(queue.IsWithdrawalGuard(guard.Id));
        Assert.Equal(extension, queue.WithdrawalTicksLeft(sim.World));
        Assert.False(queue.ExtendWithdrawal(sim.World));
        if (firstWaveArrives)
        {
            own[1].Anchor = first.Target;
        }
        else
        {
            while (sim.World.Tick < deadline + extension)
                Assert.DoesNotContain(Advance().OfType<SquadOrderCommand>(), order => order.SquadId == guard.Id);
        }

        var recall = Assert.Single(Advance().OfType<SquadOrderCommand>(), order => order.SquadId == guard.Id);
        Assert.Equal(SquadOrderKind.MoveTo, recall.Order);
        Assert.Equal(guard.Target, recall.TargetPosition);
        Assert.Equal(0, queue.WithdrawalTicksLeft(sim.World));
    }

    [Theory]
    [InlineData(17UL, BattleWeather.Clear, false)]
    [InlineData(64UL, BattleWeather.Rain, true)]
    [InlineData(103UL, BattleWeather.Snow, false)]
    public void StragglersCanShortenTheirRetreatWithoutReleasingTheGuard(
        ulong seed, BattleWeather weather, bool blocked)
    {
        const int size = 200;
        byte[] cells = Battlefield.Flat(size).Cells.ToArray();
        if (blocked)
            cells[100 * size + 55] = (byte)Ground.Water;
        var setup = new BattleSetup(Content.Value, seed,
            new ArmySetup(0, Hanmoe, [
                new SquadSetup(ContentId.Parse("core:unit/hanmoe_infantry"), 16, FixVec2.FromInts(83, 100), Fix64.Zero),
                new SquadSetup(ContentId.Parse("core:unit/hanmoe_archer"), 16, FixVec2.FromInts(77, 100), Fix64.Zero),
                new SquadSetup(ContentId.Parse("core:unit/hanmoe_infantry"), 16, FixVec2.FromInts(72, 111), Fix64.Zero)]),
            new ArmySetup(1, Cheonwon, [
                new SquadSetup(ContentId.Parse("core:unit/cheonwon_infantry"), 16, FixVec2.FromInts(105, 100), Fix64.Pi)]),
            [], field: Battlefield.FromCells(size, Terrain.Plain, cells), weather: weather);
        BattleWorld world = BattleWorld.Create(setup);
        Squad guard = world.Squads[0], lagging = world.Squads[1], nearby = world.Squads[2];
        FixVec2 enemy = world.Squads[3].Anchor;
        var guardMove = new PlannedMove(guard.Id, FixVec2.FromInts(74, 100), Fix64.Zero);
        var laggingMove = new PlannedMove(lagging.Id, FixVec2.FromInts(55, 100), Fix64.Zero);
        var nearbyMove = new PlannedMove(nearby.Id, FixVec2.FromInts(70, 111), Fix64.Zero);
        var queue = new OrderQueue();
        int deadline = SimClock.BattleTicks(3);
        queue.CoverWithdrawal([guardMove], [laggingMove, nearbyMove], deadline);

        var review = queue.ReviewWithdrawal(world, enemy);
        Assert.Equal(blocked ? (0, 1) : (1, 0), (review.Late, review.Blocked));
        PlannedMove shortcut = Assert.Single(review.Shorter);
        Assert.Equal(lagging.Id, shortcut.Id);
        Assert.True(shortcut.Target.X > laggingMove.Target.X);
        Assert.True(shortcut.Target.X <= guard.Anchor.X - Fix64.FromInt(4));
        Assert.True(queue.IsWithdrawalGuard(guard.Id));
        Assert.Equal(deadline, queue.WithdrawalTicksLeft(world));

        guard.State = SquadState.Wavering;
        Assert.Empty(queue.ReviewWithdrawal(world, enemy).Shorter);
        Assert.False(queue.ShortenWithdrawal(world, enemy, [lagging.Id]));
        guard.State = SquadState.Steady;
        Assert.False(queue.ShortenWithdrawal(world, enemy, [nearby.Id]));
        Assert.True(queue.ShortenWithdrawal(world, enemy, [lagging.Id]));
        Assert.Equal((2, 1), queue.WithdrawalProgress);
        Assert.Equal(deadline, queue.WithdrawalTicksLeft(world));

        var starts = queue.Pump(world).OfType<SquadOrderCommand>().Where(c => c.Order == SquadOrderKind.MoveTo).ToArray();
        Assert.Equal(shortcut.Target, Assert.Single(starts, order => order.SquadId == lagging.Id).TargetPosition);
        Assert.Equal(nearbyMove.Target, Assert.Single(starts, order => order.SquadId == nearby.Id).TargetPosition);
        Assert.DoesNotContain(starts, order => order.SquadId == guard.Id);
        Assert.Equal(0, queue.ReviewWithdrawal(world, enemy).Late);
        Assert.Equal(0, queue.ReviewWithdrawal(world, enemy).Blocked);

        nearby.Anchor = nearbyMove.Target;
        lagging.Anchor = shortcut.Target;
        var recall = Assert.Single(queue.Pump(world).OfType<SquadOrderCommand>(), order => order.SquadId == guard.Id);
        Assert.Equal(guardMove.Target, recall.TargetPosition);
        Assert.Equal((0, 0), queue.WithdrawalProgress);
    }

    [Fact]
    public void SelectedGuardsWithdrawWhileTheRestCoverTheFirstWave()
    {
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(BattleSetup.Skirmish(Content.Value, Seed, Hanmoe, Cheonwon)));
        Squad[] own = sim.World.Squads.Where(s => s.Side == 0).Take(3).ToArray();
        PlannedMove[] retreat = own.Select(squad =>
            new PlannedMove(squad.Id, squad.Anchor + FixVec2.FromInts(0, 5), Fix64.Zero)).ToArray();
        var queue = new OrderQueue();
        queue.CoverWithdrawal(retreat[..2], retreat[2..], SimClock.BattleTicks(24));

        int sequence = 0;
        List<SimCommand> Advance()
        {
            List<SimCommand> commands = queue.Pump(sim.World);
            foreach (SimCommand command in commands)
                sim.Submit(CommandStamp(command, sim.World.Tick, sequence++));
            sim.Step();
            return commands;
        }

        Advance();
        own[0].State = SquadState.Wavering;
        Assert.Equal(1, queue.CallInSelectedGuards(sim.World, new[] { own[0].Id, own[2].Id, own[0].Id }));
        Assert.Equal(0, queue.CallInSelectedGuards(sim.World, new[] { own[0].Id }));
        SquadOrderCommand early = Assert.Single(Advance().OfType<SquadOrderCommand>());
        Assert.Equal(own[0].Id, early.SquadId);
        Assert.Equal(retreat[0].Target, early.TargetPosition);
        Assert.Equal((1, 1), queue.WithdrawalProgress);
        Assert.True(queue.IsWithdrawalGuard(own[1].Id));
        Assert.Equal(retreat[2].Target, queue.Running(own[2].Id)?.Target);

        own[2].Anchor = retreat[2].Target;
        SquadOrderCommand remaining = Assert.Single(Advance().OfType<SquadOrderCommand>());
        Assert.Equal(own[1].Id, remaining.SquadId);
        Assert.Equal(retreat[1].Target, remaining.TargetPosition);
        Assert.Equal((0, 0), queue.WithdrawalProgress);
    }

    [Fact]
    public void TheLieutenantOrdersOnlyTheSquadsHandedToHim()
    {
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(BattleSetup.Skirmish(Content.Value, Seed, Hanmoe, Cheonwon)));
        List<Squad> own = sim.World.Squads.Where(s => s.Side == 0).ToList();
        var aide = new BattleAide(0, Seed);
        aide.Give(own[0].Id);
        var enemy = new BattleAi(1, playerId: 1, Seed);

        int sequence = 0;
        for (int tick = 0; tick < BattleAi.StaggerTicks + 3 * SimClock.BattleTicksPerSecond; tick++)
        {
            (GeneralInputCommand? general, List<SimCommand> orders) = aide.Think(sim.World, generalId: 0);
            Assert.Null(general);
            foreach (SimCommand order in orders)
            {
                sim.Submit(CommandStamp(order, sim.World.Tick, sequence++));
            }

            foreach (SimCommand command in enemy.Think(sim.World))
            {
                sim.Submit(command);
            }

            sim.Step();
        }

        Assert.Equal(SquadOrderKind.Attack, own[0].Order);
        Assert.All(own.Skip(1), s => Assert.Equal(SquadOrderKind.Hold, s.Order));
    }

    [Fact]
    public void ArmyDelegationKeepsTheRestOfTheArmyWhenASquadIsReclaimed()
    {
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(BattleSetup.Skirmish(Content.Value, Seed, Hanmoe, Cheonwon)));
        Squad[] own = sim.World.Squads.Where(squad => squad.Side == 0).ToArray();
        var aide = new BattleAide(0, Seed);
        aide.SetArmyControl(true);
        int manual = own[0].Id;
        aide.TakeBack(manual);

        int sequence = 0;
        for (int tick = 0; tick < BattleAi.StaggerTicks + SimClock.BattleTicksPerSecond; tick++)
        {
            foreach (SimCommand order in aide.Think(sim.World, generalId: 0).Orders)
            {
                if (order is SquadOrderCommand move)
                    Assert.Contains(own.Skip(1), squad => squad.Id == move.SquadId);
                sim.Submit(CommandStamp(order, sim.World.Tick, sequence++));
            }
            sim.Step();
        }

        Assert.Equal(SquadOrderKind.Hold, own[0].Order);
        Assert.Contains(own.Skip(1), squad => squad.Order == SquadOrderKind.Attack);
        int reinforcement = sim.World.Squads.Max(squad => squad.Id) + 1;
        Assert.True(aide.Leads(reinforcement));
        Assert.True(aide.Toggle([manual]));
        Assert.True(aide.Leads(manual));
        aide.SetArmyControl(false);
        Assert.False(aide.HasSquadOrders);
        Assert.False(aide.Leads(reinforcement));
    }

    [Fact]
    public void TheLieutenantLeadsTheGeneralOnlyWhenAsked()
    {
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(BattleSetup.Skirmish(Content.Value, Seed, Hanmoe, Cheonwon)));
        var aide = new BattleAide(0, Seed) { LeadsGeneral = true };
        Assert.NotNull(aide.Think(sim.World, generalId: 0).General);
        aide.LeadsGeneral = false;
        Assert.Null(aide.Think(sim.World, generalId: 0).General);
    }

    [Fact]
    public void HandingOverTwiceTakesTheSquadsBack()
    {
        var aide = new BattleAide(0, Seed);
        Assert.True(aide.Toggle(new[] { 2, 1 }));
        Assert.Equal(new[] { 1, 2 }, aide.Squads);
        Assert.False(aide.Toggle(new[] { 1, 2 }));
        Assert.Empty(aide.Squads);

        // A mixed pick hands over the rest rather than taking any back.
        aide.Give(1);
        Assert.True(aide.Toggle(new[] { 1, 3 }));
        Assert.Equal(new[] { 1, 3 }, aide.Squads);
    }

    [Fact]
    public void ABattleCommandedThroughTheQueueAndLieutenantReplaysExactly()
    {
        Assert.Equal(RunCommanded(), RunCommanded());
    }

    private static ulong RunCommanded()
    {
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(BattleSetup.Skirmish(Content.Value, Seed, Hanmoe, Cheonwon)));
        List<Squad> own = sim.World.Squads.Where(s => s.Side == 0).ToList();
        var aide = new BattleAide(0, Seed ^ 0xC3UL) { LeadsGeneral = true };
        aide.Give(own[^1].Id);
        var queue = new OrderQueue();
        var plan = own.Take(own.Count - 1).Select(s => new PlanSquad(s.Id, s.Anchor, BattlePlanner.FrontageOf(s.Formation, s.Alive), PlanGroup.Foot)).ToList();
        foreach (PlannedMove move in BattlePlanner.HoldLine(plan, BattlePlanner.Centre(plan), FixVec2.FromInts(sim.World.FieldSize, sim.World.FieldSize / 2), Fix64.FromInt(3)))
        {
            queue.Set(move.Id, new[] { QueuedStep.MoveTo(move.Target), QueuedStep.FaceTo(move.Facing), QueuedStep.AttackSquad(-1) });
        }

        var enemy = new BattleAi(1, playerId: 1, Seed);
        int sequence = 0;
        for (int tick = 0; tick < 1500 && !sim.World.IsOver; tick++)
        {
            foreach (SimCommand command in queue.Pump(sim.World))
            {
                sim.Submit(CommandStamp(command, sim.World.Tick, sequence++));
            }

            (GeneralInputCommand? general, List<SimCommand> orders) = aide.Think(sim.World, generalId: 0);
            foreach (SimCommand order in orders)
            {
                sim.Submit(CommandStamp(order, sim.World.Tick, sequence++));
            }

            if (general is not null)
            {
                sim.Submit(CommandStamp(general, sim.World.Tick, sequence++));
            }

            foreach (SimCommand command in enemy.Think(sim.World))
            {
                sim.Submit(command);
            }

            sim.Step();
        }

        return sim.LastHash;
    }

    private static SimCommand CommandStamp(SimCommand command, int tick, int sequence) =>
        Hanul.Shared.Protocol.CommandCodec.Restamp(command, tick, 0, sequence);
}
