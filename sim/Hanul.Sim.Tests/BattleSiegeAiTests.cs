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
    public void GateStrengthAndDestroyedEquipmentChangeTheAssaultRoute()
    {
        BattleWorld weak = Arena(6000, new SiegeKit(1, 0, 1), FixVec2.FromInts(100, 93));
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

    private static BattleWorld Arena(int gateHp, SiegeKit kit, FixVec2 attacker, bool mountedApproach = false)
    {
        Battlefield field = Battlefield.WithWorks(Battlefield.Flat(200), BattleSetup.SiegeWallX, 2, 2, 0);
        ContentId attackUnit = mountedApproach ? ContentId.Parse("core:unit/hanmoe_cavalry") : Infantry;
        var left = new ArmySetup(0, Hanmoe, new[] { new SquadSetup(attackUnit, 18, attacker, Fix64.Zero) });
        var guards = new List<SquadSetup>
        {
            new SquadSetup(Guard, 40, FixVec2.FromInts(142, 100), Fix64.Pi),
            new SquadSetup(Guard, 32, FixVec2.FromInts(145, 100), Fix64.Pi),
        };
        if (mountedApproach)
        {
            guards.Add(new SquadSetup(ContentId.Parse("core:unit/cheonwon_archer"), 20, FixVec2.FromInts(137, 73), Fix64.Pi));
        }

        var right = new ArmySetup(1, Cheonwon, guards);
        return BattleWorld.Create(new BattleSetup(Content.Value, 13, left, right, field: field) { GateHp = gateHp, Kit = kit });
    }
}
