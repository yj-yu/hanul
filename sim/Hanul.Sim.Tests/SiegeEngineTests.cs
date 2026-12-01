using Hanul.Sim.Battle;
using Hanul.Sim.Battle.Ai;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>Rams, siege towers and ladders, and the battlefield gifts of the peoples who fight as mercenaries.</summary>
public class SiegeEngineTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Karamsar = ContentId.Parse("core:culture/karamsar");
    private static readonly ContentId HanmoeInfantry = ContentId.Parse("core:unit/hanmoe_infantry");
    private static readonly ContentId KaramsarInfantry = ContentId.Parse("core:unit/karamsar_infantry");

    [Fact]
    public void ALongerSiegeBuildsMoreEngines()
    {
        Assert.True(SiegeKit.ForDays(0).IsEmpty);
        Assert.Equal(new SiegeKit(0, 0, 3), SiegeKit.ForDays(1));
        Assert.Equal(new SiegeKit(1, 0, 4), SiegeKit.ForDays(2));
        Assert.Equal(new SiegeKit(1, 1, 6), SiegeKit.ForDays(4));
        Assert.Equal(new SiegeKit(1, 2, SiegeRules.MaxLadders), SiegeKit.ForDays(30));
    }

    [Fact]
    public void ARamRollsUpToTheGateAndBatters()
    {
        BattleWorld world = Assault(new SiegeKit(1, 0, 0), defenders: FixVec2.FromInts(190, 10));
        SiegeEngine ram = world.Engines.Single();
        Assert.Equal(SiegeEngineState.Moving, ram.State);
        Run(world, seconds: 150);

        Assert.Equal(SiegeEngineState.Docked, ram.State);
        Assert.False(world.GateStands, $"The gate still stands at {world.GateHp}.");
        Assert.True(ram.GateDamage >= BattleWorld.GateMaxHp - SiegeRules.RamBlow);
    }

    [Fact]
    public void ADeepGatehouseBluntsHandWeaponsButNotSappersOrRams()
    {
        const int gateHp = 100000;
        int ordinaryDamage = gateHp - GateLeftAfter(HanmoeInfantry, thickness: 2, gateHp);
        int deepGateDamage = gateHp - GateLeftAfter(HanmoeInfantry, thickness: 4, gateHp);
        Assert.True(deepGateDamage > 0 && deepGateDamage * 2 < ordinaryDamage,
            $"Damage to the shallow gate: {ordinaryDamage}. Damage to the deep gate: {deepGateDamage}.");

        ContentId sapper = ContentId.Parse("core:unit/dolme_deephold_infantry");
        int sapperDamage = gateHp - GateLeftAfter(sapper, thickness: 2, gateHp);
        Assert.True(sapperDamage > 0);
        Assert.Equal(sapperDamage, gateHp - GateLeftAfter(sapper, thickness: 4, gateHp));

        var kit = new SiegeKit(1, 0, 0);
        BattleWorld shallow = Assault(kit, FixVec2.FromInts(190, 10));
        BattleWorld deep = Assault(kit, FixVec2.FromInts(190, 10), thickness: 4);
        Run(shallow, seconds: 60);
        Run(deep, seconds: 60);
        Assert.True(shallow.Engines[0].GateDamage > 0);
        Assert.Equal(shallow.Engines[0].GateDamage, deep.Engines[0].GateDamage);
    }

    [Fact]
    public void DefendersWithBladesStopARamAndHackItApart()
    {
        int face = BattleSetup.SiegeWallX;
        BattleWorld world = Assault(new SiegeKit(1, 0, 0), defenders: FixVec2.FromInts(face - 20, 100));
        SiegeEngine ram = world.Engines.Single();
        while (!world.IsOver && world.Tick < SimClock.BattleTicks(90) && !world.IsEngineContested(ram))
        {
            world.Advance(Array.Empty<SimCommand>());
        }

        Assert.True(world.IsEngineContested(ram));
        FixVec2 blockedAt = ram.Position;
        world.Advance(Array.Empty<SimCommand>());
        Assert.Equal(blockedAt, ram.Position);
        Run(world, seconds: 60);

        Assert.Equal(SiegeEngineState.Destroyed, ram.State);
        Assert.Equal(BattleWorld.GateMaxHp, world.GateHp);
        Assert.Equal(1, world.EnginesDestroyed);
    }

    [Fact]
    public void ADockedTowerBridgesTheWallAndLaddersHelpTheClimb()
    {
        int bare = ClimbSeconds(SiegeKit.None, row: 100 + SiegeRules.TowerOffsets[0]);
        int tower = ClimbSeconds(new SiegeKit(0, 1, 0), row: 100 + SiegeRules.TowerOffsets[0]);
        int ladder = ClimbSeconds(new SiegeKit(0, 0, 1), row: 100 + SiegeRules.LadderOffsets[0]);
        Assert.True(tower < ladder, $"Over the tower {tower}s, up the ladder {ladder}s.");
        Assert.True(ladder < bare, $"Up the ladder {ladder}s, the bare wall {bare}s.");
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public void ARecoveredDamagedBridgeSlowsCrossingWithoutClosingTheRoute(int wallThickness)
    {
        var kit = new SiegeKit(0, 1, 0);
        int row = 100 + SiegeRules.TowerOffsets[0];
        int intact = ClimbSeconds(kit, row, wallThickness);
        int damaged = ClimbSeconds(kit, row, wallThickness, SiegeRules.TowerBridgeDamageThreshold);
        int bare = ClimbSeconds(SiegeKit.None, row, wallThickness);

        Assert.True(intact < damaged && damaged < bare,
            $"Crossing after loading took {intact}s intact, {damaged}s damaged, and {bare}s without a bridge.");
    }

    [Fact]
    public void AssaultsWithEnginesReplayExactlyFromASave()
    {
        BattleSetup siege = BattleSetup.Siege(Content.Value, 5, Hanmoe, Karamsar, kit: SiegeKit.ForDays(8));
        var a = new Simulation<BattleWorld>(BattleWorld.Create(siege));
        var ai = new[] { new BattleAi(0, playerId: 0, 1), new BattleAi(1, playerId: 1, 2) };
        for (int tick = 0; tick < SimClock.BattleTicksPerSecond * 30; tick++)
        {
            Drive(a, ai, null);
        }

        Assert.Contains(a.World.Engines, e => e.Kind == SiegeEngineKind.Ram && e.Position.X > Fix64.FromInt(80));
        var writer = new SimWriter();
        a.World.Save(writer);
        var resumed = new Simulation<BattleWorld>(BattleWorld.Create(siege));
        resumed.World.Load(new SimReader(writer.WrittenMemory));
        for (int tick = 0; tick < SimClock.BattleTicksPerSecond * 60 && !a.World.IsOver; tick++)
        {
            Drive(a, ai, resumed);
        }

        Assert.Equal(a.LastHash, resumed.LastHash);
        for (int i = 0; i < a.World.Engines.Count; i++)
        {
            Assert.Equal(a.World.Engines[i].Hp, resumed.World.Engines[i].Hp);
            Assert.Equal(a.World.Engines[i].Position, resumed.World.Engines[i].Position);
        }
    }

    [Fact]
    public void GiantsStepOntoTheWallAndStoneFolkSapTheGate()
    {
        UnitTraits giant = Content.Value.GetUnit(ContentId.Parse("core:unit/barga_giants")).Traits;
        Assert.Equal(Fix64.Half, Battlefield.SpeedFactor(Ground.Wall, giant, mounted: false));
        Assert.Equal(Fix64.FromFraction(1, 8), Battlefield.SpeedFactor(Ground.Wall, UnitTraits.Melee, mounted: false));

        // Stone-folk foot take a gate down far faster than men of the same number.
        int men = GateLeftAfter(HanmoeInfantry);
        int sappers = GateLeftAfter(ContentId.Parse("core:unit/dolme_deephold_infantry"));
        Assert.True(BattleWorld.GateMaxHp - sappers > 2 * (BattleWorld.GateMaxHp - men), $"Sappers left {sappers}, men {men}.");
    }

    [Fact]
    public void FoxFolkCloseARingWithHalfTheMen()
    {
        Assert.Equal(Encirclement.None, RingAround(KaramsarInfantry, soldiers: 2));
        Assert.NotEqual(Encirclement.None, RingAround(ContentId.Parse("core:unit/yeoubi_markets_infantry"), soldiers: 2));
    }

    [Fact]
    public void OgresAtTheRingDenyDeathGround()
    {
        Assert.Equal(Encirclement.Trapped, RingAround(KaramsarInfantry, soldiers: 8));
        Assert.Equal(Encirclement.Encircled, RingAround(KaramsarInfantry, soldiers: 8, ogres: true));
    }

    [Fact]
    public void SwiftChasersStayInOrder()
    {
        var left = new ArmySetup(0, Hanmoe, new[] { new SquadSetup(HanmoeInfantry, 30, FixVec2.FromInts(100, 100), Fix64.Zero) });
        var right = new ArmySetup(1, Karamsar, new[] { new SquadSetup(ContentId.Parse("core:unit/moraeiri_pack_infantry"), 30, FixVec2.FromInts(110, 100), Fix64.Pi) });
        BattleWorld world = BattleWorld.Create(new BattleSetup(Content.Value, 4, left, right));
        world.Advance(new SimCommand[]
        {
            new SquadOrderCommand { Tick = 0, PlayerId = 0, Sequence = 0, SquadId = 0, Order = SquadOrderKind.Retreat },
            new SquadOrderCommand { Tick = 0, PlayerId = 1, Sequence = 0, SquadId = 1, Order = SquadOrderKind.Attack, TargetSquadId = 0 },
        });
        Run(world, seconds: 2);

        Assert.Equal(0, world.Squads[1].DisorderTicks);
    }

    [Fact]
    public void ForestFolkMarchUnseenAndSeaFolkDoNotBurn()
    {
        var cells = new byte[200 * 200];
        Array.Fill(cells, (byte)Ground.Forest);
        Battlefield woods = Battlefield.FromCells(200, Terrain.Forest, cells);
        var left = new ArmySetup(0, Hanmoe, new[]
        {
            new SquadSetup(ContentId.Parse("core:unit/solbaram_greatwood_infantry"), 20, FixVec2.FromInts(40, 40), Fix64.Zero),
            new SquadSetup(HanmoeInfantry, 20, FixVec2.FromInts(40, 160), Fix64.Zero),
            new SquadSetup(ContentId.Parse("core:unit/haein_tidecourt_infantry"), 20, FixVec2.FromInts(100, 100), Fix64.Zero),
            new SquadSetup(HanmoeInfantry, 20, FixVec2.FromInts(100, 130), Fix64.Zero),
        });
        var right = new ArmySetup(1, Karamsar, new[] { new SquadSetup(KaramsarInfantry, 10, FixVec2.FromInts(190, 10), Fix64.Pi) });
        BattleWorld world = BattleWorld.Create(new BattleSetup(Content.Value, 3, left, right, field: woods));
        world.Advance(new SimCommand[]
        {
            new SquadOrderCommand { Tick = 0, PlayerId = 0, Sequence = 0, SquadId = 0, Order = SquadOrderKind.MoveTo, TargetPosition = FixVec2.FromInts(80, 40) },
            new SquadOrderCommand { Tick = 0, PlayerId = 0, Sequence = 1, SquadId = 1, Order = SquadOrderKind.MoveTo, TargetPosition = FixVec2.FromInts(80, 160) },
        });
        Run(world, seconds: 3);
        Assert.Equal(SquadOrderKind.MoveTo, world.Squads[0].Order);
        Assert.True(world.Squads[0].Hidden, "Forest-born on the march were seen.");
        Assert.False(world.Squads[1].Hidden, "Men on the march hid in the woods.");

        var random = new DeterministicRandom(7);
        for (int k = 0; k < 40; k++)
        {
            world.Fires.TryIgnite(world.Field, world.Squads[2].Anchor, random);
            world.Fires.TryIgnite(world.Field, world.Squads[3].Anchor, random);
        }

        Run(world, seconds: 5);
        Assert.Equal(20, world.Squads[2].Alive);
        Assert.Equal(20 * Content.Value.GetUnit(ContentId.Parse("core:unit/haein_tidecourt_infantry")).Stats.Hp, Health(world, world.Squads[2]));
        Assert.True(Health(world, world.Squads[3]) < 20 * Content.Value.GetUnit(HanmoeInfantry).Stats.Hp, "Men in the fire did not burn.");
    }

    private static BattleWorld Assault(SiegeKit kit, FixVec2 defenders, int thickness = 2)
    {
        Battlefield walled = Battlefield.WithWorks(Battlefield.Flat(200), BattleSetup.SiegeWallX, 4, thickness, 0);
        var left = new ArmySetup(0, Hanmoe, new[] { new SquadSetup(HanmoeInfantry, 20, FixVec2.FromInts(20, 20), Fix64.Zero) });
        var right = new ArmySetup(1, Karamsar, new[] { new SquadSetup(KaramsarInfantry, 30, defenders, Fix64.Pi) });
        return BattleWorld.Create(new BattleSetup(Content.Value, 6, left, right, field: walled) { Kit = kit });
    }

    /// <summary>
    /// Seconds a squad takes to get from the foot of the wall over it into the town on a row, after the engines have
    /// had time to dock; the most a battle lasts with nobody hurt when it never gets in.
    /// </summary>
    private static int ClimbSeconds(SiegeKit kit, int row, int thickness = 2, int? damagedTowerHp = null)
    {
        Battlefield walled = Battlefield.WithWorks(Battlefield.Flat(200), BattleSetup.SiegeWallX, 4, thickness, 0);
        var left = new ArmySetup(0, Hanmoe, new[] { new SquadSetup(HanmoeInfantry, 9, FixVec2.FromInts(BattleSetup.SiegeWallX - 6, row), Fix64.Zero, FormationKind.Square) });
        var right = new ArmySetup(1, Karamsar, new[] { new SquadSetup(KaramsarInfantry, 10, FixVec2.FromInts(190, 10), Fix64.Pi) });
        var setup = new BattleSetup(Content.Value, 6, left, right, field: walled) { Kit = kit };
        BattleWorld world = BattleWorld.Create(setup);
        Run(world, seconds: kit.Towers > 0 ? 50 : 0);
        Assert.All(world.Engines, e => Assert.Equal(SiegeEngineState.Docked, e.State));
        if (damagedTowerHp is { } hp)
        {
            Assert.Single(world.Engines).Hp = hp;
            var save = new SimWriter();
            world.Save(save);
            world = BattleWorld.Create(setup);
            world.Load(new SimReader(save.WrittenMemory));
            Assert.True(Assert.Single(world.Engines).BridgeDamaged);
        }

        world.Advance(new SimCommand[]
        {
            new SquadOrderCommand { Tick = world.Tick, PlayerId = 0, Sequence = 0, SquadId = 0, Order = SquadOrderKind.MoveTo, TargetPosition = FixVec2.FromInts(BattleSetup.SiegeWallX + 12, row) },
        });
        for (int second = 0; second < 300; second++)
        {
            Run(world, seconds: 1);
            if (world.InsideWalls(world.Squads[0].Anchor))
            {
                return second;
            }
        }

        return int.MaxValue;
    }

    private static int GateLeftAfter(ContentId unit, int thickness = 2, int gateHp = BattleWorld.GateMaxHp)
    {
        Battlefield walled = Battlefield.WithWorks(Battlefield.Flat(200), BattleSetup.SiegeWallX, 4, thickness, 0);
        var left = new ArmySetup(0, Hanmoe, new[] { new SquadSetup(unit, 40, FixVec2.FromInts(BattleSetup.SiegeWallX - 8, 100), Fix64.Zero) });
        var right = new ArmySetup(1, Karamsar, new[] { new SquadSetup(KaramsarInfantry, 10, FixVec2.FromInts(190, 10), Fix64.Pi) });
        BattleWorld world = BattleWorld.Create(new BattleSetup(Content.Value, 6, left, right, field: walled) { GateHp = gateHp });
        world.Advance(new SimCommand[]
        {
            new SquadOrderCommand { Tick = 0, PlayerId = 0, Sequence = 0, SquadId = 0, Order = SquadOrderKind.MoveTo, TargetPosition = FixVec2.FromInts(185, 100) },
        });
        Run(world, seconds: 40);
        return world.GateHp;
    }

    /// <summary>How a lone squad stands after a few seconds in a full ring of eight small squads, with or without ogres close by.</summary>
    private static Encirclement RingAround(ContentId ringUnit, int soldiers, bool ogres = false)
    {
        var inner = new SquadSetup(HanmoeInfantry, 20, FixVec2.FromInts(100, 100), Fix64.Zero, FormationKind.Square);
        var ring = new List<SquadSetup>();
        int[][] offsets =
        {
            new[] { -5, 0 }, new[] { -4, 4 }, new[] { 0, 5 }, new[] { 4, 4 }, new[] { 0, -5 }, new[] { -4, -4 }, new[] { 4, -4 }, new[] { 5, 0 },
        };
        foreach (int[] offset in offsets)
        {
            FixVec2 at = FixVec2.FromInts(100 + offset[0], 100 + offset[1]);
            ring.Add(new SquadSetup(ringUnit, soldiers, at, (FixVec2.FromInts(100, 100) - at).Angle(), FormationKind.Square));
        }

        if (ogres)
        {
            ring.Add(new SquadSetup(ContentId.Parse("core:unit/dueok_fireisles_infantry"), 6, FixVec2.FromInts(110, 100), Fix64.Pi, FormationKind.Square));
        }

        var left = new ArmySetup(0, Hanmoe, new[] { inner });
        var right = new ArmySetup(1, Karamsar, ring.ToArray());
        BattleWorld world = BattleWorld.Create(new BattleSetup(Content.Value, 9, left, right));
        Encirclement worst = Encirclement.None;
        for (int tick = 0; tick < SimClock.BattleTicksPerSecond * 4; tick++)
        {
            world.Advance(Array.Empty<SimCommand>());
            worst = (Encirclement)System.Math.Max((int)worst, (int)world.Squads[0].Encirclement);
        }

        return worst;
    }

    private static int Health(BattleWorld world, Squad squad)
    {
        int total = 0;
        for (int i = squad.FirstSoldier; i < squad.FirstSoldier + squad.SoldierCount; i++)
        {
            total += world.Soldiers[i].IsAlive ? world.Soldiers[i].Hp : 0;
        }

        return total;
    }

    private static void Run(BattleWorld world, int seconds)
    {
        for (int tick = 0; tick < SimClock.BattleTicksPerSecond * seconds; tick++)
        {
            world.Advance(Array.Empty<SimCommand>());
        }
    }

    private static void Drive(Simulation<BattleWorld> sim, BattleAi[] ai, Simulation<BattleWorld>? mirror)
    {
        foreach (BattleAi commander in ai)
        {
            foreach (SimCommand command in commander.Think(sim.World))
            {
                sim.Submit(command);
                mirror?.Submit(command);
            }
        }

        ulong hash = sim.Step();
        if (mirror is not null)
        {
            Assert.Equal(hash, mirror.Step());
        }
    }
}
