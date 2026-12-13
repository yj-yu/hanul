using Hanul.Shared.Command;
using Hanul.Sim.Battle;
using Hanul.Sim.Battle.Ai;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class BattleSiegeAiTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private static readonly ContentId Infantry = ContentId.Parse("core:unit/hanmoe_infantry");
    private static readonly ContentId Guard = ContentId.Parse("core:unit/cheonwon_infantry");

    [Fact]
    public void AnOpenWideGateSpreadsTheAssaultAcrossTheOpening()
    {
        const int size = 200;
        Battlefield field = Battlefield.WithWorks(Battlefield.Flat(size), BattleSetup.SiegeWallX, 5, 3, 0);
        var attackers = new ArmySetup(0, Hanmoe, new[] {
            new SquadSetup(Infantry, 18, FixVec2.FromInts(124, 99), Fix64.Zero),
            new SquadSetup(Infantry, 18, FixVec2.FromInts(124, 100), Fix64.Zero),
            new SquadSetup(Infantry, 18, FixVec2.FromInts(124, 101), Fix64.Zero),
        });
        var defenders = new ArmySetup(1, Cheonwon, new[] {
            new SquadSetup(Guard, 30, FixVec2.FromInts(180, 100), Fix64.Pi),
        });
        BattleWorld world = BattleWorld.Create(new BattleSetup(Content.Value, 25, attackers, defenders, field: field) { GateHp = 0 });
        BattleAi ai = Ready(world, 0);
        List<SimCommand> orders = ai.Think(world);
        SquadOrderCommand[] advance = orders.OfType<SquadOrderCommand>().Where(o => o.Order == SquadOrderKind.MoveTo).ToArray();
        Assert.Equal(3, advance.Length);
        Assert.Equal(3, advance.Select(o => o.TargetPosition.Y.FloorToInt()).Distinct().Count());
        Assert.All(advance, order =>
        {
            int row = order.TargetPosition.Y.FloorToInt();
            Assert.Equal(Ground.Gate, world.Field.At(world.WallFaceX(row), row));
        });

        var entered = new Dictionary<int, int>();
        world.Advance(orders);
        for (int tick = 0; tick < 400 && entered.Count < advance.Length; tick++)
        {
            foreach (Squad unit in world.Squads.Take(3))
            {
                if (world.Field.At(unit.Anchor) == Ground.Gate)
                {
                    entered.TryAdd(unit.Id, unit.Anchor.Y.FloorToInt());
                }
            }

            world.Advance(Array.Empty<SimCommand>());
        }

        Assert.Equal(3, entered.Count);
        Assert.True(entered.Values.Distinct().Count() >= 2);
    }

    [Fact]
    public void AReserveShiftsTowardTheVisiblePressureAtAnOpenGate()
    {
        Battlefield field = Battlefield.WithWorks(Battlefield.Flat(200), BattleSetup.SiegeWallX, 4, 4, 4);
        BattleWorld world = Arena(0, SiegeKit.None, FixVec2.FromInts(124, 105), attackerSize: 80, terrainLayout: field);
        world.Squads[0].Anchor = FixVec2.FromInts(124, 105);
        Squad reserve = world.Squads[2];
        reserve.Anchor = world.GateCentre + FixVec2.FromInts(5, 0);
        int pressure = Assert.IsType<int>(world.OpenGatePressureRow());
        Assert.True(pressure > world.GateCentre.Y.FloorToInt());
        Assert.Equal(pressure, Hanul.Shared.Command.SiegeOrders.ReinforcementPost(world,
            Hanul.Shared.Command.SiegeSector.Gate, depth: 5).Y.FloorToInt());

        BattleAi ai = Ready(world, 1);
        SquadOrderCommand response = Assert.Single(ai.Think(world).OfType<SquadOrderCommand>(), order => order.SquadId == reserve.Id);
        Assert.Equal(SquadOrderKind.MoveTo, response.Order);
        Assert.Equal(pressure, response.TargetPosition.Y.FloorToInt());

        world.Squads[0].Hidden = true;
        Assert.Null(world.OpenGatePressureRow());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheNearestReadyAttackerShieldsATowerFromAVisibleSortie(bool hidden)
    {
        Battlefield field = Battlefield.WithWorks(Battlefield.Flat(200), BattleSetup.SiegeWallX, 4, 4, 4);
        var attackers = new ArmySetup(0, Hanmoe, new[] {
            new SquadSetup(Infantry, 30, FixVec2.FromInts(116, 81), Fix64.Zero),
            new SquadSetup(Infantry, 30, FixVec2.FromInts(116, 115), Fix64.Zero),
        });
        var defenders = new ArmySetup(1, Cheonwon, new[] {
            new SquadSetup(Guard, 24, FixVec2.FromInts(149, 86), Fix64.Pi),
        });
        BattleWorld world = BattleWorld.Create(new BattleSetup(Content.Value, 25, attackers, defenders, field: field)
        {
            GateHp = 30000, Kit = new SiegeKit(0, 1, 0),
        });
        SiegeEngine tower = Assert.Single(world.Engines);
        Assert.True(world.TryEngineDock(tower, 80, out FixVec2 dock));
        tower.Position = tower.Dock = dock;
        tower.State = SiegeEngineState.Docked;
        Squad nearer = world.Squads[0];
        Squad farther = world.Squads[1];
        Squad sortie = world.Squads[2];
        BattleAi ai = Ready(world, 0);
        nearer.Anchor = FixVec2.FromInts(116, 81);
        farther.Anchor = FixVec2.FromInts(116, 115);
        sortie.Anchor = FixVec2.FromInts(126, 83);
        sortie.Order = SquadOrderKind.SabotageEngine;
        sortie.TargetSquadId = tower.Id;
        sortie.Hidden = hidden;

        List<SimCommand> orders = ai.Think(world);
        SquadOrderCommand[] intercepts = orders.OfType<SquadOrderCommand>()
            .Where(order => order.Order == SquadOrderKind.Attack && order.TargetSquadId == sortie.Id).ToArray();
        if (hidden)
        {
            Assert.Empty(intercepts);
            return;
        }

        Assert.Equal(nearer.Id, Assert.Single(intercepts).SquadId);
        Assert.Contains(orders.OfType<SquadOrderCommand>(), order => order.SquadId == farther.Id && order.Order == SquadOrderKind.MoveTo);
        world.Advance(orders);
        sortie.Order = SquadOrderKind.RecallSortie;
        while (world.Tick % SimClock.BattleTicksPerSecond != 0)
        {
            world.Advance(Array.Empty<SimCommand>());
        }

        Assert.Contains(ai.Think(world).OfType<SquadOrderCommand>(), order => order.SquadId == nearer.Id && order.Order == SquadOrderKind.MoveTo);
    }

    [Fact]
    public void GateStrengthAndDestroyedEquipmentChangeTheAssaultRoute()
    {
        BattleWorld weak = Arena(6000, new SiegeKit(1, 0, 1), FixVec2.FromInts(100, 93));
        weak.Engines.Single(engine => engine.Kind == SiegeEngineKind.Ram).Position = FixVec2.FromInts(120, 100);
        BattleWorld strong = Arena(60000, new SiegeKit(0, 0, 1), FixVec2.FromInts(100, 93));
        var weakAi = Ready(weak, 0);
        var strongAi = Ready(strong, 0);
        SquadOrderCommand gate = Assert.Single(weakAi.Think(weak).OfType<SquadOrderCommand>());
        SquadOrderCommand wall = Assert.Single(strongAi.Think(strong).OfType<SquadOrderCommand>());
        Assert.Equal(weak.GateCentre.Y, gate.TargetPosition.Y);
        Assert.True(weak.InsideWalls(gate.TargetPosition));
        Assert.Equal(strong.Engines.Single().Dock.Y.FloorToInt(), wall.TargetPosition.Y.FloorToInt());
        Assert.False(strong.InsideWalls(wall.TargetPosition));

        strong.Engines.Single().State = SiegeEngineState.Destroyed;
        SquadOrderCommand fallback = Assert.Single(strongAi.Think(strong).OfType<SquadOrderCommand>());
        Assert.Equal(strong.GateCentre.Y, fallback.TargetPosition.Y);
        Assert.True(strong.InsideWalls(fallback.TargetPosition));
    }

    [Theory]
    [InlineData(12000, 120, false, true)]
    [InlineData(12000, 98, false, false)]
    [InlineData(12000, 120, true, false)]
    [InlineData(24000, 120, false, false)]
    public void FootAssaultWeighsRamArrivalAgainstGateStrengthAndDefenders(int gateHp, int start, bool contested, bool takeGate)
    {
        Battlefield field = Battlefield.WithWorks(Battlefield.Flat(200), BattleSetup.SiegeWallX, 4, 4, 0);
        var attackers = new ArmySetup(0, Hanmoe, new[] { new SquadSetup(Infantry, 24, FixVec2.FromInts(129, 97), Fix64.Zero) });
        var guards = new ArmySetup(1, Cheonwon, new[] { new SquadSetup(Guard, 8, FixVec2.FromInts(134, 100), Fix64.Pi) });
        BattleWorld world = BattleWorld.Create(new BattleSetup(Content.Value, 10, attackers, guards, field: field)
        {
            GateHp = gateHp,
            Kit = new SiegeKit(1, 0, 1),
        });
        SiegeEngine ram = world.Engines[0];
        ram.Position = contested ? ram.Dock : FixVec2.FromInts(start, 100);
        ram.State = contested ? SiegeEngineState.Docked : SiegeEngineState.Moving;
        BattleAi ai = Ready(world, 0);

        Assert.Equal(contested, world.IsEngineContested(ram));
        Assert.Equal(contested, world.PreviewRamBreachTicks(ram, approachTicks: 15) is null);
        SquadOrderCommand advance = Assert.Single(ai.Think(world).OfType<SquadOrderCommand>());
        int expectedRow = takeGate ? world.GateCentre.Y.FloorToInt() : world.Engines[1].Dock.Y.FloorToInt();
        Assert.Equal(expectedRow, advance.TargetPosition.Y.FloorToInt());
    }

    [Fact]
    public void SiegeTowerReroutesFromAConcentratedGarrisonUsingAnOrdinaryDeployOrder()
    {
        Battlefield field = Battlefield.WithWorks(Battlefield.Flat(200), BattleSetup.SiegeWallX, 3, 4, 4);
        var attackers = new ArmySetup(0, Hanmoe, new[] { new SquadSetup(Infantry, 32, FixVec2.FromInts(92, 86), Fix64.Zero) });
        var defenders = new ArmySetup(1, Cheonwon, new[] { new SquadSetup(Guard, 90, FixVec2.FromInts(142, 76), Fix64.Pi) });
        var setup = new BattleSetup(Content.Value, 10, attackers, defenders, field: field) { Kit = new SiegeKit(0, 2, 0) };
        BattleWorld world = BattleWorld.Create(setup);
        SiegeEngine north = world.Engines[0];
        int guardedRow = north.Dock.Y.FloorToInt();
        var ai = new BattleAi(0, 0, 9);
        List<SimCommand> orders = ai.Think(world);

        SiegeEngineOrderCommand deploy = Assert.Single(orders.OfType<SiegeEngineOrderCommand>(), o => o.EngineId == north.Id);
        Assert.Equal(SiegeEngineOrderKind.Deploy, deploy.Order);
        Assert.InRange(Math.Abs(deploy.Row - guardedRow), 6, 24);
        Assert.True(world.TryEngineDock(north, deploy.Row, out FixVec2 expected));
        world.Advance(orders);

        Assert.Equal(expected, north.Dock);
        Assert.True(Math.Abs(north.Dock.Y.FloorToInt() - world.Engines[1].Dock.Y.FloorToInt()) > 2 * SiegeRules.TowerReach);
    }

    [Theory]
    [InlineData(93)]
    [InlineData(113)]
    public void ASiegeTowerUsesAnIsolatedDockWhenItsOriginalApproachIsFlooded(int isolated)
    {
        const int size = 200;
        Battlefield walls = Battlefield.WithWall(Battlefield.Flat(size), BattleSetup.SiegeWallX);
        byte[] cells = walls.Cells.ToArray();
        for (int row = 40; row <= 150; row++)
        {
            if (row != isolated)
            {
                cells[row * size + BattleSetup.SiegeWallX - 2] = (byte)Ground.Water;
            }
        }

        Battlefield field = Battlefield.FromCells(size, Terrain.River, cells);
        var attackers = new ArmySetup(0, Hanmoe, new[] { new SquadSetup(Infantry, 32, FixVec2.FromInts(94, isolated), Fix64.Zero) });
        var defenders = new ArmySetup(1, Cheonwon, new[] { new SquadSetup(Guard, 24, FixVec2.FromInts(155, 100), Fix64.Pi) });
        var setup = new BattleSetup(Content.Value, 17, attackers, defenders, field: field) { Kit = new SiegeKit(0, 1, 0) };
        BattleWorld world = BattleWorld.Create(setup);
        SiegeEngine tower = Assert.Single(world.Engines);
        Assert.Equal(SiegeEngineState.Holding, tower.State);
        Assert.False(world.EngineHasRoute(tower));

        var ai = new BattleAi(0, 0, 9);
        List<SimCommand> orders = ai.Think(world);
        SiegeEngineOrderCommand deploy = Assert.Single(orders.OfType<SiegeEngineOrderCommand>());
        Assert.Equal(tower.Id, deploy.EngineId);
        Assert.Equal(isolated, deploy.Row);
        world.Advance(orders);
        Assert.Equal(SiegeEngineState.Moving, tower.State);
        Assert.True(world.EngineHasRoute(tower));
        for (int i = 0; i < SimClock.BattleTicks(90) && tower.State == SiegeEngineState.Moving; i++)
        {
            world.Advance(Array.Empty<SimCommand>());
            Assert.NotEqual(Ground.Water, world.GroundAt(tower.Position));
        }

        Assert.Equal(SiegeEngineState.Docked, tower.State);
        Assert.Equal(isolated, tower.Position.Y.FloorToInt());
    }

    [Fact]
    public void AWaitingTowerTakesTheOnlyDryLaneAfterTheTowerAheadIsDestroyed()
    {
        const int size = 200;
        const int dryLane = 113;
        Battlefield wall = Battlefield.WithWall(Battlefield.Flat(size), BattleSetup.SiegeWallX);
        byte[] cells = wall.Cells.ToArray();
        for (int row = 40; row <= 150; row++)
        {
            if (row != dryLane)
            {
                cells[row * size + BattleSetup.SiegeWallX - 2] = (byte)Ground.Water;
            }
        }

        var attack = new ArmySetup(0, Hanmoe, new[] { new SquadSetup(Infantry, 30, FixVec2.FromInts(90, dryLane), Fix64.Zero) });
        var defense = new ArmySetup(1, Cheonwon, new[] { new SquadSetup(Guard, 26, FixVec2.FromInts(156, 100), Fix64.Pi) });
        var setup = new BattleSetup(Content.Value, 17, attack, defense, field: Battlefield.FromCells(size, Terrain.River, cells))
        {
            Kit = new SiegeKit(0, 2, 0),
        };
        BattleWorld world = BattleWorld.Create(setup);
        SiegeEngine waiting = world.Engines[0];
        SiegeEngine docked = world.Engines[1];
        waiting.State = SiegeEngineState.Holding;
        FixVec2 dock = FixVec2.FromInts(BattleSetup.SiegeWallX - 1, dryLane);
        docked.Dock = dock;
        docked.Position = dock;
        docked.State = SiegeEngineState.Docked;
        Assert.False(world.TryEngineDock(waiting, dryLane, out _));

        var ai = new BattleAi(0, 0, 9);
        Assert.DoesNotContain(ai.Think(world).OfType<SiegeEngineOrderCommand>(), order => order.EngineId == waiting.Id);
        while (world.Tick < SimClock.BattleTicks(8))
        {
            world.Advance(Array.Empty<SimCommand>());
        }
        Assert.DoesNotContain(ai.Think(world).OfType<SiegeEngineOrderCommand>(), order => order.EngineId == waiting.Id);

        docked.State = SiegeEngineState.Destroyed;
        docked.Hp = 0;
        while (world.Tick < SimClock.BattleTicks(16))
        {
            world.Advance(Array.Empty<SimCommand>());
        }
        Assert.True(world.TryEngineDock(waiting, dryLane, out _));

        List<SimCommand> orders = ai.Think(world);
        SiegeEngineOrderCommand deploy = Assert.Single(orders.OfType<SiegeEngineOrderCommand>(), order => order.EngineId == waiting.Id);
        Assert.Equal(dryLane, deploy.Row);
        world.Advance(orders);
        Assert.Equal(SiegeEngineState.Moving, waiting.State);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnAiTowerTradesADirectApproachForAFasterRoad(bool useRoad)
    {
        const int size = 200;
        const int original = 76;
        const int road = 79;
        const int start = 82;
        Battlefield walls = Battlefield.WithWall(Battlefield.Flat(size), BattleSetup.SiegeWallX);
        byte[] cells = walls.Cells.ToArray();
        if (useRoad)
        {
            int approach = BattleSetup.SiegeWallX - start;
            Array.Fill(cells, (byte)Ground.Ford, original * size + start, approach);
            Array.Fill(cells, (byte)Ground.Road, (road - 1) * size + start, approach);
            Array.Fill(cells, (byte)Ground.Road, road * size + start, approach);
        }

        Battlefield field = Battlefield.FromCells(size, Terrain.River, cells);
        var attackers = new ArmySetup(0, Hanmoe, new[] { new SquadSetup(Infantry, 32, FixVec2.FromInts(start, original), Fix64.Zero) });
        var defenders = new ArmySetup(1, Cheonwon, new[] { new SquadSetup(Guard, 24, FixVec2.FromInts(155, 100), Fix64.Pi) });
        BattleWorld world = BattleWorld.Create(new BattleSetup(Content.Value, 17, attackers, defenders, field: field)
        {
            Kit = new SiegeKit(0, 1, 0),
        });
        SiegeEngine tower = Assert.Single(world.Engines);
        Assert.True(world.TryEngineDock(tower, original, out FixVec2 dock));
        tower.Dock = dock;
        tower.Position = FixVec2.FromInts(start, original);

        var route = new List<FixVec2>();
        Assert.True(world.PreviewEngineTravel(tower, original, route, out Fix64 straightTime));
        Assert.True(world.PreviewEngineTravel(tower, road, route, out Fix64 roadTime));
        Assert.Equal(useRoad, roadTime < straightTime);
        var ai = new BattleAi(0, 0, 9);
        List<SimCommand> orders = ai.Think(world);
        world.Advance(orders);

        Assert.Equal(useRoad ? road : original, tower.Dock.Y.FloorToInt());
    }

    [Fact]
    public void WholeArmyDelegationControlsSiegeEquipmentUntilItIsReclaimed()
    {
        const int size = 200;
        Battlefield field = Battlefield.WithWall(Battlefield.Flat(size), BattleSetup.SiegeWallX);
        var attackers = new ArmySetup(0, Hanmoe, [new SquadSetup(Infantry, 32, FixVec2.FromInts(82, 76), Fix64.Zero)]);
        var defenders = new ArmySetup(1, Cheonwon, [new SquadSetup(Guard, 24, FixVec2.FromInts(155, 100), Fix64.Pi)]);
        BattleWorld world = BattleWorld.Create(new BattleSetup(Content.Value, 17, attackers, defenders, field: field)
        {
            Kit = new SiegeKit(0, 1, 0),
        });
        SiegeEngine tower = Assert.Single(world.Engines);
        tower.State = SiegeEngineState.Holding;
        var aide = new BattleAide(0, 9);
        Assert.DoesNotContain(aide.Think(world, 0).Orders, order => order is SiegeEngineOrderCommand);
        aide.SetArmyControl(true);
        Assert.Contains(aide.Think(world, 0).Orders, order => order is SiegeEngineOrderCommand
            { EngineId: var id, Order: SiegeEngineOrderKind.Deploy } && id == tower.Id);
        var besidePlayer = new BattleAide(0, 9);
        besidePlayer.SetArmyControl(true);
        besidePlayer.TakeBackEngine(tower.Id);
        Assert.DoesNotContain(besidePlayer.Think(world, 0).Orders, order => order is SiegeEngineOrderCommand);
    }

    [Fact]
    public void AssaultEnginesAvoidTheRangeOfAnArmedBastion()
    {
        BattleWorld armed = BastionApproach();
        BattleWorld blinded = BastionApproach();
        blinded.Squads[1].BlindTicks = 20;

        int armedRow = PlannedEngineRow(armed, new BattleAi(0, 0, 19));
        int blindedRow = PlannedEngineRow(blinded, new BattleAi(0, 0, 19));
        int bastion = armed.Squads[1].Anchor.Y.FloorToInt();
        Assert.True(Math.Abs(armedRow - bastion) > Math.Abs(blindedRow - bastion));
        Assert.True(armed.TryEngineDock(armed.Engines[0], armedRow, out _));
    }

    [Fact]
    public void EngineRiskPreviewMarksOnlyThePartOfTheRouteCoveredByVisibleArchers()
    {
        BattleWorld world = BastionApproach();
        SiegeEngine tower = world.Engines[0];
        var route = new List<FixVec2>();
        Assert.True(world.PreviewEngineRoute(tower, tower.Dock.Y.FloorToInt(), route));

        var threats = new EngineRouteThreats();
        threats.Observe(world);
        var spans = new List<EngineRouteThreats.Span>();
        threats.CollectExposedSpans(tower.Position, route, spans);
        Assert.False(threats.Covers(tower.Position));
        Assert.True(threats.Covers(tower.Dock));
        Assert.NotEmpty(spans);
        Assert.All(spans, span => Assert.True(span.From.X > tower.Position.X && span.From.X < span.To.X));
        Assert.True(threats.ExposureScore(tower.Position, route) > Fix64.Zero);

        world.Squads[1].Hidden = true;
        threats.Observe(world);
        threats.CollectExposedSpans(tower.Position, route, spans);
        Assert.Empty(spans);
        Assert.False(threats.Covers(tower.Dock));
        Assert.Equal(Fix64.Zero, threats.ExposureScore(tower.Position, route));
    }

    [Fact]
    public void SortieRiskPreviewMarksOnlyTheVisibleEnemyArchersCoveringTheMarch()
    {
        Battlefield field = Battlefield.WithWorks(Battlefield.Flat(200), BattleSetup.SiegeWallX, 2, 4, 4);
        var attackers = new ArmySetup(0, Hanmoe, new[] {
            new SquadSetup(ContentId.Parse("core:unit/hanmoe_archer"), 20, FixVec2.FromInts(110, 100), Fix64.Zero),
        });
        var defenders = new ArmySetup(1, Cheonwon, new[] {
            new SquadSetup(ContentId.Parse("core:unit/cheonwon_archer"), 20, FixVec2.FromInts(116, 90), Fix64.Pi),
            new SquadSetup(Guard, 24, FixVec2.FromInts(145, 100), Fix64.Pi),
        });
        var world = BattleWorld.Create(new BattleSetup(Content.Value, 19, attackers, defenders, field: field) { GateHp = 30000 });
        var threats = new EngineRouteThreats();
        var spans = new List<EngineRouteThreats.Span>();
        FixVec2 start = FixVec2.FromInts(116, 85);
        FixVec2 end = FixVec2.FromInts(116, 115);
        FixVec2[] route = { end };

        threats.ObserveSortieArchers(world);
        threats.CollectExposedSpans(start, route, spans);

        var span = Assert.Single(spans);
        Assert.Equal(start.X, span.From.X);
        Assert.Equal(start.X, span.To.X);
        Assert.True(span.From.Y > Fix64.FromInt(90));
        Assert.True(span.To.Y < end.Y);
        Assert.True(span.From.Y < Fix64.FromInt(100) && span.To.Y > Fix64.FromInt(100));

        world.Squads[0].Hidden = true;
        threats.ObserveSortieArchers(world);
        threats.CollectExposedSpans(start, route, spans);
        Assert.Empty(spans);
    }

    [Fact]
    public void ASecondTowerCannotUseAnAssignedCrossingUntilTheTowerFalls()
    {
        BattleWorld world = Arena(30000, new SiegeKit(0, 2, 0), FixVec2.FromInts(80, 80));
        SiegeEngine tower = world.Engines[0];
        SiegeEngine other = world.Engines[1];
        int original = tower.Dock.Y.FloorToInt();
        int alternate = original - 12;
        Assert.True(world.TryEngineDock(tower, alternate, out _));
        tower.Position = tower.Dock - FixVec2.FromInts(5, 0);
        other.Dock = tower.Dock;
        other.State = SiegeEngineState.Moving;
        int[] rows = { original, alternate };
        var advice = new EngineRouteThreats();

        Assert.True(world.TowerLaneInUse(tower, original));
        Assert.Equal(alternate, advice.RecommendDock(world, tower, rows));
        Assert.Equal(-1, advice.RecommendDock(world, tower, new[] { original }));
        Assert.False(world.TryEngineDock(tower, original, out _));

        other.State = SiegeEngineState.Holding;
        other.Position = other.Dock - FixVec2.FromInts(20, 0);
        Assert.True(world.TowerLaneInUse(tower, original));
        Assert.Equal(alternate, advice.RecommendDock(world, tower, rows));

        other.State = SiegeEngineState.Destroyed;
        Assert.False(world.TowerLaneInUse(tower, original));
        Assert.True(world.TryEngineDock(tower, original, out _));
        Assert.Equal(original, advice.RecommendDock(world, tower, rows));
    }

    [Fact]
    public void ARecommendedDockAccountsForExposureAndLeavesTheEngineOrderUntouched()
    {
        BattleWorld world = BastionApproach(archerCount: 40);
        SiegeEngine tower = world.Engines[0];
        var threats = new EngineRouteThreats();
        int original = tower.Dock.Y.FloorToInt();
        var rows = new[] { 0, original, 79 };

        Assert.Equal(79, threats.RecommendDock(world, tower, rows));
        Assert.Equal(original, tower.Dock.Y.FloorToInt());
        Assert.Equal(-1, threats.RecommendDock(world, tower, new[] { 0 }));

        world.Squads[1].Hidden = true;
        Assert.Equal(original, threats.RecommendDock(world, tower, rows));
        Assert.Equal(original, tower.Dock.Y.FloorToInt());
    }

    [Fact]
    public void ARecommendedTowerDockAccountsForLandingGuardsAndTheSelectedSquad()
    {
        BattleWorld world = Arena(60000, new SiegeKit(0, 1, 0), FixVec2.FromInts(95, 88));
        SiegeEngine tower = Assert.Single(world.Engines);
        int original = tower.Dock.Y.FloorToInt();
        int alternate = original + 12;
        tower.Position = FixVec2.FromInts(tower.Position.X.FloorToInt(), original + 6);
        int[] rows = { original, alternate };
        Squad[] assault = { world.Squads[0] };
        var advice = new EngineRouteThreats();

        Assert.Equal(original, advice.RecommendDock(world, tower, rows));
        Assert.Equal(alternate, advice.RecommendDock(world, tower, rows, assault));

        foreach (Squad guard in world.Squads.Where(squad => squad.Side == 1))
        {
            guard.Anchor = new FixVec2(world.GateCentre.X, Fix64.FromInt(original));
        }

        Assert.Equal(72, EngineRouteThreats.TowerLandingGuards(world, original));
        Assert.Equal(0, EngineRouteThreats.TowerLandingGuards(world, alternate));
        Assert.Equal(alternate, advice.RecommendDock(world, tower, rows));
        Assert.Equal(original, tower.Dock.Y.FloorToInt());
    }

    [Fact]
    public void TowerDockPlanningFavorsTheThinnerCurtainWhenTheApproachesAreComparable()
    {
        const int size = 200;
        const int thin = 82;
        const int thick = 85;
        const int original = 94;
        const int wall = BattleSetup.SiegeWallX;
        byte[] cells = Battlefield.Flat(size).Cells.ToArray();
        cells[76 * size + wall - 12] = (byte)Ground.Hill;
        Array.Fill(cells, (byte)Ground.Ford, thick * size + 100, 6);
        Battlefield ground = Battlefield.FromCells(size, Terrain.Hills, cells);
        Battlefield field = Battlefield.WithWorks(ground, wall, 3, 4, 0, ridgeCurtain: true);
        FixVec2 start = new(Fix64.FromInt(92), Fix64.FromInt(thick) + Fix64.FromFraction(3, 10));
        FixVec2 infantry = new(start.X, Fix64.FromFraction(thin + thick, 2));
        var attackers = new ArmySetup(0, Hanmoe, new[] { new SquadSetup(Infantry, 32, infantry, Fix64.Zero) });
        var defenders = new ArmySetup(1, Cheonwon, new[] { new SquadSetup(Guard, 24, FixVec2.FromInts(155, 150), Fix64.Pi) });
        BattleWorld world = BattleWorld.Create(new BattleSetup(Content.Value, 19, attackers, defenders, field: field)
        {
            Kit = new SiegeKit(0, 1, 0),
        });
        SiegeEngine tower = Assert.Single(world.Engines);
        tower.Position = start;
        Assert.True(world.TryEngineDock(tower, original, out FixVec2 dock));
        tower.Dock = dock;
        Assert.Equal(3, world.WallInsideX(thin) - world.WallFaceX(thin));
        Assert.Equal(4, world.WallInsideX(thick) - world.WallFaceX(thick));

        var route = new List<FixVec2>();
        Assert.True(world.PreviewEngineTravel(tower, thin, route, out Fix64 thinTravel));
        Assert.True(world.PreviewEngineTravel(tower, thick, route, out Fix64 thickTravel));
        Assert.True(thinTravel > thickTravel, $"thin={thinTravel}, thick={thickTravel}");
        var advice = new EngineRouteThreats();
        int[] rows = { thick, thin };
        Assert.True(thin == advice.RecommendDock(world, tower, rows), $"thin={thinTravel}, thick={thickTravel}");
        Assert.Equal(thin, PlannedEngineRow(world, new BattleAi(0, 0, 9)));

        world.Squads[1].Anchor = FixVec2.FromInts(wall + 3, thin - 8);
        Assert.Equal(24, EngineRouteThreats.TowerLandingGuards(world, thin));
        Assert.Equal(0, EngineRouteThreats.TowerLandingGuards(world, thick));
        Assert.Equal(thick, advice.RecommendDock(world, tower, rows));
    }

    [Fact]
    public void AStillDistantTowerDivertsOnceWhenArchersTakeUpTheBastion()
    {
        BattleWorld world = BastionApproach(archerCount: 40);
        SiegeEngine tower = world.Engines[0];
        Squad archers = world.Squads[1];
        FixVec2 bastion = archers.Anchor;
        archers.Anchor = FixVec2.FromInts(152, 120);
        var ai = new BattleAi(0, 0, 19);
        world.Advance(ai.Think(world));
        int original = tower.Dock.Y.FloorToInt();
        while (world.Tick < SimClock.BattleTicks(24))
        {
            world.Advance(Array.Empty<SimCommand>());
        }

        Assert.Equal(SiegeEngineState.Moving, tower.State);
        archers.Anchor = bastion;
        List<SimCommand> revised = ai.Think(world);
        SiegeEngineOrderCommand deploy = Assert.Single(revised.OfType<SiegeEngineOrderCommand>());
        int row = bastion.Y.FloorToInt();
        Assert.True(Math.Abs(deploy.Row - row) > Math.Abs(original - row),
            $"The first plan used row {original}, the second used {deploy.Row}, bastion at {row}.");
        world.Advance(revised);
        Assert.Equal(deploy.Row, tower.Dock.Y.FloorToInt());
    }

    [Fact]
    public void AHeavilyDamagedTowerPullsBackAndReturnsOnAnUncoveredApproach()
    {
        BattleWorld world = BastionApproach(archerCount: 1);
        SiegeEngine tower = Assert.Single(world.Engines);
        tower.Position = tower.Dock;
        tower.State = SiegeEngineState.Docked;
        tower.Hp = SiegeRules.MaxHp(tower.Kind) / 4;
        int exposedRow = tower.Dock.Y.FloorToInt();
        var threats = new EngineRouteThreats();
        threats.Observe(world);
        Assert.True(threats.Covers(tower.Position));

        var ai = new BattleAi(0, 0, 19);
        List<SimCommand> initial = ai.Think(world);
        Assert.Equal(SiegeEngineOrderKind.Withdraw, Assert.Single(initial.OfType<SiegeEngineOrderCommand>()).Order);
        world.Advance(initial);
        Assert.Equal(SiegeEngineState.Withdrawing, tower.State);

        SiegeEngineOrderCommand? redeploy = null;
        int reachedRear = -1;
        for (int i = 0; i < SimClock.BattleTicks(55) && redeploy is null; i++)
        {
            List<SimCommand> orders = ai.Think(world);
            if (reachedRear < 0 && tower.State == SiegeEngineState.Withdrawn)
            {
                reachedRear = world.Tick;
            }

            redeploy = orders.OfType<SiegeEngineOrderCommand>().SingleOrDefault();
            if (redeploy is not null)
            {
                Assert.Equal(SiegeEngineState.Withdrawn, tower.State);
                Assert.Equal(SiegeEngineOrderKind.Deploy, redeploy.Order);
                Assert.NotEqual(exposedRow, redeploy.Row);
                Assert.True(reachedRear > 0 && world.Tick >= reachedRear + SimClock.BattleTicks(6));
                var waypoints = new List<FixVec2>();
                Assert.True(world.PreviewEngineTravel(tower, redeploy.Row, waypoints, out _));
                threats.Observe(world);
                Assert.Equal(Fix64.Zero, threats.ExposureScore(tower.Position, waypoints));
            }

            world.Advance(orders);
        }

        Assert.NotNull(redeploy);
        Assert.True(tower.Stands);
        Assert.Equal(redeploy.Row, tower.Dock.Y.FloorToInt());
    }

    [Fact]
    public void AThreatenedRamStaysWhenItCanBreachBeforeTheArrowsArrive()
    {
        BattleWorld world = Arena(SiegeRules.RamBlow, new SiegeKit(1, 0, 0), FixVec2.FromInts(95, 100));
        SiegeEngine ram = Assert.Single(world.Engines);
        ram.Position = ram.Dock;
        ram.State = SiegeEngineState.Docked;
        var shots = (List<Projectile>)typeof(BattleWorld).GetField("_projectiles",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(world)!;
        shots.Add(new Projectile { Side = 1, TargetEngineId = ram.Id, Target = ram.Position, Attack = ram.Hp, TicksLeft = 45, TotalTicks = 45 });
        Assert.True(world.IncomingArrowsCanDestroy(ram));
        Assert.Equal(0, world.PreviewEngineWithdrawalArrowDamage(ram));
        var ai = new BattleAi(0, 0, 19);

        List<SimCommand> orders = ai.Think(world);
        Assert.DoesNotContain(orders.OfType<SiegeEngineOrderCommand>(), order => order.Order == SiegeEngineOrderKind.Withdraw);
        world.Advance(orders);
        Assert.False(world.GateStands);
        Assert.True(ram.Stands);
    }

    [Fact]
    public void TheGarrisonUsesItsReserveToBraceTheGateBeforeARamArrives()
    {
        BattleWorld world = Arena(7200, new SiegeKit(1, 0, 0), FixVec2.FromInts(80, 100));
        BattleAi ai = Ready(world, 1);
        SiegeEngine ram = Assert.Single(world.Engines);
        ram.Position = ram.Dock - FixVec2.FromInts(36, 0);
        ram.State = SiegeEngineState.Moving;
        List<SimCommand> orders = ai.Think(world);
        SquadOrderCommand brace = Assert.Single(orders.OfType<SquadOrderCommand>(), order => order.Order == SquadOrderKind.BraceGate);
        world.Advance(orders);
        Assert.Equal(brace.SquadId, world.GateBraceBuilder?.Id);

        for (int elapsed = 0; elapsed < SimClock.BattleTicks(20) && !world.GateBraceBuilt; elapsed++)
        {
            world.Advance(ai.Think(world));
        }

        Assert.True(world.GateBraceBuilt);
        Assert.Equal(world.GateBraceMaxHp, world.GateBraceHp);
        Assert.Equal(SiegeEngineState.Moving, ram.State);
    }

    [Fact]
    public void TheGarrisonKeepsItsReserveAvailableForAnOpenFlank()
    {
        BattleWorld world = Arena(7200, new SiegeKit(1, 1, 0), FixVec2.FromInts(126, 76), attackerSize: 50);
        BattleAi ai = Ready(world, 1);
        SiegeEngine ram = world.Engines[0];
        ram.Position = ram.Dock - FixVec2.FromInts(36, 0);
        ram.State = SiegeEngineState.Moving;
        SiegeEngine tower = world.Engines[1];
        tower.Position = tower.Dock;
        tower.State = SiegeEngineState.Docked;
        Assert.False(world.GateBraceUnderThreat);
        Assert.Contains(world.Squads, world.CanBuildGateBrace);

        Assert.DoesNotContain(ai.Think(world).OfType<SquadOrderCommand>(), command => command.Order == SquadOrderKind.BraceGate);
        tower.State = SiegeEngineState.Destroyed;
        Assert.Contains(ai.Think(world).OfType<SquadOrderCommand>(), command => command.Order == SquadOrderKind.BraceGate);
    }

    [Fact]
    public void AProlongedAttackReleasesTheGateBraceCrew()
    {
        BattleWorld world = Arena(30000, SiegeKit.None, FixVec2.FromInts(134, 100), attackerSize: 30);
        BattleAi ai = Ready(world, 1);
        Squad builder = world.Squads[1];
        int started = world.Tick;
        world.Advance([new SquadOrderCommand
        {
            Tick = started, PlayerId = 1, Sequence = 0, SquadId = builder.Id, Order = SquadOrderKind.BraceGate,
        }]);
        Assert.Equal(builder, world.GateBraceBuilder);
        Assert.True(world.GateBraceUnderThreat);

        while (world.GateBraceBuilder is not null && world.Tick < started + SimClock.BattleTicks(7))
        {
            world.Advance(ai.Think(world));
        }

        Assert.Null(world.GateBraceBuilder);
        Assert.False(world.GateBraceBuilt);
        Assert.True(world.Tick >= started + SimClock.BattleTicks(4));
    }

    private static int PlannedEngineRow(BattleWorld world, BattleAi ai) =>
        ai.Think(world).OfType<SiegeEngineOrderCommand>().SingleOrDefault()?.Row ?? world.Engines[0].Dock.Y.FloorToInt();

    private static BattleWorld BastionApproach(int archerCount = 24)
    {
        Battlefield field = Battlefield.WithWorks(Battlefield.Flat(200), BattleSetup.SiegeWallX, 3, 4, 4);
        var attackers = new ArmySetup(0, Hanmoe, new[] { new SquadSetup(Infantry, 32, FixVec2.FromInts(82, 85), Fix64.Zero) });
        FixVec2 battlement = FixVec2.FromInts(134, 91) + new FixVec2(Fix64.Half, Fix64.Half);
        var defenders = new ArmySetup(1, Cheonwon, new[]
        {
            new SquadSetup(ContentId.Parse("core:unit/cheonwon_archer"), archerCount, battlement, Fix64.Pi),
        });
        BattleWorld world = BattleWorld.Create(new BattleSetup(Content.Value, 10, attackers, defenders, field: field)
        {
            Kit = new SiegeKit(0, 1, 0),
            GateHp = 30000,
        });
        SiegeEngine tower = Assert.Single(world.Engines);
        Assert.True(world.IsBastionTile(battlement));
        Assert.True(world.TryEngineDock(tower, 85, out FixVec2 dock));
        tower.Dock = dock;
        tower.Position = FixVec2.FromInts(68, 85);
        return world;
    }

    [Fact]
    public void AnAssaultKeepsCrossingWhenItsFormationDriftsButFindsAnotherRouteWhenTheBridgeLifts()
    {
        var kit = new SiegeKit(0, 1, 0);
        BattleWorld world = Arena(60000, kit, FixVec2.FromInts(131, 76) + new FixVec2(Fix64.Zero, Fix64.Half));
        SiegeEngine tower = Assert.Single(world.Engines);
        tower.Position = tower.Dock;
        tower.State = SiegeEngineState.Docked;
        BattleAi ai = Ready(world, 0);

        SquadOrderCommand crossing = Assert.Single(ai.Think(world).OfType<SquadOrderCommand>());
        Assert.True(world.InsideWalls(crossing.TargetPosition));
        Assert.Equal(tower.Dock.Y.FloorToInt(), crossing.TargetPosition.Y.FloorToInt());
        world.Advance(new[] { crossing });
        while (world.Tick % SimClock.BattleTicksPerSecond != 0)
        {
            world.Advance(Array.Empty<SimCommand>());
        }

        Squad vanguard = world.Squads[0];
        vanguard.Anchor = new FixVec2(vanguard.Anchor.X, crossing.TargetPosition.Y + Fix64.One);
        Assert.False(world.InsideWalls(vanguard.Anchor));
        Assert.Empty(ai.Think(world).OfType<SquadOrderCommand>());

        tower.State = SiegeEngineState.Holding;
        SquadOrderCommand gate = Assert.Single(ai.Think(world).OfType<SquadOrderCommand>());
        Assert.Equal(world.GateCentre.Y, gate.TargetPosition.Y);
    }

    [Theory]
    [InlineData(SiegeEngineState.Holding, false)]
    [InlineData(SiegeEngineState.Holding, true)]
    [InlineData(SiegeEngineState.Destroyed, true)]
    public void AnAiVanguardReturnsToTheApronBeforeChoosingAnotherLane(SiegeEngineState state, bool anchorOutside)
    {
        FixVec2 staging = FixVec2.FromInts(131, 76) + new FixVec2(Fix64.Zero, Fix64.Half);
        BattleWorld world = Arena(60000, new SiegeKit(0, 1, 0), staging);
        SiegeEngine tower = Assert.Single(world.Engines);
        tower.Position = tower.Dock;
        tower.State = SiegeEngineState.Docked;
        BattleAi ai = Ready(world, 0);
        Squad vanguard = world.Squads[0];

        world.Advance(ai.Think(world));
        while (world.Tick < SimClock.BattleTicks(20)
            && (world.GroundAt(vanguard.Anchor) != Ground.Wall || world.Tick % SimClock.BattleTicksPerSecond != 0))
        {
            world.Advance(ai.Think(world));
        }

        Assert.Equal(Ground.Wall, world.GroundAt(vanguard.Anchor));
        Assert.True(world.SquadHasTroopsOnSiegeWall(vanguard));
        if (anchorOutside)
        {
            int face = world.WallFaceX(vanguard.Anchor.Y.FloorToInt());
            vanguard.Anchor = new FixVec2(Fix64.FromInt(face - 1), vanguard.Anchor.Y);
            Assert.True(world.OutsideSiegeWall(vanguard.Anchor));
        }

        tower.State = state;
        FixVec2 retreat = world.SquadWallWithdrawalPoint(vanguard);
        List<SimCommand> orders = ai.Think(world);
        Assert.Equal(retreat, Assert.Single(orders.OfType<SquadOrderCommand>()).TargetPosition);
        world.Advance(orders);
        while (world.Tick < SimClock.BattleTicks(45)
            && (!world.OutsideSiegeWall(vanguard.Anchor) || world.SquadHasTroopsOnSiegeWall(vanguard)))
        {
            Assert.Equal(retreat.Y, vanguard.Anchor.Y);
            List<SimCommand> withdrawal = ai.Think(world);
            Assert.All(withdrawal.OfType<SquadOrderCommand>(), order => Assert.Equal(retreat, order.TargetPosition));
            world.Advance(withdrawal);
        }

        Assert.True(world.OutsideSiegeWall(vanguard.Anchor));
        Assert.False(world.SquadHasTroopsOnSiegeWall(vanguard));
        while (world.Tick % SimClock.BattleTicksPerSecond != 0)
        {
            world.Advance(Array.Empty<SimCommand>());
        }

        SquadOrderCommand gate = Assert.Single(ai.Think(world).OfType<SquadOrderCommand>());
        Assert.Equal(world.GateCentre.Y, gate.TargetPosition.Y);
    }

    [Fact]
    public void FootAssaultUsesAReadyLadderInsteadOfWaitingForADistantTower()
    {
        BattleWorld world = Arena(60000, new SiegeKit(0, 1, 8),
            FixVec2.FromInts(125, 76) + new FixVec2(Fix64.Zero, Fix64.Half));
        SiegeEngine tower = world.Engines[0];
        int closestLadder = world.Engines.Where(e => e.Kind == SiegeEngineKind.Ladder)
            .OrderBy(e => Fix64.Abs(e.Dock.Y - world.Squads[0].Anchor.Y)).First().Dock.Y.FloorToInt();
        BattleAi ai = Ready(world, 0);

        SquadOrderCommand order = Assert.Single(ai.Think(world).OfType<SquadOrderCommand>());

        Assert.Equal(SiegeEngineState.Moving, tower.State);
        Assert.NotEqual(tower.Dock.Y.FloorToInt(), closestLadder);
        Assert.Equal(closestLadder, order.TargetPosition.Y.FloorToInt());
    }

    [Fact]
    public void AStagingSquadFollowsItsTowerWhenTheDockMovesTowardAnExistingLadder()
    {
        var kit = new SiegeKit(0, 1, 8);
        BattleWorld world = Arena(60000, kit, FixVec2.FromInts(125, 76) + new FixVec2(Fix64.Zero, Fix64.Half));
        SiegeEngine tower = world.Engines[0];
        tower.Position = tower.Dock - FixVec2.FromInts(7, 0);
        BattleAi ai = Ready(world, 0);

        SquadOrderCommand stage = Assert.Single(ai.Think(world).OfType<SquadOrderCommand>());
        Assert.Equal(76, stage.TargetPosition.Y.FloorToInt());
        var deploy = new SiegeEngineOrderCommand
        {
            Tick = world.Tick,
            PlayerId = 0,
            Sequence = 400,
            EngineId = tower.Id,
            Order = SiegeEngineOrderKind.Deploy,
            Row = 82,
        };
        world.Advance(new SimCommand[] { stage, deploy });
        while (world.Tick % SimClock.BattleTicksPerSecond != 0)
        {
            world.Advance(Array.Empty<SimCommand>());
        }

        SquadOrderCommand restage = Assert.Single(ai.Think(world).OfType<SquadOrderCommand>());
        Assert.Equal(tower.Dock.Y.FloorToInt(), restage.TargetPosition.Y.FloorToInt());
        Assert.False(world.InsideWalls(restage.TargetPosition));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TwoAssaultSquadsUseTheSameBridgeInSequence(bool towerWithdraws)
    {
        Battlefield field = Battlefield.WithWorks(Battlefield.Flat(200), BattleSetup.SiegeWallX, 4, 4, 0);
        FixVec2 approach = FixVec2.FromInts(131, 76) + new FixVec2(Fix64.Zero, Fix64.Half);
        var attackers = new ArmySetup(0, Hanmoe, new[]
        {
            new SquadSetup(Infantry, 24, approach, Fix64.Zero),
            new SquadSetup(Infantry, 24, approach, Fix64.Zero),
        });
        var defenders = new ArmySetup(1, Cheonwon, new[]
        {
            new SquadSetup(Guard, 12, FixVec2.FromInts(188, 115), Fix64.Pi),
        });
        BattleWorld world = BattleWorld.Create(new BattleSetup(Content.Value, 10, attackers, defenders, field: field)
        {
            Kit = new SiegeKit(0, 1, towerWithdraws ? 1 : 0),
            GateHp = 60000,
        });
        SiegeEngine tower = world.Engines[0];
        tower.Position = tower.Dock;
        tower.State = SiegeEngineState.Docked;
        BattleAi ai = Ready(world, 0);

        List<SimCommand> orders = ai.Think(world);
        SquadOrderCommand crossing = Assert.Single(orders.OfType<SquadOrderCommand>(), o => world.InsideWalls(o.TargetPosition));
        SquadOrderCommand staging = Assert.Single(orders.OfType<SquadOrderCommand>(), o => o.SquadId != crossing.SquadId);
        Assert.True(staging.TargetPosition.X < approach.X - Fix64.One);
        Assert.Equal(crossing.TargetPosition.Y, staging.TargetPosition.Y);
        world.Advance(orders);

        if (towerWithdraws)
        {
            Squad vanguard = world.Squads[crossing.SquadId];
            while (world.Tick < SimClock.BattleTicks(25)
                && (world.GroundAt(vanguard.Anchor) != Ground.Wall || world.Tick % SimClock.BattleTicksPerSecond != 0))
            {
                world.Advance(ai.Think(world));
            }

            Assert.Equal(Ground.Wall, world.GroundAt(vanguard.Anchor));
            SiegeEngine ladder = world.Engines[1];
            ladder.Dock = tower.Dock;
            ladder.Position = ladder.Dock;
            ladder.State = SiegeEngineState.Docked;
            tower.State = SiegeEngineState.Holding;
            orders = ai.Think(world);
            SquadOrderCommand withdrawal = Assert.Single(orders.OfType<SquadOrderCommand>(), o => o.SquadId == crossing.SquadId);
            Assert.Equal(world.WallWithdrawalPoint(vanguard.Anchor), withdrawal.TargetPosition);
            while (world.Tick < SimClock.BattleTicks(45) && !world.OutsideSiegeWall(vanguard.Anchor))
            {
                Assert.DoesNotContain(orders.OfType<SquadOrderCommand>(), o => o.SquadId == staging.SquadId && world.InsideWalls(o.TargetPosition));
                world.Advance(orders);
                if (!world.OutsideSiegeWall(vanguard.Anchor))
                {
                    orders = ai.Think(world);
                }
            }

            Assert.True(world.OutsideSiegeWall(vanguard.Anchor));
            return;
        }

        int firstEntry = -1;
        int secondCrossing = -1;
        int inlandAdvance = -1;
        for (int i = 0; i < SimClock.BattleTicks(35) && (secondCrossing < 0 || inlandAdvance < 0); i++)
        {
            if (firstEntry < 0 && world.InsideWalls(world.Squads[crossing.SquadId].Anchor))
            {
                firstEntry = world.Tick;
            }

            orders = ai.Think(world);
            if (secondCrossing < 0 && orders.OfType<SquadOrderCommand>()
                .Any(o => o.SquadId == staging.SquadId && o.Order == SquadOrderKind.MoveTo && world.InsideWalls(o.TargetPosition)))
            {
                secondCrossing = world.Tick;
            }

            if (inlandAdvance < 0 && orders.OfType<SquadOrderCommand>().Any(o => o.SquadId == crossing.SquadId
                && o.Order == SquadOrderKind.MoveTo && o.TargetPosition.X > crossing.TargetPosition.X))
                inlandAdvance = world.Tick;

            world.Advance(orders);
        }

        Assert.True(firstEntry >= 0);
        Assert.True(secondCrossing >= firstEntry, $"The second squad was ordered across at {secondCrossing}, the first entered at {firstEntry}.");
        Assert.True(inlandAdvance >= firstEntry, $"The vanguard reached the interior at {firstEntry}, but no follow-up advance occurred.");
    }

    [Theory]
    [InlineData(2, BattleWeather.Clear, 12, false, false)]
    [InlineData(4, BattleWeather.Rain, 40, false, true)]
    [InlineData(5, BattleWeather.Fog, 40, true, false)]
    public void ABridgeheadVanguardMakesRoomOrHoldsForSupport(int thickness, BattleWeather weather, int defenders,
        bool hidden, bool waits)
    {
        Battlefield field = Battlefield.WithWorks(Battlefield.Flat(200), BattleSetup.SiegeWallX, 4, thickness, 0);
        FixVec2 approach = FixVec2.FromInts(131, 76) + new FixVec2(Fix64.Zero, Fix64.Half);
        var attackers = new ArmySetup(0, Hanmoe, [
            new SquadSetup(Infantry, 24, approach, Fix64.Zero),
            new SquadSetup(Infantry, 24, approach, Fix64.Zero),
        ]);
        var garrison = new ArmySetup(1, Cheonwon, [new SquadSetup(Guard, defenders, FixVec2.FromInts(191, 115), Fix64.Pi)]);
        BattleWorld world = BattleWorld.Create(new BattleSetup(Content.Value, 10, attackers, garrison, field: field, weather: weather)
        {
            Kit = new SiegeKit(0, 1, 0),
            GateHp = 60000,
        });
        SiegeEngine tower = world.Engines[0];
        tower.Position = tower.Dock;
        tower.State = SiegeEngineState.Docked;
        BattleAi ai = Ready(world, 0);
        List<SimCommand> initial = ai.Think(world);
        var crossing = Assert.Single(initial.OfType<SquadOrderCommand>(), order => world.InsideWalls(order.TargetPosition));
        Squad lead = world.Squads[crossing.SquadId];
        Squad follower = world.Squads[1 - lead.Id];
        Squad guard = world.Squads[2];
        world.Advance(initial);
        AdvanceToDecision();

        int row = tower.Dock.Y.FloorToInt();
        int inner = world.WallInsideX(row);
        Place(lead, FixVec2.FromInts(inner + 7, row));
        Place(guard, FixVec2.FromInts(inner + 16, row));
        guard.Hidden = hidden;
        Assert.True(world.SquadFullyInsideWalls(lead));
        var orders = ai.Think(world);
        var action = Assert.Single(orders.OfType<SquadOrderCommand>(), order => order.SquadId == lead.Id);
        if (waits)
        {
            Assert.Equal(SquadOrderKind.Hold, action.Order);
            world.Advance(orders);
            AdvanceToDecision();
            Place(lead, FixVec2.FromInts(inner + 7, row));
            Place(follower, FixVec2.FromInts(inner + 6, row + 3));
            Assert.True(world.SquadFullyInsideWalls(follower));
            Assert.Contains(ai.Think(world).OfType<SquadOrderCommand>(), order =>
                order.SquadId == lead.Id && order.Order is SquadOrderKind.Attack or SquadOrderKind.MoveTo);
        }
        else
        {
            Assert.Equal(SquadOrderKind.MoveTo, action.Order);
            Assert.True(action.TargetPosition.X > lead.Anchor.X);
            world.Advance(orders);
            AdvanceToDecision();
            Assert.DoesNotContain(ai.Think(world).OfType<SquadOrderCommand>(),
                order => order.SquadId == lead.Id && order.Order == SquadOrderKind.Attack);
        }

        void AdvanceToDecision()
        {
            do world.Advance([]);
            while (world.Tick % SimClock.BattleTicksPerSecond != 0);
        }

        void Place(Squad squad, FixVec2 anchor)
        {
            var soldiers = (Soldier[])typeof(BattleWorld).GetField("_soldiers",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(world)!;
            for (int i = squad.FirstSoldier; i < squad.FirstSoldier + squad.SoldierCount; i++)
                soldiers[i].Position += anchor - squad.Anchor;
            squad.Anchor = anchor;
        }
    }

    [Theory]
    [InlineData(10UL, 2, BattleWeather.Clear, false, false, false)]
    [InlineData(29UL, 4, BattleWeather.Rain, true, false, false)]
    [InlineData(41UL, 5, BattleWeather.Fog, false, true, false)]
    [InlineData(59UL, 5, BattleWeather.Snow, false, false, true)]
    public void ABridgeheadUsesAnotherInteriorLaneOrWaitsIfVisibleScreensCoverThemAll(ulong seed,
        int thickness, BattleWeather weather, bool hidden, bool screenedAfterMoving, bool bothFlanks)
    {
        Battlefield field = Battlefield.WithWorks(Battlefield.Flat(200), BattleSetup.SiegeWallX, 4, thickness, 0);
        var approach = new FixVec2(Fix64.FromInt(131), Fix64.FromFraction(153, 2));
        var attackers = new ArmySetup(0, Hanmoe, [
            new SquadSetup(Infantry, 24, approach, Fix64.Zero), new SquadSetup(Infantry, 24, approach, Fix64.Zero),
        ]);
        var guards = new List<SquadSetup> { new(Guard, 40, FixVec2.FromInts(191, 110), Fix64.Pi) };
        if (bothFlanks)
        {
            guards.Add(new SquadSetup(Guard, 40, FixVec2.FromInts(192, 115), Fix64.Pi));
            guards.Add(new SquadSetup(Guard, 40, FixVec2.FromInts(192, 105), Fix64.Pi));
        }
        BattleWorld world = BattleWorld.Create(new BattleSetup(Content.Value, seed, attackers,
            new ArmySetup(1, Cheonwon, guards), field: field, weather: weather) { Kit = new SiegeKit(0, 1, 0), GateHp = 60000 });
        SiegeEngine tower = world.Engines[0];
        tower.Position = tower.Dock;
        tower.State = SiegeEngineState.Docked;
        BattleAi ai = Ready(world, 0);
        List<SimCommand> initial = ai.Think(world);
        var crossing = Assert.Single(initial.OfType<SquadOrderCommand>(), order => world.InsideWalls(order.TargetPosition));
        Squad lead = world.Squads[crossing.SquadId];
        Squad guard = world.Squads[2];
        world.Advance(initial);
        AdvanceToDecision();

        int row = tower.Dock.Y.FloorToInt();
        int inner = world.WallInsideX(row);
        FixVec2 landing = FixVec2.FromInts(inner + 7, row);
        PlaceFormation(lead, landing);
        PlaceFormation(guard, FixVec2.FromInts(inner + 19, row + 1));
        guard.Hidden = hidden || screenedAfterMoving;
        if (bothFlanks)
        {
            PlaceFormation(world.Squads[3], FixVec2.FromInts(inner + 19, row - 8));
            PlaceFormation(world.Squads[4], FixVec2.FromInts(inner + 19, row + 8));
        }
        Assert.True(world.SquadFullyInsideWalls(lead));

        var orders = ai.Think(world);
        if (screenedAfterMoving)
        {
            var direct = Assert.Single(orders.OfType<SquadOrderCommand>(), order => order.SquadId == lead.Id);
            Assert.Equal(landing.Y, direct.TargetPosition.Y);
            world.Advance(orders);
            AdvanceToDecision();
            PlaceFormation(lead, landing);
            PlaceFormation(guard, FixVec2.FromInts(inner + 19, row + 1));
            guard.Hidden = false;
            Assert.Equal(direct.TargetPosition, lead.TargetPosition);
            orders = ai.Think(world);
        }

        var chosen = Assert.Single(orders.OfType<SquadOrderCommand>(), order => order.SquadId == lead.Id);
        if (bothFlanks)
        {
            Assert.Equal(SquadOrderKind.Hold, chosen.Order);
            return;
        }

        Assert.Equal(SquadOrderKind.MoveTo, chosen.Order);
        Assert.True(world.InsideWalls(chosen.TargetPosition));
        Assert.True(chosen.TargetPosition.X > landing.X);
        Assert.Equal(hidden, chosen.TargetPosition.Y == landing.Y);
        var path = new List<FixVec2>();
        world.PreviewMarchRoute(lead, chosen.TargetPosition, path);
        Assert.NotEmpty(path);
        Assert.All(path, point => Assert.True(world.InsideWalls(point)));

        void AdvanceToDecision()
        {
            do world.Advance([]);
            while (world.Tick % SimClock.BattleTicksPerSecond != 0);
        }

        void PlaceFormation(Squad squad, FixVec2 anchor)
        {
            var soldiers = (Soldier[])typeof(BattleWorld).GetField("_soldiers",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(world)!;
            for (int i = squad.FirstSoldier; i < squad.FirstSoldier + squad.SoldierCount; i++)
                soldiers[i].Position += anchor - squad.Anchor;
            squad.Anchor = anchor;
        }
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(4, true)]
    public void FollowersWeighTheDelayOfADamagedBridgeWithoutRecallingTheVanguard(int thickness, bool divert)
    {
        Battlefield field = Battlefield.WithWorks(Battlefield.Flat(200), BattleSetup.SiegeWallX, 4, thickness, 0);
        FixVec2 approach = FixVec2.FromInts(131, 76) + new FixVec2(Fix64.Zero, Fix64.Half);
        var attackers = new ArmySetup(0, Hanmoe, new[]
        {
            new SquadSetup(Infantry, 24, approach, Fix64.Zero),
            new SquadSetup(Infantry, 24, approach, Fix64.Zero),
        });
        var defenders = new ArmySetup(1, Cheonwon, new[] { new SquadSetup(Guard, 12, FixVec2.FromInts(188, 115), Fix64.Pi) });
        BattleWorld world = BattleWorld.Create(new BattleSetup(Content.Value, 10, attackers, defenders, field: field)
        {
            Kit = new SiegeKit(0, 2, 0),
            GateHp = 60000,
        });
        SiegeEngine first = world.Engines[0];
        SiegeEngine second = world.Engines[1];
        Assert.True(world.TryEngineDock(second, 88, out FixVec2 alternate));
        first.Position = first.Dock;
        first.State = SiegeEngineState.Docked;
        second.State = SiegeEngineState.Holding;
        BattleAi ai = Ready(world, 0);
        List<SimCommand> orders = ai.Think(world);
        SquadOrderCommand lead = Assert.Single(orders.OfType<SquadOrderCommand>(), o => world.InsideWalls(o.TargetPosition));
        SquadOrderCommand follower = Assert.Single(orders.OfType<SquadOrderCommand>(), o => o.SquadId != lead.SquadId);
        world.Advance(orders);
        Squad vanguard = world.Squads[lead.SquadId];
        int limit = world.Tick + SimClock.BattleTicks(15);
        while (world.Tick < limit && (world.Tick % SimClock.BattleTicksPerSecond != 0
            || (divert && world.GroundAt(vanguard.Anchor) != Ground.Wall)))
        {
            world.Advance(ai.Think(world));
        }

        if (divert)
        {
            Assert.Equal(Ground.Wall, world.GroundAt(vanguard.Anchor));
        }

        first.Hp = SiegeRules.TowerBridgeDamageThreshold;
        second.Position = second.Dock = alternate;
        second.State = SiegeEngineState.Docked;
        orders = ai.Think(world);
        Assert.DoesNotContain(orders.OfType<SquadOrderCommand>(), o => o.SquadId == lead.SquadId
            && o.TargetPosition.Y != lead.TargetPosition.Y);
        world.Advance(orders);
        Assert.Equal(lead.TargetPosition, vanguard.TargetPosition);
        Squad following = world.Squads[follower.SquadId];
        Assert.Equal(divert ? 88 : 76, following.TargetPosition.Y.FloorToInt());
    }

    [Fact]
    public void TheReserveShiftsInsideTheWallAndKeepsOneGuardAtTheGate()
    {
        BattleWorld world = Arena(60000, new SiegeKit(0, 0, 1), FixVec2.FromInts(123, 88));
        var ai = Ready(world, 1);
        SquadOrderCommand reserve = Assert.Single(ai.Think(world).OfType<SquadOrderCommand>());
        Assert.Equal(2, reserve.SquadId);
        Assert.Equal(SquadOrderKind.MoveTo, reserve.Order);
        Assert.Equal(Fix64.FromInt(88), reserve.TargetPosition.Y);
        Assert.True(world.InsideWalls(reserve.TargetPosition));
        Assert.True(world.GateStands);
    }

    [Fact]
    public void FreshReservesCounterattackThroughAnOpenGateAndReturnIfTheAttackStalls()
    {
        BattleWorld world = Arena(0, SiegeKit.None, FixVec2.FromInts(130, 100));
        var ai = Ready(world, 1);
        SquadOrderCommand counter = Assert.Single(ai.Think(world).OfType<SquadOrderCommand>());
        Assert.Equal(2, counter.SquadId);
        Assert.Equal(SquadOrderKind.Attack, counter.Order);
        Assert.Equal(0, counter.TargetSquadId);
        world.Squads[2].Anchor = FixVec2.FromInts(133, 100);
        world.Squads[2].Morale = Fix64.FromInt(35);
        SquadOrderCommand returnOrder = Assert.Single(ai.Think(world).OfType<SquadOrderCommand>());
        Assert.Equal(SquadOrderKind.MoveTo, returnOrder.Order);
        Assert.True(world.InsideWalls(returnOrder.TargetPosition));
        Assert.Equal(world.GateCentre.Y, returnOrder.TargetPosition.Y);
    }

    [Fact]
    public void WallArchersMoveToTheGatehouseWhenOnlyRidersRemainOutside()
    {
        BattleWorld world = Arena(30000, SiegeKit.None, FixVec2.FromInts(129, 100), mountedApproach: true);
        var ai = Ready(world, 1);
        SquadOrderCommand archers = Assert.Single(ai.Think(world).OfType<SquadOrderCommand>(), c => c.SquadId == 3);
        Assert.Equal(SquadOrderKind.MoveTo, archers.Order);
        Assert.Equal(Ground.Wall, world.GroundAt(archers.TargetPosition));
        Assert.True(Fix64.Abs(archers.TargetPosition.Y - world.GateCentre.Y) <= Fix64.FromInt(8));
        Assert.True(world.GateStands);
    }

    [Fact]
    public void TheNearestWallArchersShootAnUnescortedRamBeforeItBreaksTheGate()
    {
        BattleWorld world = Arena(30000, new SiegeKit(1, 0, 0), FixVec2.FromInts(100, 100), gateArchers: true);
        SiegeEngine ram = world.Engines[0];
        ram.Position = ram.Dock - FixVec2.FromInts(15, 0);
        BattleAi ai = Ready(world, 1);
        List<SimCommand> orders = ai.Think(world);
        SquadOrderCommand march = Assert.Single(orders.OfType<SquadOrderCommand>(), order => order.SquadId >= 3);
        Assert.Equal(4, march.SquadId);
        Assert.Equal(SquadOrderKind.MoveTo, march.Order);
        Assert.Equal(Ground.Wall, world.GroundAt(march.TargetPosition));
        world.Advance(orders);
        for (int i = 0; i < SimClock.BattleTicks(40) && ram.Hp == SiegeRules.MaxHp(ram.Kind) && world.GateStands; i++)
        {
            world.Advance(ai.Think(world));
        }

        Assert.True(ram.Hp < SiegeRules.MaxHp(ram.Kind), "Gatehouse archers never hit the ram.");
        Assert.True(world.GateStands);
        Assert.Equal(FixVec2.FromInts(137, 73), world.Squads[3].Anchor);
    }

    [Theory]
    [InlineData(BattleWeather.Clear, true)]
    [InlineData(BattleWeather.Rain, false)]
    public void GateArchersFocusFireOnADockedRamWhenTheWeatherAllows(BattleWeather weather, bool focused)
    {
        BattleWorld world = Arena(60000, new SiegeKit(1, 0, 0), FixVec2.FromInts(95, 100), gateArchers: true, weather: weather);
        SiegeEngine ram = Assert.Single(world.Engines);
        ram.Position = ram.Dock;
        ram.State = SiegeEngineState.Docked;
        Squad gateArchers = world.Squads[4];
        if (focused)
        {
            gateArchers.Anchor = world.EngineFiringPost(ram.Dock, gateArchers.Anchor);
        }

        BattleAi ai = Ready(world, 1);
        List<SimCommand> orders = ai.Think(world);
        SquadOrderCommand response = Assert.Single(orders.OfType<SquadOrderCommand>(), order => order.SquadId >= 3);
        Assert.Equal(gateArchers.Id, response.SquadId);
        Assert.Equal(focused ? SquadOrderKind.BurnEngine : SquadOrderKind.MoveTo, response.Order);
        if (focused)
        {
            Assert.Equal(ram.Id, response.TargetSquadId);
        }

        world.Advance(orders);
        bool fire = false;
        for (int i = 0; i < SimClock.BattleTicks(35) && !fire; i++)
        {
            world.Advance(ai.Think(world));
            fire = world.Projectiles.ToArray().Any(p => p.TargetEngineId == ram.Id
                && p.Attack == (focused ? SiegeRules.FocusedFireDamage : SiegeRules.ArrowDamage));
        }

        Assert.True(fire, "Gatehouse archers did not fire the ammunition expected for the weather.");
        Assert.Equal(FixVec2.FromInts(137, 73), world.Squads[3].Anchor);
    }

    [Fact]
    public void SeparateArcherSquadsCoverAnEngagedRamAndTower()
    {
        BattleWorld world = Arena(60000, new SiegeKit(1, 1, 0), FixVec2.FromInts(95, 100), gateArchers: true);
        SiegeEngine ram = Assert.Single(world.Engines, e => e.Kind == SiegeEngineKind.Ram);
        SiegeEngine tower = Assert.Single(world.Engines, e => e.Kind == SiegeEngineKind.Tower);
        ram.Position = ram.Dock;
        ram.State = SiegeEngineState.Docked;
        tower.Position = tower.Dock - FixVec2.FromInts(12, 0);
        Squad gateArchers = world.Squads[4];
        gateArchers.Anchor = world.EngineFiringPost(ram.Dock, gateArchers.Anchor);
        BattleAi ai = Ready(world, 1);

        List<SquadOrderCommand> volleys = ai.Think(world).OfType<SquadOrderCommand>()
            .Where(order => order.Order == SquadOrderKind.BurnEngine).ToList();
        Assert.Collection(volleys,
            volley =>
            {
                Assert.Equal(3, volley.SquadId);
                Assert.Equal(tower.Id, volley.TargetSquadId);
            },
            volley =>
            {
                Assert.Equal(gateArchers.Id, volley.SquadId);
                Assert.Equal(ram.Id, volley.TargetSquadId);
            });
    }

    [Theory]
    [InlineData(BattleWeather.Clear, 2)]
    [InlineData(BattleWeather.Rain, 0)]
    public void OppositeWallArchersCanCoverTwoTowersWhenTheWeatherAllows(BattleWeather weather, int volleys)
    {
        BattleWorld world = Arena(60000, new SiegeKit(0, 2, 0), FixVec2.FromInts(95, 100), gateArchers: true, weather: weather);
        foreach (SiegeEngine tower in world.Engines)
        {
            tower.State = SiegeEngineState.Holding;
        }

        BattleAi ai = Ready(world, 1);
        foreach (SiegeEngine tower in world.Engines)
        {
            tower.Position = tower.Dock;
            tower.State = SiegeEngineState.Docked;
        }

        SquadOrderCommand[] fire = ai.Think(world).OfType<SquadOrderCommand>()
            .Where(order => order.Order == SquadOrderKind.BurnEngine).ToArray();
        Assert.Equal(volleys, fire.Length);
        if (volleys > 0)
        {
            Assert.Equal(new[] { 3, 4 }, fire.Select(order => order.SquadId));
            Assert.Equal(new[] { world.Engines[0].Id, world.Engines[1].Id }, fire.Select(order => order.TargetSquadId));
        }
    }

    [Fact]
    public void AVolleyIsReassignedWhenOnlyOneArcherSquadCanCoverTheSecondTower()
    {
        BattleWorld world = Arena(60000, new SiegeKit(0, 2, 0), FixVec2.FromInts(95, 100), gateArchers: true);
        SiegeEngine north = world.Engines[0];
        SiegeEngine south = world.Engines[1];
        Assert.True(world.TryEngineDock(south, 88, out FixVec2 shifted));
        north.State = south.State = SiegeEngineState.Holding;
        world.Squads[3].Anchor = FixVec2.FromInts(137, 77);
        world.Squads[4].Anchor = FixVec2.FromInts(137, 61);
        BattleAi ai = Ready(world, 1);
        north.Position = north.Dock;
        south.Position = south.Dock = shifted;
        north.State = south.State = SiegeEngineState.Docked;

        Dictionary<int, int> volleys = ai.Think(world).OfType<SquadOrderCommand>()
            .Where(order => order.Order == SquadOrderKind.BurnEngine)
            .ToDictionary(order => order.SquadId, order => order.TargetSquadId);
        Assert.Equal(south.Id, volleys[3]);
        Assert.Equal(north.Id, volleys[4]);
    }

    [Fact]
    public void GateArchersKeepTheirFireFlexibleWhenInfantryCoverTheRam()
    {
        BattleWorld world = Arena(60000, new SiegeKit(1, 0, 0), FixVec2.FromInts(127, 100), gateArchers: true);
        SiegeEngine ram = Assert.Single(world.Engines);
        ram.Position = ram.Dock;
        ram.State = SiegeEngineState.Docked;
        Squad gateArchers = world.Squads[4];
        gateArchers.Anchor = world.EngineFiringPost(ram.Dock, gateArchers.Anchor);
        BattleAi ai = Ready(world, 1);

        Assert.DoesNotContain(ai.Think(world).OfType<SquadOrderCommand>(), order => order.Order == SquadOrderKind.BurnEngine);
    }

    [Theory]
    [InlineData(1800, 0, true)]
    [InlineData(30000, 0, false)]
    [InlineData(1800, 2, true)]
    [InlineData(1800, 15, false)]
    public void TheReserveWeighsAnImminentRamBreachAgainstAnOpenTowerBridge(int gateHp, int distanceFromGate, bool urgentGate)
    {
        BattleWorld world = Arena(gateHp, new SiegeKit(1, 1, 0), FixVec2.FromInts(95, 100));
        SiegeEngine ram = world.Engines[0];
        SiegeEngine tower = world.Engines[1];
        ram.State = tower.State = SiegeEngineState.Holding;
        Squad reserve = world.Squads[2];
        reserve.Anchor = FixVec2.FromInts(149, 110);
        BattleAi ai = Ready(world, 1);
        ram.Position = ram.Dock - FixVec2.FromInts(distanceFromGate, 0);
        tower.Position = tower.Dock;
        ram.State = distanceFromGate == 0 ? SiegeEngineState.Docked : SiegeEngineState.Moving;
        tower.State = SiegeEngineState.Docked;

        SquadOrderCommand move = Assert.Single(ai.Think(world).OfType<SquadOrderCommand>(), order => order.SquadId == reserve.Id);
        Assert.Equal(SquadOrderKind.MoveTo, move.Order);
        Assert.Equal(urgentGate ? world.GateCentre.Y.FloorToInt() : tower.Dock.Y.FloorToInt(), move.TargetPosition.Y.FloorToInt());
        Assert.True(world.InsideWalls(move.TargetPosition));
    }

    [Theory]
    [InlineData(600, true)]
    [InlineData(1800, false)]
    public void TheReserveChecksWhetherArrowsWillStopTheRamBeforeItBreaksTheGate(int gateHp, bool ramStrikesFirst)
    {
        BattleWorld world = Arena(gateHp, new SiegeKit(1, 1, 0), FixVec2.FromInts(95, 100),
            gateArchers: true, northArcherPost: FixVec2.FromInts(137, 95));
        SiegeEngine ram = world.Engines[0];
        SiegeEngine tower = world.Engines[1];
        ram.State = tower.State = SiegeEngineState.Holding;
        Squad reserve = world.Squads[2];
        reserve.Anchor = FixVec2.FromInts(149, 110);
        BattleAi ai = Ready(world, 1);
        while ((world.Tick + 1) % SimClock.BattleTicksPerSecond != 0)
        {
            world.Advance(Array.Empty<SimCommand>());
        }

        ram.Position = ram.Dock;
        ram.State = SiegeEngineState.Docked;
        world.Advance(new[] { new SquadOrderCommand
        {
            Tick = world.Tick,
            PlayerId = 1,
            Sequence = 0,
            SquadId = 3,
            Order = SquadOrderKind.BurnEngine,
            TargetSquadId = ram.Id,
        } });
        Assert.Equal(gateHp, world.GateHp);
        ram.Hp = world.IncomingEngineArrowDamage(ram);
        Assert.InRange(ram.Hp, 1, SiegeRules.MaxHp(ram.Kind) - 1);
        int breach = Assert.IsType<int>(world.PreviewRamBreachTicks(ram));
        Assert.Equal(ramStrikesFirst, world.IncomingEngineArrowDamage(ram, breach) < ram.Hp);
        tower.Position = tower.Dock;
        tower.State = SiegeEngineState.Docked;

        SquadOrderCommand move = Assert.Single(ai.Think(world).OfType<SquadOrderCommand>(), order => order.SquadId == reserve.Id);
        Assert.Equal(SquadOrderKind.MoveTo, move.Order);
        Assert.Equal(ramStrikesFirst ? world.GateCentre.Y : tower.Dock.Y, move.TargetPosition.Y);
    }

    [Fact]
    public void AReserveMarchesToAnApproachingTowerWhileItsInfantryAreStillFarAway()
    {
        BattleWorld world = Arena(30000, new SiegeKit(0, 1, 0), FixVec2.FromInts(95, 100));
        SiegeEngine tower = Assert.Single(world.Engines);
        tower.Position = tower.Dock - FixVec2.FromInts(12, 0);
        BattleAi ai = Ready(world, 1);

        SquadOrderCommand move = Assert.Single(ai.Think(world).OfType<SquadOrderCommand>());
        Assert.Equal(2, move.SquadId);
        Assert.Equal(SquadOrderKind.MoveTo, move.Order);
        Assert.Equal(tower.Dock.Y.FloorToInt(), move.TargetPosition.Y.FloorToInt());
        Assert.True(world.InsideWalls(move.TargetPosition));
    }

    [Fact]
    public void WallArchersFocusFireOnATowerUntilAttackersReachTheirPost()
    {
        BattleWorld world = Arena(30000, new SiegeKit(0, 1, 0), FixVec2.FromInts(95, 100), gateArchers: true);
        SiegeEngine tower = Assert.Single(world.Engines);
        tower.Position = tower.Dock - FixVec2.FromInts(12, 0);
        BattleAi ai = Ready(world, 1);

        List<SimCommand> orders = ai.Think(world);
        SquadOrderCommand volley = Assert.Single(orders.OfType<SquadOrderCommand>(), order => order.Order == SquadOrderKind.BurnEngine);
        Assert.Equal(3, volley.SquadId);
        Assert.Equal(tower.Id, volley.TargetSquadId);
        world.Advance(orders);
        bool fired = false;
        for (int i = 0; i < SimClock.BattleTicks(15) && !fired; i++)
        {
            world.Advance(ai.Think(world));
            fired = world.Projectiles.ToArray().Any(p => p.TargetEngineId == tower.Id && p.Attack == SiegeRules.FocusedFireDamage);
        }

        Assert.True(fired, "The AI never landed on a firing position to shoot the tower.");
        while (world.Tick % SimClock.BattleTicksPerSecond != 0)
        {
            world.Advance(ai.Think(world));
        }

        world.Squads[0].Anchor = world.Squads[3].Anchor + FixVec2.FromInts(4, 0);
        SquadOrderCommand screen = Assert.Single(ai.Think(world).OfType<SquadOrderCommand>(), order => order.SquadId == volley.SquadId);
        Assert.Equal(SquadOrderKind.Attack, screen.Order);
        Assert.Equal(0, screen.TargetSquadId);
    }

    [Fact]
    public void TheReserveUsesAPosternToDestroyAnExposedTowerAndReturns()
    {
        BattleWorld world = SortieArena();
        SiegeEngine tower = Assert.Single(world.Engines);
        Squad reserve = world.Squads[2];
        FixVec2 post = reserve.Anchor;
        BattleAi ai = Ready(world, 1);

        List<SimCommand> orders = ai.Think(world);
        SquadOrderCommand sortie = Assert.Single(orders.OfType<SquadOrderCommand>(), o => o.Order == SquadOrderKind.SabotageEngine);
        Assert.Equal(reserve.Id, sortie.SquadId);
        Assert.Equal(tower.Id, sortie.TargetSquadId);
        world.Advance(orders);
        for (int i = 0; i < SimClock.BattleTicks(70) && reserve.Order != SquadOrderKind.Hold && !world.IsOver; i++)
        {
            world.Advance(ai.Think(world));
        }

        Assert.Equal(SiegeEngineState.Destroyed, tower.State);
        Assert.True(world.GateStands);
        Assert.Equal(SquadOrderKind.Hold, reserve.Order);
        Assert.True(FixVec2.DistanceSquared(reserve.Anchor, post) <= Fix64.One);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheReserveFavorsAnUncoveredTowerWhenArchersCanAlreadyShootTheOther(bool archersReady)
    {
        BattleWorld world = SortieArena(towers: 2, gateArchers: true);
        SiegeEngine north = world.Engines[0];
        SiegeEngine south = world.Engines[1];
        Assert.True(world.TryEngineDock(south, world.PosternRows.Max() + 7, out FixVec2 dock));
        south.Position = south.Dock = dock;
        south.State = SiegeEngineState.Docked;
        world.Squads[3].BlindTicks = archersReady ? 0 : SimClock.BattleTicks(90);
        world.Squads[4].BlindTicks = SimClock.BattleTicks(90);
        BattleAi ai = Ready(world, 1);

        Assert.Equal(archersReady, world.CanVolleyReachEngine(world.Squads[3], north));
        List<SimCommand> orders = ai.Think(world);
        SquadOrderCommand sortie = Assert.Single(orders.OfType<SquadOrderCommand>(), order => order.Order == SquadOrderKind.SabotageEngine);
        Assert.Equal(archersReady ? south.Id : north.Id, sortie.TargetSquadId);
        if (archersReady)
        {
            SquadOrderCommand volley = Assert.Single(orders.OfType<SquadOrderCommand>(), order => order.Order == SquadOrderKind.BurnEngine);
            Assert.Equal(north.Id, volley.TargetSquadId);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BothSidesReactToArrowsThatCanDestroyTheTower(bool lethal)
    {
        BattleWorld world = SortieArena(gateArchers: true);
        SiegeEngine tower = Assert.Single(world.Engines);
        tower.State = SiegeEngineState.Holding;
        tower.Position = tower.Dock - FixVec2.FromInts(35, 0);
        BattleAi ai = Ready(world, 1);
        BattleAi attackers = Ready(world, 0);
        while (world.Tick % SimClock.BattleTicksPerSecond != SimClock.BattleTicksPerSecond - 1)
        {
            world.Advance(Array.Empty<SimCommand>());
        }

        tower.Position = tower.Dock;
        tower.State = SiegeEngineState.Docked;
        world.Advance(new SimCommand[] { new SquadOrderCommand
        {
            Tick = world.Tick,
            PlayerId = 1,
            Sequence = 0,
            SquadId = 3,
            Order = SquadOrderKind.BurnEngine,
            TargetSquadId = tower.Id,
        } });

        int volley = world.Projectiles.ToArray().Where(arrow => arrow.TargetEngineId == tower.Id).Sum(arrow => arrow.Attack);
        Assert.InRange(volley, 1, SiegeRules.MaxHp(tower.Kind) - 1);
        tower.Hp = lethal ? volley : volley + 1;
        tower.State = SiegeEngineState.Moving;
        Assert.Equal(0, world.IncomingEngineArrowDamage(tower));
        Assert.False(world.IncomingArrowsCanDestroy(tower));
        tower.State = SiegeEngineState.Holding;
        Assert.Equal(volley, world.IncomingEngineArrowDamage(tower));
        tower.Position -= FixVec2.FromInts(6, 0);
        Assert.Equal(0, world.IncomingEngineArrowDamage(tower));
        tower.Position = tower.Dock;
        tower.State = SiegeEngineState.Docked;
        Assert.Equal(volley, world.IncomingEngineArrowDamage(tower));
        Projectile[] incoming = world.Projectiles.ToArray().Where(arrow => arrow.TargetEngineId == tower.Id).ToArray();
        Assert.Equal(0, world.IncomingEngineArrowDamage(tower, incoming.Min(arrow => arrow.TicksLeft) - 1));
        Assert.Equal(volley, world.IncomingEngineArrowDamage(tower, incoming.Max(arrow => arrow.TicksLeft)));
        Assert.Equal(lethal, world.IncomingArrowsCanDestroy(tower));
        world.Squads[3].Order = SquadOrderKind.Hold;
        List<SimCommand> orders = ai.Think(world);
        Assert.Equal(!lethal, orders.OfType<SquadOrderCommand>().Any(o => o.Order == SquadOrderKind.SabotageEngine));
        Assert.Equal(!lethal, orders.OfType<SquadOrderCommand>().Any(o => o.Order == SquadOrderKind.BurnEngine));

        Squad vanguard = world.Squads[0];
        vanguard.Anchor = FixVec2.FromInts(112, tower.Dock.Y.FloorToInt());
        SquadOrderCommand push = Assert.Single(attackers.Think(world).OfType<SquadOrderCommand>(), order => order.SquadId == vanguard.Id);
        Assert.Equal(SquadOrderKind.MoveTo, push.Order);
        Assert.Equal((lethal ? world.GateCentre.Y : tower.Dock.Y).FloorToInt(), push.TargetPosition.Y.FloorToInt());
        if (lethal)
        {
            for (int i = 0; i < SimClock.BattleTicks(3) && tower.Stands; i++)
            {
                world.Advance(Array.Empty<SimCommand>());
            }

            Assert.Equal(SiegeEngineState.Destroyed, tower.State);
        }
    }

    [Fact]
    public void AReturnedReserveRegroupsBeforeSortyingAgainstAnotherTower()
    {
        BattleWorld world = SortieArena(towers: 2);
        SiegeEngine first = world.Engines[0];
        SiegeEngine second = world.Engines[1];
        second.State = SiegeEngineState.Holding;
        Squad reserve = world.Squads[2];
        BattleAi ai = Ready(world, 1);

        List<SimCommand> firstOrders = ai.Think(world);
        Assert.Equal(first.Id, Assert.Single(firstOrders.OfType<SquadOrderCommand>(), o => o.Order == SquadOrderKind.SabotageEngine).TargetSquadId);
        world.Advance(firstOrders);
        for (int i = 0; i < SimClock.BattleTicks(70) && reserve.Order != SquadOrderKind.Hold; i++)
        {
            world.Advance(ai.Think(world));
        }

        Assert.Equal(SiegeEngineState.Destroyed, first.State);
        Assert.Equal(SquadOrderKind.Hold, reserve.Order);
        Assert.True(world.InsideWalls(reserve.Anchor));
        Assert.True(world.TryEngineDock(second, first.Dock.Y.FloorToInt(), out FixVec2 dock));
        second.Position = second.Dock = dock;
        second.State = SiegeEngineState.Docked;

        int returned = world.Tick;
        while (world.Tick < returned + SimClock.BattleTicks(16))
        {
            List<SimCommand> orders = ai.Think(world);
            Assert.DoesNotContain(orders.OfType<SquadOrderCommand>(), o => o.Order == SquadOrderKind.SabotageEngine);
            world.Advance(orders);
        }

        SquadOrderCommand? secondOrder = null;
        for (int i = 0; i < SimClock.BattleTicks(12) && secondOrder is null; i++)
        {
            List<SimCommand> orders = ai.Think(world);
            secondOrder = orders.OfType<SquadOrderCommand>().SingleOrDefault(o => o.Order == SquadOrderKind.SabotageEngine);
            world.Advance(orders);
        }

        Assert.NotNull(secondOrder);
        Assert.Equal(reserve.Id, secondOrder.SquadId);
        Assert.Equal(second.Id, secondOrder.TargetSquadId);
    }

    [Fact]
    public void TheReserveRetriesAnEngineOnceAfterTheEscortLeavesAndTheSquadRegroups()
    {
        BattleWorld world = SortieArena(attackerSize: 40);
        SiegeEngine tower = Assert.Single(world.Engines);
        Squad escort = world.Squads[0];
        Squad reserve = world.Squads[2];
        FixVec2 distant = escort.Anchor;
        BattleAi ai = Ready(world, 1);

        SquadOrderCommand? UntilOrder(SquadOrderKind kind, int ticks)
        {
            for (int i = 0; i < ticks; i++)
            {
                List<SimCommand> orders = ai.Think(world);
                SquadOrderCommand? order = orders.OfType<SquadOrderCommand>().SingleOrDefault(o => o.Order == kind);
                world.Advance(orders);
                if (order is not null)
                {
                    return order;
                }
            }

            return null;
        }

        Assert.Equal(tower.Id, Assert.IsType<SquadOrderCommand>(
            UntilOrder(SquadOrderKind.SabotageEngine, SimClock.BattleTicks(2))).TargetSquadId);
        escort.Anchor = tower.Position;
        Assert.NotNull(UntilOrder(SquadOrderKind.RecallSortie, SimClock.BattleTicks(2)));
        Assert.Null(UntilOrder(SquadOrderKind.SabotageEngine, SimClock.BattleTicks(20)));
        Assert.Equal(SquadOrderKind.Hold, reserve.Order);

        escort.Anchor = distant;
        Assert.Equal(tower.Id, Assert.IsType<SquadOrderCommand>(
            UntilOrder(SquadOrderKind.SabotageEngine, SimClock.BattleTicks(3))).TargetSquadId);
        escort.Anchor = tower.Position;
        Assert.NotNull(UntilOrder(SquadOrderKind.RecallSortie, SimClock.BattleTicks(2)));
        escort.Anchor = distant;
        Assert.Null(UntilOrder(SquadOrderKind.SabotageEngine, SimClock.BattleTicks(35)));
    }

    [Fact]
    public void TheReserveWaitsForTheEscortToLeaveAndThenRecallsIfMoraleFalls()
    {
        BattleWorld world = SortieArena();
        SiegeEngine tower = Assert.Single(world.Engines);
        BattleAi ai = Ready(world, 1);
        world.Squads[0].Anchor = tower.Dock;
        Assert.DoesNotContain(ai.Think(world).OfType<SquadOrderCommand>(), o => o.Order == SquadOrderKind.SabotageEngine);

        world.Squads[0].Anchor = FixVec2.FromInts(95, 100);
        List<SimCommand> orders = ai.Think(world);
        Assert.Contains(orders.OfType<SquadOrderCommand>(), o => o.Order == SquadOrderKind.SabotageEngine);
        world.Advance(orders);
        while (world.Tick % SimClock.BattleTicksPerSecond != 0)
        {
            world.Advance(ai.Think(world));
        }

        world.Squads[2].Morale = Fix64.FromInt(39);
        SquadOrderCommand recall = Assert.Single(ai.Think(world).OfType<SquadOrderCommand>(), o => o.SquadId == 2);
        Assert.Equal(SquadOrderKind.RecallSortie, recall.Order);
        world.Advance(new[] { recall });
        Assert.True(world.IsSortieReturning(world.Squads[2]));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheReserveWaitsForAPathPastAnEnemyScreen(bool screenAtExit)
    {
        BattleWorld world = SortieArena(attackerSize: 36);
        SiegeEngine tower = Assert.Single(world.Engines);
        int exit = world.PosternRows.Min();
        Squad reserve = world.Squads[2];
        reserve.Anchor = FixVec2.FromInts(world.WallInsideX(exit) + 5, exit);
        Assert.True(world.TryEngineDock(tower, exit - 13, out FixVec2 dock));
        tower.Dock = dock;
        tower.State = SiegeEngineState.Holding;
        BattleAi ai = Ready(world, 1);
        tower.Position = screenAtExit ? dock : dock - FixVec2.FromInts(13, 0);
        tower.State = screenAtExit ? SiegeEngineState.Docked : SiegeEngineState.Moving;

        Assert.Equal(exit, world.PreviewSortieExitRow(reserve, tower));
        Squad screen = world.Squads[0];
        screen.Anchor = screenAtExit ? FixVec2.FromInts(world.WallFaceX(exit) - 1, exit) : tower.Dock;
        Assert.True(FixVec2.DistanceSquared(screen.Anchor, tower.Position) > Fix64.FromInt(11 * 11));
        var expected = new SortieThreat(screen.Alive, ExitScreened: screenAtExit, EquipmentGuarded: !screenAtExit);
        Assert.Equal(expected, world.AssessSortieThreat(tower, exit, includeDock: true));
        screen.Hidden = true;
        Assert.Equal(default, world.AssessSortieThreat(tower, exit, includeDock: true));
        screen.Hidden = false;
        Assert.DoesNotContain(ai.Think(world).OfType<SquadOrderCommand>(), o => o.Order == SquadOrderKind.SabotageEngine);

        screen.Anchor = FixVec2.FromInts(95, 100);
        List<SimCommand> orders = ai.Think(world);
        SquadOrderCommand sortie = Assert.Single(orders.OfType<SquadOrderCommand>(), o => o.Order == SquadOrderKind.SabotageEngine);
        Assert.Equal(tower.Id, sortie.TargetSquadId);
        if (screenAtExit)
        {
            world.Advance(orders);
            while (world.Tick % SimClock.BattleTicksPerSecond != 0)
            {
                world.Advance(ai.Think(world));
            }

            screen.Anchor = FixVec2.FromInts(world.WallFaceX(exit) - 1, exit);
            Assert.Contains(ai.Think(world).OfType<SquadOrderCommand>(), o => o.Order == SquadOrderKind.RecallSortie);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheReserveUsesAnotherPosternWhenTheNearestExitIsScreened(bool screened)
    {
        BattleWorld world = Arena(30000, new SiegeKit(1, 0, 0), FixVec2.FromInts(95, 100),
            withPosterns: true, attackerSize: 36);
        SiegeEngine ram = Assert.Single(world.Engines);
        ram.State = SiegeEngineState.Holding;
        Squad reserve = world.Squads[2];
        reserve.Anchor = FixVec2.FromInts(145, 103);
        BattleAi ai = Ready(world, 1);
        ram.Position = ram.Dock;
        ram.State = SiegeEngineState.Docked;
        int nearest = Assert.IsType<int>(world.PreviewSortieExitRow(reserve, ram));
        int alternate = Assert.Single(world.PosternRows, row => row != nearest);
        if (screened)
        {
            int direction = nearest < world.GateCentre.Y.FloorToInt() ? -1 : 1;
            world.Squads[0].Anchor = world.SortieApron(nearest) + FixVec2.FromInts(0, 4 * direction);
            Assert.True(world.AssessSortieThreat(ram, nearest, includeDock: true).ExitScreened);
            Assert.Equal(default, world.AssessSortieThreat(ram, alternate, includeDock: true));
        }

        List<SimCommand> orders = ai.Think(world);
        SquadOrderCommand sortie = Assert.Single(orders.OfType<SquadOrderCommand>(), order => order.Order == SquadOrderKind.SabotageEngine);
        Assert.Equal(screened ? alternate : nearest, sortie.SortieExitRow);
        world.Advance(orders);
        Assert.Equal(sortie.SortieExitRow, reserve.SortiePassageRow);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheReserveAccountsForArchersAlongTheRouteEvenWhenTheyGuardNeitherEnd(bool hidden)
    {
        BattleWorld world = Arena(30000, new SiegeKit(1, 0, 0), FixVec2.FromInts(95, 100),
            withPosterns: true, attackerSize: 60, rangedApproach: true);
        SiegeEngine ram = Assert.Single(world.Engines);
        ram.State = SiegeEngineState.Holding;
        Squad reserve = world.Squads[2];
        reserve.Anchor = FixVec2.FromInts(145, 102);
        BattleAi ai = Ready(world, 1);
        ram.Position = ram.Dock;
        ram.State = SiegeEngineState.Docked;

        int nearest = Assert.IsType<int>(world.PreviewSortieExitRow(reserve, ram));
        int alternate = Assert.Single(world.PosternRows, row => row != nearest);
        int approachY = nearest + Math.Sign(nearest - ram.Dock.Y.FloorToInt());
        Squad archers = world.Squads[0];
        archers.Anchor = FixVec2.FromInts(world.SortieApron(nearest).X.FloorToInt() - 6, approachY);
        archers.Hidden = hidden;
        Assert.True(world.AssessSortieThreat(ram, nearest, includeDock: true) == default,
            $"Apron {world.SortieApron(nearest)}; dock {ram.Dock}; archer {archers.Anchor}; reserve {reserve.Anchor}; alternate {alternate}");
        Assert.Equal(default, world.AssessSortieThreat(ram, alternate, includeDock: true));

        SquadOrderCommand sortie = Assert.Single(ai.Think(world).OfType<SquadOrderCommand>(),
            order => order.Order == SquadOrderKind.SabotageEngine);
        Assert.Equal(hidden ? nearest : alternate, sortie.SortieExitRow);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheReserveTakesTheOtherPosternWhenWaterMakesTheNearestRouteLonger(bool flooded)
    {
        const int size = 200;
        Battlefield field = Battlefield.WithWorks(Battlefield.Flat(size), BattleSetup.SiegeWallX, 2, 4, 4);
        if (flooded)
        {
            byte[] cells = field.Cells.ToArray();
            for (int row = 93; row <= 97; row++)
            {
                Array.Fill(cells, (byte)Ground.Water, row * size + 123, 13);
            }

            field = Battlefield.FromCells(size, Terrain.River, cells);
        }

        BattleWorld world = Arena(30000, new SiegeKit(1, 0, 0), FixVec2.FromInts(95, 100),
            terrainLayout: field);
        SiegeEngine ram = Assert.Single(world.Engines);
        ram.State = SiegeEngineState.Holding;
        Squad reserve = world.Squads[2];
        reserve.Anchor = FixVec2.FromInts(142, 97);
        BattleAi ai = Ready(world, 1);
        ram.Position = ram.Dock;
        ram.State = SiegeEngineState.Docked;

        int nearest = Assert.IsType<int>(world.PreviewSortieExitRow(reserve, ram));
        Assert.True(nearest < ram.Dock.Y.FloorToInt());
        int alternate = Assert.Single(world.PosternRows, row => row != nearest);
        SquadOrderCommand sortie = Assert.Single(ai.Think(world).OfType<SquadOrderCommand>(),
            order => order.Order == SquadOrderKind.SabotageEngine);
        Assert.Equal(flooded ? alternate : nearest, sortie.SortieExitRow);
    }

    [Fact]
    public void SortieThreatCountsAnEnemySquadOnlyOnceWhenItCoversTheExitAndEquipment()
    {
        BattleWorld world = SortieArena();
        SiegeEngine tower = Assert.Single(world.Engines);
        int exit = world.PosternRows.Min();
        Squad screen = world.Squads[0];
        screen.Anchor = world.SortieApron(exit);
        var threat = world.AssessSortieThreat(tower, exit, includeDock: true);
        Assert.Equal(new SortieThreat(screen.Alive, ExitScreened: true, EquipmentGuarded: true), threat);
    }

    [Theory]
    [InlineData(true, false, 0, null, true)]
    [InlineData(false, false, 0, null, false)]
    [InlineData(true, true, 0, null, false)]
    [InlineData(true, false, 1, null, false)]
    [InlineData(true, false, 0, SiegeSector.North, true)]
    [InlineData(true, false, 0, SiegeSector.South, true)]
    [InlineData(true, true, 0, SiegeSector.South, false)]
    public void TwoVisibleOverloadedCrossingsCanDrawASecondReserveWithoutStrippingTheGate(
        bool secondBridge, bool hidden, int unready, SiegeSector? damagedBridge, bool secondDispatch)
    {
        (BattleWorld world, SiegeEngine north, SiegeEngine south) = TwoFrontArena(unready);
        BattleAi ai = Ready(world, 1);
        north.State = SiegeEngineState.Docked;
        north.Position = north.Dock;
        if (secondBridge)
        {
            south.State = SiegeEngineState.Docked;
            south.Position = south.Dock;
        }

        if (damagedBridge == SiegeSector.North)
        {
            north.Hp = SiegeRules.TowerBridgeDamageThreshold;
        }
        else if (damagedBridge == SiegeSector.South)
        {
            south.Hp = SiegeRules.TowerBridgeDamageThreshold;
        }

        world.Squads[1].Hidden = hidden;
        SquadOrderCommand[] orders = ai.Think(world).OfType<SquadOrderCommand>()
            .Where(o => o.Order == SquadOrderKind.MoveTo).ToArray();
        Assert.Contains(orders, o => o.SquadId == 3 && o.TargetPosition.Y.FloorToInt() == north.Dock.Y.FloorToInt());
        Assert.DoesNotContain(orders, o => o.SquadId == 2);
        if (secondDispatch)
        {
            SquadOrderCommand second = Assert.Single(orders, o => o.SquadId == 4);
            Assert.Equal(south.Dock.Y.FloorToInt(), second.TargetPosition.Y.FloorToInt());
            Assert.True(world.InsideWalls(second.TargetPosition));
            return;
        }

        Assert.DoesNotContain(orders, o => o.SquadId == 4);
    }

    [Theory]
    [InlineData(13, 2, 9, false, false, true)]
    [InlineData(19, 4, 9, false, true, true)]
    [InlineData(27, 3, 30, false, true, false)]
    [InlineData(33, 2, 9, true, false, false)]
    public void ASecondReserveStartsBeforeAnEscortedTowerDocks(
        int seed, int wallDepth, int approach, bool hiddenEscort, bool bothMoving, bool dispatch)
    {
        (BattleWorld world, SiegeEngine north, SiegeEngine south) = TwoFrontArena(seed: seed, wallDepth: wallDepth);
        BattleAi ai = Ready(world, 1);
        north.State = bothMoving ? SiegeEngineState.Moving : SiegeEngineState.Docked;
        north.Position = north.Dock - FixVec2.FromInts(bothMoving ? 9 : 0, 0);
        south.State = SiegeEngineState.Moving;
        south.Position = south.Dock - FixVec2.FromInts(approach, 0);
        world.Squads[1].Hidden = hiddenEscort;

        SquadOrderCommand[] orders = ai.Think(world).OfType<SquadOrderCommand>().ToArray();
        Assert.Contains(orders, order => order.SquadId == 3 && order.Order == SquadOrderKind.MoveTo
            && order.TargetPosition.Y.FloorToInt() == north.Dock.Y.FloorToInt());
        Assert.DoesNotContain(orders, order => order.SquadId == 2 && order.Order == SquadOrderKind.MoveTo);
        Assert.Equal(dispatch, orders.Any(order => order.SquadId == 4 && order.Order == SquadOrderKind.MoveTo
            && order.TargetPosition.Y.FloorToInt() == south.Dock.Y.FloorToInt()));

        if (dispatch)
        {
            FixVec2 destination = orders.Single(order => order.SquadId == 4 && order.Order == SquadOrderKind.MoveTo).TargetPosition;
            Fix64 originalDistance = FixVec2.DistanceSquared(world.Squads[4].Anchor, destination);
            world.Advance(orders);
            while (world.Tick < SimClock.BattleTicks(2))
                world.Advance(ai.Think(world));
            Assert.Equal(SiegeEngineState.Moving, south.State);
            Assert.True(FixVec2.DistanceSquared(world.Squads[4].Anchor, destination) < originalDistance);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheSecondReserveHoldsThroughABriefGapAndReturnsWhenTheWingClears(bool damageWhileGuarded)
    {
        (BattleWorld world, SiegeEngine north, SiegeEngine south) = TwoFrontArena();
        BattleAi ai = Ready(world, 1);
        north.State = south.State = SiegeEngineState.Docked;
        north.Position = north.Dock;
        south.Position = south.Dock;
        Squad secondary = world.Squads[4];
        FixVec2 home = secondary.Anchor;
        List<SimCommand> deployment = ai.Think(world);
        SquadOrderCommand closing = Assert.Single(deployment.OfType<SquadOrderCommand>(), o => o.SquadId == secondary.Id);
        world.Advance(deployment);
        secondary.Anchor = closing.TargetPosition;
        if (damageWhileGuarded)
        {
            south.Hp = SiegeRules.TowerBridgeDamageThreshold;
            int waitUntil = world.Tick + SimClock.BattleTicks(5);
            while (world.Tick < waitUntil)
            {
                List<SimCommand> orders = ai.Think(world);
                Assert.DoesNotContain(orders.OfType<SquadOrderCommand>(), o => o.SquadId == secondary.Id
                    && o.Order == SquadOrderKind.MoveTo && o.TargetPosition == home);
                world.Advance(orders);
            }
        }

        world.Squads[1].Anchor = FixVec2.FromInts(86, 152);

        while (world.Tick % SimClock.BattleTicksPerSecond != 0)
        {
            world.Advance(Array.Empty<SimCommand>());
        }

        Assert.DoesNotContain(ai.Think(world).OfType<SquadOrderCommand>(), o => o.SquadId == secondary.Id
            && o.Order == SquadOrderKind.MoveTo && o.TargetPosition == home);
        SquadOrderCommand? returning = null;
        int limit = world.Tick + SimClock.BattleTicks(6);
        while (returning is null && world.Tick < limit)
        {
            List<SimCommand> orders = ai.Think(world);
            returning = orders.OfType<SquadOrderCommand>().FirstOrDefault(o => o.SquadId == secondary.Id
                && o.Order == SquadOrderKind.MoveTo && o.TargetPosition == home);
            world.Advance(orders);
        }

        Assert.NotNull(returning);
    }

    [Theory]
    [InlineData(24, false)]
    [InlineData(6, true)]
    public void TheSecondReserveStaysOnItsBreachUnlessTheIntruderCanReachIt(int intruderDistance, bool intercept)
    {
        (BattleWorld world, SiegeEngine north, SiegeEngine south) = TwoFrontArena(withIntruder: true);
        BattleAi ai = Ready(world, 1);
        north.State = south.State = SiegeEngineState.Docked;
        north.Position = north.Dock;
        south.Position = south.Dock;
        Squad reserve = world.Squads[5];
        List<SimCommand> initial = ai.Think(world);
        SquadOrderCommand southOrder = Assert.Single(initial.OfType<SquadOrderCommand>(), command => command.SquadId == reserve.Id);
        Assert.Equal(SquadOrderKind.MoveTo, southOrder.Order);
        Assert.Equal(south.Dock.Y.FloorToInt(), southOrder.TargetPosition.Y.FloorToInt());
        world.Advance(initial);
        while (world.Tick % SimClock.BattleTicksPerSecond != 0)
        {
            world.Advance(Array.Empty<SimCommand>());
        }

        Squad intruder = world.Squads[2];
        intruder.Anchor = reserve.Anchor - FixVec2.FromInts(0, intruderDistance);
        Assert.True(world.InsideWalls(intruder.Anchor));
        SquadOrderCommand[] next = ai.Think(world).OfType<SquadOrderCommand>().ToArray();
        if (intercept)
        {
            Assert.Contains(next, command => command.SquadId == reserve.Id
                && command.Order == SquadOrderKind.Attack && command.TargetSquadId == intruder.Id);
            return;
        }

        Assert.DoesNotContain(next, command => command.SquadId == reserve.Id && command.Order == SquadOrderKind.Attack);
        Assert.Equal(southOrder.TargetPosition, reserve.TargetPosition);
        Assert.Contains(next, command => command.SquadId != reserve.Id
            && command.Order == SquadOrderKind.Attack && command.TargetSquadId == intruder.Id);
    }

    [Theory]
    [InlineData(90, false)]
    [InlineData(120, false)]
    [InlineData(90, true)]
    public void AStrongerSecondBreachDoesNotPullTheOnlyGuardOffTheFirst(int southStrength, bool reliefAtNorth)
    {
        (BattleWorld world, SiegeEngine north, SiegeEngine south) = TwoFrontArena(southStrength: southStrength);
        BattleAi ai = Ready(world, 1);
        world.Squads[1].Hidden = true;
        north.State = SiegeEngineState.Docked;
        north.Position = north.Dock;
        List<SimCommand> opening = ai.Think(world);
        SquadOrderCommand primaryOrder = Assert.Single(opening.OfType<SquadOrderCommand>(), command => command.SquadId == 3);
        Assert.Equal(north.Dock.Y.FloorToInt(), primaryOrder.TargetPosition.Y.FloorToInt());
        world.Advance(opening);
        world.Squads[3].Anchor = primaryOrder.TargetPosition;
        world.Squads[3].Order = SquadOrderKind.Hold;
        if (reliefAtNorth)
        {
            world.Squads[2].Anchor = primaryOrder.TargetPosition;
            world.Squads[5].Anchor = primaryOrder.TargetPosition;
        }

        while (world.Tick % SimClock.BattleTicksPerSecond != 0)
            world.Advance(Array.Empty<SimCommand>());
        south.State = SiegeEngineState.Docked;
        south.Position = south.Dock;
        world.Squads[1].Hidden = false;
        SquadOrderCommand[] changes = ai.Think(world).OfType<SquadOrderCommand>().ToArray();
        int southRow = south.Dock.Y.FloorToInt();
        if (reliefAtNorth)
        {
            Assert.Contains(changes, command => command.SquadId == 3 && command.Order == SquadOrderKind.MoveTo
                && command.TargetPosition.Y.FloorToInt() == southRow);
        }
        else
        {
            Assert.DoesNotContain(changes, command => command.SquadId == 3 && command.Order == SquadOrderKind.MoveTo
                && command.TargetPosition.Y.FloorToInt() == southRow);
            Assert.Contains(changes, command => command.SquadId == 4 && command.Order == SquadOrderKind.MoveTo
                && command.TargetPosition.Y.FloorToInt() == southRow);
        }
    }

    [Theory]
    [InlineData(24, false)]
    [InlineData(6, true)]
    public void AGuardHoldingTheFirstBreachOnlyInterceptsAnIntruderCloseEnoughToThreatenIt(int distance, bool intercept)
    {
        (BattleWorld world, SiegeEngine north, _) = TwoFrontArena(withIntruder: true);
        BattleAi ai = Ready(world, 1);
        north.State = SiegeEngineState.Docked;
        north.Position = north.Dock;
        Squad primary = world.Squads[4];
        List<SimCommand> first = ai.Think(world);
        SquadOrderCommand dispatch = Assert.Single(first.OfType<SquadOrderCommand>(), order => order.SquadId == primary.Id);
        world.Advance(first);
        primary.Anchor = dispatch.TargetPosition;
        primary.Order = SquadOrderKind.Hold;
        while (world.Tick % SimClock.BattleTicksPerSecond != 0)
            world.Advance(Array.Empty<SimCommand>());

        Squad intruder = world.Squads[2];
        intruder.Anchor = primary.Anchor + FixVec2.FromInts(0, distance);
        Assert.True(world.InsideWalls(intruder.Anchor));
        SquadOrderCommand[] orders = ai.Think(world).OfType<SquadOrderCommand>().ToArray();
        Assert.Equal(intercept, orders.Any(order => order.SquadId == primary.Id && order.Order == SquadOrderKind.Attack
            && order.TargetSquadId == intruder.Id));
    }

    [Theory]
    [InlineData(false, false, false, true)]
    [InlineData(false, true, false, true)]
    [InlineData(true, false, false, false)]
    [InlineData(false, false, true, false)]
    public void AnInlandFlankCanDrawTheSecondReserveAfterItsCrossingCloses(
        bool hidden, bool towerLost, bool alreadyGuarded, bool dispatch)
    {
        (BattleWorld world, SiegeEngine north, SiegeEngine south) = TwoFrontArena(southStrength: alreadyGuarded ? 20 : 34);
        BattleAi ai = Ready(world, 1);
        north.State = SiegeEngineState.Docked;
        north.Position = north.Dock;
        Squad intruder = world.Squads[1];
        intruder.Hidden = true;
        List<SimCommand> first = ai.Think(world);
        SquadOrderCommand primary = Assert.Single(first.OfType<SquadOrderCommand>(), order => order.SquadId == 3);
        world.Advance(first);
        world.Squads[3].Anchor = primary.TargetPosition;
        world.Squads[3].Order = SquadOrderKind.Hold;
        while (world.Tick % SimClock.BattleTicksPerSecond != 0)
            world.Advance(Array.Empty<SimCommand>());

        int row = south.Dock.Y.FloorToInt() + 8;
        int inside = world.WallInsideX(row);
        intruder.Anchor = FixVec2.FromInts(inside + 20, row);
        intruder.Hidden = hidden;
        world.Squads[4].Anchor = FixVec2.FromInts(inside + 15, row - 33);
        if (towerLost)
            south.Hp = 0;
        if (alreadyGuarded)
            world.Squads[5].Anchor = intruder.Anchor + FixVec2.FromInts(4, 0);

        Assert.True(world.InsideWalls(intruder.Anchor));
        SquadOrderCommand[] orders = ai.Think(world).OfType<SquadOrderCommand>().ToArray();
        Assert.DoesNotContain(orders, order => order.SquadId == 3 && order.Order == SquadOrderKind.MoveTo
            && order.TargetPosition.Y.FloorToInt() == row);
        Assert.DoesNotContain(orders, order => order.SquadId == 2 && order.Order == SquadOrderKind.MoveTo);
        Assert.Equal(dispatch, orders.Any(order => order.SquadId == 4
            && order.Order == SquadOrderKind.MoveTo && order.TargetPosition.Y.FloorToInt() == row));
    }

    private static (BattleWorld World, SiegeEngine North, SiegeEngine South) TwoFrontArena(int unready = 0, bool withIntruder = false, int southStrength = 34, int seed = 13, int wallDepth = 2)
    {
        var assault = new List<SquadSetup>
        {
            new(Infantry, 50, FixVec2.FromInts(80, 65), Fix64.Zero),
            new(Infantry, southStrength, FixVec2.FromInts(80, 135), Fix64.Zero),
        };
        if (withIntruder)
        {
            assault.Add(new SquadSetup(Infantry, 6, FixVec2.FromInts(72, 100), Fix64.Zero));
        }

        var attackers = new ArmySetup(0, Hanmoe, assault);
        var defenders = new ArmySetup(1, Cheonwon, new[]
        {
            new SquadSetup(Guard, 40, FixVec2.FromInts(142, 100), Fix64.Pi),
            new SquadSetup(Guard, 32, FixVec2.FromInts(167, 100), Fix64.Pi),
            new SquadSetup(Guard, 30, FixVec2.FromInts(152, 135), Fix64.Pi),
            new SquadSetup(Guard, 24, FixVec2.FromInts(141, 96), Fix64.Pi),
        });
        BattleWorld world = BattleWorld.Create(new BattleSetup(Content.Value, (ulong)seed, attackers, defenders,
            field: Battlefield.WithWorks(Battlefield.Flat(200), BattleSetup.SiegeWallX, 2, wallDepth, 0))
        {
            GateHp = 30000,
            Kit = new SiegeKit(0, 2, 0),
        });
        SiegeEngine[] towers = world.Engines.OrderBy(e => e.Dock.Y).ToArray();
        for (int i = 0; i < towers.Length; i++)
        {
            towers[i].State = SiegeEngineState.Holding;
            world.Squads[i].Anchor = towers[i].Dock - FixVec2.FromInts(7, 0);
        }

        Assert.Equal(2, towers.Length);
        if (unready > 0)
        {
            world.Squads[4].Morale = Fix64.FromInt(12);
        }

        return (world, towers[0], towers[1]);
    }

    [Theory]
    [InlineData(false, 100, false, true, false)]
    [InlineData(true, 100, false, false, false)]
    [InlineData(false, 119, false, false, false)]
    [InlineData(false, 100, true, false, false)]
    [InlineData(false, 100, false, false, true)]
    [InlineData(false, 100, true, true, true)]
    public void UncommittedAttackersUseTheTowerWhenVisibleReliefWillReachTheGate(
        bool hidden, int guardPostRow, bool longDetour, bool usesTower, bool leaving)
    {
        var attackers = new ArmySetup(0, Hanmoe,
            [new SquadSetup(Infantry, 32, FixVec2.FromInts(118, 86), Fix64.Zero)]);
        var defenders = new ArmySetup(1, Cheonwon,
            [new SquadSetup(Guard, 126, FixVec2.FromInts(154, 108), Fix64.Pi)]);
        BattleWorld world = BattleWorld.Create(new BattleSetup(Content.Value, 23, attackers, defenders,
            field: Battlefield.WithWorks(Battlefield.Flat(200), BattleSetup.SiegeWallX, 2, 2, 0))
        {
            GateHp = 0,
            Kit = new SiegeKit(0, 1, 0),
        });
        SiegeEngine tower = Assert.Single(world.Engines);
        tower.State = SiegeEngineState.Docked;
        tower.Position = tower.Dock;
        BattleAi ai = Ready(world, 0);
        Squad guard = world.Squads[1];
        guard.Order = SquadOrderKind.MoveTo;
        guard.TargetPosition = FixVec2.FromInts(141, guardPostRow);
        guard.Hidden = hidden;
        if (leaving)
        {
            guard.Anchor = FixVec2.FromInts(145, guardPostRow);
            guard.TargetPosition = FixVec2.FromInts(160, guardPostRow);
        }
        if (longDetour)
        {
            guard.PathGoal = guard.TargetPosition;
            guard.Path.Add(FixVec2.FromInts(184, 145));
            guard.Path.Add(guard.TargetPosition);
        }

        SquadOrderCommand choice = Assert.Single(ai.Think(world).OfType<SquadOrderCommand>(),
            order => order.SquadId == 0 && order.Order == SquadOrderKind.MoveTo);
        Assert.Equal(usesTower, choice.TargetPosition.Y.FloorToInt() == tower.Dock.Y.FloorToInt());

        if (usesTower && !leaving)
        {
            Squad vanguard = world.Squads[0];
            world.Advance([choice]);
            int limit = world.Tick + SimClock.BattleTicks(35);
            while (world.Tick < limit && !world.InsideWalls(vanguard.Anchor))
                world.Advance(ai.Think(world));
            Assert.True(world.InsideWalls(vanguard.Anchor));
            Assert.InRange(vanguard.Anchor.Y.FloorToInt(), tower.Dock.Y.FloorToInt() - 3, tower.Dock.Y.FloorToInt() + 3);
        }
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(30, true)]
    public void AnInfantrySquadKeepsTheGateUnderPressureForItsMountedWing(int mounted, bool gate)
    {
        BattleWorld world = Arena(60000, new SiegeKit(0, 0, 2), FixVec2.FromInts(110, 88), supportingCavalry: mounted);
        BattleAi ai = Ready(world, 0);
        SquadOrderCommand order = Assert.Single(ai.Think(world).OfType<SquadOrderCommand>(), command => command.SquadId == 0);

        Assert.Equal(SquadOrderKind.MoveTo, order.Order);
        Assert.Equal(gate, order.TargetPosition.Y.FloorToInt() == world.GateCentre.Y.FloorToInt());
    }


    private static BattleWorld SortieArena(int attackerSize = 18, int towers = 1, bool gateArchers = false)
    {
        BattleWorld world = Arena(30000, new SiegeKit(0, towers, 0), FixVec2.FromInts(95, 100), gateArchers: gateArchers,
            withPosterns: true, attackerSize: attackerSize, northArcherPost: FixVec2.FromInts(137, 82));
        SiegeEngine tower = world.Engines[0];
        Assert.True(world.TryEngineDock(tower, world.PosternRows.Min() - 5, out FixVec2 dock));
        tower.Position = tower.Dock = dock;
        tower.State = SiegeEngineState.Docked;
        return world;
    }

    private static BattleAi Ready(BattleWorld world, int side)
    {
        var ai = new BattleAi(side, side, 13);
        ai.Think(world);
        for (int i = 0; i < BattleAi.StaggerTicks; i++)
        {
            world.Advance(Array.Empty<SimCommand>());
        }

        return ai;
    }

    private static BattleWorld Arena(int gateHp, SiegeKit kit, FixVec2 attacker, bool mountedApproach = false, bool gateArchers = false,
        bool withPosterns = false, BattleWeather weather = BattleWeather.Clear, int attackerSize = 18,
        FixVec2? northArcherPost = null, bool rangedApproach = false, Battlefield? terrainLayout = null, int supportingCavalry = 0)
    {
        Battlefield field = terrainLayout ?? Battlefield.WithWorks(Battlefield.Flat(200), BattleSetup.SiegeWallX, 2,
            withPosterns ? 4 : 2, withPosterns ? 4 : 0);
        ContentId attackUnit = mountedApproach ? ContentId.Parse("core:unit/hanmoe_cavalry") : Infantry;
        if (rangedApproach)
        {
            attackUnit = ContentId.Parse("core:unit/hanmoe_archer");
        }

        var attackSquads = new List<SquadSetup> { new(attackUnit, attackerSize, attacker, Fix64.Zero) };
        if (supportingCavalry > 0)
        {
            attackSquads.Add(new SquadSetup(ContentId.Parse("core:unit/hanmoe_cavalry"), supportingCavalry, FixVec2.FromInts(90, 100), Fix64.Zero));
        }

        var left = new ArmySetup(0, Hanmoe, attackSquads);
        var guards = new List<SquadSetup>
        {
            new SquadSetup(Guard, 40, FixVec2.FromInts(142, 100), Fix64.Pi),
            new SquadSetup(Guard, 32, FixVec2.FromInts(145, 100), Fix64.Pi),
        };
        if (mountedApproach || gateArchers)
        {
            guards.Add(new SquadSetup(ContentId.Parse("core:unit/cheonwon_archer"), 20, northArcherPost ?? FixVec2.FromInts(137, 73), Fix64.Pi));
        }

        if (gateArchers)
        {
            guards.Add(new SquadSetup(ContentId.Parse("core:unit/cheonwon_archer"), 20, FixVec2.FromInts(137, 116), Fix64.Pi));
        }

        var right = new ArmySetup(1, Cheonwon, guards);
        return BattleWorld.Create(new BattleSetup(Content.Value, 13, left, right, field: field, weather: weather) { GateHp = gateHp, Kit = kit });
    }
}
