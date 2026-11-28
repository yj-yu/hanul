using Hanul.Sim.Battle;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public class BattleWorldTests
{
    private const ulong Seed = 20261128;
    private const int PerSide = 120;

    [Fact]
    public void SkirmishIsDeterministicAcrossRuns()
    {
        var a = new Simulation<BattleWorld>(BattleWorld.CreateSkirmish(Seed, PerSide));
        var b = new Simulation<BattleWorld>(BattleWorld.CreateSkirmish(Seed, PerSide));
        for (int tick = 0; tick < 1500; tick++)
        {
            Assert.Equal(a.Step(), b.Step());
        }

        Assert.Equal(a.World.AliveCount(0), b.World.AliveCount(0));
        Assert.Equal(a.World.AliveCount(1), b.World.AliveCount(1));
    }

    [Fact]
    public void SkirmishEndsWithAWinnerAndConsistentCounts()
    {
        var sim = new Simulation<BattleWorld>(BattleWorld.CreateSkirmish(Seed, PerSide));
        int ticks = 0;
        while (!sim.World.IsOver && ticks < SimClock.BattleTicks(600))
        {
            sim.Step();
            ticks++;
        }

        Assert.True(sim.World.IsOver, $"Battle still running after {ticks} ticks.");
        Assert.InRange(sim.World.Winner, 0, 2);

        for (int side = 0; side < 2; side++)
        {
            int alive = 0;
            int fighting = 0;
            foreach (Soldier s in sim.World.Soldiers)
            {
                if (s.Side != side)
                {
                    continue;
                }

                if (s.IsAlive)
                {
                    alive++;
                }

                if (s.State == SoldierState.Fighting)
                {
                    fighting++;
                }
            }

            Assert.Equal(alive, sim.World.AliveCount(side));
            Assert.Equal(fighting, sim.World.FightingCount(side));
        }

        // Once over, the world freezes: hashes stay identical tick after tick apart from the tick counter.
        ulong frozen = WorldHash(sim.World);
        sim.Run(50);
        Assert.Equal(frozen, WorldHash(sim.World));
    }

    [Fact]
    public void DifferentSeedsGiveDifferentBattles()
    {
        var a = new Simulation<BattleWorld>(BattleWorld.CreateSkirmish(1, PerSide));
        var b = new Simulation<BattleWorld>(BattleWorld.CreateSkirmish(2, PerSide));
        a.Run(600);
        b.Run(600);
        Assert.NotEqual(a.LastHash, b.LastHash);
    }

    [Fact]
    public void HoldOrderKeepsASideInPlace()
    {
        var sim = new Simulation<BattleWorld>(BattleWorld.CreateSkirmish(Seed, PerSide));
        sim.Submit(new SideOrderCommand { Tick = 0, PlayerId = 0, Sequence = 0, Side = 0, Order = SideOrder.Hold });
        sim.Submit(new SideOrderCommand { Tick = 0, PlayerId = 1, Sequence = 0, Side = 1, Order = SideOrder.Hold });

        sim.Run(1);
        Assert.Equal(SideOrder.Hold, sim.World.OrderOf(0));
        Assert.Equal(SideOrder.Hold, sim.World.OrderOf(1));

        // Cooldowns settle within a second; after that nothing moves, so the world hash is stable.
        sim.Run(BattleWorld.AttackCooldownTicks);
        ulong settled = WorldHash(sim.World);
        sim.Run(200);
        Assert.Equal(settled, WorldHash(sim.World));
        Assert.Equal(PerSide, sim.World.AliveCount(0));
        Assert.Equal(PerSide, sim.World.AliveCount(1));
    }

    [Fact]
    public void OrdersChangeTheOutcome()
    {
        var advance = new Simulation<BattleWorld>(BattleWorld.CreateSkirmish(Seed, PerSide));
        var oneHolds = new Simulation<BattleWorld>(BattleWorld.CreateSkirmish(Seed, PerSide));
        oneHolds.Submit(new SideOrderCommand { Tick = 0, PlayerId = 1, Sequence = 0, Side = 1, Order = SideOrder.Hold });

        advance.Run(300);
        oneHolds.Run(300);
        Assert.NotEqual(advance.LastHash, oneHolds.LastHash);
    }

    [Fact]
    public void SnapshotRoundTripMidBattleContinuesIdentically()
    {
        var reference = new Simulation<BattleWorld>(BattleWorld.CreateSkirmish(Seed, PerSide));
        reference.Run(400);

        var writer = new SimWriter();
        reference.World.Save(writer);

        var resumed = new Simulation<BattleWorld>(BattleWorld.CreateSkirmish(Seed, PerSide));
        resumed.World.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(400, resumed.World.Tick);
        Assert.Equal(WorldHash(reference.World), WorldHash(resumed.World));

        for (int tick = 0; tick < 400; tick++)
        {
            Assert.Equal(reference.Step(), resumed.Step());
        }
    }

    [Fact]
    public void RejectsBadConstructionAndCommands()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => BattleWorld.CreateSkirmish(Seed, 0));

        var sim = new Simulation<BattleWorld>(BattleWorld.CreateSkirmish(Seed, 4));
        sim.Submit(new SideOrderCommand { Tick = 0, PlayerId = 0, Sequence = 0, Side = 7, Order = SideOrder.Hold });
        Assert.Throws<InvalidOperationException>(() => sim.Step());
    }

    private static ulong WorldHash(BattleWorld world)
    {
        var hasher = new StateHasher();
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
