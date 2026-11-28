using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public class BattleWorldTests
{
    private const ulong Seed = 20261128;
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Fact]
    public void SkirmishIsDeterministicAcrossRuns()
    {
        Simulation<BattleWorld> a = NewSkirmish(Seed, attack: true);
        Simulation<BattleWorld> b = NewSkirmish(Seed, attack: true);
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
        Simulation<BattleWorld> sim = NewSkirmish(Seed, attack: true);
        int ticks = 0;
        while (!sim.World.IsOver && ticks < SimClock.BattleTicks(900))
        {
            sim.Step();
            ticks++;
        }

        string squads = string.Join(" | ", sim.World.Squads.Select(q => $"S{q.Side} {q.Alive}/{q.SoldierCount} {q.State} {q.Order} m={q.Morale.FloorToInt()} r={q.Rallies} @({q.Anchor.X.FloorToInt()},{q.Anchor.Y.FloorToInt()})"));
        Assert.True(sim.World.IsOver, $"Battle still running after {ticks} ticks: {squads}");
        Assert.InRange(sim.World.Winner, 0, 2);

        foreach (Squad squad in sim.World.Squads)
        {
            int alive = 0;
            foreach (Soldier s in sim.World.Soldiers)
            {
                if (s.SquadId == squad.Id && s.IsAlive)
                {
                    alive++;
                }
            }

            Assert.Equal(alive, squad.Alive);
            Assert.True(squad.Alive > 0 || squad.State == SquadState.Destroyed);
        }

        ulong frozen = WorldHash(sim.World);
        sim.Run(50);
        Assert.Equal(frozen, WorldHash(sim.World));
    }

    [Fact]
    public void HoldingSquadsOutOfRangeStayPutWithoutLosses()
    {
        Simulation<BattleWorld> sim = NewSkirmish(Seed, attack: false);
        FixVec2[] anchors = sim.World.Squads.Select(q => q.Anchor).ToArray();
        sim.Run(200);

        Assert.Equal(anchors, sim.World.Squads.Select(q => q.Anchor).ToArray());
        Assert.Equal(0, sim.World.ProjectileCount);
        foreach (Squad squad in sim.World.Squads)
        {
            Assert.Equal(squad.SoldierCount, squad.Alive);
            Assert.Equal(SquadState.Steady, squad.State);
        }

        // Soldiers settle into their slots and stop moving.
        ulong settled = WorldHash(sim.World);
        sim.Run(20);
        Assert.Equal(settled, WorldHash(sim.World));
    }

    [Fact]
    public void MoveToOrderMarchesTheSquadAndThenHolds()
    {
        Simulation<BattleWorld> sim = NewSkirmish(Seed, attack: false);
        Squad squad = sim.World.Squads[0];
        var destination = new FixVec2(squad.Anchor.X + Fix64.FromInt(10), squad.Anchor.Y);
        sim.Submit(new SquadOrderCommand { Tick = 0, PlayerId = 0, Sequence = 0, SquadId = 0, Order = SquadOrderKind.MoveTo, TargetPosition = destination });

        sim.Run(SimClock.BattleTicks(12));
        Assert.Equal(destination, squad.Anchor);
        Assert.Equal(SquadOrderKind.Hold, squad.Order);
    }

    [Fact]
    public void ArchersShootSpendAmmoAndHurtTheEnemy()
    {
        ContentDatabase content = Content.Value;
        var setup = new BattleSetup(
            content,
            Seed,
            new ArmySetup(0, Hanmoe, new[] { new SquadSetup(ContentId.Parse("core:unit/hanmoe_archer"), 40, FixVec2.FromInts(90, 100), Fix64.Zero) }),
            new ArmySetup(1, Cheonwon, new[] { new SquadSetup(ContentId.Parse("core:unit/cheonwon_infantry"), 60, FixVec2.FromInts(96, 100), Fix64.Pi) }));
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(setup));

        sim.Run(SimClock.BattleTicks(8));

        int ammoLeft = sim.World.Soldiers.ToArray().Where(s => s.Side == 0).Sum(s => s.Ammo);
        int startAmmo = 40 * content.GetUnit(ContentId.Parse("core:unit/hanmoe_archer")).Stats.Ammo;
        Assert.True(ammoLeft < startAmmo, "archers never fired");

        int infantryHp = sim.World.Soldiers.ToArray().Where(s => s.Side == 1).Sum(s => s.Hp);
        int startHp = 60 * content.GetUnit(ContentId.Parse("core:unit/cheonwon_infantry")).Stats.Hp;
        Assert.True(infantryHp < startHp, "arrows never landed");
    }

    [Fact]
    public void OutnumberedSquadRoutsBeforeItIsWipedOut()
    {
        ContentDatabase content = Content.Value;
        var setup = new BattleSetup(
            content,
            Seed,
            new ArmySetup(0, Hanmoe, new[] { new SquadSetup(ContentId.Parse("core:unit/hanmoe_infantry"), 20, FixVec2.FromInts(96, 100), Fix64.Zero) }),
            new ArmySetup(1, Cheonwon, new[] { new SquadSetup(ContentId.Parse("core:unit/cheonwon_infantry"), 120, FixVec2.FromInts(104, 100), Fix64.Pi) }));
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(setup));
        sim.Submit(new SquadOrderCommand { Tick = 0, PlayerId = 1, Sequence = 0, SquadId = 1, Order = SquadOrderKind.Attack });

        int ticks = 0;
        Squad small = sim.World.Squads[0];
        while (small.State is SquadState.Steady or SquadState.Wavering && ticks < SimClock.BattleTicks(300))
        {
            sim.Step();
            ticks++;
        }

        Assert.True(small.State is SquadState.Routing or SquadState.Destroyed, "the small squad never broke");
        Assert.True(small.Alive > 0 || small.State == SquadState.Destroyed);
    }

    [Fact]
    public void FormationChangeRewritesWidth()
    {
        Simulation<BattleWorld> sim = NewSkirmish(Seed, attack: false);
        Squad squad = sim.World.Squads[0];
        int lineWidth = squad.Width;
        sim.Submit(new SquadFormationCommand { Tick = 0, PlayerId = 0, Sequence = 0, SquadId = 0, Formation = FormationKind.Column });
        sim.Step();
        Assert.Equal(FormationKind.Column, squad.Formation);
        Assert.Equal(4, squad.Width);
        Assert.NotEqual(lineWidth, squad.Width);
    }

    [Fact]
    public void SnapshotRoundTripMidBattleContinuesIdentically()
    {
        Simulation<BattleWorld> reference = NewSkirmish(Seed, attack: true);
        reference.Run(500);

        var writer = new SimWriter();
        reference.World.Save(writer);

        Simulation<BattleWorld> resumed = NewSkirmish(Seed, attack: false);
        resumed.World.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(500, resumed.World.Tick);
        Assert.Equal(WorldHash(reference.World), WorldHash(resumed.World));

        for (int tick = 0; tick < 400; tick++)
        {
            Assert.Equal(reference.Step(), resumed.Step());
        }
    }

    [Fact]
    public void DifferentSeedsGiveDifferentBattles()
    {
        Simulation<BattleWorld> a = NewSkirmish(1, attack: true);
        Simulation<BattleWorld> b = NewSkirmish(2, attack: true);
        a.Run(600);
        b.Run(600);
        Assert.NotEqual(a.LastHash, b.LastHash);
    }

    [Fact]
    public void RejectsUnknownSquadAndBadSetup()
    {
        Simulation<BattleWorld> sim = NewSkirmish(Seed, attack: false);
        sim.Submit(new SquadOrderCommand { Tick = 0, PlayerId = 0, Sequence = 0, SquadId = 99, Order = SquadOrderKind.Hold });
        Assert.Throws<InvalidOperationException>(() => sim.Step());

        ContentDatabase content = Content.Value;
        Assert.Throws<ArgumentException>(() => new BattleSetup(
            content,
            Seed,
            new ArmySetup(1, Hanmoe, Array.Empty<SquadSetup>()),
            new ArmySetup(0, Cheonwon, Array.Empty<SquadSetup>())));
        Assert.Throws<ArgumentException>(() => BattleWorld.Create(new BattleSetup(
            content,
            Seed,
            new ArmySetup(0, Hanmoe, new[] { new SquadSetup(ContentId.Parse("core:unit/hanmoe_infantry"), 0, FixVec2.Zero, Fix64.Zero) }),
            new ArmySetup(1, Cheonwon, Array.Empty<SquadSetup>()))));
    }

    private static Simulation<BattleWorld> NewSkirmish(ulong seed, bool attack)
    {
        BattleSetup setup = BattleSetup.Skirmish(Content.Value, seed, Hanmoe, Cheonwon);
        var sim = new Simulation<BattleWorld>(BattleWorld.Create(setup));
        if (attack)
        {
            int sequence = 0;
            foreach (Squad squad in sim.World.Squads)
            {
                sim.Submit(new SquadOrderCommand
                {
                    Tick = 0,
                    PlayerId = squad.Side,
                    Sequence = sequence++,
                    SquadId = squad.Id,
                    Order = SquadOrderKind.Attack,
                });
            }
        }

        return sim;
    }

    private static ulong WorldHash(BattleWorld world)
    {
        var hasher = new StateHasher();
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
