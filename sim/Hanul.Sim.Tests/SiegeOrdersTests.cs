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

    private static BattleWorld Arena(int gateHp, FixVec2 attacker, bool ram = false, FixVec2? defender = null, bool tower = false)
    {
        ContentId hanmoe = ContentId.Parse("core:culture/hanmoe");
        ContentId cheonwon = ContentId.Parse("core:culture/cheonwon");
        Battlefield field = Battlefield.WithWall(Battlefield.Flat(200), BattleSetup.SiegeWallX);
        var attack = new ArmySetup(0, hanmoe, new[] { new SquadSetup(ContentId.Parse("core:unit/hanmoe_infantry"), 18, attacker, Fix64.Zero) });
        var defense = new ArmySetup(1, cheonwon, new[]
        {
            new SquadSetup(ContentId.Parse("core:unit/cheonwon_infantry"), 30, defender ?? FixVec2.FromInts(165, 105), Fix64.Pi),
            new SquadSetup(ContentId.Parse("core:unit/cheonwon_archer"), 20, FixVec2.FromInts(155, 110), Fix64.Pi),
        });
        return BattleWorld.Create(new BattleSetup(Content.Value, 8, attack, defense, field: field)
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
