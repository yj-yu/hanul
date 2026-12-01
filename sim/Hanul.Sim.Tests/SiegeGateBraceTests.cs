using Hanul.Shared.Command;
using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class SiegeGateBraceTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Fact]
    public void TheBraceAbsorbsRamBlowsAndSurvivesSnapshotRoundTrips()
    {
        BattleSetup setup = Arena();
        BattleWorld world = BattleWorld.Create(setup);
        Squad builder = world.Squads[1];
        SiegeEngine ram = Assert.Single(world.Engines);
        ram.State = SiegeEngineState.Holding;
        world.Advance([Order(world, builder, SquadOrderKind.BraceGate)]);
        Assert.Equal(builder, world.GateBraceBuilder);
        AdvanceUntil(world, () => world.GateBraceWorkTicks >= 40);
        BattleWorld copy = Clone(world, setup);
        Assert.Equal(builder.Id, copy.GateBraceBuilder?.Id);
        Assert.Equal(world.GateBraceWorkTicks, copy.GateBraceWorkTicks);

        while (!world.GateBraceBuilt)
        {
            world.Advance([]);
            copy.Advance([]);
            Assert.Equal(world.GateBraceWorkTicks, copy.GateBraceWorkTicks);
        }

        Assert.Null(world.GateBraceBuilder);
        Assert.Equal(world.GateBraceMaxHp, world.GateBraceHp);
        Assert.Equal(world.GateBraceHp, copy.GateBraceHp);
        Assert.Equal(world.GateHp + world.GateBraceHp, world.GateResistance);
        Assert.False(world.CanBuildGateBrace(builder));

        ram.Position = ram.Dock;
        ram.State = SiegeEngineState.Docked;
        int starting = world.GateHp;
        int brace = world.GateBraceHp;
        int breachAt = world.Tick + Assert.IsType<int>(world.PreviewRamBreachTicks(ram));
        AdvanceUntil(world, () => ram.GateDamage > 0);
        Assert.Equal(starting, world.GateHp);
        Assert.Equal(brace - SiegeRules.RamBlow, world.GateBraceHp);
        Assert.Equal(world.GateBraceHp, Clone(world, setup).GateBraceHp);

        AdvanceUntil(world, () => !world.GateStands);
        Assert.Equal(breachAt, world.Tick);
        Assert.Equal(0, world.GateBraceHp);
        Assert.True(Clone(world, setup).GateBraceBuilt);
    }

    [Fact]
    public void AnEnemyAtTheGatePausesWorkAndReassigningTheSquadCancelsIt()
    {
        BattleSetup setup = Arena(enemyAtGate: true);
        BattleWorld world = BattleWorld.Create(setup);
        Squad attacker = world.Squads[0];
        Squad builder = world.Squads[1];
        Assert.False(world.CanBuildGateBrace(attacker));
        world.Advance([Order(world, attacker, SquadOrderKind.BraceGate), Order(world, builder, SquadOrderKind.BraceGate)]);
        Assert.Equal(builder, world.GateBraceBuilder);
        AdvanceUntil(world, () => builder.Anchor == world.GateBracePost);
        Assert.True(world.GateBraceUnderThreat);
        Assert.Equal(0, world.GateBraceWorkTicks);

        world.Advance([Order(world, attacker, SquadOrderKind.MoveTo, FixVec2.FromInts(95, 100))]);
        AdvanceUntil(world, () => world.GateBraceWorkTicks >= 12);
        Assert.False(world.GateBraceUnderThreat);
        world.Advance([Order(world, builder, SquadOrderKind.Hold)]);
        Assert.Null(world.GateBraceBuilder);
        Assert.False(world.GateBraceBuilt);
        Assert.Equal(0, world.GateBraceWorkTicks);
        Assert.True(world.CanBuildGateBrace(builder));
        world.Advance([Order(world, builder, SquadOrderKind.BraceGate)]);
        AdvanceUntil(world, () => world.GateBraceBuilt);
        Assert.Equal(world.GateBraceMaxHp, world.GateBraceHp);
    }

    [Fact]
    public void TheBuilderIsAvailableToAutomaticReservesOnlyAfterWorkEnds()
    {
        BattleWorld world = BattleWorld.Create(Arena());
        Squad builder = world.Squads[1];
        Assert.Contains(builder, SiegeOrders.Reserves(world));
        world.Advance([Order(world, builder, SquadOrderKind.BraceGate)]);
        AdvanceUntil(world, () => world.GateBraceWorkTicks >= 12);
        Assert.Equal(SquadOrderKind.Hold, builder.Order);
        Assert.DoesNotContain(builder, SiegeOrders.Reserves(world));

        world.Advance([Order(world, builder, SquadOrderKind.Hold, builder.Anchor)]);
        Assert.Contains(builder, SiegeOrders.Reserves(world));
    }

    private static BattleSetup Arena(bool enemyAtGate = false)
    {
        var hanmoe = ContentId.Parse("core:culture/hanmoe");
        var cheonwon = ContentId.Parse("core:culture/cheonwon");
        var left = new ArmySetup(0, hanmoe,
        [
            new SquadSetup(ContentId.Parse("core:unit/hanmoe_infantry"), 8,
                FixVec2.FromInts(enemyAtGate ? BattleSetup.SiegeWallX - 1 : 80, 100), Fix64.Zero),
        ]);
        var right = new ArmySetup(1, cheonwon,
        [
            new SquadSetup(ContentId.Parse("core:unit/cheonwon_infantry"), 12, FixVec2.FromInts(146, 100), Fix64.Pi),
        ]);
        Battlefield field = Battlefield.WithWorks(Battlefield.Flat(200), BattleSetup.SiegeWallX, 3, 3, 0);
        return new BattleSetup(Content.Value, 23, left, right, field: field)
        {
            GateHp = 7200,
            Kit = new SiegeKit(1, 0, 0),
        };
    }

    private static SquadOrderCommand Order(BattleWorld world, Squad squad, SquadOrderKind order, FixVec2 position = default) =>
        new() { Tick = world.Tick, PlayerId = squad.Side, Sequence = 0, SquadId = squad.Id, Order = order, TargetPosition = position };

    private static void AdvanceUntil(BattleWorld world, Func<bool> done)
    {
        int limit = world.Tick + SimClock.BattleTicks(75);
        while (!done() && world.Tick < limit)
        {
            world.Advance([]);
        }

        Assert.True(done());
    }

    private static BattleWorld Clone(BattleWorld world, BattleSetup setup)
    {
        var save = new SimWriter();
        world.Save(save);
        BattleWorld copy = BattleWorld.Create(setup);
        copy.Load(new SimReader(save.WrittenMemory));
        var hasher = new StateHasher();
        world.WriteHash(hasher);
        ulong hash = hasher.Finish();
        hasher.Reset();
        copy.WriteHash(hasher);
        Assert.Equal(hash, hasher.Finish());
        return copy;
    }
}
