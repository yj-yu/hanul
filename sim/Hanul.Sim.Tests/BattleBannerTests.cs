using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>The general on the field: squads that follow the banner, and the front line a fighting general steadies.</summary>
public sealed class BattleBannerTests
{
    private const ulong Seed = 777;
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private static readonly ContentId HanmoeInfantry = ContentId.Parse("core:unit/hanmoe_infantry");
    private static readonly ContentId CheonwonInfantry = ContentId.Parse("core:unit/cheonwon_infantry");
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Fact]
    public void ASquadFollowingTheBannerKeepsItsPlaceBesideTheGeneral()
    {
        Simulation<BattleWorld> sim = Arena(generalAt: FixVec2.FromInts(40, 100), friendAt: FixVec2.FromInts(40, 100), enemyAt: FixVec2.FromInts(190, 190));
        BattleWorld world = sim.World;
        FixVec2 offset = FixVec2.FromInts(-4, 0);
        sim.Submit(new SquadOrderCommand { Tick = 0, PlayerId = 0, Sequence = 0, SquadId = 0, Order = SquadOrderKind.Follow, TargetPosition = offset });
        // The general rides ahead (faster than men on foot), then waits for them.
        for (int tick = 0; tick < 100; tick++)
        {
            sim.Submit(Input(tick, move: FixVec2.UnitX, sequence: 1));
        }

        sim.Run(600);
        Squad squad = world.Squads[0];
        Assert.Equal(SquadOrderKind.Follow, squad.Order);
        FixVec2 goal = world.Generals[0].Position + offset;
        Assert.True(world.Generals[0].Position.X > Fix64.FromInt(50), "the general rode on");
        Assert.True(FixVec2.DistanceSquared(squad.Anchor, goal) < Fix64.FromInt(36), $"the squad fell behind: {squad.Anchor} vs {goal}");
    }

    [Fact]
    public void AFollowOrderTooFarFromTheGeneralIsRefusedAndAFallenBannerMeansHold()
    {
        Simulation<BattleWorld> sim = Arena(generalAt: FixVec2.FromInts(40, 100), friendAt: FixVec2.FromInts(40, 100), enemyAt: FixVec2.FromInts(190, 190));
        BattleWorld world = sim.World;
        sim.Submit(new SquadOrderCommand { Tick = 0, PlayerId = 0, Sequence = 0, SquadId = 0, Order = SquadOrderKind.Follow, TargetPosition = FixVec2.FromInts(60, 0) });
        sim.Step();
        Assert.NotEqual(SquadOrderKind.Follow, world.Squads[0].Order);

        sim.Submit(new SquadOrderCommand { Tick = 1, PlayerId = 0, Sequence = 1, SquadId = 0, Order = SquadOrderKind.Follow, TargetPosition = FixVec2.FromInts(-3, 0) });
        sim.Step();
        Assert.Equal(SquadOrderKind.Follow, world.Squads[0].Order);
        world.Generals[0].Hp = 0;
        world.Generals[0].State = GeneralState.Down;
        sim.Step();
        Assert.Equal(SquadOrderKind.Hold, world.Squads[0].Order);
    }

    [Fact]
    public void ADeadLastStandardBearerLeavesNoBannerPosition()
    {
        var attackers = new ArmySetup(0, Hanmoe, new[] {
            new SquadSetup(HanmoeInfantry, 36, FixVec2.FromInts(98, 100), Fix64.Zero),
        });
        var defenders = new ArmySetup(1, Cheonwon, new[] {
            new SquadSetup(CheonwonInfantry, 1, FixVec2.FromInts(101, 100), Fix64.Pi),
        });
        BattleWorld world = BattleWorld.Create(new BattleSetup(Content.Value, Seed, attackers, defenders, field: Battlefield.Flat(200)));
        Squad target = world.Squads[1];
        int bearer = world.StandardBearerOf(target);
        Assert.True(bearer >= 0);
        world.Advance(new SimCommand[]
        {
            new SquadOrderCommand { Tick = 0, PlayerId = 0, Sequence = 0, SquadId = 0,
                Order = SquadOrderKind.Attack, TargetSquadId = target.Id },
        });
        for (int i = 0; i < 200 && world.Soldiers[bearer].IsAlive; i++)
        {
            world.Advance(Array.Empty<SimCommand>());
        }

        Assert.False(world.Soldiers[bearer].IsAlive);
        Assert.Equal(-1, world.StandardBearerOf(target, bearer));
    }

    [Fact]
    public void AGeneralWhoseBlowsLandFightsAtTheFrontAndItLiftsTheMenBesideThem()
    {
        Simulation<BattleWorld> fighting = Arena(generalAt: FixVec2.FromInts(100, 100), friendAt: FixVec2.FromInts(98, 104), enemyAt: FixVec2.FromInts(101, 100));
        Simulation<BattleWorld> idle = Arena(generalAt: FixVec2.FromInts(100, 100), friendAt: FixVec2.FromInts(98, 104), enemyAt: FixVec2.FromInts(101, 100));
        for (int tick = 0; tick < 120; tick++)
        {
            fighting.Submit(Input(tick, aim: FixVec2.UnitX, buttons: GeneralButtons.Attack));
            idle.Submit(Input(tick, aim: -FixVec2.UnitX));
        }

        // Shaken men, so there is room to steady them (morale never climbs past the unit's own).
        fighting.World.Squads[0].Morale = Fix64.FromInt(30);
        idle.World.Squads[0].Morale = Fix64.FromInt(30);
        bool seen = false;
        bool ahead = false;
        for (int tick = 0; tick < 120; tick++)
        {
            fighting.Step();
            idle.Step();
            seen |= fighting.World.Generals[0].AtTheFront;
            ahead |= fighting.World.Squads[0].Morale > idle.World.Squads[0].Morale;
            Assert.True(fighting.World.Squads[0].Morale >= idle.World.Squads[0].Morale);
            Assert.False(idle.World.Generals[0].AtTheFront);
        }

        Assert.True(seen, "the general's blows never landed");
        Assert.True(ahead, "the men beside a fighting general should steady sooner");
    }

    [Fact]
    public void BannerAndFrontStateSurviveSaveAndLoad()
    {
        Simulation<BattleWorld> sim = Arena(generalAt: FixVec2.FromInts(100, 100), friendAt: FixVec2.FromInts(96, 100), enemyAt: FixVec2.FromInts(101, 100));
        sim.Submit(new SquadOrderCommand { Tick = 0, PlayerId = 0, Sequence = 0, SquadId = 0, Order = SquadOrderKind.Follow, TargetPosition = FixVec2.FromInts(-4, 0) });
        for (int tick = 0; tick < 30; tick++)
        {
            sim.Submit(Input(tick, aim: FixVec2.UnitX, buttons: GeneralButtons.Attack, sequence: 1));
        }

        sim.Run(30);
        var writer = new SimWriter();
        sim.World.Save(writer);
        Simulation<BattleWorld> resumed = Arena(generalAt: FixVec2.FromInts(100, 100), friendAt: FixVec2.FromInts(96, 100), enemyAt: FixVec2.FromInts(101, 100));
        resumed.World.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(Hash(sim.World), Hash(resumed.World));
        Assert.Equal(sim.World.Generals[0].FrontTicks, resumed.World.Generals[0].FrontTicks);
        Assert.Equal(SquadOrderKind.Follow, resumed.World.Squads[0].Order);
        for (int tick = 0; tick < 50; tick++)
        {
            Assert.Equal(sim.Step(), resumed.Step());
        }
    }

    private static Simulation<BattleWorld> Arena(FixVec2 generalAt, FixVec2 friendAt, FixVec2 enemyAt)
    {
        var setup = new BattleSetup(
            Content.Value,
            Seed,
            new ArmySetup(0, Hanmoe, new[] { new SquadSetup(HanmoeInfantry, 20, friendAt, Fix64.Zero) }),
            new ArmySetup(1, Cheonwon, new[] { new SquadSetup(CheonwonInfantry, 30, enemyAt, Fix64.Pi) }),
            new[] { new GeneralSetup(0, 0, generalAt, Fix64.Zero) });
        return new Simulation<BattleWorld>(BattleWorld.Create(setup));
    }

    private static GeneralInputCommand Input(int tick, FixVec2 move = default, FixVec2 aim = default, GeneralButtons buttons = GeneralButtons.None, int sequence = 0) => new()
    {
        Tick = tick,
        PlayerId = 0,
        Sequence = sequence,
        GeneralId = 0,
        Move = move,
        Aim = aim,
        Buttons = buttons,
    };

    private static ulong Hash(BattleWorld world)
    {
        var hasher = new StateHasher();
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
