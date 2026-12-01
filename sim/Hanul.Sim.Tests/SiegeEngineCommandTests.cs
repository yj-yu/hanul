using Hanul.Shared.Protocol;
using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class SiegeEngineCommandTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Fact]
    public void DestinationOptionsKeepAnIsolatedDryDockBetweenSampleRows()
    {
        const int size = 200;
        const int isolated = 81;
        BattleSetup setup = Arena(defenderArcher: false, gateHp: 30000);
        byte[] cells = setup.Field!.Cells.ToArray();
        for (int row = 78; row <= 86; row++)
        {
            if (row != isolated)
            {
                cells[row * size + BattleSetup.SiegeWallX - 2] = (byte)Ground.Water;
            }
        }

        Battlefield field = Battlefield.FromCells(size, Terrain.River, cells);
        BattleWorld world = BattleWorld.Create(new BattleSetup(Content.Value, setup.Seed, setup.Armies[0], setup.Armies[1], field: field)
        {
            GateHp = setup.GateHp,
            Kit = setup.Kit,
        });
        SiegeEngine tower = Assert.Single(world.Engines, engine => engine.Kind == SiegeEngineKind.Tower);
        var rows = new List<int>();
        world.CollectEngineDockRows(tower, 76, 88, 6, rows);
        Assert.Equal(new[] { 76, isolated, 88 }, rows);
        Assert.All(rows, row => Assert.True(world.TryEngineDock(tower, row, out _)));

        Advance(world, Engine(world, tower, SiegeEngineOrderKind.Deploy, isolated));
        Assert.Equal(isolated, tower.Dock.Y.FloorToInt());
        Assert.True(world.EngineHasRoute(tower));
    }

    [Theory]
    [InlineData(Ground.Road)]
    [InlineData(Ground.Ford)]
    [InlineData(Ground.Marsh)]
    public void TravelEstimateTracksActualRamMovementAcrossMixedGround(Ground terrain)
    {
        BattleSetup setup = Arena(defenderArcher: false, gateHp: 30000);
        byte[] cells = setup.Field.Cells.ToArray();
        const int row = 100;
        const int start = 105;
        Array.Fill(cells, (byte)terrain, row * setup.FieldSize + start, 12);
        Battlefield field = Battlefield.FromCells(setup.FieldSize, Terrain.River, cells);
        BattleWorld world = BattleWorld.Create(new BattleSetup(Content.Value, setup.Seed, setup.Armies[0], setup.Armies[1], field: field)
        {
            GateHp = setup.GateHp,
            Kit = setup.Kit,
        });
        SiegeEngine ram = world.Engines[0];
        ram.Position = FixVec2.FromInts(start, row);
        var route = new List<FixVec2>();
        Assert.True(world.PreviewEngineTravel(ram, row, route, out Fix64 estimate));
        Assert.Equal(ram.Dock, route[^1]);
        int ticks = (estimate * SimClock.BattleTicksPerSecond + Fix64.Half).FloorToInt();
        while (ram.State != SiegeEngineState.Docked && world.Tick < ticks + SimClock.BattleTicksPerSecond)
        {
            Advance(world);
        }

        Assert.Equal(SiegeEngineState.Docked, ram.State);
        Assert.Equal(ticks, world.Tick);
    }

    [Theory]
    [InlineData(600, 1, 1, 0, false)]
    [InlineData(601, 4, 2, 7, false)]
    [InlineData(1320, 4, 3, 19, true)]
    [InlineData(600, 4, 1, 17, true)]
    public void RamBreachEstimateMatchesActualStrikesAndTime(int gateHp, int thickness, int strikes, int phase, bool approaching)
    {
        BattleWorld world = BattleWorld.Create(Arena(defenderArcher: false, gateHp: gateHp, thickness: thickness));
        SiegeEngine ram = world.Engines[0];
        for (int i = 0; i < phase; i++)
        {
            Advance(world);
        }

        int? approachTicks = null;
        ram.Position = ram.Dock;
        ram.State = SiegeEngineState.Docked;
        if (approaching)
        {
            ram.State = SiegeEngineState.Moving;
            ram.Position = ram.Dock - FixVec2.FromInts(4, 0);
            Assert.Null(world.PreviewRamBreachTicks(ram));
            var route = new List<FixVec2>();
            Assert.True(world.PreviewEngineTravel(ram, ram.Dock.Y.FloorToInt(), route, out Fix64 seconds));
            approachTicks = Fix64.Ceiling(seconds * SimClock.BattleTicksPerSecond).FloorToInt();
        }

        int breachTick = phase + Assert.IsType<int>(world.PreviewRamBreachTicks(ram, approachTicks));
        Assert.Equal(strikes, SiegeRules.RamBlowsToBreach(world.GateHp));
        while (world.GateStands && world.Tick <= breachTick)
        {
            Advance(world);
        }

        Assert.False(world.GateStands);
        Assert.Equal(breachTick, world.Tick);
        Assert.Equal(strikes * SiegeRules.RamBlow, ram.GateDamage);
        Assert.Equal(0, SiegeRules.RamBlowsToBreach(world.GateHp));
        Assert.Null(world.PreviewRamBreachTicks(ram));
    }

    [Theory]
    [InlineData(SiegeEngineKind.Ram, false)]
    [InlineData(SiegeEngineKind.Tower, false)]
    [InlineData(SiegeEngineKind.Tower, true)]
    public void WithdrawalReturnsToDryGroundAndResumesFromASnapshot(SiegeEngineKind kind, bool floodedRally)
    {
        BattleSetup setup = Arena(defenderArcher: false, gateHp: 30000);
        BattleWorld world = BattleWorld.Create(setup);
        SiegeEngine engine = Assert.Single(world.Engines, candidate => candidate.Kind == kind);
        FixVec2 dock = engine.Dock;
        int row = dock.Y.FloorToInt();
        if (floodedRally)
        {
            byte[] cells = setup.Field.Cells.ToArray();
            int rear = world.WallFaceX(row) - 22;
            for (int y = row - 2; y <= row + 2; y++)
            {
                Array.Fill(cells, (byte)Ground.Water, y * setup.FieldSize + rear - 2, 5);
            }

            Battlefield field = Battlefield.FromCells(setup.FieldSize, Terrain.River, cells);
            setup = new BattleSetup(Content.Value, setup.Seed, setup.Armies[0], setup.Armies[1], field: field)
            {
                GateHp = setup.GateHp,
                Kit = setup.Kit,
            };
            world = BattleWorld.Create(setup);
            engine = Assert.Single(world.Engines, candidate => candidate.Kind == kind);
        }

        Assert.False(world.CanWithdrawEngine(engine));
        engine.Position = engine.Dock;
        engine.State = SiegeEngineState.Docked;
        var route = new List<FixVec2>();
        Assert.True(world.CanWithdrawEngine(engine));
        Assert.True(world.PreviewEngineWithdrawal(engine, route, out Fix64 estimate));
        Assert.True(estimate > Fix64.Zero);
        FixVec2 rally = route[^1];
        Assert.True(rally.X < dock.X);
        Assert.NotEqual(Ground.Water, world.GroundAt(rally));
        if (floodedRally)
            Assert.NotEqual(FixVec2.FromInts(world.WallFaceX(row) - 22, row), rally);

        int gateDamage = engine.GateDamage;
        Advance(world, Engine(world, engine, SiegeEngineOrderKind.Withdraw));
        Assert.Equal(SiegeEngineState.Withdrawing, engine.State);
        Assert.False(world.CanWithdrawEngine(engine));

        var save = new SimWriter();
        world.Save(save);
        BattleWorld reloaded = BattleWorld.Create(setup);
        reloaded.Load(new SimReader(save.WrittenMemory));
        SiegeEngine copy = reloaded.Engines[engine.Id];
        int expectedTicks = (estimate * SimClock.BattleTicksPerSecond + Fix64.Half).FloorToInt();
        for (int tick = 1; tick < expectedTicks + SimClock.BattleTicksPerSecond && engine.State == SiegeEngineState.Withdrawing; tick++)
        {
            Advance(world);
            Advance(reloaded);
            Assert.Equal(engine.State, copy.State);
            Assert.Equal(engine.Position, copy.Position);
            Assert.NotEqual(Ground.Water, world.GroundAt(engine.Position));
        }

        Assert.Equal(expectedTicks, world.Tick);
        Assert.Equal(SiegeEngineState.Withdrawn, engine.State);
        Assert.Equal(rally, engine.Position);
        Assert.Equal(dock, engine.Dock);
        Assert.Equal(gateDamage, engine.GateDamage);
        Assert.False(world.CanWithdrawEngine(engine));
        Advance(world, Engine(world, engine, SiegeEngineOrderKind.Deploy, row));
        Assert.Equal(SiegeEngineState.Moving, engine.State);
        Assert.Equal(dock, engine.Dock);
    }

    [Fact]
    public void StoppingAWithdrawalDoesNotReclaimATowerApproach()
    {
        BattleWorld world = BattleWorld.Create(Arena(defenderArcher: false, gateHp: 30000, kit: new SiegeKit(0, 2, 0)));
        SiegeEngine first = world.Engines[0];
        SiegeEngine second = world.Engines[1];
        int releasedRow = first.Dock.Y.FloorToInt();
        first.Position = first.Dock;
        first.State = SiegeEngineState.Docked;
        Assert.True(world.TowerLaneInUse(second, releasedRow));

        Advance(world, Engine(world, first, SiegeEngineOrderKind.Withdraw));
        Assert.Equal(SiegeEngineState.Withdrawing, first.State);
        Assert.False(world.TowerLaneInUse(second, releasedRow));
        Advance(world, Engine(world, second, SiegeEngineOrderKind.Deploy, releasedRow));
        Assert.Equal(first.Dock, second.Dock);
        Assert.True(world.TowerLaneInUse(first, releasedRow));

        Advance(world, Engine(world, first, SiegeEngineOrderKind.Hold));
        Assert.Equal(SiegeEngineState.Withdrawn, first.State);
        Assert.False(world.TowerLaneInUse(second, releasedRow));
        Advance(world, Engine(world, first, SiegeEngineOrderKind.Deploy, releasedRow));
        Assert.Equal(SiegeEngineState.Withdrawn, first.State);

        Advance(world, Engine(world, first, SiegeEngineOrderKind.Withdraw));
        Assert.Equal(SiegeEngineState.Withdrawing, first.State);
    }

    [Fact]
    public void TowerStopsAndRepositionsWhileRamRequiresAnIntactGate()
    {
        BattleSetup setup = Arena(defenderArcher: false, gateHp: 30000);
        BattleWorld world = BattleWorld.Create(setup);
        SiegeEngine ram = world.Engines[0];
        SiegeEngine tower = world.Engines[1];
        int oldRow = tower.Dock.Y.FloorToInt();
        tower.Position = tower.Dock;
        tower.State = SiegeEngineState.Docked;
        Advance(world, Engine(world, tower, SiegeEngineOrderKind.Hold));
        Assert.Equal(SiegeEngineState.Holding, tower.State);
        FixVec2 held = tower.Position;
        for (int i = 0; i < 20; i++)
        {
            Advance(world);
        }

        Assert.Equal(held, tower.Position);
        Advance(world, Engine(world, tower, SiegeEngineOrderKind.Deploy, 100));
        Assert.Equal(SiegeEngineState.Holding, tower.State);
        Assert.Equal(oldRow, tower.Dock.Y.FloorToInt());
        Advance(world, Engine(world, tower, SiegeEngineOrderKind.Deploy, 118));
        Assert.Equal(SiegeEngineState.Moving, tower.State);
        Assert.Equal(118, tower.Dock.Y.FloorToInt());
        Advance(world, Engine(world, ram, SiegeEngineOrderKind.Deploy, 118));
        Assert.Equal(100, ram.Dock.Y.FloorToInt());
        Advance(world, Engine(world, ram, SiegeEngineOrderKind.Deploy, 102));
        Assert.Equal(102, ram.Dock.Y.FloorToInt());

        for (int i = 0; i < 1300 && tower.State != SiegeEngineState.Docked; i++)
        {
            Advance(world);
            Assert.DoesNotContain(world.GroundAt(tower.Position), new[] { Ground.Wall, Ground.Gate });
        }

        Assert.Equal(SiegeEngineState.Docked, tower.State);
        Assert.Equal(tower.Dock, tower.Position);
    }

    [Fact]
    public void WheelsUseASingleTileFordAndContinueAfterLoadingMidRoute()
    {
        BattleSetup setup = Arena(defenderArcher: false, gateHp: 30000, ground: RiverBarrier(ford: true));
        BattleWorld world = BattleWorld.Create(setup);
        SiegeEngine ram = world.Engines[0];
        List<FixVec2> preview = new();
        Assert.True(world.PreviewEngineRoute(ram, ram.Dock.Y.FloorToInt(), preview));
        Assert.Contains(preview, p => world.GroundAt(p) == Ground.Ford);
        for (int i = 0; i < 340; i++)
        {
            Advance(world);
        }

        var save = new SimWriter();
        world.Save(save);
        BattleWorld reloaded = BattleWorld.Create(setup);
        reloaded.Load(new SimReader(save.WrittenMemory));
        bool inFord = world.GroundAt(ram.Position) == Ground.Ford;
        for (int i = 0; i < 2100 && ram.State != SiegeEngineState.Docked; i++)
        {
            Advance(world);
            Advance(reloaded);
            Assert.NotEqual(Ground.Water, world.GroundAt(ram.Position));
            Assert.Equal(ram.Position, reloaded.Engines[ram.Id].Position);
            inFord |= world.GroundAt(ram.Position) == Ground.Ford;
        }

        Assert.True(inFord);
        Assert.Equal(SiegeEngineState.Docked, ram.State);
        Assert.Equal(ram.Dock, ram.Position);
    }

    [Fact]
    public void EngineHoldsWhenWaterSeparatesEveryDockFromItsStartingBank()
    {
        BattleWorld world = BattleWorld.Create(Arena(defenderArcher: false, gateHp: 30000, ground: RiverBarrier(ford: false)));
        SiegeEngine ram = world.Engines[0];
        Assert.False(world.EngineHasRoute(ram));
        Assert.False(world.TryEngineDock(ram, ram.Dock.Y.FloorToInt(), out _));
        FixVec2 start = ram.Position;
        Advance(world, Engine(world, ram, SiegeEngineOrderKind.Deploy, ram.Dock.Y.FloorToInt()));
        for (int i = 0; i < 1600 && !world.IsOver; i++)
        {
            Advance(world);
        }

        Assert.Equal(start, ram.Position);
        Assert.Equal(SiegeEngineState.Holding, ram.State);
        Assert.True(world.IsOver);
    }

    [Fact]
    public void FocusedArchersSpendAmmoOnlyOnChosenEngineAndPersistAcrossSave()
    {
        BattleSetup setup = Arena(defenderArcher: true, gateHp: 30000);
        BattleWorld world = BattleWorld.Create(setup);
        SiegeEngine ram = world.Engines[0];
        SiegeEngine tower = world.Engines[1];
        ram.Position = FixVec2.FromInts(133, 100);
        tower.Position = FixVec2.FromInts(133, 101);
        ram.State = tower.State = SiegeEngineState.Holding;
        int startingTowerHp = SiegeRules.TowerBridgeDamageThreshold + 1;
        tower.Hp = startingTowerHp;
        int ammo = world.Soldiers.ToArray().Where(s => s.Side == 1).Sum(s => s.Ammo);
        Advance(world, Target(world, tower, SquadOrderKind.BurnEngine));
        for (int i = 0; i < 25 && world.ProjectileCount == 0; i++)
        {
            Advance(world);
        }

        Assert.NotEmpty(world.Projectiles.ToArray());
        Assert.All(world.Projectiles.ToArray(), p => Assert.Equal(tower.Id, p.TargetEngineId));
        Assert.Equal(SiegeRules.MaxHp(ram.Kind), ram.Hp);
        Assert.Equal(startingTowerHp, tower.Hp);
        Assert.False(tower.BridgeDamaged);
        Assert.True(world.Soldiers.ToArray().Where(s => s.Side == 1).Sum(s => s.Ammo) < ammo);
        var save = new SimWriter();
        world.Save(save);
        BattleWorld resumed = BattleWorld.Create(setup);
        resumed.Load(new SimReader(save.WrittenMemory));
        Assert.Equal(SquadOrderKind.BurnEngine, resumed.Squads[1].Order);
        Assert.Equal(tower.Id, resumed.Squads[1].TargetSquadId);
        Assert.Equal(world.Projectiles.ToArray(), resumed.Projectiles.ToArray());
        for (int i = 0; i < 100; i++)
        {
            Advance(world);
            Advance(resumed);
        }

        Assert.Equal(world.Engines[1].Hp, resumed.Engines[1].Hp);
        Assert.True(tower.BridgeDamaged);
        Assert.True(resumed.Engines[1].BridgeDamaged);
        Assert.Equal(SiegeRules.MaxHp(ram.Kind), resumed.Engines[0].Hp);
    }

    [Fact]
    public void OpportunisticArchersSpendArrowsAndNeverHitBothEnginesWithOneShot()
    {
        BattleWorld world = BattleWorld.Create(Arena(defenderArcher: true, gateHp: 30000));
        SiegeEngine ram = world.Engines[0];
        SiegeEngine tower = world.Engines[1];
        ram.Position = tower.Position = FixVec2.FromInts(132, 106);
        ram.State = tower.State = SiegeEngineState.Holding;
        int Ammo() => world.Soldiers.ToArray().Where(s => s.Side == 1).Sum(s => s.Ammo);
        int initial = Ammo();
        world.Squads[1].BlindTicks = 30;
        for (int i = 0; i < 22; i++)
        {
            Advance(world);
        }

        Assert.Equal(initial, Ammo());
        Assert.Equal(0, world.ProjectileCount);
        for (int i = 0; i < 30 && world.ProjectileCount == 0; i++)
        {
            Advance(world);
        }

        Assert.NotEmpty(world.Projectiles.ToArray());
        Assert.All(world.Projectiles.ToArray(), p => Assert.Equal(ram.Id, p.TargetEngineId));
        Assert.True(Ammo() < initial);
        for (int i = 0; i < 30; i++)
        {
            Advance(world);
        }

        Assert.True(ram.Hp < SiegeRules.MaxHp(ram.Kind));
        Assert.Equal(SiegeRules.MaxHp(tower.Kind), tower.Hp);
    }

    [Fact]
    public void BastionArchersReachEnginesBeyondTheOrdinaryBattlementRange()
    {
        FixVec2 bastion = FixVec2.FromInts(BattleSetup.SiegeWallX - 2, 90) + new FixVec2(Fix64.Half, Fix64.Half);
        FixVec2 ordinaryWall = bastion + FixVec2.FromInts(4, 0);
        BattleWorld exposed = BattleWorld.Create(Arena(defenderArcher: true, gateHp: 30000, thickness: 4, towers: 4, archerPost: bastion));
        BattleWorld ordinary = BattleWorld.Create(Arena(defenderArcher: true, gateHp: 30000, thickness: 4, towers: 4, archerPost: ordinaryWall));
        FixVec2 target = bastion - FixVec2.FromInts(9, 0);
        Assert.True(exposed.IsBastionTile(bastion));
        Assert.False(ordinary.IsBastionTile(ordinaryWall));
        Assert.True(exposed.IsBastionTile(exposed.EngineFiringPost(target, ordinaryWall)));

        foreach (BattleWorld world in new[] { exposed, ordinary })
        {
            world.Engines[0].State = SiegeEngineState.Holding;
            SiegeEngine tower = world.Engines[1];
            tower.Position = target;
            tower.State = SiegeEngineState.Holding;
            Advance(world, new SquadFireCommand { Tick = 0, PlayerId = 1, Sequence = 0, SquadId = 1, Fire = true });
            for (int tick = 0; tick < BattleWorld.MeleeCooldownTicks && world.ProjectileCount == 0; tick++)
            {
                Advance(world);
            }
        }

        Assert.Empty(ordinary.Projectiles.ToArray());
        Assert.Contains(exposed.Projectiles.ToArray(), arrow => arrow.TargetEngineId == exposed.Engines[1].Id
            && exposed.IsBastionTile(arrow.Origin) && arrow.Flaming && arrow.Attack == SiegeRules.FireArrowDamage + SiegeRules.BastionFireArrowBonus);
    }

    [Fact]
    public void AttackingFootFallsBackAlongTheSameWallRowAfterTheBridgeLifts()
    {
        FixVec2 onWall = FixVec2.FromInts(138, 76) + new FixVec2(Fix64.Half, Fix64.Half);
        BattleWorld world = BattleWorld.Create(Arena(defenderArcher: false, gateHp: 30000, thickness: 4, attackerPost: onWall));
        foreach (SiegeEngine engine in world.Engines)
        {
            engine.State = SiegeEngineState.Holding;
        }

        Squad vanguard = world.Squads[0];
        FixVec2 outside = new(Fix64.FromInt(132), onWall.Y);
        Advance(world, new SquadOrderCommand
        {
            Tick = 0, PlayerId = 0, Sequence = 0, SquadId = vanguard.Id, Order = SquadOrderKind.MoveTo, TargetPosition = outside,
        });
        for (int i = 0; i < SimClock.BattleTicks(45) && vanguard.Order == SquadOrderKind.MoveTo; i++)
        {
            Assert.Equal(onWall.Y, vanguard.Anchor.Y);
            Advance(world);
        }

        Assert.True(world.GateStands);
        Assert.Equal(outside, vanguard.Anchor);
        Assert.Equal(SquadOrderKind.Hold, vanguard.Order);
    }

    [Fact]
    public void ADefendingArcherMarchesStraightToAProjectedBastionWithoutOpeningTheGate()
    {
        BattleWorld world = BattleWorld.Create(Arena(defenderArcher: true, gateHp: 30000, thickness: 4,
            towers: 4, archerPost: FixVec2.FromInts(142, 92)));
        SiegeEngine tower = world.Engines[1];
        Assert.True(world.TryEngineDock(tower, 85, out FixVec2 dock));
        tower.Position = tower.Dock = dock;
        tower.State = SiegeEngineState.Docked;
        world.Engines[0].State = SiegeEngineState.Holding;
        Squad archer = world.Squads[1];
        FixVec2 post = world.EngineBastionPosts(archer, tower)
            .MinBy(position => FixVec2.DistanceSquared(position, archer.Anchor));
        var paths = new FieldPaths(world.Field);
        Assert.False(paths.LineIsClear(FixVec2.FromInts(142, 100), FixVec2.FromInts(132, 100),
            mounted: false, allowWalls: true));

        Advance(world, new SquadOrderCommand
        {
            Tick = 0, PlayerId = 1, Sequence = 0, SquadId = archer.Id, Order = SquadOrderKind.MoveTo, TargetPosition = post,
        });
        for (int i = 0; i < SimClock.BattleTicks(65) && archer.Order == SquadOrderKind.MoveTo; i++)
        {
            Advance(world);
        }

        Assert.True(world.GateStands);
        Assert.True(world.IsBastionTile(post));
        Assert.Equal(post, archer.Anchor);
        Assert.Equal(SquadOrderKind.Hold, archer.Order);
    }

    [Fact]
    public void CourtyardArchersMoveToTheBattlementsBeforeFiringAtAnEngine()
    {
        BattleWorld world = BattleWorld.Create(Arena(defenderArcher: true, gateHp: 30000, thickness: 1, archerPost: FixVec2.FromInts(140, 100)));
        SiegeEngine ram = world.Engines[0];
        SiegeEngine tower = world.Engines[1];
        ram.Position = FixVec2.FromInts(132, 100);
        ram.State = tower.State = SiegeEngineState.Holding;
        for (int i = 0; i < 40; i++)
        {
            Advance(world);
        }

        Assert.Equal(0, world.ProjectileCount);
        Advance(world, Target(world, ram, SquadOrderKind.BurnEngine));
        for (int i = 0; i < 550 && world.ProjectileCount == 0; i++)
        {
            Advance(world);
        }

        Assert.NotEmpty(world.Projectiles.ToArray());
        Assert.All(world.Projectiles.ToArray(), p =>
        {
            Assert.Equal(Ground.Wall, world.GroundAt(p.Origin));
            Assert.Equal(ram.Id, p.TargetEngineId);
        });
    }

    [Fact]
    public void WithdrawalForecastUsesTheEnginesPositionBeforeEachImpact()
    {
        BattleWorld world = BattleWorld.Create(Arena(defenderArcher: false, gateHp: 30000));
        SiegeEngine tower = world.Engines[1];
        tower.Position = tower.Dock;
        tower.State = SiegeEngineState.Docked;
        var shots = (List<Projectile>)typeof(BattleWorld).GetField("_projectiles",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(world)!;
        FixVec2 target = tower.Position;
        shots.Add(new Projectile { Side = 1, TargetEngineId = tower.Id, Target = target, Attack = 11, TicksLeft = 34, TotalTicks = 34 });
        shots.Add(new Projectile { Side = 1, TargetEngineId = tower.Id, Target = target, Attack = 17, TicksLeft = 35, TotalTicks = 35 });
        Assert.Equal(28, world.IncomingEngineArrowDamage(tower));
        Assert.Equal(11, world.PreviewEngineWithdrawalArrowDamage(tower));

        int hp = tower.Hp;
        Advance(world, Engine(world, tower, SiegeEngineOrderKind.Withdraw));
        for (int tick = 1; tick < 35; tick++)
        {
            Advance(world);
        }

        Assert.Equal(hp - 11, tower.Hp);
    }

    [Fact]
    public void VolleyRangeTracksAnArcherFormationReachingItsFiringPosition()
    {
        BattleWorld world = BattleWorld.Create(Arena(defenderArcher: true, gateHp: 30000, archerPost: FixVec2.FromInts(145, 86)));
        SiegeEngine tower = world.Engines[1];
        tower.Position = tower.Dock;
        tower.State = SiegeEngineState.Docked;
        Squad archers = world.Squads[1];
        Advance(world, Target(world, tower, SquadOrderKind.BurnEngine));
        Assert.False(world.EngineVolleyInRange(archers, tower));
        for (int i = 0; i < SimClock.BattleTicks(20) && !world.EngineVolleyInRange(archers, tower); i++)
        {
            Advance(world);
        }

        Assert.True(world.EngineVolleyInRange(archers, tower));
        Assert.False(world.EngineVolleyInRange(archers, world.Engines[0]));
        archers.BlindTicks = 1;
        Assert.False(world.EngineVolleyInRange(archers, tower));
    }

    [Fact]
    public void DefendersCanSwitchFireToARamBatteringTheGate()
    {
        BattleWorld world = BattleWorld.Create(Arena(defenderArcher: true, gateHp: 30000,
            archerPost: FixVec2.FromInts(137, 104), attackerPost: FixVec2.FromInts(131, 105)));
        SiegeEngine ram = world.Engines[0];
        SiegeEngine tower = world.Engines[1];
        Assert.True(world.TryEngineDock(ram, world.GateCentre.Y.FloorToInt() + 3, out FixVec2 dock));
        ram.Dock = ram.Position = dock;
        ram.State = SiegeEngineState.Docked;
        tower.Position = FixVec2.FromInts(133, 106);
        tower.State = SiegeEngineState.Holding;
        for (int i = 0; i < 30 && !world.Projectiles.ToArray().Any(p => p.TargetEngineId == ram.Id); i++)
        {
            Advance(world);
        }

        Assert.Contains(world.Projectiles.ToArray(), p => p.TargetEngineId == ram.Id);
        Assert.True(world.GateHp < 30000);
    }

    [Fact]
    public void ReserveSalliesThroughBreachedGateThenReturns()
    {
        BattleWorld closed = BattleWorld.Create(Arena(defenderArcher: false, gateHp: 30000));
        Advance(closed, Target(closed, closed.Engines[0], SquadOrderKind.SabotageEngine));
        Assert.Equal(SquadOrderKind.Hold, closed.Squads[1].Order);

        BattleWorld world = BattleWorld.Create(Arena(defenderArcher: false, gateHp: 0));
        SiegeEngine ram = world.Engines[0];
        ram.Position = FixVec2.FromInts(130, 91);
        ram.State = SiegeEngineState.Holding;
        ram.Hp = 20;
        Squad reserve = world.Squads[1];
        FixVec2 post = reserve.Anchor;
        Advance(world, Target(world, ram, SquadOrderKind.SabotageEngine));
        Assert.Equal(SquadOrderKind.SabotageEngine, reserve.Order);
        for (int i = 0; i < 1100 && reserve.Order != SquadOrderKind.Hold; i++)
        {
            Advance(world);
        }

        Assert.True(ram.State == SiegeEngineState.Destroyed,
            $"Tick {world.Tick}, ram {ram.Hp} hp, squad {reserve.Order} at {reserve.Anchor}.");
        Assert.Equal(SquadOrderKind.Hold, reserve.Order);
        Assert.True(FixVec2.DistanceSquared(post, reserve.Anchor) <= Fix64.One);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void ReserveReachesATowerParkedAgainstTheWallAndReturns(int thickness)
    {
        BattleWorld world = BattleWorld.Create(Arena(defenderArcher: false, gateHp: 0, thickness: thickness));
        SiegeEngine tower = world.Engines[1];
        tower.Position = tower.Dock;
        tower.State = SiegeEngineState.Docked;
        Squad reserve = world.Squads[1];
        FixVec2 post = reserve.Anchor;

        Advance(world, Target(world, tower, SquadOrderKind.SabotageEngine));
        for (int i = 0; i < 2200 && reserve.Order != SquadOrderKind.Hold; i++)
        {
            Advance(world);
        }

        Assert.Equal(SiegeEngineState.Destroyed, tower.State);
        Assert.Equal(SquadOrderKind.Hold, reserve.Order);
        Assert.True(FixVec2.DistanceSquared(post, reserve.Anchor) <= Fix64.One);
    }

    [Fact]
    public void FootReserveUsesTheNearPosternWithTheMainGateIntact()
    {
        BattleWorld world = BattleWorld.Create(Arena(defenderArcher: false, gateHp: 30000, thickness: 4, towers: 4));
        world.Engines[0].State = SiegeEngineState.Holding;
        Assert.Equal(2, world.PosternRows.Count);
        int postern = world.PosternRows.Max();
        SiegeEngine tower = world.Engines[1];
        int dockRow = postern + 5;
        Assert.True(world.TryEngineDock(tower, dockRow, out FixVec2 dock));
        tower.Dock = tower.Position = dock;
        tower.State = SiegeEngineState.Docked;
        Squad reserve = world.Squads[1];
        FixVec2 home = reserve.Anchor;
        Assert.Equal(postern, world.SortieExitRow(world.UnitTypeOf(reserve), home, tower));
        Assert.Equal(postern, world.PreviewSortieExitRow(reserve, tower));
        Assert.True(world.CanTargetEngine(reserve, tower, SquadOrderKind.SabotageEngine));
        BattleWorld mounted = BattleWorld.Create(Arena(defenderArcher: false, gateHp: 30000, thickness: 4, towers: 4, mounted: true));
        Assert.False(mounted.CanTargetEngine(mounted.Squads[1], mounted.Engines[1], SquadOrderKind.SabotageEngine));
        Assert.Null(mounted.PreviewSortieExitRow(mounted.Squads[1], mounted.Engines[1]));

        bool crossedPostern = false;
        var crossedSoldiers = new HashSet<int>();
        Advance(world, Target(world, tower, SquadOrderKind.SabotageEngine));
        for (int i = 0; i < 2200 && reserve.Order != SquadOrderKind.Hold; i++)
        {
            Advance(world);
            crossedPostern |= world.GroundAt(reserve.Anchor) == Ground.Wall
                && Fix64.Abs(reserve.Anchor.Y - Fix64.FromInt(postern)) <= Fix64.Half;
            foreach (ref readonly Soldier soldier in world.Soldiers)
            {
                if (soldier.SquadId == reserve.Id && world.GroundAt(soldier.Position) == Ground.Wall
                    && Fix64.Abs(soldier.Position.Y - Fix64.FromInt(postern)) <= Fix64.Half)
                {
                    crossedSoldiers.Add(soldier.Id);
                }
            }
        }

        Assert.True(crossedPostern);
        Assert.True(crossedSoldiers.Count >= reserve.SoldierCount / 2);
        Assert.True(world.GateStands);
        Assert.Equal(SiegeEngineState.Destroyed, tower.State);
        Assert.Equal(SquadOrderKind.Hold, reserve.Order);
        Assert.True(FixVec2.DistanceSquared(home, reserve.Anchor) <= Fix64.One);
    }

    [Fact]
    public void AReserveAtTheSouthPosternUsesItEvenWhenTheTowerIsBeyondTheNorthPostern()
    {
        BattleWorld world = BattleWorld.Create(Arena(defenderArcher: false, gateHp: 30000, thickness: 4, towers: 4));
        world.Engines[0].State = SiegeEngineState.Holding;
        SiegeEngine tower = world.Engines[1];
        int south = world.PosternRows.Max();
        int north = world.PosternRows.Min();
        Assert.True(world.TryEngineDock(tower, north - 5, out FixVec2 dock));
        tower.Dock = tower.Position = dock;
        tower.State = SiegeEngineState.Docked;
        Squad reserve = world.Squads[1];
        reserve.Anchor = FixVec2.FromInts(world.WallInsideX(south), south);

        Assert.Equal(south, world.PreviewSortieExitRow(reserve, tower));
        Advance(world, Target(world, tower, SquadOrderKind.SabotageEngine));
        for (int i = 0; i < SimClock.BattleTicks(12) && !world.OutsideSiegeWall(reserve.Anchor); i++)
        {
            Advance(world);
        }

        Assert.True(world.OutsideSiegeWall(reserve.Anchor));
        Assert.Equal(south, reserve.Anchor.Y.FloorToInt());
        Assert.True(world.GateStands);
    }

    [Fact]
    public void SortieExteriorPreviewUsesAClearDetourFromTheChosenPostern()
    {
        BattleSetup setup = Arena(defenderArcher: false, gateHp: 30000, thickness: 4, towers: 4);
        int row = BattleWorld.Create(setup).PosternRows.Min();
        int size = setup.FieldSize;
        byte[] cells = setup.Field.Cells.ToArray();
        for (int y = row - 4; y <= row + 4; y++)
        {
            Array.Fill(cells, (byte)Ground.Water, y * size + 124, 4);
        }

        Battlefield field = Battlefield.FromCells(size, Terrain.River, cells);
        BattleWorld world = BattleWorld.Create(new BattleSetup(Content.Value, setup.Seed, setup.Armies[0], setup.Armies[1], field: field)
        {
            GateHp = setup.GateHp,
            Kit = setup.Kit,
        });
        SiegeEngine tower = world.Engines[1];
        tower.Position = FixVec2.FromInts(110, row);
        var route = new List<FixVec2>();
        var paths = new FieldPaths(field);
        FixVec2 from = world.SortieApron(row);
        FixVec2 goal = FixVec2.FromInts(111, row);
        Assert.False(paths.LineIsClear(from, goal, mounted: false));
        Assert.True(world.PreviewSortieExterior(world.Squads[1], tower, row, route));
        Assert.Equal(goal, route[^1]);
        Assert.True(route.Count > 1);
        foreach (FixVec2 waypoint in route)
        {
            Assert.True(paths.LineIsClear(from, waypoint, mounted: false));
            from = waypoint;
        }
    }

    [Fact]
    public void AnExplicitPosternIsUsedOnDepartureAndRecall()
    {
        BattleWorld world = BattleWorld.Create(Arena(defenderArcher: false, gateHp: 30000, thickness: 4, towers: 4));
        world.Engines[0].State = SiegeEngineState.Holding;
        SiegeEngine tower = world.Engines[1];
        int north = world.PosternRows.Min();
        int south = world.PosternRows.Max();
        Assert.True(world.TryEngineDock(tower, south + 5, out FixVec2 dock));
        tower.Position = tower.Dock = dock;
        tower.State = SiegeEngineState.Docked;
        Squad reserve = world.Squads[1];
        Assert.Equal(south, world.PreviewSortieExitRow(reserve, tower));
        Assert.True(world.CanChooseSortieExit(reserve, north));

        Advance(world, Target(world, tower, SquadOrderKind.SabotageEngine) with { SortieExitRow = 100 });
        Assert.Equal(SquadOrderKind.Hold, reserve.Order);

        SquadOrderCommand chosen = Target(world, tower, SquadOrderKind.SabotageEngine) with { SortieExitRow = north };
        var writer = new SimWriter();
        CommandCodec.Write(writer, chosen);
        Assert.Equal(chosen, CommandCodec.Read(new SimReader(writer.WrittenMemory)));
        Advance(world, chosen);
        Assert.Equal(north, reserve.SortiePassageRow);
        Advance(world, Target(world, tower, SquadOrderKind.SabotageEngine) with { SortieExitRow = south });
        Assert.Equal(north, reserve.SortiePassageRow);

        for (int i = 0; i < SimClock.BattleTicks(30) && !world.OutsideSiegeWall(reserve.Anchor); i++)
        {
            Advance(world);
        }

        Assert.True(world.OutsideSiegeWall(reserve.Anchor));
        Assert.Equal(north, reserve.Anchor.Y.FloorToInt());
        Advance(world, Target(world, tower, SquadOrderKind.RecallSortie));
        Assert.Equal(north, world.PreviewSortieReturnRow(reserve));
        for (int i = 0; i < SimClock.BattleTicks(45) && reserve.Order != SquadOrderKind.Hold; i++)
        {
            Advance(world);
        }

        Assert.True(world.InsideWalls(reserve.Anchor));
        Assert.Equal(SquadOrderKind.Hold, reserve.Order);
    }

    [Fact]
    public void ASharedSortiePassageSurvivesTowerRedeploymentAndSnapshotRestore()
    {
        BattleSetup setup = Arena(defenderArcher: false, gateHp: 30000, thickness: 4, towers: 4);
        BattleWorld world = BattleWorld.Create(setup);
        world.Engines[0].State = SiegeEngineState.Holding;
        SiegeEngine tower = world.Engines[1];
        int south = world.PosternRows.Max();
        int north = world.PosternRows.Min();
        Assert.True(world.TryEngineDock(tower, south + 5, out FixVec2 dock));
        tower.Dock = tower.Position = dock;
        tower.State = SiegeEngineState.Docked;
        Squad reserve = world.Squads[1];
        FixVec2 home = FixVec2.FromInts(world.WallInsideX(south) + 6, 100);
        reserve.Anchor = home;
        Assert.Equal(south, world.PreviewSortieExitRow(reserve, tower));

        Advance(world, Target(world, tower, SquadOrderKind.SabotageEngine));
        for (int i = 0; i < SimClock.BattleTicks(20) && world.GroundAt(reserve.Anchor) != Ground.Wall; i++)
        {
            Advance(world);
        }

        Assert.Equal(Ground.Wall, world.GroundAt(reserve.Anchor));
        Advance(world, Engine(world, tower, SiegeEngineOrderKind.Deploy, north - 5));
        Assert.Equal(north, world.SortieExitRow(world.UnitTypeOf(reserve), home, tower));
        Assert.Equal(south, reserve.SortiePassageRow);
        Assert.Equal(south, world.PreviewSortieExitRow(reserve, tower));

        var writer = new SimWriter();
        world.Save(writer);
        BattleWorld reloaded = BattleWorld.Create(setup);
        reloaded.Load(new SimReader(writer.WrittenMemory));
        Squad copy = reloaded.Squads[reserve.Id];
        Assert.Equal(south, reloaded.PreviewSortieExitRow(copy, reloaded.Engines[tower.Id]));
        for (int i = 0; i < SimClock.BattleTicks(15) && !world.OutsideSiegeWall(reserve.Anchor); i++)
        {
            Advance(world);
            Advance(reloaded);
            Assert.Equal(reserve.Anchor, copy.Anchor);
        }

        Assert.True(world.OutsideSiegeWall(reserve.Anchor));
        Assert.Equal(south, reserve.Anchor.Y.FloorToInt());
        Assert.Equal(south, world.PreviewSortieReturnRow(reserve));
        Assert.Equal(south, reloaded.PreviewSortieReturnRow(copy));
        Assert.Equal(world.Soldiers.ToArray(), reloaded.Soldiers.ToArray());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RecalledSortieReturnsTheWholeReserveWithoutAttackingItsTarget(bool outside)
    {
        BattleSetup setup = Arena(defenderArcher: false, gateHp: 30000, thickness: 4, towers: 4);
        BattleWorld world = BattleWorld.Create(setup);
        SiegeEngine tower = world.Engines[1];
        Assert.True(world.TryEngineDock(tower, world.PosternRows.Max() + 9, out FixVec2 dock));
        tower.Dock = tower.Position = dock;
        tower.State = SiegeEngineState.Docked;
        Squad reserve = world.Squads[1];
        FixVec2 home = reserve.Anchor;
        Advance(world, Target(world, tower, SquadOrderKind.SabotageEngine));
        int ticks = 0;
        while (ticks++ < (outside ? 1000 : 20) && !world.OutsideSiegeWall(reserve.Anchor))
        {
            Advance(world);
        }

        Assert.Equal(outside, world.OutsideSiegeWall(reserve.Anchor));
        Assert.True(world.CanRecallSortie(reserve));
        Advance(world, new SquadOrderCommand { Tick = world.Tick, PlayerId = 1, Sequence = 0, SquadId = reserve.Id, Order = SquadOrderKind.RecallSortie });
        Assert.True(world.IsSortieReturning(reserve));
        var writer = new SimWriter();
        world.Save(writer);
        BattleWorld reloaded = BattleWorld.Create(setup);
        reloaded.Load(new SimReader(writer.WrittenMemory));
        int engineHpAtRecall = tower.Hp;
        for (int i = 0; i < 1000 && reserve.Order != SquadOrderKind.Hold; i++)
        {
            Advance(world);
            Advance(reloaded);
        }

        Assert.True(world.GateStands);
        Assert.Equal(engineHpAtRecall, tower.Hp);
        Assert.Equal(reserve.Anchor, reloaded.Squads[reserve.Id].Anchor);
        Assert.Equal(SquadOrderKind.Hold, reserve.Order);
        Assert.Equal(SquadOrderKind.Hold, reloaded.Squads[reserve.Id].Order);
        Assert.True(FixVec2.DistanceSquared(home, reserve.Anchor) <= Fix64.One);
        Assert.All(world.Soldiers.ToArray().Where(s => s.SquadId == reserve.Id && s.State == SoldierState.Fighting),
            s => Assert.True(world.InsideWalls(s.Position)));
    }

    [Fact]
    public void ARecalledSortieMarchesAroundWaterBeforeReenteringTheChosenPostern()
    {
        BattleSetup setup = Arena(defenderArcher: false, gateHp: 30000, thickness: 4, towers: 4);
        int row = BattleWorld.Create(setup).PosternRows.Min();
        int size = setup.FieldSize;
        byte[] cells = setup.Field.Cells.ToArray();
        for (int y = row - 4; y <= row + 4; y++)
        {
            Array.Fill(cells, (byte)Ground.Water, y * size + 124, 4);
        }

        Battlefield field = Battlefield.FromCells(size, Terrain.River, cells);
        var riverSetup = new BattleSetup(Content.Value, setup.Seed, setup.Armies[0], setup.Armies[1], field: field)
        {
            GateHp = setup.GateHp,
            Kit = setup.Kit,
        };
        BattleWorld world = BattleWorld.Create(riverSetup);
        SiegeEngine tower = world.Engines[1];
        Squad reserve = world.Squads[1];
        FixVec2 home = reserve.Anchor;
        Assert.True(world.TryEngineDock(tower, row - 5, out FixVec2 dock));
        tower.Position = tower.Dock = dock;
        tower.State = SiegeEngineState.Docked;
        Advance(world, Target(world, tower, SquadOrderKind.SabotageEngine) with { SortieExitRow = row });
        reserve.Anchor = FixVec2.FromInts(109, row);

        Advance(world, Target(world, tower, SquadOrderKind.RecallSortie));
        var route = new List<FixVec2>();
        Assert.True(world.PreviewSortieReturnExterior(reserve, route));
        Assert.True(route.Count > 1);
        Assert.Equal(world.SortieApron(row), route[^1]);

        var writer = new SimWriter();
        world.Save(writer);
        BattleWorld loaded = BattleWorld.Create(riverSetup);
        loaded.Load(new SimReader(writer.WrittenMemory));
        Squad copy = loaded.Squads[reserve.Id];

        bool reachedApron = false;
        for (int i = 0; i < 1000 && reserve.Order != SquadOrderKind.Hold; i++)
        {
            Assert.NotEqual(Ground.Water, world.GroundAt(reserve.Anchor));
            reachedApron |= FixVec2.DistanceSquared(reserve.Anchor, world.SortieApron(row)) <= Fix64.One;
            Advance(world);
            Advance(loaded);
            Assert.Equal(reserve.Anchor, copy.Anchor);
        }

        Assert.True(reachedApron);
        Assert.Equal(SquadOrderKind.Hold, reserve.Order);
        Assert.Equal(SquadOrderKind.Hold, copy.Order);
        Assert.True(FixVec2.DistanceSquared(home, reserve.Anchor) <= Fix64.One);
        Assert.Equal(world.Soldiers.ToArray(), loaded.Soldiers.ToArray());
    }

    [Fact]
    public void EngineOrdersRoundTripAndRestampThroughTheBattleProtocol()
    {
        SiegeEngineOrderCommand command = new() { Tick = 1, PlayerId = 3, Sequence = 5, EngineId = 7, Row = 108, Order = SiegeEngineOrderKind.Deploy };
        var writer = new SimWriter();
        CommandCodec.Write(writer, command);
        Assert.Equal(command, CommandCodec.Read(new SimReader(writer.WrittenMemory)));
        Assert.Equal(command with { Tick = 9, PlayerId = 10, Sequence = 11 }, CommandCodec.Restamp(command, 9, 10, 11));
    }

    [Fact]
    public void CastleProfilesChangeWallThicknessAndTowerDocking()
    {
        ContentId hanmoe = ContentId.Parse("core:culture/hanmoe");
        ContentId cheonwon = ContentId.Parse("core:culture/cheonwon");
        SiegeKit kit = new(1, 1, 0);
        BattleWorld timber = BattleWorld.Create(BattleSetup.Siege(Content.Value, 5, hanmoe, cheonwon, terrain: Terrain.Forest, kit: kit));
        BattleWorld keep = BattleWorld.Create(BattleSetup.Siege(Content.Value, 5, hanmoe, cheonwon, terrain: Terrain.Hills, kit: kit));
        int gateRow = keep.GateCentre.Y.FloorToInt();
        Assert.Equal(1, timber.WallInsideX(gateRow) - timber.WallFaceX(gateRow));
        Assert.Equal(4, keep.WallInsideX(gateRow) - keep.WallFaceX(gateRow));
        Assert.True(keep.GateStartingHp > timber.GateStartingHp);
        int projectedRow = gateRow - 9;
        Assert.Equal(BattleSetup.SiegeWallX - 2, keep.WallFaceX(projectedRow));
        SiegeEngine tower = keep.Engines.Single(e => e.Kind == SiegeEngineKind.Tower);
        Assert.False(keep.TryEngineDock(tower, projectedRow, out _));
        Assert.True(keep.TryEngineDock(tower, gateRow - 18, out FixVec2 dock));
        Assert.Equal(keep.WallFaceX(gateRow - 18) - 2, dock.X.FloorToInt());
    }

    private static Battlefield RiverBarrier(bool ford)
    {
        const int size = 200;
        byte[] cells = new byte[size * size];
        for (int row = 0; row < size; row++)
        {
            Array.Fill(cells, (byte)(ford && row == 110 ? Ground.Ford : Ground.Water), row * size + 88, 4);
        }

        return Battlefield.FromCells(size, Terrain.River, cells);
    }

    private static BattleSetup Arena(bool defenderArcher, int gateHp, int thickness = 2, int towers = 0, bool mounted = false,
        Battlefield? ground = null, FixVec2? archerPost = null, FixVec2? attackerPost = null, SiegeKit? kit = null)
    {
        ContentId hanmoe = ContentId.Parse("core:culture/hanmoe");
        ContentId cheonwon = ContentId.Parse("core:culture/cheonwon");
        Battlefield field = Battlefield.WithWorks(ground ?? Battlefield.Flat(200), BattleSetup.SiegeWallX, 4, thickness, towers);
        string unit = defenderArcher ? "cheonwon_archer" : mounted ? "cheonwon_cavalry" : "cheonwon_infantry";
        FixVec2 post = defenderArcher ? archerPost ?? FixVec2.FromInts(137, 106) : FixVec2.FromInts(145, 109);
        var attack = new ArmySetup(0, hanmoe, new[] {
            new SquadSetup(ContentId.Parse("core:unit/hanmoe_infantry"), 8, attackerPost ?? FixVec2.FromInts(25, 35), Fix64.Zero),
        });
        var defense = new ArmySetup(1, cheonwon, new[] {
            new SquadSetup(ContentId.Parse("core:unit/" + unit), 12, post, Fix64.Pi),
        });
        return new BattleSetup(Content.Value, 5, attack, defense, field: field) { GateHp = gateHp, Kit = kit ?? new SiegeKit(1, 1, 0) };
    }

    private static SiegeEngineOrderCommand Engine(BattleWorld world, SiegeEngine engine, SiegeEngineOrderKind order, int row = 0) =>
        new() { Tick = world.Tick, PlayerId = 0, Sequence = 0, EngineId = engine.Id, Order = order, Row = row };

    private static SquadOrderCommand Target(BattleWorld world, SiegeEngine engine, SquadOrderKind order) =>
        new() { Tick = world.Tick, PlayerId = 1, Sequence = 0, SquadId = 1, Order = order, TargetSquadId = engine.Id };

    private static void Advance(BattleWorld world, params SimCommand[] commands) => world.Advance(commands);
}
