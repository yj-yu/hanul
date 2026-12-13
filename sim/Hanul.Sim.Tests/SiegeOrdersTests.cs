using Hanul.Shared.Command;
using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class SiegeOrdersTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Fact]
    public void GateOrderBreaksTheGateWhileAStagedWallOrderCrossesWithoutIt()
    {
        BattleWorld gate = Arena(gateHp: 50, attacker: FixVec2.FromInts(132, 100));
        March(gate, SiegeOrders.Post(gate, SiegeSector.Gate, 7), stop: () => gate.InsideWalls(gate.Squads[0].Anchor));
        Assert.False(gate.GateStands);
        Assert.True(gate.InsideWalls(gate.Squads[0].Anchor));
        Assert.Contains(BattleReport.For(gate, 0).Stratagems, tally => tally.Kind == StratagemKind.GateBreached);

        BattleWorld alreadyOpen = Arena(gateHp: 0, attacker: FixVec2.FromInts(132, 100));
        Assert.DoesNotContain(BattleReport.For(alreadyOpen, 0).Stratagems, tally => tally.Kind == StratagemKind.GateBreached);

        BattleWorld flank = Arena(gateHp: 30000, attacker: FixVec2.FromInts(125, 83));
        SiegeEngine ladder = Assert.Single(SiegeOrders.WallEngines(flank, SiegeSector.North));
        Assert.Empty(SiegeOrders.WallEngines(flank, SiegeSector.South));
        FixVec2 staging = SiegeOrders.Staging(flank, ladder);
        int row = ladder.Dock.Y.FloorToInt();
        Assert.Equal(staging, SiegeOrders.Staging(flank, row));
        Assert.Equal(SiegeOrders.Landing(flank, ladder), SiegeOrders.Landing(flank, row));
        March(flank, staging, stop: () => flank.Squads[0].Anchor == staging);
        Assert.Equal(staging, flank.Squads[0].Anchor);
        March(flank, SiegeOrders.Landing(flank, ladder), stop: () => flank.InsideWalls(flank.Squads[0].Anchor));
        Assert.True(flank.InsideWalls(flank.Squads[0].Anchor));
        Assert.Equal(staging.Y, flank.Squads[0].Anchor.Y);
        Assert.True(flank.GateStands);
    }

    [Theory]
    [InlineData(0, false, false, true)]
    [InlineData(0, false, true, true)]
    [InlineData(0, true, false, true)]
    [InlineData(30000, false, false, false)]
    public void AssaultEntryRaceUsesOnlyVisibleMarchesAndKnownOpenings(int gateHp, bool hidden, bool detour, bool forecast)
    {
        BattleWorld world = Arena(gateHp, FixVec2.FromInts(116, 100), defender: FixVec2.FromInts(154, 108), tower: true);
        Squad attacker = world.Squads[0];
        Squad defender = world.Squads[1];
        defender.Order = SquadOrderKind.MoveTo;
        defender.TargetPosition = FixVec2.FromInts(141, 100);
        defender.Hidden = hidden;
        if (detour)
        {
            defender.PathGoal = defender.TargetPosition;
            defender.Path.Add(FixVec2.FromInts(184, 145));
            defender.Path.Add(defender.TargetPosition);
        }

        List<SiegeGuardMarch> marches = [];
        List<FixVec2> route = [];
        world.ObserveSiegeGuardMarches(marches);
        var race = SiegeOrders.ForecastAssaultRace(world, SiegeSector.Gate, attacker, marches, route);
        Assert.Equal(forecast, race.HasValue);
        if (race is { } shown)
        {
            Assert.Equal(hidden || detour ? 0 : defender.Alive, shown.VisibleDefendersAtEntry);
            Assert.Equal(detour, shown.AttackFirst);
            Assert.Equal(!hidden && !detour, shown.GuardFirst);
            Assert.Equal(!hidden, shown.GuardSeconds.HasValue);
        }

        var ladder = Assert.IsType<SiegeAssaultRace>(SiegeOrders.ForecastAssaultRace(world, SiegeSector.North, attacker, marches, route));
        Assert.Null(ladder.GuardSeconds);
        Assert.Equal(0, ladder.VisibleDefendersAtEntry);
    }

    [Theory]
    [InlineData(2, 0, BattleWeather.Clear)]
    [InlineData(4, 2, BattleWeather.Rain)]
    [InlineData(6, 4, BattleWeather.Snow)]
    public void VisibleDefendersAtEntryIncludesLaterReinforcementsThatBeatTheVanguard(
        int thickness, int bastions, BattleWeather weather)
    {
        BattleWorld world = Arena(0, FixVec2.FromInts(116, 100), defender: FixVec2.FromInts(154, 108),
            secondReserve: FixVec2.FromInts(155, 109), thirdReserve: FixVec2.FromInts(152, 110),
            thickness: thickness, bastions: bastions, weather: weather);
        Squad attacker = world.Squads[0], first = world.Squads[1], second = world.Squads[2], posted = world.Squads[3];
        int row = world.GateAssaultRow(attacker.Anchor, []);
        int interior = world.WallInsideX(row) + 2;
        first.TargetPosition = second.TargetPosition = posted.Anchor = FixVec2.FromInts(interior, row);
        first.Alive = 5;
        second.Alive = 17;
        posted.Alive = 9;
        var initial = Assert.IsType<SiegeAssaultRace>(Race([]));
        Assert.Null(initial.GuardSeconds);
        Assert.Equal(9, initial.VisibleDefendersAtEntry);

        Fix64 entry = initial.AttackSeconds;
        Fix64 ahead = entry - Fix64.FromInt(2);
        Assert.True(ahead > Fix64.Zero);
        var together = Assert.IsType<SiegeAssaultRace>(Race([new(first, ahead), new(second, entry)]));
        Assert.Equal(ahead, together.GuardSeconds);
        Assert.Equal(31, together.VisibleDefendersAtEntry);
        Assert.Equal(14, Race([new(first, ahead), new(second, entry + Fix64.FromFraction(1, 16))])?.VisibleDefendersAtEntry);
        second.Hidden = true;
        Assert.Equal(14, Race([new(first, ahead), new(second, entry)])?.VisibleDefendersAtEntry);

        posted.TargetPosition = FixVec2.FromInts(interior + 20, row);
        Assert.Equal(5, Race([new(first, ahead), new(posted, entry)])?.VisibleDefendersAtEntry);

        SiegeAssaultRace? Race(IReadOnlyList<SiegeGuardMarch> marches) =>
            SiegeOrders.ForecastAssaultRace(world, SiegeSector.Gate, attacker, marches, []);
    }

    [Fact]
    public void TheAssaultRaceAccountsForATowerThatIsStillApproachingOrDamaged()
    {
        BattleWorld world = Arena(30000, FixVec2.FromInts(130, 76), tower: true, thickness: 4);
        SiegeEngine tower = world.Engines.Single(engine => engine.Kind == SiegeEngineKind.Tower);
        int row = tower.Dock.Y.FloorToInt();
        Squad attacker = world.Squads[0];
        Squad defender = world.Squads[1];
        defender.Anchor = FixVec2.FromInts(154, row);
        defender.Order = SquadOrderKind.MoveTo;
        defender.TargetPosition = FixVec2.FromInts(world.WallInsideX(row) + 2, row);
        List<SiegeGuardMarch> marches = [];
        List<FixVec2> route = [];
        world.ObserveSiegeGuardMarches(marches);

        tower.State = SiegeEngineState.Docked;
        tower.Position = tower.Dock;
        SiegeAssaultRace ready = Assert.IsType<SiegeAssaultRace>(Race());
        tower.Hp = SiegeRules.TowerBridgeDamageThreshold;
        SiegeAssaultRace damaged = Assert.IsType<SiegeAssaultRace>(Race());
        Assert.True(damaged.AttackSeconds > ready.AttackSeconds);
        tower.State = SiegeEngineState.Moving;
        tower.Position = tower.Dock - FixVec2.FromInts(12, 0);
        var unopposedLadder = Assert.IsType<SiegeAssaultRace>(Race());
        Assert.Null(unopposedLadder.GuardSeconds);
        Assert.Equal(0, unopposedLadder.VisibleDefendersAtEntry);
        SiegeEngine ladder = world.Engines.Single(engine => engine.Kind == SiegeEngineKind.Ladder);
        ladder.Hp = 0;
        ladder.State = SiegeEngineState.Destroyed;
        Assert.Same(tower, SiegeOrders.WallEngineFor(world, SiegeSector.North, attacker));
        SiegeAssaultRace approaching = Assert.IsType<SiegeAssaultRace>(Race());
        Assert.True(approaching.AttackSeconds > damaged.AttackSeconds);
        Assert.Equal(ready.GuardSeconds, approaching.GuardSeconds);
        tower.State = SiegeEngineState.Holding;
        Assert.Null(Race());

        SiegeAssaultRace? Race() => SiegeOrders.ForecastAssaultRace(world, SiegeSector.North, attacker, marches, route);
    }

    [Theory]
    [InlineData(2, 4)]
    [InlineData(5, 2)]
    public void ObliqueGateAssaultsCrossTheirAssignedLanes(int gateHalfWidth, int thickness)
    {
        Battlefield field = Battlefield.WithWorks(Battlefield.Flat(200), BattleSetup.SiegeWallX, gateHalfWidth, thickness, towers: 2);
        BattleWorld world = Arena(gateHp: 0, attacker: FixVec2.FromInts(120, 88), secondAttacker: FixVec2.FromInts(118, 112),
            defender: FixVec2.FromInts(175, 100), field: field);
        Squad first = world.Squads[0];
        Squad second = world.Squads[1];
        var north = SiegeOrders.GateEntry(world, first, Array.Empty<int>(), depth: 7);
        var south = SiegeOrders.GateEntry(world, second, new[] { north.Row }, depth: 8);
        Assert.NotEqual(north.Row, south.Row);
        Assert.Equal(2, north.Steps.Length);
        Assert.Equal(2, south.Steps.Length);

        var queue = new OrderQueue();
        queue.Set(first.Id, north.Steps);
        queue.Set(second.Id, south.Steps);
        int? firstRow = null;
        int? secondRow = null;
        for (int tick = 0; tick < 900 && (queue.Has(first.Id) || queue.Has(second.Id)) && !world.IsOver; tick++)
        {
            world.Advance(queue.Pump(world).Select(command => command with { Tick = world.Tick }).ToArray());
            if (world.Field.At(first.Anchor) == Ground.Gate)
            {
                firstRow ??= first.Anchor.Y.FloorToInt();
                Assert.Equal(north.Row, first.Anchor.Y.FloorToInt());
            }

            if (world.Field.At(second.Anchor) == Ground.Gate)
            {
                secondRow ??= second.Anchor.Y.FloorToInt();
                Assert.Equal(south.Row, second.Anchor.Y.FloorToInt());
            }
        }

        Assert.Equal(north.Row, firstRow);
        Assert.Equal(south.Row, secondRow);
        Assert.Equal(north.Steps[^1].Target, first.Anchor);
        Assert.Equal(south.Steps[^1].Target, second.Anchor);
    }

    [Theory]
    [InlineData(0, 98)]
    [InlineData(-1, 100)]
    public void AFormationAlreadyAlignedOrInTheOpeningDoesNotBackOut(int offset, int row)
    {
        BattleWorld world = Arena(gateHp: 0, attacker: FixVec2.FromInts(BattleSetup.SiegeWallX + offset, row), thickness: 4);
        Squad squad = world.Squads[0];
        int[] assigned = offset == 0 ? new[] { row } : Array.Empty<int>();
        var entry = SiegeOrders.GateEntry(world, squad, assigned, depth: 7);
        Assert.Equal(row, entry.Row);
        Assert.True(world.InsideWalls(Assert.Single(entry.Steps).Target));
    }

    [Theory]
    [InlineData(1, BattleWeather.Clear, FormationKind.Line)]
    [InlineData(4, BattleWeather.Snow, FormationKind.Column)]
    public void CrossingEstimateMatchesTheFrontRanksMarchOverAnIntactOrDamagedBridge(int thickness, BattleWeather weather, FormationKind formation)
    {
        const int row = 76;
        FixVec2 start = FixVec2.FromInts(BattleSetup.SiegeWallX, row) + new FixVec2(Fix64.Zero, Fix64.Half);
        foreach (bool damaged in new[] { false, true })
        {
            BattleWorld world = Arena(gateHp: 30000, attacker: start, tower: true, thickness: thickness, weather: weather);
            SiegeEngine tower = Assert.Single(world.Engines, engine => engine.Kind == SiegeEngineKind.Tower);
            tower.Position = tower.Dock;
            tower.State = SiegeEngineState.Docked;
            if (damaged)
            {
                tower.Hp = SiegeRules.TowerBridgeDamageThreshold;
            }

            Squad squad = world.Squads[0];
            squad.Formation = formation;
            Fix64 seconds = SiegeOrders.EstimateTowerCrossingSeconds(world, squad, row, damaged)!.Value;
            int expectedTicks = Fix64.Ceiling(seconds * SimClock.BattleTicksPerSecond).FloorToInt();
            March(world, SiegeOrders.Landing(world, row), () => world.InsideWalls(squad.Anchor));
            Assert.True(world.InsideWalls(squad.Anchor));
            Assert.InRange(world.Tick, expectedTicks, expectedTicks + 1);
        }
    }

    [Fact]
    public void GeometryReportsTheOriginalGateWidthAndTheOnlyPostern()
    {
        BattleWorld world = Arena(gateHp: 0, attacker: FixVec2.FromInts(125, 83), thickness: 3, bastions: 1);
        int postern = Assert.Single(world.PosternRows);
        Assert.False(world.GateStands);
        Assert.Equal(8, SiegeOrders.GateWidth(world));
        Assert.Equal(postern, SiegeOrders.PosternIn(world, SiegeSector.North));
        Assert.Null(SiegeOrders.PosternIn(world, SiegeSector.South));
        Assert.Null(SiegeOrders.PosternIn(world, SiegeSector.Gate));
    }

    [Fact]
    public void DefenseReportsVisibleMenAndCanCounterOnlyAnAccessibleThreat()
    {
        BattleWorld world = Arena(gateHp: 1000, attacker: FixVec2.FromInts(126, 88));
        Squad foe = world.Squads[0];
        SiegePressure north = SiegeOrders.Inspect(world)[(int)SiegeSector.North];
        Assert.True(north.Critical);
        Assert.Equal(foe.Alive, north.Attackers);
        Assert.Equal(0, north.Intruders);
        Assert.False(SiegeOrders.ThreatIn(world, foe, SiegeSector.North));
        FixVec2 reinforce = SiegeOrders.ReinforcementPost(world, SiegeSector.North, 5);
        Assert.True(world.InsideWalls(reinforce));
        Assert.Equal(foe.Anchor.Y, reinforce.Y);
        Assert.Equal(1, SiegeOrders.Reserves(world).First().Id);

        foe.Anchor = FixVec2.FromInts(140, 88);
        Assert.True(SiegeOrders.ThreatIn(world, foe, SiegeSector.North));
        Assert.Equal(foe.Alive, SiegeOrders.Inspect(world)[(int)SiegeSector.North].Intruders);
        foe.Hidden = true;
        Assert.False(SiegeOrders.ThreatIn(world, foe, SiegeSector.North));
        Assert.Equal(0, SiegeOrders.Inspect(world)[(int)SiegeSector.North].Attackers);

        BattleWorld opened = Arena(gateHp: 0, attacker: FixVec2.FromInts(126, 100));
        Assert.True(SiegeOrders.ThreatIn(opened, opened.Squads[0], SiegeSector.Gate));
        Assert.False(SiegeOrders.ThreatIn(opened, opened.Squads[0], SiegeSector.South));
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(4, 2)]
    public void AutomaticReliefRespondsToTheSelectedFlank(int thickness, int bastions)
    {
        BattleWorld world = Arena(gateHp: 1000, attacker: FixVec2.FromInts(110, 100), defender: FixVec2.FromInts(148, 86),
            thickness: thickness, bastions: bastions, secondReserve: FixVec2.FromInts(160, 117));
        Squad northReserve = world.Squads[1];
        Squad southReserve = world.Squads[3];
        FixVec2 north = SiegeOrders.ReinforcementPost(world, SiegeSector.North, depth: 5);
        FixVec2 south = SiegeOrders.ReinforcementPost(world, SiegeSector.South, depth: 5);
        Assert.Same(southReserve, SiegeOrders.Reserves(world).First());
        Assert.Same(northReserve, SiegeOrders.ReservesFor(world, north, counter: false).First());
        Assert.Same(southReserve, SiegeOrders.ReservesFor(world, south, counter: false).First());

        northReserve.Anchor = north;
        Assert.Same(southReserve, SiegeOrders.ReservesFor(world, north, counter: false).First());
        Assert.Same(northReserve, SiegeOrders.ReservesFor(world, north, counter: true).First());

        world.Squads[0].Anchor = north + FixVec2.FromInts(3, 0);
        Assert.DoesNotContain(northReserve, SiegeOrders.ReservesFor(world, north, counter: true));
    }

    [Theory]
    [InlineData(Terrain.Plain, BattleWeather.Clear, 2, 0)]
    [InlineData(Terrain.Hills, BattleWeather.Fog, 4, 4)]
    [InlineData(Terrain.River, BattleWeather.Rain, 2, 4)]
    public void ThePriorityUsesVisibleIntrudersAndGuardsCloseEnoughToHoldTheBreach(
        Terrain terrain, BattleWeather weather, int thickness, int towers)
    {
        Battlefield field = Battlefield.WithWorks(Battlefield.Generate(181, terrain), BattleSetup.SiegeWallX,
            4, thickness, towers, wetApproach: true, ridgeCurtain: true);
        BattleWorld world = Arena(gateHp: 1000, attacker: FixVec2.FromInts(146, 76),
            secondAttacker: FixVec2.FromInts(130, 127), defender: FixVec2.FromInts(150, 30),
            secondReserve: FixVec2.FromInts(145, 127), field: field, weather: weather);

        SiegePressure[] pressure = SiegeOrders.Inspect(world);
        SiegePressure north = pressure[(int)SiegeSector.North];
        SiegePressure south = pressure[(int)SiegeSector.South];
        Assert.Equal(18, north.Intruders);
        Assert.Equal(0, north.Defenders);
        Assert.Equal(24, south.Defenders);
        Assert.True(north.Urgency > south.Urgency);

        world.Squads[0].Hidden = true;
        world.Squads[1].Anchor = FixVec2.FromInts(145, 127);
        pressure = SiegeOrders.Inspect(world);
        Assert.Equal(0, pressure[(int)SiegeSector.North].Urgency);
        Assert.True(pressure[(int)SiegeSector.South].Urgency > 0);
    }

    [Theory]
    [InlineData(Terrain.Plain, 2, 0)]
    [InlineData(Terrain.Hills, 4, 4)]
    [InlineData(Terrain.River, 2, 4)]
    public void MovingAReserveShowsTheTroopsLeftBehindAtTheWall(Terrain terrain, int thickness, int bastions)
    {
        Battlefield field = Battlefield.WithWorks(Battlefield.Generate(181, terrain), BattleSetup.SiegeWallX, 4, thickness, bastions);
        BattleWorld world = Arena(gateHp: 1000, attacker: FixVec2.FromInts(146, 76),
            defender: FixVec2.FromInts(150, 76), secondReserve: FixVec2.FromInts(148, 128), field: field);
        Squad guard = world.Squads.First(squad => squad.Side == 1);
        Squad replacement = world.Squads.Last(squad => squad.Side == 1);
        FixVec2 south = SiegeOrders.ReinforcementPost(world, SiegeSector.South, 5);
        FixVec2 rear = FixVec2.FromInts(174, 76);
        SiegePressure[] pressure = SiegeOrders.Inspect(world);
        Assert.Equal(18, pressure[(int)SiegeSector.North].Attackers);
        Assert.Equal(30, pressure[(int)SiegeSector.North].Defenders);
        var expected = new SiegeReliefRisk(SiegeSector.North, 0, 18);
        Assert.Equal(expected, SiegeOrders.ReserveDepartureRisk(world, guard, south, pressure));
        Assert.Equal(expected, SiegeOrders.ReserveDepartureRisk(world, guard, rear, pressure));
        Assert.Null(SiegeOrders.ReserveDepartureRisk(world, guard, guard.Anchor + FixVec2.FromInts(1, 0), pressure));

        replacement.Anchor = FixVec2.FromInts(149, 78);
        Assert.Null(SiegeOrders.ReserveDepartureRisk(world, guard, south, SiegeOrders.Inspect(world)));

        replacement.Anchor = FixVec2.FromInts(148, 128);
        world.Squads[0].Hidden = true;
        Assert.Null(SiegeOrders.ReserveDepartureRisk(world, guard, south, SiegeOrders.Inspect(world)));
    }


    [Theory]
    [InlineData(0, 8, 8, SiegeReliefTiming.BeforeOpening)]
    [InlineData(4, 8, 12, SiegeReliefTiming.NearOpening)]
    [InlineData(7, 8, 15, SiegeReliefTiming.AfterOpening)]
    [InlineData(-1, 8, -1, SiegeReliefTiming.Unknown)]
    [InlineData(4, -1, -1, SiegeReliefTiming.Unknown)]
    public void HandoffArrivalCountsTheWaitBeforeTheMarch(int wait, int march, int expected, SiegeReliefTiming timing)
    {
        var breach = new SiegeOpening(SiegeOpeningKind.GateBreach, 12 * SimClock.BattleTicksPerSecond);
        int arrival = SiegeOrders.ReliefHandoffArrival(wait, march);
        Assert.Equal(expected, arrival);
        Assert.Equal(timing, breach.Compare(arrival));
    }

    [Theory]
    [InlineData(Terrain.Plain, 2, 0)]
    [InlineData(Terrain.Hills, 4, 4)]
    [InlineData(Terrain.River, 2, 4)]
    public void AReliefTransferNeedsEnoughIncomingTroopsAtTheRightPartOfTheWall(Terrain terrain, int thickness, int bastions)
    {
        Battlefield field = Battlefield.WithWorks(Battlefield.Generate(181, terrain), BattleSetup.SiegeWallX, 4, thickness, bastions);
        BattleWorld world = Arena(gateHp: 1000, attacker: FixVec2.FromInts(146, 76),
            defender: FixVec2.FromInts(150, 76), secondReserve: FixVec2.FromInts(173, 83), field: field);
        Squad guard = world.Squads.First(squad => squad.Side == 1);
        Squad replacement = world.Squads.Last(squad => squad.Side == 1);
        FixVec2 source = SiegeOrders.ReinforcementPost(world, SiegeSector.North, 6);
        FixVec2 target = SiegeOrders.ReinforcementPost(world, SiegeSector.South, 5);
        SiegeReliefRisk? Risk() => SiegeOrders.ReserveDepartureRisk(world, guard, target, SiegeOrders.Inspect(world));

        var risk = Assert.IsType<SiegeReliefRisk>(Risk());
        Assert.True(SiegeOrders.CanHoldReliefPost(world, SiegeSector.North, source));
        Assert.False(SiegeOrders.CanHoldReliefPost(world, SiegeSector.North, target));
        Assert.True(SiegeOrders.CanCoverReserveTransfer(world, risk, replacement, source));
        Assert.True(SiegeOrders.CanFinishReserveTransfer(world, risk, replacement, source));
        Assert.False(SiegeOrders.CanCoverReserveTransfer(world, risk, replacement, target));
        Assert.False(SiegeOrders.CanCoverReserveTransfer(world, risk with { Attackers = replacement.Alive + 1 }, replacement, source));
        replacement.State = SquadState.Wavering;
        Assert.False(SiegeOrders.CanCoverReserveTransfer(world, risk, replacement, source));
        Assert.False(SiegeOrders.CanFinishReserveTransfer(world, risk, replacement, source));
        replacement.State = SquadState.Steady;
        Assert.NotNull(Risk());

        replacement.Anchor = source;
        Assert.Null(Risk());
        Assert.Equal(risk, SiegeOrders.ReserveDepartureRisk(world, guard, target, SiegeOrders.Inspect(world), [(replacement, target)]));
        Assert.False(SiegeOrders.CanCoverReserveTransfer(world, risk, replacement, source));
        Assert.False(SiegeOrders.CanFinishReserveTransfer(world, risk, replacement, source));
        Assert.True(SiegeOrders.CanFinishReserveTransfer(world, risk with { DefendersLeft = replacement.Alive }, replacement, source));
        replacement.State = SquadState.Routing;
        Assert.NotNull(Risk());
    }

    [Theory]
    [InlineData(Terrain.Plain, 2, 0)]
    [InlineData(Terrain.Hills, 4, 4)]
    [InlineData(Terrain.River, 2, 4)]
    public void APostedGuardCanLeaveWhenOtherSteadyFormationsHoldTheWall(Terrain terrain, int thickness, int bastions)
    {
        Battlefield field = Battlefield.WithWorks(Battlefield.Generate(181, terrain), BattleSetup.SiegeWallX, 4, thickness, bastions);
        BattleWorld world = Arena(1000, FixVec2.FromInts(146, 76), secondReserve: FixVec2.FromInts(173, 83), field: field);
        Squad[] defenders = world.Squads.Where(squad => squad.Side == 1).ToArray();
        Squad guard = defenders[0], helping = defenders[1], replacement = defenders[2];
        const SiegeSector sector = SiegeSector.North;
        FixVec2 post = SiegeOrders.ReinforcementPost(world, sector, 5);
        guard.Anchor = helping.Anchor = replacement.Anchor = post;
        helping.Alive = 12;
        replacement.Alive = 6;
        var pressure = SiegeOrders.Inspect(world)[(int)sector];
        Assert.Equal(18, pressure.Attackers);

        SiegeReliefRisk? Check(int leaving = -1) =>
            SiegeOrders.HandoffDepartureRisk(world, guard, sector, pressure, squad => squad.Id != leaving);

        Assert.Null(Check());
        Assert.Equal(6, Check(helping.Id)?.DefendersLeft);
        helping.Anchor = SiegeOrders.ReinforcementPost(world, SiegeSector.South, 5);
        Assert.Equal(6, Check()?.DefendersLeft);
        helping.Anchor = post;
        replacement.State = SquadState.Wavering;
        Assert.Equal(12, Check()?.DefendersLeft);
        FixVec2 destination = SiegeOrders.ReinforcementPost(world, SiegeSector.South, 5);
        SiegePressure[] current = SiegeOrders.Inspect(world);
        Assert.Null(SiegeOrders.ReserveDepartureRisk(world, guard, destination, current));
        Assert.Equal(Check(), SiegeOrders.ReserveDepartureRisk(world, guard, destination, current, staying: _ => true));
        Assert.Equal(0, SiegeOrders.ReserveDepartureRisk(world, guard, destination, current,
            staying: squad => squad.Id != helping.Id)?.DefendersLeft);
        Assert.Null(SiegeOrders.ReserveDepartureRisk(world, guard, post, current, staying: _ => false));
        helping.Alive = 18;
        Assert.Null(Check());
    }

    [Theory]
    [InlineData(2, 0, BattleWeather.Clear)]
    [InlineData(3, 2, BattleWeather.Rain)]
    [InlineData(5, 4, BattleWeather.Snow)]
    public void ANewHandoffUsesAFreeReserveWithoutStrippingTheOtherThreatenedFront(
        int thickness, int bastions, BattleWeather weather)
    {
        BattleWorld world = Arena(gateHp: 0, attacker: FixVec2.FromInts(146, 76),
            secondAttacker: FixVec2.FromInts(133, 100), defender: FixVec2.FromInts(151, 76),
            secondReserve: FixVec2.FromInts(156, 100), thirdReserve: FixVec2.FromInts(182, 82),
            thickness: thickness, bastions: bastions, weather: weather);
        Squad[] garrison = world.Squads.Where(squad => squad.Side == 1).ToArray();
        Squad guard = garrison[0];
        garrison[1].Anchor = FixVec2.FromInts(190, 110);
        Squad gateGuard = garrison[2];
        Squad spare = garrison[3];
        FixVec2 destination = SiegeOrders.ReinforcementPost(world, SiegeSector.South, 5);
        SiegePressure[] pressure = SiegeOrders.Inspect(world);
        SiegeReliefRisk risk = Assert.IsType<SiegeReliefRisk>(SiegeOrders.ReserveDepartureRisk(world, guard, destination, pressure));
        Assert.Equal(SiegeSector.North, risk.Sector);
        FixVec2 post = SiegeOrders.ReinforcementPost(world, risk.Sector, 5);
        Assert.Equal(SiegeSector.Gate, SiegeOrders.ReserveDepartureRisk(world, gateGuard, post, pressure)?.Sector);

        SiegeReliefDispatch dispatch = Assert.IsType<SiegeReliefDispatch>(SiegeOrders.PlanReliefReplacement(world, risk, pressure,
            squad => squad.Id != guard.Id, []));
        Assert.Same(spare, dispatch.Squad);
        Assert.Equal(post, dispatch.Post);
        Assert.True(dispatch.Seconds > 0);
        Assert.Null(SiegeOrders.PlanReliefReplacement(world, risk, pressure, squad => squad.Id == gateGuard.Id, []));
        spare.State = SquadState.Wavering;
        Assert.Null(SiegeOrders.PlanReliefReplacement(world, risk, pressure, squad => squad.Id != guard.Id, []));

        world.Squads[1].Hidden = true;
        SiegeReliefDispatch released = Assert.IsType<SiegeReliefDispatch>(SiegeOrders.PlanReliefReplacement(world, risk,
            SiegeOrders.Inspect(world), squad => squad.Id == gateGuard.Id, []));
        Assert.Same(gateGuard, released.Squad);
        Assert.All(world.Squads.Where(squad => squad.Side == 1), squad => Assert.Equal(SquadOrderKind.Hold, squad.Order));
    }

    [Theory]
    [InlineData(2, 0, BattleWeather.Clear)]
    [InlineData(3, 2, BattleWeather.Rain)]
    [InlineData(5, 4, BattleWeather.Snow)]
    public void CrossingReservesCanSwapMarchesWithoutLeavingAThreatenedWallUncovered(int thickness, int bastions, BattleWeather weather)
    {
        BattleWorld world = Arena(1000, FixVec2.FromInts(133, 75), secondAttacker: FixVec2.FromInts(133, 125),
            secondReserve: FixVec2.FromInts(182, 75), thickness: thickness, bastions: bastions, weather: weather);
        Squad[] defenders = world.Squads.Where(squad => squad.Side == 1).ToArray();
        Squad northbound = defenders[0], southbound = defenders[2];
        defenders[1].Anchor = FixVec2.FromInts(185, 100);
        FixVec2 north = SiegeOrders.ReinforcementPost(world, SiegeSector.North, 5);
        FixVec2 south = SiegeOrders.ReinforcementPost(world, SiegeSector.South, 5);
        northbound.Anchor = FixVec2.FromInts(182, south.Y.FloorToInt());
        southbound.Anchor = FixVec2.FromInts(182, north.Y.FloorToInt());
        world.Advance([Move(northbound, north), Move(southbound, south)]);
        Assert.Equal(SquadOrderKind.MoveTo, northbound.Order);
        Assert.Equal(SquadOrderKind.MoveTo, southbound.Order);
        SiegeReliefDispatch originalNorth = new(northbound, SiegeSector.North, north, Seconds(northbound, north));
        SiegeReliefDispatch originalSouth = new(southbound, SiegeSector.South, south, Seconds(southbound, south));
        SiegePressure[] pressure = SiegeOrders.Inspect(world);
        // Keep the deadline separate from troop pressure so the two forecasts can be exercised independently.
        var openings = new SiegeOpening?[3];
        openings[(int)SiegeSector.South] = new(SiegeOpeningKind.TowerDocking, SimClock.BattleTicks(10));

        var commitments = new Dictionary<int, SiegeReliefCommitment>
        {
            [southbound.Id] = new(southbound, south, originalSouth.Seconds, Marching: true, ReinforcesWall: true)
        };
        SiegeReliefExchange? Exchange(SiegeReliefDispatch fromNorth)
        {
            commitments[northbound.Id] = new(northbound, north, fromNorth.Seconds, Marching: true, ReinforcesWall: true);
            return SiegeOrders.PlanReliefExchange(world, fromNorth, SiegeSector.South, [originalSouth], pressure, openings,
                [(northbound, north), (southbound, south)], commitments);
        }

        SiegeReliefExchange plan = Assert.IsType<SiegeReliefExchange>(Exchange(originalNorth));
        Assert.Equal((northbound, south, originalSouth.Seconds),
            (plan.ToSelectedWall.Squad, plan.ToSelectedWall.Post, plan.SelectedWallBefore));
        Assert.Equal((southbound, north, originalNorth.Seconds),
            (plan.ToOriginalWall.Squad, plan.ToOriginalWall.Post, plan.OriginalWallBefore));
        Assert.True(plan.ToSelectedWall.Seconds <= originalSouth.Seconds - 2);
        Assert.True(plan.ToOriginalWall.Seconds < originalNorth.Seconds);
        Assert.Equal(north, northbound.PathGoal);
        Assert.Equal(south, southbound.PathGoal);

        openings[(int)SiegeSector.North] = new(SiegeOpeningKind.TowerDocking, SimClock.BattleTicks(1));
        Assert.Null(Exchange(originalNorth with { Seconds = 1 }));
        southbound.State = SquadState.Wavering;
        Assert.Null(Exchange(originalNorth));
        southbound.State = SquadState.Steady;
        SiegePressure southPressure = pressure[(int)SiegeSector.South];
        pressure[(int)SiegeSector.South] = southPressure with { Attackers = 20, Defenders = 0 };
        int troops = northbound.Alive;
        northbound.Alive = 5;
        Assert.Null(Exchange(originalNorth));
        Squad third = defenders[1];
        third.Alive = 15;
        commitments[third.Id] = new(third, south, 2, Marching: true, ReinforcesWall: true);
        SiegeReliefExchange supported = Assert.IsType<SiegeReliefExchange>(Exchange(originalNorth));
        Assert.Equal(0, supported.SelectedCoverage.After.RemainingShortfall);
        Assert.Equal(Math.Max(2, supported.ToSelectedWall.Seconds), supported.SelectedCoverage.After.CoveredSeconds);
        Assert.True(supported.SelectedCoverage.After.CoveredSeconds < supported.SelectedCoverage.Before.CoveredSeconds);
        third.Alive = 20;
        Assert.Null(Exchange(originalNorth)); // The third squad covers the breach alone sooner than either swapped squad.
        commitments.Remove(third.Id);
        northbound.Alive = troops;
        pressure[(int)SiegeSector.South] = southPressure;

        world.Advance([Move(plan.ToSelectedWall.Squad, plan.ToSelectedWall.Post), Move(plan.ToOriginalWall.Squad, plan.ToOriginalWall.Post)]);
        Assert.Equal(south, northbound.PathGoal);
        Assert.Equal(north, southbound.PathGoal);

        SimCommand Move(Squad squad, FixVec2 post) =>
            OrderQueue.ToCommand(squad.Id, QueuedStep.MoveTo(post)) with { Tick = world.Tick, PlayerId = 1, Sequence = squad.Id };

        int Seconds(Squad squad, FixVec2 post) =>
            Fix64.Ceiling(world.SiegeReinforcementTravelSeconds(squad, post, followCurrentPath: true)).FloorToInt();
    }

    [Theory]
    [InlineData(BattleWeather.Clear)]
    [InlineData(BattleWeather.Rain)]
    [InlineData(BattleWeather.Snow)]
    public void TheReliefCountdownFollowsTheRemainingDetourAndIgnoresAnOldRoute(BattleWeather weather)
    {
        BattleWorld world = Arena(gateHp: 1000, attacker: FixVec2.FromInts(110, 100),
            defender: FixVec2.FromInts(165, 104), weather: weather);
        Squad reserve = world.Squads[1];
        FixVec2 post = FixVec2.FromInts(143, 109);
        reserve.Order = SquadOrderKind.MoveTo;
        reserve.PathGoal = post;
        reserve.Path.Add(FixVec2.FromInts(165, 126));
        reserve.Path.Add(FixVec2.FromInts(143, 126));

        Fix64 direct = world.SiegeReinforcementTravelSeconds(reserve, post);
        Fix64 onRoute = world.SiegeReinforcementTravelSeconds(reserve, post, followCurrentPath: true);
        Assert.True(onRoute > direct);

        reserve.Anchor = reserve.Path[1];
        reserve.PathIndex = 2;
        Assert.Equal(world.SiegeReinforcementTravelSeconds(reserve, post),
            world.SiegeReinforcementTravelSeconds(reserve, post, followCurrentPath: true));

        FixVec2 otherPost = FixVec2.FromInts(143, 86);
        reserve.PathIndex = 0;
        Assert.Equal(world.SiegeReinforcementTravelSeconds(reserve, otherPost),
            world.SiegeReinforcementTravelSeconds(reserve, otherPost, followCurrentPath: true));
    }

    [Theory]
    [InlineData(Terrain.Plain, BattleWeather.Clear, 2, 0, 181)]
    [InlineData(Terrain.Plain, BattleWeather.Clear, 2, 0, 183)]
    [InlineData(Terrain.Hills, BattleWeather.Fog, 4, 4, 181)]
    [InlineData(Terrain.Hills, BattleWeather.Fog, 4, 4, 183)]
    [InlineData(Terrain.River, BattleWeather.Rain, 2, 4, 181)]
    [InlineData(Terrain.River, BattleWeather.Rain, 2, 4, 183)]
    public void ReliefCountdownTracksTheMarchBetweenOppositeWalls(
        Terrain terrain, BattleWeather weather, int thickness, int towers, int seed)
    {
        Battlefield field = Battlefield.WithWorks(Battlefield.Generate((ulong)seed, terrain), BattleSetup.SiegeWallX,
            4, thickness, towers, wetApproach: true, ridgeCurtain: true);
        BattleWorld world = Arena(gateHp: 1000, attacker: FixVec2.FromInts(80, 127),
            defender: FixVec2.FromInts(152, 125), field: field, weather: weather);
        Squad reserve = world.Squads[1];
        FixVec2 post = SiegeOrders.ReinforcementPost(world, SiegeSector.North, 5);
        SimCommand order = OrderQueue.ToCommand(reserve.Id, QueuedStep.MoveTo(post));
        world.Advance(new[] { order with { Tick = world.Tick, PlayerId = 1 } });
        int observedAt = world.Tick;
        Fix64 predicted = world.SiegeReinforcementTravelSeconds(reserve, post, followCurrentPath: true);
        int limit = world.Tick + SimClock.BattleTicks(120);
        while (reserve.Order == SquadOrderKind.MoveTo && world.Tick < limit)
        {
            world.Advance(Array.Empty<SimCommand>());
        }

        Assert.Equal(post, reserve.Anchor);
        Fix64 actual = Fix64.FromFraction(world.Tick - observedAt, SimClock.BattleTicksPerSecond);
        Fix64 tolerance = Fix64.Max(Fix64.FromInt(2), actual * Fix64.FromFraction(1, 5));
        Assert.True(Fix64.Abs(actual - predicted) <= tolerance,
            $"{terrain}, seed {seed}: predicted {predicted}s, actual {actual}s, tolerance {tolerance}s.");
    }

    [Fact]
    public void ALongerRoadCanBringReliefBeforeAShorterMarshMarch()
    {
        const int size = 200;
        byte[] cells = Battlefield.WithWall(Battlefield.Flat(size), BattleSetup.SiegeWallX).Cells.ToArray();
        for (int x = 142; x <= 151; x++)
        {
            cells[83 * size + x] = (byte)Ground.Marsh;
        }

        for (int y = 83; y <= 96; y++)
        {
            cells[y * size + 142] = (byte)Ground.Road;
        }

        Battlefield terrain = Battlefield.FromCells(size, Terrain.Plain, cells);
        BattleWorld world = Arena(gateHp: 1000, attacker: FixVec2.FromInts(110, 100), defender: FixVec2.FromInts(151, 83),
            secondReserve: FixVec2.FromInts(142, 96), field: terrain);
        FixVec2 north = SiegeOrders.ReinforcementPost(world, SiegeSector.North, depth: 5);
        Assert.True(FixVec2.DistanceSquared(world.Squads[1].Anchor, north) < FixVec2.DistanceSquared(world.Squads[3].Anchor, north));
        Assert.Same(world.Squads[3], SiegeOrders.ReservesFor(world, north, counter: false).First());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReserveRankingFollowsARouteAroundCliffsAndSkipsIsolatedSquads(bool sealedRoute)
    {
        const int size = 200;
        byte[] cells = Battlefield.WithWall(Battlefield.Flat(size), BattleSetup.SiegeWallX).Cells.ToArray();
        for (int y = sealedRoute ? 0 : 78; y < (sealedRoute ? size : 89); y++)
        {
            for (int x = 149; x <= 154; x++)
                cells[y * size + x] = (byte)Ground.Cliff;
        }

        BattleWorld world = Arena(gateHp: 1000, attacker: FixVec2.FromInts(110, 100),
            defender: FixVec2.FromInts(158, 83), secondReserve: FixVec2.FromInts(143, 94),
            field: Battlefield.FromCells(size, Terrain.Plain, cells));
        FixVec2 post = SiegeOrders.ReinforcementPost(world, SiegeSector.North, 5);
        Squad otherSide = world.Squads[1];
        Assert.Equal(Fix64.MaxValue, world.SiegeReinforcementTravelSeconds(otherSide, post));
        Squad[] ranked = SiegeOrders.ReservesFor(world, post, counter: false).ToArray();
        Assert.Same(world.Squads[3], ranked[0]);
        Assert.Equal(!sealedRoute, ranked.Contains(otherSide));
    }

    [Theory]
    [InlineData(false, 3)]
    [InlineData(true, 1)]
    public void AnAutomaticCounterattackPicksTheReserveThatCanReachTheEnemyFirst(bool marsh, int expected)
    {
        const int size = 200;
        Battlefield wall = Battlefield.WithWorks(Battlefield.Flat(size), BattleSetup.SiegeWallX, 4, 2, 0);
        byte[] cells = wall.Cells.ToArray();
        if (marsh)
        {
            for (int x = 155; x < 165; x++)
            {
                cells[100 * size + x] = (byte)Ground.Marsh;
            }
        }

        BattleWorld world = Arena(gateHp: 0, attacker: FixVec2.FromInts(155, 100),
            defender: FixVec2.FromInts(142, 100), secondReserve: FixVec2.FromInts(165, 100),
            field: Battlefield.FromCells(size, Terrain.Plain, cells));
        FixVec2 post = SiegeOrders.ReinforcementPost(world, SiegeSector.Gate, depth: 5);
        Squad[] available = SiegeOrders.ReservesFor(world, post, counter: true).ToArray();
        Assert.Equal(1, available[0].Id);
        Assert.Equal(2, available.Length);

        var plan = SiegeCounterattack.FirstReserve(world, available, SiegeSector.Gate, post);
        Assert.Equal(expected, plan!.Value.Reserve.Id);
        Assert.Same(world.Squads[0], plan.Value.Enemy);

        world.Squads[0].Hidden = true;
        Assert.Null(SiegeCounterattack.FirstReserve(world, available, SiegeSector.Gate, post));
    }

    [Theory]
    [InlineData(2, 0, false)]
    [InlineData(4, 2, false)]
    [InlineData(4, 2, true)]
    public void CounterattackTimeStartsWhenTheReserveReachesTheEnemy(int thickness, int bastions, bool breached)
    {
        BattleWorld world = Arena(gateHp: breached ? 0 : 1000,
            attacker: FixVec2.FromInts(breached ? 128 : 144, 100), defender: FixVec2.FromInts(breached ? 155 : 166, 100),
            thickness: thickness, bastions: bastions);
        Squad enemy = world.Squads[0];
        Squad reserve = world.Squads[1];
        FixVec2 post = SiegeOrders.ReinforcementPost(world, SiegeSector.Gate, depth: 5);
        SiegeCounterattack original = SiegeCounterattack.Start(world.Tick);
        SiegeCounterattack order = original;
        SimCommand attack = OrderQueue.ToCommand(reserve.Id, QueuedStep.AttackSquad(enemy.Id)) with { Tick = world.Tick, PlayerId = 1 };
        world.Advance(new[] { attack });

        while (!order.InContact && world.Tick <= original.Until)
        {
            order = Assert.IsType<SiegeCounterattack>(order.Advance(world, reserve, enemy, SiegeSector.Gate, post));
            if (!order.InContact)
            {
                world.Advance(Array.Empty<SimCommand>());
            }
        }

        Assert.True(order.InContact);
        Assert.True(world.Tick > 10 * SimClock.BattleTicksPerSecond);
        Assert.Equal(world.Tick + 10 * SimClock.BattleTicksPerSecond, order.Until);
        Assert.Equal(order, order.Advance(world, reserve, enemy, SiegeSector.Gate, post));
    }

    [Fact]
    public void CounterattackEndsIfTheApproachExpiresOrTheEnemyDrawsItAway()
    {
        BattleWorld world = Arena(gateHp: 0, attacker: FixVec2.FromInts(125, 100));
        Squad enemy = world.Squads[0];
        Squad reserve = world.Squads[1];
        FixVec2 post = SiegeOrders.ReinforcementPost(world, SiegeSector.Gate, depth: 5);
        SiegeCounterattack order = SiegeCounterattack.Start(world.Tick);
        Assert.True(SiegeCounterattack.CanTarget(world, enemy, SiegeSector.Gate, post));
        Assert.Null((order with { Until = world.Tick }).Advance(world, reserve, enemy, SiegeSector.Gate, post));

        enemy.Order = SquadOrderKind.Retreat;
        Assert.Null(order.Advance(world, reserve, enemy, SiegeSector.Gate, post));

        enemy.Order = SquadOrderKind.Hold;
        enemy.Anchor = FixVec2.FromInts(178, 100);
        Assert.True(SiegeOrders.ThreatIn(world, enemy, SiegeSector.Gate));
        Assert.False(SiegeCounterattack.CanTarget(world, enemy, SiegeSector.Gate, post));
        Assert.Null(order.Advance(world, reserve, enemy, SiegeSector.Gate, post));
    }

    [Fact]
    public void GateReportSeparatesAnApproachingOrWorkingRamFromABreach()
    {
        BattleWorld world = Arena(gateHp: 30000, attacker: FixVec2.FromInts(95, 100), ram: true);
        SiegeEngine ram = world.Engines[0];
        SiegePressure Gate() => SiegeOrders.Inspect(world)[(int)SiegeSector.Gate];
        Assert.Null(Gate().ThreateningEngine);

        ram.Position = ram.Dock - FixVec2.FromInts(8, 0);
        Assert.Same(ram, Gate().ThreateningEngine);
        Assert.False(Gate().Open);

        ram.Position = ram.Dock;
        ram.State = SiegeEngineState.Docked;
        Assert.Same(ram, Gate().ThreateningEngine);
        Assert.True(Gate().Critical);
        Assert.False(Gate().Open);

        ram.State = SiegeEngineState.Holding;
        Assert.Null(Gate().ThreateningEngine);
        Assert.False(Gate().Critical);

        BattleWorld contested = Arena(gateHp: 30000, attacker: FixVec2.FromInts(95, 100), ram: true,
            defender: ram.Dock);
        SiegeEngine stopped = contested.Engines[0];
        stopped.Position = stopped.Dock;
        stopped.State = SiegeEngineState.Docked;
        Assert.True(contested.IsEngineContested(stopped));
        SiegePressure held = SiegeOrders.Inspect(contested)[(int)SiegeSector.Gate];
        Assert.Null(held.ThreateningEngine);
        Assert.False(held.Open);
        Assert.False(held.Critical);
    }

    [Theory]
    [InlineData(2, 0, BattleWeather.Clear)]
    [InlineData(4, 2, BattleWeather.Rain)]
    [InlineData(6, 4, BattleWeather.Snow)]
    public void ReliefTimingUsesRealRamImpactsAndTowerDockingOnDifferentWalls(int thickness, int bastions, BattleWeather weather)
    {
        BattleWorld world = Arena(gateHp: 1200, attacker: FixVec2.FromInts(95, 80), ram: true, tower: true,
            thickness: thickness, bastions: bastions, weather: weather);
        SiegeEngine ram = world.Engines.Single(engine => engine.Kind == SiegeEngineKind.Ram);
        SiegeEngine tower = world.Engines.Single(engine => engine.Kind == SiegeEngineKind.Tower);
        ram.Position = ram.Dock;
        ram.State = SiegeEngineState.Docked;
        int row = world.GateCentre.Y.FloorToInt() + 16;
        Assert.True(world.TryEngineDock(tower, row, out FixVec2 dock));
        tower.Dock = dock;
        tower.Position = dock - FixVec2.FromInts(8, 0);
        List<FixVec2> route = [];
        SiegePressure[] pressure = SiegeOrders.Inspect(world);
        SiegePressure gate = pressure[(int)SiegeSector.Gate];
        SiegePressure south = pressure[(int)SiegeSector.South];
        SiegeOpening gateOpening = Assert.IsType<SiegeOpening>(SiegeOrders.EstimateOpening(world, gate, route));
        SiegeOpening bridge = Assert.IsType<SiegeOpening>(SiegeOrders.EstimateOpening(world, south with { Open = true }, route));
        Assert.Null(SiegeOrders.EstimateOpening(world, south with { Intruders = 1 }, route));
        Assert.Equal(SiegeOpeningKind.GateBreach, gateOpening.Kind);
        Assert.Equal(SiegeOpeningKind.TowerDocking, bridge.Kind);
        Assert.Equal(SiegeReliefTiming.BeforeOpening, bridge.Compare(1));
        Assert.Equal(SiegeReliefTiming.NearOpening, bridge.Compare(bridge.Seconds));
        Assert.Equal(SiegeReliefTiming.AfterOpening, bridge.Compare(bridge.Seconds + 3));
        Assert.InRange(bridge.MarginSeconds(1), bridge.Seconds - 2, bridge.Seconds - 1);
        Assert.InRange(bridge.MarginSeconds(bridge.Seconds), -1, 0);
        Assert.InRange(bridge.MarginSeconds(bridge.Seconds + 3), -4, -3);
        Assert.True(SiegeOrders.DefencePriority(south, bridge, bridge.Seconds + 3, posted: false)
            > SiegeOrders.DefencePriority(south, bridge, 1, posted: false));
        Assert.Equal(south.Urgency, SiegeOrders.DefencePriority(south, bridge, -1, posted: true));

        int gateAt = -1, bridgeAt = -1;
        for (int i = 1; i <= Math.Max(gateOpening.Ticks, bridge.Ticks) + 2; i++)
        {
            world.Advance([]);
            if (!world.GateStands && gateAt < 0)
                gateAt = i;
            if (tower.State == SiegeEngineState.Docked && bridgeAt < 0)
                bridgeAt = i;
        }
        Assert.Equal(gateOpening.Ticks, gateAt);
        Assert.InRange(bridgeAt, bridge.Ticks - 1, bridge.Ticks + 1);
        Assert.Null(SiegeOrders.EstimateOpening(world, SiegeOrders.Inspect(world)[(int)SiegeSector.South], route));
    }

    [Theory]
    [InlineData(2, 0, BattleWeather.Clear)]
    [InlineData(4, 2, BattleWeather.Rain)]
    [InlineData(6, 4, BattleWeather.Snow)]
    public void ReliefCoverageNeedsEnoughLivingSteadySoldiersAndCanFallShortAgain(int thickness, int bastions, BattleWeather weather)
    {
        BattleWorld world = Arena(gateHp: 1200, attacker: FixVec2.FromInts(146, 73),
            secondAttacker: FixVec2.FromInts(146, 78), secondReserve: FixVec2.FromInts(184, 78),
            thirdReserve: FixVec2.FromInts(190, 92), thickness: thickness, bastions: bastions, weather: weather);
        const SiegeSector sector = SiegeSector.North;
        FixVec2 north = SiegeOrders.ReinforcementPost(world, sector, 5);
        FixVec2 south = SiegeOrders.ReinforcementPost(world, SiegeSector.South, 5);
        Squad guard = world.Squads[2], archer = world.Squads[3], early = world.Squads[4], late = world.Squads[5];
        guard.Anchor = north;
        guard.Alive = 9;
        archer.Anchor = south;
        early.Alive = 12;
        var pressure = new SiegePressure(36, guard.Alive, 18, true, null);
        var orders = new Dictionary<int, SiegeReliefCommitment>
        {
            [early.Id] = new(early, north, 3, Marching: true, ReinforcesWall: true),
            [late.Id] = new(late, north, 11, Marching: true, ReinforcesWall: true),
        };

        SiegeReliefCoverage Initially() => SiegeOrders.ForecastReliefCoverage(world, sector, pressure, orders);
        var coverage = Initially();
        Assert.Equal(new SiegeReliefCoverage(9, 36, 38, 11), coverage);
        Assert.NotNull(SiegeOrders.UrgentReliefNeed(sector, pressure, null, coverage.CoveredSeconds, posted: false));
        var need = new SiegeReliefNeed(sector, null) { RequireAdditionalDefenders = true };
        SiegePressure[] snapshot = SiegeOrders.Inspect(world);
        guard.Anchor = north + FixVec2.FromInts(8, 0);
        Assert.True(SiegeOrders.CanHoldReliefPost(world, sector, guard.Anchor));
        Assert.Null(SiegeOrders.PlanWallRelief(world, need, snapshot, squad => squad.Id == guard.Id, []));
        Assert.Equal(early.Id, SiegeOrders.PlanWallRelief(world, need, snapshot, squad => squad.Id == early.Id, [])?.Squad.Id);
        guard.Anchor = north;

        late.State = SquadState.Wavering;
        Assert.Equal(new SiegeReliefCoverage(9, 36, 12, -1), Initially());
        Assert.Equal(15, Initially().RemainingShortfall);
        late.State = SquadState.Steady;
        late.Alive = 16;
        Assert.Equal(11, Initially().CoveredSeconds);
        late.Alive = 14;
        Assert.Equal(1, Initially().RemainingShortfall);
        orders[late.Id] = orders[late.Id] with { Seconds = -1 };
        Assert.Equal(15, Initially().RemainingShortfall);

        orders[guard.Id] = new(guard, south, 7, Marching: false, ReinforcesWall: true);
        Assert.Equal(9, Initially().Holding); // Waiting for a handoff, still at the wall.
        orders[guard.Id] = orders[guard.Id] with { Marching = true };
        Assert.Equal(0, Initially().Holding);
        early.Anchor = north;
        Assert.Equal(new SiegeReliefCoverage(12, 36, 0, -1), Initially()); // Count the arriving men only once.
    }

    [Theory]
    [InlineData(2, 0, BattleWeather.Clear)]
    [InlineData(4, 2, BattleWeather.Rain)]
    [InlineData(6, 4, BattleWeather.Snow)]
    public void ARedirectChangesBothWallForecastsWhileTheReserveIsStillInTransit(
        int thickness, int bastions, BattleWeather weather)
    {
        BattleWorld world = Arena(gateHp: 1200, attacker: FixVec2.FromInts(146, 73),
            secondAttacker: FixVec2.FromInts(146, 122), secondReserve: FixVec2.FromInts(184, 78),
            thirdReserve: FixVec2.FromInts(190, 92), thickness: thickness, bastions: bastions, weather: weather);
        FixVec2 north = SiegeOrders.ReinforcementPost(world, SiegeSector.North, 5);
        FixVec2 south = SiegeOrders.ReinforcementPost(world, SiegeSector.South, 5);
        Squad northGuard = world.Squads[2], southGuard = world.Squads[3], inbound = world.Squads[4], backup = world.Squads[5];
        northGuard.Anchor = north;
        southGuard.Anchor = south;
        northGuard.Alive = southGuard.Alive = 9;
        inbound.Alive = 20;
        backup.Alive = 6;
        var pressure = new SiegePressure(25, 9, 12, true, null);
        var orders = new Dictionary<int, SiegeReliefCommitment>
        {
            [inbound.Id] = new(inbound, north, 5, Marching: true, ReinforcesWall: true),
            [backup.Id] = new(backup, north, 12, Marching: true, ReinforcesWall: true),
        };

        Assert.False(SiegeOrders.CanHoldReliefPost(world, SiegeSector.North, inbound.Anchor));
        Assert.Equal(new SiegeReliefCoverage(9, 25, 26, 5), Coverage(SiegeSector.North));
        Assert.Equal(16, Coverage(SiegeSector.South).RemainingShortfall);

        Fix64 travel = world.SiegeReinforcementTravelSeconds(inbound, south);
        Assert.True(travel > Fix64.Zero);
        int eta = Fix64.Ceiling(travel).FloorToInt();
        SiegeReliefCommitment redirect = orders[inbound.Id] with { Post = south, Seconds = eta };
        Assert.Equal(10, Coverage(SiegeSector.North, redirect).RemainingShortfall);
        Assert.Equal(eta, Coverage(SiegeSector.South, redirect).CoveredSeconds);

        SiegeReliefCommitment recall = redirect with { Post = inbound.Anchor, ReinforcesWall = false };
        Assert.Equal(10, Coverage(SiegeSector.North, recall).RemainingShortfall);
        Assert.Equal(16, Coverage(SiegeSector.South, recall).RemainingShortfall);
        var inside = redirect with { Post = south + FixVec2.FromInts(30, 0), ReinforcesWall = false };
        Assert.Equal(10, Coverage(SiegeSector.North, inside).RemainingShortfall);
        Assert.Equal(16, Coverage(SiegeSector.South, inside).RemainingShortfall);
        Assert.Equal(5, Coverage(SiegeSector.North).CoveredSeconds);

        var opening = new SiegeOpening(SiegeOpeningKind.TowerDocking, SimClock.BattleTicks(5));
        Assert.Equal(0, Coverage(SiegeSector.North, opening: opening).OpeningShortfall);
        Assert.Equal(16, Coverage(SiegeSector.North, opening: opening with { Ticks = opening.Ticks - 1 }).OpeningShortfall);
        Assert.Equal(16, Coverage(SiegeSector.North, redirect, opening).OpeningShortfall);
        var southOpening = opening with { Ticks = SimClock.BattleTicks(eta) };
        Assert.Equal(16, Coverage(SiegeSector.South, opening: southOpening).OpeningShortfall);
        Assert.Equal(0, Coverage(SiegeSector.South, redirect, southOpening).OpeningShortfall);
        var laterNorthOpening = opening with { Ticks = SimClock.BattleTicks(12) };
        Assert.Equal(10, Coverage(SiegeSector.North, recall, laterNorthOpening).OpeningShortfall);

        SiegeReliefCoverage Coverage(SiegeSector sector, SiegeReliefCommitment? change = null, SiegeOpening? opening = null) =>
            SiegeOrders.ForecastReliefCoverage(world, sector, pressure, orders, change, opening: opening);
    }

    [Theory]
    [InlineData(2, 0)]
    [InlineData(4, 4)]
    [InlineData(1, 1)]
    public void AGuardInAHandoffStopsCoveringTheOldWallBeforeReachingTheNewOne(int thickness, int bastions)
    {
        BattleWorld world = Arena(gateHp: 1200, attacker: FixVec2.FromInts(146, 73),
            secondAttacker: FixVec2.FromInts(146, 122), secondReserve: FixVec2.FromInts(184, 78),
            thirdReserve: FixVec2.FromInts(190, 92), thickness: thickness, bastions: bastions);
        FixVec2 north = SiegeOrders.ReinforcementPost(world, SiegeSector.North, 5);
        FixVec2 south = SiegeOrders.ReinforcementPost(world, SiegeSector.South, 5);
        Squad guard = world.Squads[2], southGuard = world.Squads[3], relief = world.Squads[4], backup = world.Squads[5];
        guard.Anchor = north;
        southGuard.Anchor = south;
        guard.Alive = 20;
        southGuard.Alive = 10;
        relief.Alive = 12;
        backup.Alive = 8;
        var pressure = new SiegePressure(20, 0, 0, false, null);
        var handoff = new SiegeReliefCommitment(guard, south, 10, Marching: false, ReinforcesWall: true) { LeavesWallAt = 4 };
        var orders = new Dictionary<int, SiegeReliefCommitment>
        {
            [guard.Id] = handoff,
            [relief.Id] = new(relief, north, 4, Marching: true, ReinforcesWall: true),
            [backup.Id] = new(backup, north, 7, Marching: true, ReinforcesWall: true),
        };

        var opening = new SiegeOpening(SiegeOpeningKind.TowerDocking, SimClock.BattleTicks(4));
        SiegeReliefCoverage justBefore = At(SiegeSector.North, opening with { Ticks = opening.Ticks - 1 });
        Assert.Equal(0, justBefore.OpeningShortfall);
        SiegeReliefCoverage during = At(SiegeSector.North, opening);
        Assert.Equal(20, during.Holding);
        Assert.Equal(20, during.Outgoing);
        Assert.Equal(4, during.LosesCoverageAt);
        Assert.Equal(8, during.OpeningShortfall);
        Assert.Equal(7, during.CoveredSeconds);
        Assert.Equal(0, during.RemainingShortfall);

        SiegeReliefCoverage destination = At(SiegeSector.South, opening with { Ticks = SimClock.BattleTicks(9) });
        Assert.Equal(10, destination.OpeningShortfall);
        Assert.Equal(10, destination.CoveredSeconds);
        Assert.Equal(0, At(SiegeSector.South, opening with { Ticks = SimClock.BattleTicks(10) }).OpeningShortfall);

        var replacementRedirect = orders[relief.Id] with { Post = south, Seconds = 6 };
        var stillHolding = new SiegeReliefCommitment(guard, north, 0, Marching: false, ReinforcesWall: false);
        SiegeReliefCoverage afterRedirect = SiegeOrders.ForecastReliefCoverage(world, SiegeSector.North, pressure,
            orders, replacementRedirect, stillHolding, opening);
        Assert.Equal(0, afterRedirect.OpeningShortfall);
        Assert.Equal(0, afterRedirect.Outgoing);
        Assert.Null(afterRedirect.LosesCoverageAt);

        orders[guard.Id] = handoff with { Post = north + FixVec2.FromInts(34, 0), ReinforcesWall = false };
        Assert.Equal(8, At(SiegeSector.North, opening).OpeningShortfall);
        Assert.Equal(10, At(SiegeSector.South, opening).RemainingShortfall);

        orders.Remove(backup.Id);
        Assert.Equal(8, At(SiegeSector.North, opening).RemainingShortfall);
        relief.Alive = 20;
        SiegeReliefCoverage cleanHandoff = At(SiegeSector.North, opening);
        Assert.Null(cleanHandoff.LosesCoverageAt);
        Assert.Equal(0, cleanHandoff.CoveredSeconds);
        Assert.Equal(0, cleanHandoff.OpeningShortfall);

        orders[guard.Id] = handoff with { LeavesWallAt = 0 };
        Assert.Equal(0, At(SiegeSector.North, opening).Holding);
        Assert.Equal(4, At(SiegeSector.North, opening).CoveredSeconds);

        SiegeReliefCoverage At(SiegeSector sector, SiegeOpening deadline) =>
            SiegeOrders.ForecastReliefCoverage(world, sector, pressure, orders, opening: deadline);
    }

    [Theory]
    [InlineData(2, 0)]
    [InlineData(4, 4)]
    public void AReserveCanFollowANewBreachOnTheSameWallWithoutChasingSmallMoves(int thickness, int bastions)
    {
        BattleWorld world = Arena(gateHp: 1200, attacker: FixVec2.FromInts(146, 73), thickness: thickness, bastions: bastions);
        Squad intruders = world.Squads[0];
        FixVec2 firstPost = SiegeOrders.ReinforcementPost(world, SiegeSector.North, 5);
        intruders.Anchor += FixVec2.FromInts(0, 2);
        FixVec2 nearby = SiegeOrders.ReinforcementPost(world, SiegeSector.North, 5);
        Assert.False(SiegeOrders.CanShiftReliefPost(world, SiegeSector.North, firstPost, nearby));
        intruders.Anchor += FixVec2.FromInts(0, 10);
        FixVec2 changed = SiegeOrders.ReinforcementPost(world, SiegeSector.North, 5);
        Assert.True(SiegeOrders.CanShiftReliefPost(world, SiegeSector.North, firstPost, changed));
        intruders.Hidden = true;
        Assert.False(SiegeOrders.CanShiftReliefPost(world, SiegeSector.North, firstPost, changed));
    }

    [Fact]
    public void ACloseTowerNextToTheGateThreatensTheWallAndSetsTheReservePost()
    {
        BattleWorld world = Arena(gateHp: 30000, attacker: FixVec2.FromInts(95, 100), tower: true);
        SiegeEngine tower = world.Engines.Single(e => e.Kind == SiegeEngineKind.Tower);
        int row = world.GateCentre.Y.FloorToInt() + 6;
        Assert.True(world.TryEngineDock(tower, row, out FixVec2 dock));
        tower.Dock = dock;
        tower.Position = dock - FixVec2.FromInts(8, 0);

        Assert.Equal(SiegeSector.South, SiegeOrders.SectorOf(world, dock));
        SiegePressure South() => SiegeOrders.Inspect(world)[(int)SiegeSector.South];
        Assert.Same(tower, South().ThreateningEngine);
        Assert.False(South().Open);
        Assert.Equal(dock.Y, SiegeOrders.ReinforcementPost(world, SiegeSector.South, 5).Y);

        tower.Position = dock;
        tower.State = SiegeEngineState.Docked;
        Assert.True(South().Open);
        Assert.True(South().Critical);
        Assert.False(SiegeOrders.Inspect(world)[(int)SiegeSector.Gate].Open);

        tower.State = SiegeEngineState.Holding;
        Assert.Null(South().ThreateningEngine);
        Assert.False(South().Open);
    }

    [Theory]
    [InlineData(1, 0, BattleWeather.Clear)]
    [InlineData(3, 1, BattleWeather.Rain)]
    [InlineData(4, 2, BattleWeather.Snow)]
    public void TwoThreatenedWallsGetDifferentReservesAndTheTighterDeadlineGetsTheFastestOne(
        int thickness, int bastions, BattleWeather weather)
    {
        BattleWorld world = Arena(gateHp: 1000, attacker: FixVec2.FromInts(146, 80), secondAttacker: FixVec2.FromInts(146, 121),
            defender: FixVec2.FromInts(173, 103), secondReserve: FixVec2.FromInts(183, 103), thickness: thickness,
            bastions: bastions, weather: weather);
        SiegePressure[] pressure = SiegeOrders.Inspect(world);
        Assert.True(pressure[(int)SiegeSector.North].Critical);
        Assert.True(pressure[(int)SiegeSector.South].Critical);
        var first = new SiegeReliefNeed(SiegeSector.North, new SiegeOpening(SiegeOpeningKind.TowerDocking, 1));
        var second = new SiegeReliefNeed(SiegeSector.South, null);
        Squad fastest = SiegeOrders.ReservesFor(world, SiegeOrders.ReinforcementPost(world, first.Sector, 5), counter: false).First();
        SiegeSplitRelief plan = Assert.IsType<SiegeSplitRelief>(SiegeOrders.PlanSplitRelief(world, first, second, pressure, _ => true, []));
        Assert.Equal(fastest.Id, plan.First.Squad.Id);
        Assert.NotEqual(plan.First.Squad.Id, plan.Second.Squad.Id);
        Assert.Equal(first.Sector, plan.First.Sector);
        Assert.Equal(second.Sector, plan.Second.Sector);
        Assert.True(plan.First.Seconds > 0 && plan.Second.Seconds > 0);
        // An existing breach takes priority even without an engine deadline.
        Assert.Equal(fastest.Id, SiegeOrders.PlanSplitRelief(world, first with { Opening = null }, second,
            pressure, _ => true, [])!.Value.First.Squad.Id);
        Assert.Null(SiegeOrders.PlanSplitRelief(world, first, second, pressure, squad => squad.Id != fastest.Id, []));
        bool LastReserve(Squad squad) => squad.Id == fastest.Id;
        Assert.Null(SiegeOrders.PlanSplitRelief(world, first, second, pressure, LastReserve, []));
        var north = Assert.IsType<SiegeReliefDispatch>(SiegeOrders.PlanWallRelief(world, first.Sector, pressure, LastReserve, []));
        var south = Assert.IsType<SiegeReliefDispatch>(SiegeOrders.PlanWallRelief(world, second.Sector, pressure, LastReserve, []));
        Assert.Same(fastest, north.Squad);
        Assert.Same(fastest, south.Squad);
        Assert.Equal(first.Sector, north.Sector);
        Assert.Equal(second.Sector, south.Sector);
        Assert.True(north.Seconds > 0 && south.Seconds > 0);
        Assert.NotEqual(north.Post, south.Post);

        var deadline = new SiegeOpening(SiegeOpeningKind.TowerDocking, 1);
        SiegePressure northPressure = pressure[(int)first.Sector];
        Assert.Null(SiegeOrders.UrgentReliefNeed(first.Sector, northPressure, deadline, north.Seconds + 5, posted: true));
        SiegeReliefNeed late = Assert.IsType<SiegeReliefNeed>(
            SiegeOrders.UrgentReliefNeed(first.Sector, northPressure, deadline, north.Seconds + 5, posted: false));
        Assert.Equal(north.Seconds + 5, late.CommittedSeconds);
        Assert.Equal(north, SiegeOrders.PlanWallRelief(world, late, pressure, LastReserve, []));
        Assert.Null(SiegeOrders.PlanWallRelief(world, late with { CommittedSeconds = north.Seconds + 1 }, pressure, LastReserve, []));
        Assert.Null(SiegeOrders.PlanSplitRelief(world, late with { CommittedSeconds = north.Seconds + 1 }, second, pressure, _ => true, []));
        Assert.NotNull(SiegeOrders.PlanSplitRelief(world, late, second, pressure, _ => true, []));
        Squad stronger = plan.Second.Squad;
        fastest.Alive = 4;
        stronger.Alive = 24;
        var smallerNorth = Assert.IsType<SiegeReliefDispatch>(SiegeOrders.PlanWallRelief(world, first.Sector, pressure, LastReserve, []));
        var strongerNorth = Assert.IsType<SiegeReliefDispatch>(
            SiegeOrders.PlanWallRelief(world, first.Sector, pressure, squad => squad.Id == stronger.Id, []));
        Assert.True(strongerNorth.Seconds > smallerNorth.Seconds);
        var bothArrive = new SiegeOpening(SiegeOpeningKind.TowerDocking, SimClock.BattleTicks(strongerNorth.Seconds));
        var enoughMen = first with { Opening = bothArrive, OpeningShortfall = 20 };
        Assert.Equal(stronger.Id, SiegeOrders.PlanWallRelief(world, enoughMen, pressure, _ => true, [])?.Squad.Id);
        SiegeSplitRelief strongerPlan = Assert.IsType<SiegeSplitRelief>(SiegeOrders.PlanSplitRelief(world, enoughMen, second, pressure, _ => true, []));
        Assert.Same(stronger, strongerPlan.First.Squad);
        Assert.Same(fastest, strongerPlan.Second.Squad);
        Assert.True(strongerPlan.First.Seconds > smallerNorth.Seconds);

        var justInTime = bothArrive with { Ticks = SimClock.BattleTicks(smallerNorth.Seconds) };
        var justLate = justInTime with { Ticks = justInTime.Ticks - 1 };
        Assert.Equal(fastest.Id, SiegeOrders.PlanWallRelief(world, enoughMen with { Opening = justInTime },
            pressure, _ => true, [])?.Squad.Id);
        SiegeReliefNeed lastChance = Assert.IsType<SiegeReliefNeed>(SiegeOrders.UrgentReliefNeed(first.Sector, northPressure,
            justLate, smallerNorth.Seconds, posted: false, openingShortfall: 20));
        Assert.Equal(20, lastChance.OpeningShortfall);
        var oneSecondEarlier = lastChance with { Opening = justInTime, CommittedSeconds = smallerNorth.Seconds + 1 };
        Assert.Equal(fastest.Id, SiegeOrders.PlanWallRelief(world, oneSecondEarlier, pressure, _ => true, [])?.Squad.Id);

        Assert.All(world.Squads.Where(squad => squad.Side == 1), squad => Assert.Equal(SquadOrderKind.Hold, squad.Order));
    }

    [Theory]
    [InlineData(2, 0, BattleWeather.Clear)]
    [InlineData(3, 2, BattleWeather.Rain)]
    [InlineData(5, 4, BattleWeather.Snow)]
    public void AThreeFrontReliefUsesDistinctReservesAndContinuesWithTheBestFeasiblePair(
        int thickness, int bastions, BattleWeather weather)
    {
        BattleWorld world = Arena(gateHp: 0, attacker: FixVec2.FromInts(169, 100),
            secondAttacker: FixVec2.FromInts(170, 78), thirdAttacker: FixVec2.FromInts(170, 122),
            defender: FixVec2.FromInts(190, 76), secondReserve: FixVec2.FromInts(192, 99),
            thirdReserve: FixVec2.FromInts(195, 126), thickness: thickness, bastions: bastions, weather: weather);
        SiegePressure[] pressure = SiegeOrders.Inspect(world);
        Assert.All(pressure, sector => Assert.True(sector.Critical));
        SiegeReliefNeed[] needs = [new(SiegeSector.Gate, null), new(SiegeSector.North, null), new(SiegeSector.South, null)];
        FixVec2 gate = SiegeOrders.ReinforcementPost(world, SiegeSector.Gate, depth: 5);
        Squad quickestToGate = SiegeOrders.ReservesFor(world, gate, counter: false).First();

        var full = SiegeOrders.PlanJointRelief(world, needs, pressure, _ => true, []);
        Assert.Equal(new[] { SiegeSector.Gate, SiegeSector.North, SiegeSector.South }, full.Select(order => order.Sector));
        Assert.Equal(3, full.Select(order => order.Squad.Id).Distinct().Count());
        Assert.Equal(quickestToGate.Id, full[0].Squad.Id);
        Assert.All(full, order => Assert.True(order.Seconds > 0));
        Assert.Equal(full, Assert.Single(SiegeOrders.JointReliefOptions(world, needs, pressure, _ => true, [])));

        bool SouthReserveUnavailable(Squad squad) => squad.Id != full[2].Squad.Id;
        var pair = SiegeOrders.PlanJointRelief(world, needs, pressure, SouthReserveUnavailable, []);
        Assert.Equal(new[] { SiegeSector.Gate, SiegeSector.North }, pair.Select(order => order.Sector));
        Assert.Equal(2, pair.Select(order => order.Squad.Id).Distinct().Count());
        var choices = SiegeOrders.JointReliefOptions(world, needs, pressure, SouthReserveUnavailable, []);
        Assert.Collection(choices,
            plan => Assert.Equal(new[] { SiegeSector.Gate, SiegeSector.North }, plan.Select(order => order.Sector)),
            plan => Assert.Equal(new[] { SiegeSector.Gate, SiegeSector.South }, plan.Select(order => order.Sector)),
            plan => Assert.Equal(new[] { SiegeSector.North, SiegeSector.South }, plan.Select(order => order.Sector)));
        Assert.Equal(pair, choices[0]);
        Assert.All(choices, plan =>
        {
            Assert.Equal(2, plan.Select(order => order.Squad.Id).Distinct().Count());
            Assert.All(plan, order => Assert.True(order.Seconds > 0 && SouthReserveUnavailable(order.Squad)));
            Assert.Null(SiegeOrders.ReserveDepartureRisk(world, plan[1].Squad, plan[1].Post, pressure, [(plan[0].Squad, plan[0].Post)]));
        });
        Assert.Empty(SiegeOrders.JointReliefOptions(world, needs, pressure, squad => squad.Id == quickestToGate.Id, []));
        Assert.Empty(SiegeOrders.PlanJointRelief(world, needs, pressure, squad => squad.Id == quickestToGate.Id, []));
        Assert.All(needs, need => Assert.NotNull(SiegeOrders.PlanWallRelief(world, need.Sector, pressure,
            squad => squad.Id == quickestToGate.Id, [])));
        Assert.All(world.Squads.Where(squad => squad.Side == 1), squad => Assert.Equal(SquadOrderKind.Hold, squad.Order));
    }

    [Fact]
    public void TwoIndividuallySafeDeparturesCannotTogetherStripAThirdSector()
    {
        BattleWorld world = Arena(gateHp: 0, attacker: FixVec2.FromInts(133, 100),
            defender: FixVec2.FromInts(156, 99), secondReserve: FixVec2.FromInts(157, 101));
        Squad[] reserves = SiegeOrders.Reserves(world).ToArray();
        Assert.Equal(2, reserves.Length);
        var first = new SiegeReliefNeed(SiegeSector.North, null);
        var second = new SiegeReliefNeed(SiegeSector.South, null);
        SiegePressure[] pressure = SiegeOrders.Inspect(world);
        FixVec2 firstPost = SiegeOrders.ReinforcementPost(world, first.Sector, 5);
        FixVec2 secondPost = SiegeOrders.ReinforcementPost(world, second.Sector, 5);
        Assert.Equal(18, pressure[(int)SiegeSector.Gate].Attackers);
        Assert.Null(SiegeOrders.ReserveDepartureRisk(world, reserves[0], firstPost, pressure));
        Assert.Null(SiegeOrders.ReserveDepartureRisk(world, reserves[1], secondPost, pressure));
        Assert.NotNull(SiegeOrders.ReserveDepartureRisk(world, reserves[1], secondPost, pressure, [(reserves[0], firstPost)]));
        bool SecondReserve(Squad squad) => squad.Id == reserves[1].Id;
        Assert.NotNull(SiegeOrders.PlanWallRelief(world, second.Sector, pressure, SecondReserve, []));
        Assert.Null(SiegeOrders.PlanWallRelief(world, second.Sector, pressure, SecondReserve, [(reserves[0], firstPost)]));
        Assert.Null(SiegeOrders.PlanSplitRelief(world, first, second, pressure, _ => true, []));
    }

    [Theory]
    [InlineData(1, BattleWeather.Clear)]
    [InlineData(3, BattleWeather.Rain)]
    [InlineData(4, BattleWeather.Snow)]
    public void AStrandedAssaultCanChooseADifferentConnectedCrossing(int thickness, BattleWeather weather)
    {
        BattleWorld world = Arena(gateHp: 1000, attacker: FixVec2.FromInts(110, 118), tower: true,
            thickness: thickness, weather: weather);
        SiegeEngine ladder = Assert.Single(world.Engines, engine => engine.Kind == SiegeEngineKind.Ladder);
        ladder.Hp = 0;
        SiegeEngine tower = Assert.Single(world.Engines, engine => engine.Kind == SiegeEngineKind.Tower);
        Squad attackers = world.Squads[0];
        var route = new List<FixVec2>();
        tower.State = SiegeEngineState.Holding;
        Assert.Null(SiegeOrders.FindAssaultFallback(world, attackers, route));

        tower.State = SiegeEngineState.Docked;
        tower.Position = tower.Dock;
        var choice = Assert.IsType<SiegeAssaultFallback>(SiegeOrders.FindAssaultFallback(world, attackers, route));
        Assert.Same(tower, choice.Engine);
        Assert.Equal(SiegeOrders.SectorOf(world, tower.Dock), choice.Sector);
        Assert.True(choice.ApproachSeconds > Fix64.Zero);
        Assert.Equal(SquadOrderKind.Hold, attackers.Order);

        attackers.Anchor = SiegeOrders.Landing(world, tower);
        Assert.True(world.InsideWalls(attackers.Anchor));
        Assert.Null(SiegeOrders.FindAssaultFallback(world, attackers, route));
    }

    [Fact]
    public void AnOpenedGateRemainsAFallbackWhenTheLastBridgeIsLost()
    {
        BattleWorld world = Arena(gateHp: 0, attacker: FixVec2.FromInts(121, 86), tower: true);
        foreach (SiegeEngine engine in world.Engines)
            engine.Hp = 0;

        var choice = Assert.IsType<SiegeAssaultFallback>(SiegeOrders.FindAssaultFallback(world, world.Squads[0], []));
        Assert.Equal(SiegeSector.Gate, choice.Sector);
        Assert.Null(choice.Engine);
        Assert.True(choice.ApproachSeconds > Fix64.Zero);
    }

    [Theory]
    [InlineData(BattleWeather.Clear)]
    [InlineData(BattleWeather.Rain)]
    [InlineData(BattleWeather.Snow)]
    public void ACloserLadderCanStageSoonerButTheOpenGateLetsTheFormationEnterFirst(BattleWeather weather)
    {
        BattleWorld world = Arena(0, FixVec2.FromInts(130, 88), thickness: 7, weather: weather);
        Squad squad = world.Squads[0];
        SiegeEngine ladder = Assert.Single(world.Engines);
        squad.Anchor = SiegeOrders.Staging(world, ladder) + FixVec2.FromInts(-3, 3);

        var held = Assert.IsType<SiegeAssaultFallback>(SiegeOrders.FindAssaultFallback(world, squad, [], entryHeld: true));
        var walking = Assert.IsType<SiegeAssaultFallback>(SiegeOrders.FindAssaultFallback(world, squad, []));
        Assert.Same(ladder, held.Engine);
        Assert.True(held.ApproachSeconds < walking.ApproachSeconds);
        Assert.Equal(SiegeSector.Gate, walking.Sector);
        Assert.True(walking.EntrySeconds < held.EntrySeconds);

        var queue = new OrderQueue();
        queue.Set(squad.Id, SiegeOrders.GateEntry(world, squad, [], depth: 7).Steps);
        while (!world.InsideWalls(squad.Anchor) && world.Tick < 500 && !world.IsOver)
            world.Advance(queue.Pump(world).Select(command => command with { Tick = world.Tick }).ToArray());
        Assert.True(world.InsideWalls(squad.Anchor));
        int actual = world.Tick;
        int forecast = Fix64.Ceiling(walking.EntrySeconds * SimClock.BattleTicksPerSecond).FloorToInt();
        Assert.InRange(actual, forecast - SimClock.BattleTicksPerSecond * 2, forecast + SimClock.BattleTicksPerSecond * 2);
    }

    [Theory]
    [InlineData(2, BattleWeather.Clear)]
    [InlineData(4, BattleWeather.Rain)]
    [InlineData(6, BattleWeather.Snow)]
    public void FallbackTakesALightlyDefendedOpeningOnlyWhenItIsNearlyAsQuick(int thickness, BattleWeather weather)
    {
        BattleWorld world = Arena(1000, FixVec2.FromInts(130, 100), tower: true, thickness: thickness, weather: weather);
        Squad squad = world.Squads[0], guard = world.Squads[1];
        SiegeEngine tower = world.Engines.Single(engine => engine.Kind == SiegeEngineKind.Tower);
        SiegeEngine ladder = world.Engines.Single(engine => engine.Kind == SiegeEngineKind.Ladder);
        Assert.True(world.TryEngineDock(tower, world.GateCentre.Y.FloorToInt() + 22, out FixVec2 southDock));
        tower.Dock = tower.Position = southDock;
        tower.State = SiegeEngineState.Docked;
        guard.Hidden = true;

        int towerRow = tower.Dock.Y.FloorToInt(), ladderRow = ladder.Dock.Y.FloorToInt();
        var towerRoute = Assert.IsType<SiegeAssaultFallback>(Plan(new() { [ladderRow] = Fix64.MaxValue }));
        var ladderRoute = Assert.IsType<SiegeAssaultFallback>(Plan(new() { [towerRow] = Fix64.MaxValue }));
        var (early, late) = towerRoute.EntrySeconds <= ladderRoute.EntrySeconds ? (towerRoute, ladderRoute) : (ladderRoute, towerRoute);
        int earlyRow = early.Engine!.Dock.Y.FloorToInt(), lateRow = late.Engine!.Dock.Y.FloorToInt();
        Assert.True(Math.Abs(earlyRow - lateRow) > 24);

        var nearby = new Dictionary<int, Fix64>
        {
            [earlyRow] = early.ApproachSeconds + Fix64.Max(Fix64.Zero, late.EntrySeconds - early.EntrySeconds - Fix64.FromInt(2)),
        };
        Assert.Same(early.Engine, Plan(nearby)?.Engine);
        var staging = SiegeOrders.FindAssaultFallback(world, squad, [], entryHeld: true, laneAvailability: nearby);

        guard.Anchor = FixVec2.FromInts(world.WallInsideX(earlyRow) + 1, earlyRow);
        guard.Hidden = false;
        var safer = Assert.IsType<SiegeAssaultFallback>(Plan(nearby));
        Assert.Same(late.Engine, safer.Engine);
        Assert.Equal(0, safer.VisibleDefendersAtEntry);
        Assert.Equal(staging, SiegeOrders.FindAssaultFallback(world, squad, [], entryHeld: true, laneAvailability: nearby));

        nearby[lateRow] = late.ApproachSeconds + Fix64.FromInt(10);
        var quick = Assert.IsType<SiegeAssaultFallback>(Plan(nearby));
        Assert.Same(early.Engine, quick.Engine);
        Assert.Equal(guard.Alive, quick.VisibleDefendersAtEntry);

        SiegeAssaultFallback? Plan(Dictionary<int, Fix64> lanes) =>
            SiegeOrders.FindAssaultFallback(world, squad, [], laneAvailability: lanes);
    }

    [Fact]
    public void AnOccupiedBridgeCanLoseToAFreeRouteButStillServesAsAStagingPoint()
    {
        BattleWorld world = Arena(1000, FixVec2.FromInts(130, 88), tower: true);
        Squad squad = world.Squads[0];
        SiegeEngine tower = world.Engines.Single(engine => engine.Kind == SiegeEngineKind.Tower);
        SiegeEngine ladder = world.Engines.Single(engine => engine.Kind == SiegeEngineKind.Ladder);
        tower.State = SiegeEngineState.Docked;
        tower.Position = tower.Dock;
        squad.Anchor = SiegeOrders.Staging(world, ladder);
        int lane = ladder.Dock.Y.FloorToInt();
        var occupied = new Dictionary<int, Fix64> { [lane] = Fix64.FromInt(60) };

        var assault = Assert.IsType<SiegeAssaultFallback>(SiegeOrders.FindAssaultFallback(world, squad, [], laneAvailability: occupied));
        Assert.Same(tower, assault.Engine);
        Assert.True(assault.LaneFreeSeconds > assault.EntrySeconds);
        var held = Assert.IsType<SiegeAssaultFallback>(SiegeOrders.FindAssaultFallback(world, squad, [], entryHeld: true, laneAvailability: occupied));
        Assert.Same(ladder, held.Engine);
        Assert.Equal(Fix64.Zero, held.ApproachSeconds);

        tower.State = SiegeEngineState.Holding;
        var delayed = Assert.IsType<SiegeAssaultFallback>(SiegeOrders.FindAssaultFallback(world, squad, [], laneAvailability: occupied));
        Assert.Same(ladder, delayed.Engine);
        Assert.True(delayed.EntrySeconds > occupied[lane]);
        occupied[lane] = Fix64.MaxValue;
        Assert.Null(SiegeOrders.FindAssaultFallback(world, squad, [], laneAvailability: occupied));
    }

    [Theory]
    [InlineData(2, 0, BattleWeather.Clear)]
    [InlineData(4, 4, BattleWeather.Rain)]
    [InlineData(5, 0, BattleWeather.Fog)]
    public void ABridgeheadCanPushInlandWithoutSendingUnlandedTroopsAfterIt(int thickness, int bastions, BattleWeather weather)
    {
        BattleWorld world = Arena(gateHp: 0, attacker: FixVec2.FromInts(145, 78),
            secondAttacker: FixVec2.FromInts(127, 78), defender: FixVec2.FromInts(178, 120),
            thickness: thickness, bastions: bastions, weather: weather);
        Squad vanguard = world.Squads[0], follower = world.Squads[1];
        follower.Anchor = vanguard.Anchor; // A standard can reach the far side before the rear ranks.
        var advance = Assert.Single(SiegeOrders.PlanBridgeheadAdvance(world, SiegeSector.North, [vanguard, follower], []));
        Assert.Same(vanguard, advance.Squad);
        Assert.True(advance.Destination.X > vanguard.Anchor.X);
        Assert.True(advance.Seconds > Fix64.Zero);
        Assert.Equal(SquadOrderKind.Hold, vanguard.Order);
        Assert.Empty(SiegeOrders.PlanBridgeheadAdvance(world, SiegeSector.South, [vanguard], []));

        Fix64 start = vanguard.Anchor.X;
        March(world, advance.Destination, () => !SiegeOrders.AtBridgehead(world, vanguard, SiegeSector.North));
        Assert.True(vanguard.Anchor.X > start);
        Assert.False(SiegeOrders.AtBridgehead(world, vanguard, SiegeSector.North));
        Assert.Equal(SquadOrderKind.Hold, follower.Order);
    }

    [Fact]
    public void TwoLandedFormationsCanClearTheSameApproachWithoutStackingTheirDestinations()
    {
        BattleWorld world = Arena(gateHp: 1000, attacker: FixVec2.FromInts(145, 78),
            secondAttacker: FixVec2.FromInts(145, 78));
        var plans = SiegeOrders.PlanBridgeheadAdvance(world, SiegeSector.North, world.Squads.Take(2), []);
        Assert.Equal(2, plans.Count);
        Assert.True(FixVec2.DistanceSquared(plans[0].Destination, plans[1].Destination) >= Fix64.FromInt(16));
        Assert.All(plans, plan => Assert.True(world.InsideWalls(plan.Destination)));
    }

    [Theory]
    [InlineData(2, BattleWeather.Clear)]
    [InlineData(4, BattleWeather.Rain)]
    [InlineData(5, BattleWeather.Fog)]
    public void ABridgeheadOffersDistinctInteriorLanesAndCountsVisibleDefendersOnlyOnce(int thickness, BattleWeather weather)
    {
        BattleWorld world = Arena(gateHp: 0, attacker: FixVec2.FromInts(146, 100),
            secondAttacker: FixVec2.FromInts(146, 96), thirdAttacker: FixVec2.FromInts(127, 100),
            defender: FixVec2.FromInts(158, 102), thickness: thickness, weather: weather);
        Squad guard = world.Squads.First(squad => squad.Side == 1);
        world.Squads.Single(squad => squad.Side == 1 && world.UnitTypeOf(squad).Stats.IsRanged).Anchor = FixVec2.FromInts(192, 140);
        Squad[] candidates = world.Squads.Where(squad => squad.Side == 0).ToArray();
        var forward = SiegeOrders.PlanBridgeheadRoute(world, SiegeSector.Gate, candidates, [], SiegeBridgeheadDirection.Forward);
        var north = SiegeOrders.PlanBridgeheadRoute(world, SiegeSector.Gate, candidates, [], SiegeBridgeheadDirection.North);
        var south = SiegeOrders.PlanBridgeheadRoute(world, SiegeSector.Gate, candidates, [], SiegeBridgeheadDirection.South);

        Assert.Equal(2, forward.Advances.Count);
        Assert.Equal(2, north.Advances.Count);
        Assert.Equal(2, south.Advances.Count);
        Assert.All(north.Advances, advance => Assert.True(advance.Destination.Y < advance.Squad.Anchor.Y));
        Assert.All(south.Advances, advance => Assert.True(advance.Destination.Y > advance.Squad.Anchor.Y));
        foreach (SiegeBridgeheadRoute option in new[] { forward, north, south })
        {
            Assert.DoesNotContain(option.Advances, advance => advance.Squad.Id == candidates[2].Id);
            Assert.True(FixVec2.DistanceSquared(option.Advances[0].Destination, option.Advances[1].Destination) >= Fix64.FromInt(16));
            Assert.All(option.Advances, advance => Assert.All(advance.Path, point => Assert.True(world.InsideWalls(point))));
        }

        Assert.True(north.Seconds > forward.Seconds);
        Assert.Equal(guard.Alive, forward.VisibleDefenders);
        Assert.True(north.VisibleDefenders < forward.VisibleDefenders);
        guard.Hidden = true;
        var withHiddenGuard = SiegeOrders.PlanBridgeheadRoute(world, SiegeSector.Gate, candidates, []);
        Assert.Equal(0, withHiddenGuard.VisibleDefenders);
        Assert.Equal(forward.Advances.Select(advance => advance.Destination), withHiddenGuard.Advances.Select(advance => advance.Destination));
    }

    [Theory]
    [InlineData(2, 0, BattleWeather.Clear)]
    [InlineData(4, 4, BattleWeather.Rain)]
    [InlineData(5, 0, BattleWeather.Fog)]
    public void InteriorReliefCanInterceptAVisibleSquadWithoutAbandoningTheGate(int thickness, int bastions, BattleWeather weather)
    {
        BattleWorld world = Arena(gateHp: 0, attacker: FixVec2.FromInts(170, 77),
            secondAttacker: FixVec2.FromInts(134, 100), defender: FixVec2.FromInts(145, 100),
            secondReserve: FixVec2.FromInts(183, 84), thickness: thickness, bastions: bastions, weather: weather);
        Squad intruder = world.Squads[0];
        Squad guard = world.Squads.First(squad => squad.Side == 1);
        Squad reserve = world.Squads.Last(squad => squad.Side == 1);
        world.Squads.Single(squad => squad.Side == 1 && world.UnitTypeOf(squad).Stats.IsRanged).Anchor = FixVec2.FromInts(165, 119);

        var threat = Assert.IsType<SiegeInteriorThreat>(SiegeOrders.InteriorThreatIn(world, SiegeSector.North));
        Assert.Equal(intruder.Id, threat.SquadId);
        FixVec2 post = threat.Post;
        Assert.True(post.X > intruder.Anchor.X);
        Assert.True(world.InsideWalls(post));
        Assert.Null(SiegeOrders.InteriorThreatIn(world, SiegeSector.Gate));
        var pressure = SiegeOrders.Inspect(world);
        Assert.Null(SiegeOrders.PlanInteriorRelief(world, SiegeSector.North, post, pressure, [guard], []));
        var plan = Assert.IsType<SiegeReliefDispatch>(SiegeOrders.PlanInteriorRelief(world, SiegeSector.North, post, pressure, [guard, reserve], []));
        Assert.Same(reserve, plan.Squad);
        Assert.Equal(post, plan.Post);
        Assert.True(plan.Seconds > 0);
        Assert.Equal(SquadOrderKind.Hold, guard.Order);

        intruder.Hidden = true;
        Assert.Null(SiegeOrders.InteriorThreatIn(world, SiegeSector.North));
        intruder.Hidden = false;
        intruder.Anchor = FixVec2.FromInts(world.WallInsideX(77) + 4, 77);
        Assert.Null(SiegeOrders.InteriorThreatIn(world, SiegeSector.North));

        intruder.Anchor = FixVec2.FromInts(170, 77);
        Fix64 startDistance = FixVec2.DistanceSquared(reserve.Anchor, post);
        SimCommand order = OrderQueue.ToCommand(reserve.Id, QueuedStep.MoveTo(post));
        world.Advance([order with { Tick = world.Tick, PlayerId = 1 }]);
        for (int tick = 0; tick < SimClock.BattleTicksPerSecond * 2 && !world.IsOver; tick++)
            world.Advance([]);
        Assert.True(FixVec2.DistanceSquared(reserve.Anchor, post) < startDistance);
        Assert.NotEqual(SquadOrderKind.MoveTo, guard.Order);
    }

    [Theory]
    [InlineData(2, 0, BattleWeather.Clear)]
    [InlineData(4, 4, BattleWeather.Rain)]
    [InlineData(5, 0, BattleWeather.Fog)]
    public void AnInteriorReserveCanFollowItsVisibleThreatToAnotherSector(int thickness, int bastions, BattleWeather weather)
    {
        BattleWorld world = Arena(gateHp: 0, attacker: FixVec2.FromInts(170, 89),
            secondAttacker: FixVec2.FromInts(171, 71), defender: FixVec2.FromInts(181, 90),
            thickness: thickness, bastions: bastions, weather: weather);
        Squad intruder = world.Squads[0];
        Squad decoy = world.Squads[1];
        Squad reserve = world.Squads.First(squad => squad.Side == 1);
        var initial = Assert.IsType<SiegeInteriorThreat>(SiegeOrders.InteriorThreat(world, intruder.Id));
        intruder.Anchor += FixVec2.FromInts(2, 2);
        var drift = Assert.IsType<SiegeInteriorThreat>(SiegeOrders.InteriorThreat(world, intruder.Id));
        Assert.False(drift.HasMoved(initial.Sector, initial.Post));

        intruder.Anchor = FixVec2.FromInts(172, 119);
        Assert.Equal(decoy.Id, SiegeOrders.InteriorThreatIn(world, SiegeSector.North)?.SquadId);
        var changed = Assert.IsType<SiegeInteriorThreat>(SiegeOrders.InteriorThreat(world, intruder.Id));
        Assert.True(changed.HasMoved(initial.Sector, initial.Post));
        Assert.Equal(SiegeSector.South, changed.Sector);
        var plan = Assert.IsType<SiegeReliefDispatch>(SiegeOrders.PlanInteriorRelief(world, changed.Sector, changed.Post,
            SiegeOrders.Inspect(world), [reserve], [(reserve, initial.Post)], reposition: true));
        Assert.Same(reserve, plan.Squad);
        Assert.Equal(changed.Post, plan.Post);

        intruder.Hidden = true;
        Assert.Null(SiegeOrders.InteriorThreat(world, intruder.Id));
        Assert.Null(SiegeOrders.InteriorThreatIn(world, SiegeSector.South));
    }

    [Theory]
    [InlineData(2, 0, BattleWeather.Clear)]
    [InlineData(4, 4, BattleWeather.Rain)]
    [InlineData(5, 0, BattleWeather.Fog)]
    public void AReserveThatWillMissTheGateCanHoldAnInnerLineWithoutPullingItsGuard(int thickness, int bastions, BattleWeather weather)
    {
        BattleWorld world = Arena(gateHp: 1000, attacker: FixVec2.FromInts(135, 100), ram: true,
            defender: FixVec2.FromInts(146, 100), secondReserve: FixVec2.FromInts(183, 100),
            thickness: thickness, bastions: bastions, weather: weather);
        Squad attacker = world.Squads[0];
        Squad guard = world.Squads.First(squad => squad.Side == 1);
        Squad reserve = world.Squads.Last(squad => squad.Side == 1);
        world.Squads.Single(squad => squad.Side == 1 && world.UnitTypeOf(squad).Stats.IsRanged).Anchor = FixVec2.FromInts(168, 124);

        var pressure = SiegeOrders.Inspect(world);
        var soon = new SiegeOpening(SiegeOpeningKind.GateBreach, 2 * SimClock.BattleTicksPerSecond);
        var direct = Assert.IsType<SiegeReliefDispatch>(SiegeOrders.PlanWallRelief(world, SiegeSector.Gate,
            pressure, squad => squad == reserve, []));
        Assert.Equal(SiegeReliefTiming.AfterOpening, soon.Compare(direct.Seconds));
        Assert.Null(SiegeOrders.PlanFallbackRelief(world, SiegeSector.Gate, soon, direct.Seconds, pressure, [guard], []));
        var line = Assert.IsType<SiegeReliefDispatch>(SiegeOrders.PlanFallbackRelief(world, SiegeSector.Gate,
            soon, direct.Seconds, pressure, [guard, reserve], []));
        Assert.Same(reserve, line.Squad);
        Assert.True(line.Post.X > direct.Post.X);
        Assert.True(line.Seconds + 2 <= direct.Seconds);
        Assert.True(world.InsideWalls(line.Post));
        Assert.False(SiegeOrders.CanHoldReliefPost(world, SiegeSector.Gate, line.Post));
        var inTime = soon with { Ticks = (direct.Seconds + 2) * SimClock.BattleTicksPerSecond };
        Assert.Null(SiegeOrders.PlanFallbackRelief(world, SiegeSector.Gate, inTime, direct.Seconds, pressure, [reserve], []));
        Assert.Null(SiegeOrders.PlanFallbackRelief(world, SiegeSector.Gate, null, direct.Seconds, pressure, [reserve], []));

        attacker.Anchor = line.Post + FixVec2.FromInts(3, 0);
        Assert.Null(SiegeOrders.PlanFallbackRelief(world, SiegeSector.Gate, soon, direct.Seconds,
            SiegeOrders.Inspect(world), [reserve], []));
        attacker.Anchor = FixVec2.FromInts(135, 100);
        Fix64 start = FixVec2.DistanceSquared(reserve.Anchor, line.Post);
        SimCommand order = OrderQueue.ToCommand(reserve.Id, QueuedStep.MoveTo(line.Post));
        world.Advance([order with { Tick = world.Tick, PlayerId = 1 }]);
        for (int tick = 0; tick < SimClock.BattleTicksPerSecond * 2 && !world.IsOver; tick++)
            world.Advance([]);
        Assert.True(FixVec2.DistanceSquared(reserve.Anchor, line.Post) < start);
        Assert.NotEqual(SquadOrderKind.MoveTo, guard.Order);
    }

    [Theory]
    [InlineData(SiegeSector.North, 78)]
    [InlineData(SiegeSector.South, 122)]
    [InlineData(SiegeSector.Gate, 100)]
    public void TheFallbackRaceIncludesCrossingAndTheMarchInside(SiegeSector sector, int row)
    {
        bool gate = sector == SiegeSector.Gate;
        BattleWorld world = Arena(gateHp: 1000, attacker: FixVec2.FromInts(135, row), ram: gate, tower: !gate,
            defender: FixVec2.FromInts(183, row), thickness: gate ? 2 : 4, weather: gate ? BattleWeather.Clear : BattleWeather.Rain);
        SiegeEngine engine = world.Engines.Single(engine => engine.Kind == (gate ? SiegeEngineKind.Ram : SiegeEngineKind.Tower));
        if (!gate)
        {
            Assert.True(world.TryEngineDock(engine, row, out FixVec2 dock));
            engine.Dock = dock;
        }
        engine.Position = engine.Dock;
        engine.State = SiegeEngineState.Docked;

        Squad attacker = world.Squads[0];
        Squad reserve = world.Squads.First(squad => squad.Side == 1);
        FixVec2 post = FixVec2.FromInts(world.GateCentre.X.FloorToInt() + 24, row);
        var fallback = new SiegeReliefDispatch(reserve, sector, post, 3);
        var route = new List<FixVec2>();
        var entry = Assert.IsType<SiegeAssaultRace>(SiegeOrders.ForecastAssaultRace(world, sector, attacker, [], route));
        Fix64 reachesInnerLine = Assert.IsType<Fix64>(SiegeOrders.ForecastEnemyArrivalAtFallback(world, fallback, route));
        Assert.True(reachesInnerLine > entry.AttackSeconds);
        Assert.Equal(SiegeReliefTiming.BeforeOpening, SiegeOrders.CompareInteriorArrival(reachesInnerLine, 1));
        int later = Fix64.Ceiling(reachesInnerLine).FloorToInt() + 2;
        Assert.Equal(SiegeReliefTiming.AfterOpening, SiegeOrders.CompareInteriorArrival(reachesInnerLine, later));

        attacker.Hidden = true;
        Assert.Null(SiegeOrders.ForecastEnemyArrivalAtFallback(world, fallback, route));
        attacker.Hidden = false;
        attacker.Anchor = post + FixVec2.FromInts(2, 0);
        Assert.Equal(Fix64.Zero, SiegeOrders.ForecastEnemyArrivalAtFallback(world, fallback, route));
    }

    [Theory]
    [InlineData(SiegeSector.North, 78)]
    [InlineData(SiegeSector.South, 122)]
    public void AReserveCanTakeTheSecondLineBehindEitherWall(SiegeSector sector, int row)
    {
        BattleWorld world = Arena(gateHp: 1000, attacker: FixVec2.FromInts(135, row),
            defender: FixVec2.FromInts(183, row), thickness: 4);
        Squad reserve = world.Squads.First(squad => squad.Side == 1);
        var pressure = SiegeOrders.Inspect(world);
        var towerDocking = new SiegeOpening(SiegeOpeningKind.TowerDocking, 2 * SimClock.BattleTicksPerSecond);
        var direct = Assert.IsType<SiegeReliefDispatch>(SiegeOrders.PlanWallRelief(world, sector,
            pressure, squad => squad == reserve, []));
        var line = Assert.IsType<SiegeReliefDispatch>(SiegeOrders.PlanFallbackRelief(world, sector,
            towerDocking, direct.Seconds, pressure, [reserve], []));
        Assert.Equal(sector, SiegeOrders.SectorOf(world, line.Post));
        Assert.Equal(row, line.Post.Y.FloorToInt());
        Assert.True(line.Post.X > direct.Post.X);
        Assert.True(line.Seconds + 2 <= direct.Seconds);
    }

    [Theory]
    [InlineData(SiegeSector.North, 77, BattleWeather.Clear, 2)]
    [InlineData(SiegeSector.Gate, 100, BattleWeather.Rain, 4)]
    [InlineData(SiegeSector.South, 122, BattleWeather.Fog, 5)]
    public void AnInteriorReserveTakesTheNearestPostItCanReachFirst(SiegeSector sector, int row, BattleWeather weather, int thickness)
    {
        BattleWorld world = Arena(gateHp: 1000, attacker: FixVec2.FromInts(159, row),
            defender: FixVec2.FromInts(146, 100), secondReserve: FixVec2.FromInts(180, row), thickness: thickness, weather: weather);
        Squad attacker = world.Squads[0];
        Squad reserve = world.Squads.Last(squad => squad.Side == 1);
        var threat = Assert.IsType<SiegeInteriorThreat>(SiegeOrders.InteriorThreat(world, attacker.Id));
        Assert.Equal(sector, threat.Sector);
        SiegePressure[] pressure = SiegeOrders.Inspect(world);
        var direct = Assert.IsType<SiegeReliefDispatch>(SiegeOrders.PlanInteriorRelief(world, sector, threat.Post, pressure, [reserve], []));
        var race = Assert.IsType<SiegeInteriorBlock>(SiegeOrders.PlanInteriorBlock(world, threat, pressure, [reserve], []));

        Assert.Equal(SiegeReliefTiming.BeforeOpening, race.Timing);
        Assert.True(race.DeeperPost);
        Assert.Equal(threat, race.Threat);
        Assert.True(race.Dispatch.Post.X > direct.Post.X);
        Assert.Equal(sector, SiegeOrders.SectorOf(world, race.Dispatch.Post));
        Assert.True(race.EnemySeconds > race.Dispatch.Seconds);
        Assert.Empty(reserve.Path);

        reserve.Anchor = threat.Post + FixVec2.FromInts(0, 1);
        race = Assert.IsType<SiegeInteriorBlock>(
            SiegeOrders.PlanInteriorBlock(world, threat, SiegeOrders.Inspect(world), [reserve], [], reposition: true));
        Assert.False(race.DeeperPost);
        Assert.Equal(SiegeReliefTiming.BeforeOpening, race.Timing);
    }

    [Fact]
    public void OnlyVisibleIntrudersCountWhenTheNearerPostIsAlreadyContested()
    {
        BattleWorld world = Arena(gateHp: 1000, attacker: FixVec2.FromInts(159, 100),
            defender: FixVec2.FromInts(180, 118), secondAttacker: FixVec2.FromInts(181, 103));
        Squad reserve = world.Squads.First(squad => squad.Side == 1);
        var threat = Assert.IsType<SiegeInteriorThreat>(SiegeOrders.InteriorThreat(world, 0));
        var crowded = Assert.IsType<SiegeInteriorBlock>(
            SiegeOrders.PlanInteriorBlock(world, threat, SiegeOrders.Inspect(world), [reserve], []));
        Assert.Equal(SiegeReliefTiming.AfterOpening, crowded.Timing);
        Assert.Equal(0, crowded.EnemySeconds);
        Assert.Equal(threat.Post, crowded.Dispatch.Post);

        world.Squads[1].Hidden = true;
        var clear = Assert.IsType<SiegeInteriorBlock>(SiegeOrders.PlanInteriorBlock(world, threat, SiegeOrders.Inspect(world), [reserve], []));
        Assert.NotEqual(0, clear.EnemySeconds);
        Assert.True(clear.EnemySeconds > crowded.EnemySeconds);
    }

    [Fact]
    public void WallLandingCountsOnlyNearbyAlliesAndDefendersWhoCanCoverThatCrossing()
    {
        const int watchedRow = 76, openRow = 128;
        BattleWorld world = Arena(200, FixVec2.FromInts(40, watchedRow), secondAttacker: FixVec2.FromInts(40, openRow));
        FixVec2 watched = SiegeOrders.Landing(world, watchedRow);
        FixVec2 open = SiegeOrders.Landing(world, openRow);
        Squad waiting = world.Squads[0], vanguard = world.Squads[1];
        Squad guard = world.Squads[2], archer = world.Squads[3];
        vanguard.Anchor = watched;
        guard.Anchor = watched + FixVec2.FromInts(3, 0);
        archer.Anchor = watched + FixVec2.FromInts(2, 1);
        archer.Hidden = true;

        SiegeWallLanding threatened = SiegeOrders.InspectWallLanding(world, watchedRow);
        Assert.Equal(watched, threatened.Landing);
        Assert.True(world.InsideWalls(threatened.InsideEdge));
        Assert.Equal(1, threatened.FriendlySquads);
        Assert.Equal(guard.Alive, threatened.VisibleDefenders);
        Assert.Equal(0, SiegeOrders.InspectWallLanding(world, openRow).VisibleDefenders);

        archer.Hidden = false;
        guard.Anchor = waiting.Anchor;
        vanguard.Anchor = open;
        SiegeWallLanding uncovered = SiegeOrders.InspectWallLanding(world, watchedRow);
        Assert.Equal(0, uncovered.FriendlySquads);
        Assert.Equal(archer.Alive, uncovered.VisibleDefenders);
        Assert.Equal(1, SiegeOrders.InspectWallLanding(world, openRow).FriendlySquads);
    }

    private static BattleWorld Arena(int gateHp, FixVec2 attacker, bool ram = false, FixVec2? defender = null, bool tower = false,
        int thickness = 2, BattleWeather weather = BattleWeather.Clear, int bastions = 0, FixVec2? secondReserve = null,
        Battlefield? field = null, FixVec2? secondAttacker = null, FixVec2? thirdAttacker = null, FixVec2? thirdReserve = null)
    {
        ContentId hanmoe = ContentId.Parse("core:culture/hanmoe");
        ContentId cheonwon = ContentId.Parse("core:culture/cheonwon");
        field ??= Battlefield.WithWorks(Battlefield.Flat(200), BattleSetup.SiegeWallX, 4, thickness, bastions);
        ContentId attackerType = ContentId.Parse("core:unit/hanmoe_infantry");
        var attackers = new List<SquadSetup> { new(attackerType, 18, attacker, Fix64.Zero) };
        if (secondAttacker.HasValue)
        {
            attackers.Add(new SquadSetup(attackerType, 18, secondAttacker.Value, Fix64.Zero));
        }

        if (thirdAttacker.HasValue)
            attackers.Add(new SquadSetup(attackerType, 18, thirdAttacker.Value, Fix64.Zero));

        var attack = new ArmySetup(0, hanmoe, attackers);
        var defenders = new List<SquadSetup>
        {
            new(ContentId.Parse("core:unit/cheonwon_infantry"), 30, defender ?? FixVec2.FromInts(165, 105), Fix64.Pi),
            new(ContentId.Parse("core:unit/cheonwon_archer"), 20, FixVec2.FromInts(155, 110), Fix64.Pi),
        };
        if (secondReserve.HasValue)
        {
            defenders.Add(new SquadSetup(ContentId.Parse("core:unit/cheonwon_infantry"), 24, secondReserve.Value, Fix64.Pi));
        }

        if (thirdReserve.HasValue)
            defenders.Add(new SquadSetup(ContentId.Parse("core:unit/cheonwon_infantry"), 26, thirdReserve.Value, Fix64.Pi));

        var defense = new ArmySetup(1, cheonwon, defenders);
        return BattleWorld.Create(new BattleSetup(Content.Value, 8, attack, defense, field: field, weather: weather)
        {
            GateHp = gateHp,
            Kit = new SiegeKit(ram ? 1 : 0, tower ? 1 : 0, 1),
        });
    }

    private static void March(BattleWorld world, FixVec2 goal, Func<bool> stop)
    {
        SimCommand order = OrderQueue.ToCommand(0, QueuedStep.MoveTo(goal));
        world.Advance(new[] { order with { Tick = world.Tick } });
        for (int tick = 0; tick < 900 && !stop() && !world.IsOver; tick++)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
    }
}
