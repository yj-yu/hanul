using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public class GeneralTests
{
    private const ulong Seed = 777;
    private static readonly ContentId Hanmoe = ContentId.Parse("core:culture/hanmoe");
    private static readonly ContentId Cheonwon = ContentId.Parse("core:culture/cheonwon");
    private static readonly ContentId HanmoeInfantry = ContentId.Parse("core:unit/hanmoe_infantry");
    private static readonly ContentId CheonwonInfantry = ContentId.Parse("core:unit/cheonwon_infantry");
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Fact]
    public void GeneralMovesWithInputAndStopsAtTheFieldEdge()
    {
        Simulation<BattleWorld> sim = Arena(generalPosition: FixVec2.FromInts(100, 100), enemyPosition: FixVec2.FromInts(180, 180));
        General general = sim.World.Generals[0];
        FixVec2 start = general.Position;

        for (int tick = 0; tick < 20; tick++)
        {
            sim.Submit(Input(tick, move: FixVec2.UnitX));
        }

        sim.Run(20);
        double travelled = (general.Position.X - start.X).ToDouble();
        Assert.InRange(travelled, 2.9, 3.1);
        Assert.Equal(start.Y, general.Position.Y);

        for (int tick = 20; tick < 2000; tick++)
        {
            sim.Submit(Input(tick, move: FixVec2.UnitX));
        }

        sim.Run(1980);
        Assert.Equal(Fix64.FromInt(sim.World.FieldSize), general.Position.X);
    }

    [Fact]
    public void DashIsFasterAndCostsStamina()
    {
        Simulation<BattleWorld> sim = Arena(generalPosition: FixVec2.FromInts(100, 100), enemyPosition: FixVec2.FromInts(180, 180));
        General general = sim.World.Generals[0];
        FixVec2 start = general.Position;
        sim.Submit(Input(0, move: FixVec2.UnitX, buttons: GeneralButtons.Dash));
        for (int tick = 1; tick < BattleWorld.DashDurationTicks; tick++)
        {
            sim.Submit(Input(tick, move: FixVec2.UnitX));
        }

        sim.Run(BattleWorld.DashDurationTicks);
        double dashed = (general.Position.X - start.X).ToDouble();
        Assert.InRange(dashed, 2.6, 2.8);
        Assert.True(general.Stamina < Fix64.FromInt(general.Stats.MaxStamina));
    }

    [Fact]
    public void SwingHurtsSoldiersInFrontOnly()
    {
        Simulation<BattleWorld> sim = Arena(generalPosition: FixVec2.FromInts(100, 100), enemyPosition: FixVec2.FromInts(101, 100));
        int startHp = sim.World.Soldiers.ToArray().Where(s => s.Side == 1).Sum(s => s.Hp);

        // Face away from the enemy and swing: nothing should be hit.
        sim.Submit(Input(0, aim: -FixVec2.UnitX, buttons: GeneralButtons.Attack));
        sim.Step();
        Assert.Equal(startHp, sim.World.Soldiers.ToArray().Where(s => s.Side == 1).Sum(s => s.Hp));

        for (int tick = 1; tick <= 60; tick++)
        {
            sim.Submit(Input(tick, aim: FixVec2.UnitX, buttons: GeneralButtons.Attack));
        }

        sim.Run(60);
        Assert.True(sim.World.Soldiers.ToArray().Where(s => s.Side == 1).Sum(s => s.Hp) < startHp, "swings never landed");
        Assert.True(sim.World.Generals[0].Kills > 0, "no kills after 60 ticks of swinging into a squad");
    }

    [Fact]
    public void BlockingReducesDamageTaken()
    {
        int hpWithoutBlock = HpAfterStandingInEnemyLine(block: false);
        int hpWithBlock = HpAfterStandingInEnemyLine(block: true);
        Assert.True(hpWithBlock > hpWithoutBlock, $"block {hpWithBlock} vs no block {hpWithoutBlock}");
        Assert.True(hpWithoutBlock < GeneralStats.Default.Hp, "the general was never hit");
    }

    [Fact]
    public void FallenGeneralShakesNearbySquads()
    {
        var fragile = new GeneralStats { Hp = 1, Defense = 0 };
        Simulation<BattleWorld> sim = Arena(
            generalPosition: FixVec2.FromInts(100, 100),
            enemyPosition: FixVec2.FromInts(101, 100),
            friendPosition: FixVec2.FromInts(95, 100),
            stats: fragile);
        Squad friends = sim.World.Squads[0];
        Fix64 baseMorale = friends.Morale;

        sim.Run(BattleWorld.MeleeCooldownTicks + 2);

        Assert.Equal(GeneralState.Down, sim.World.Generals[0].State);
        Assert.True(friends.Morale < baseMorale, "friendly squad kept full morale after its general fell");
    }

    [Fact]
    public void GeneralStateSurvivesSnapshotAndStaysDeterministic()
    {
        Simulation<BattleWorld> a = Skirmish();
        Simulation<BattleWorld> b = Skirmish();
        for (int tick = 0; tick < 300; tick++)
        {
            GeneralButtons buttons = tick % 50 == 1 ? GeneralButtons.Rally : tick % 3 == 0 ? GeneralButtons.Attack : GeneralButtons.None;
            GeneralInputCommand input = Input(tick, move: FixVec2.UnitX, aim: FixVec2.UnitX, buttons: buttons);
            a.Submit(input);
            b.Submit(input);
        }

        a.Run(300);
        b.Run(300);
        Assert.Equal(a.LastHash, b.LastHash);

        var writer = new SimWriter();
        a.World.Save(writer);
        Simulation<BattleWorld> resumed = Skirmish();
        resumed.World.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(a.World.Generals[0].Position, resumed.World.Generals[0].Position);
        Assert.Equal(WorldHash(a.World), WorldHash(resumed.World));

        for (int tick = 0; tick < 100; tick++)
        {
            Assert.Equal(a.Step(), resumed.Step());
        }
    }

    [Fact]
    public void RejectsUnknownGeneral()
    {
        Simulation<BattleWorld> sim = Skirmish();
        sim.Submit(new GeneralInputCommand { Tick = 0, PlayerId = 0, Sequence = 0, GeneralId = 9 });
        Assert.Throws<InvalidOperationException>(() => sim.Step());
    }

    [Fact]
    public void RallyShoutBringsBackARoutingSquadAtOnce()
    {
        Simulation<BattleWorld> sim = Arena(
            generalPosition: FixVec2.FromInts(96, 100),
            enemyPosition: FixVec2.FromInts(150, 100),
            friendPosition: FixVec2.FromInts(95, 100));
        Squad friends = sim.World.Squads[0];
        friends.Morale = Fix64.Zero;
        sim.Run(11);
        Assert.Equal(SquadState.Routing, friends.State);

        General general = sim.World.Generals[0];
        Assert.True(sim.World.IsRallyShoutSquadTarget(general, friends));
        Assert.False(sim.World.IsRallyShoutSquadTarget(general, sim.World.Squads[1]));
        friends.Rallies = Squad.MaxRallies;
        Assert.False(sim.World.IsRallyShoutSquadTarget(general, friends));
        friends.Rallies = 0;
        Fix64 staminaBefore = general.Stamina;
        sim.Submit(Input(11, buttons: GeneralButtons.Rally));
        sim.Submit(Input(12, buttons: GeneralButtons.Rally));
        sim.Run(2);

        Assert.Equal(SquadState.Steady, friends.State);
        Assert.True(friends.Morale >= Fix64.FromInt(60), $"rallied at morale {friends.Morale}");
        Assert.Equal(1, friends.Rallies);
        Assert.Equal(1, general.RallyShouts);
        Assert.Equal(BattleWorld.RallyCooldownTicks - 1, general.RallyCooldown);
        Assert.True(general.Stamina < staminaBefore, "the shout was free");
        Assert.All(sim.World.Soldiers.ToArray().Where(s => s.Side == 0), s => Assert.Equal(SoldierState.Fighting, s.State));
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 2)]
    public void OwnRegroupForecastMatchesMoraleChecksWithAndWithoutSupport(bool commanderNearby, int expectedChecks)
    {
        Simulation<BattleWorld> sim = Arena(
            generalPosition: FixVec2.FromInts(commanderNearby ? 93 : 60, 100),
            enemyPosition: FixVec2.FromInts(150, 100),
            friendPosition: FixVec2.FromInts(95, 100));
        Squad friends = sim.World.Squads[0];
        Assert.Null(sim.World.EstimateOwnRegroupTicks(friends));
        friends.Morale = Fix64.Zero;
        sim.Run(11);
        Assert.Equal(SquadState.Routing, friends.State);
        friends.Morale = Fix64.FromInt(35);
        int next = BattleWorld.MoraleCheckInterval - sim.World.Tick % BattleWorld.MoraleCheckInterval;
        int expected = next + (expectedChecks - 1) * BattleWorld.MoraleCheckInterval;
        ulong before = WorldHash(sim.World);
        Assert.Equal(expected, sim.World.EstimateOwnRegroupTicks(friends));
        Assert.Equal(before, WorldHash(sim.World));

        sim.Run(expected - 1);
        Assert.Equal(SquadState.Routing, friends.State);
        Assert.Equal(1, sim.World.EstimateOwnRegroupTicks(friends));
        sim.Step();

        Assert.True(friends.IsFighting);
        Assert.Equal(1, friends.Rallies);
        Assert.Equal(0, sim.World.Generals[0].RallyShouts);
    }

    [Fact]
    public void OwnRegroupForecastStopsUnderVisiblePursuitButTheCommanderCanStillHelp()
    {
        Simulation<BattleWorld> sim = Arena(
            generalPosition: FixVec2.FromInts(92, 100),
            enemyPosition: FixVec2.FromInts(103, 100),
            friendPosition: FixVec2.FromInts(95, 100));
        Squad friends = sim.World.Squads[0];
        friends.Morale = Fix64.Zero;
        sim.Run(11);
        Assert.Equal(SquadState.Routing, friends.State);
        Assert.True(BattleWorld.CanRally(friends));
        Assert.Null(sim.World.EstimateOwnRegroupTicks(friends));
        Assert.True(sim.World.IsRallyShoutSquadTarget(sim.World.Generals[0], friends));

        sim.Submit(Input(sim.World.Tick, buttons: GeneralButtons.Rally));
        sim.Step();
        Assert.True(friends.IsFighting);
        Assert.Equal(1, sim.World.Generals[0].RallyShouts);
    }

    [Fact]
    public void RallyShoutLiftsNearbyFightingSquads()
    {
        Simulation<BattleWorld> sim = Arena(
            generalPosition: FixVec2.FromInts(96, 100),
            enemyPosition: FixVec2.FromInts(150, 100),
            friendPosition: FixVec2.FromInts(95, 100));
        Squad friends = sim.World.Squads[0];
        friends.Morale = Fix64.FromInt(30);
        friends.State = SquadState.Wavering;

        sim.Submit(Input(0, buttons: GeneralButtons.Rally));
        sim.Step();

        Assert.True(friends.Morale >= Fix64.FromInt(45), $"morale only {friends.Morale}");
        Assert.Equal(SquadState.Steady, friends.State);
    }

    private static int HpAfterStandingInEnemyLine(bool block)
    {
        Simulation<BattleWorld> sim = Arena(generalPosition: FixVec2.FromInts(100, 100), enemyPosition: FixVec2.FromInts(100, 100));
        for (int tick = 0; tick < 60; tick++)
        {
            sim.Submit(Input(tick, buttons: block ? GeneralButtons.Block : GeneralButtons.None));
        }

        sim.Run(60);
        return sim.World.Generals[0].Hp;
    }

    private static Simulation<BattleWorld> Arena(FixVec2 generalPosition, FixVec2 enemyPosition, FixVec2? friendPosition = null, GeneralStats? stats = null)
    {
        ContentDatabase content = Content.Value;
        var setup = new BattleSetup(
            content,
            Seed,
            new ArmySetup(0, Hanmoe, new[] { new SquadSetup(HanmoeInfantry, 20, friendPosition ?? FixVec2.FromInts(10, 10), Fix64.Zero) }),
            new ArmySetup(1, Cheonwon, new[] { new SquadSetup(CheonwonInfantry, 30, enemyPosition, Fix64.Pi) }),
            new[] { new GeneralSetup(0, 0, generalPosition, Fix64.Zero, stats) });
        return new Simulation<BattleWorld>(BattleWorld.Create(setup));
    }

    private static Simulation<BattleWorld> Skirmish() =>
        new(BattleWorld.Create(BattleSetup.Skirmish(Content.Value, Seed, Hanmoe, Cheonwon)));

    private static GeneralInputCommand Input(int tick, FixVec2 move = default, FixVec2 aim = default, GeneralButtons buttons = GeneralButtons.None) => new()
    {
        Tick = tick,
        PlayerId = 0,
        Sequence = 0,
        GeneralId = 0,
        Move = move,
        Aim = aim,
        Buttons = buttons,
    };

    private static ulong WorldHash(BattleWorld world)
    {
        var hasher = new StateHasher();
        world.WriteHash(hasher);
        return hasher.Finish();
    }
}
