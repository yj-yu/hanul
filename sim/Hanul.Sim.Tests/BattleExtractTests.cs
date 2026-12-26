using Hanul.Sim.Battle;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class BattleExtractTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void LeavingByTheHomeEdgeConcedesTheBattleButReturnsTheSoldiersToTheirArmy(int side)
    {
        BattleSetup setup = Field();
        BattleWorld world = BattleWorld.Create(setup);
        Squad leaving = world.Squads.Single(q => q.Side == side);
        Fix64 edge = Fix64.FromInt(side == 0 ? 0 : world.FieldSize);
        FixVec2 start = leaving.Anchor;
        world.Advance([Order(world, leaving, SquadOrderKind.Extract)]);
        Assert.Equal(SquadOrderKind.Extract, leaving.Order);
        Assert.Equal(new FixVec2(edge, start.Y), leaving.TargetPosition);
        Assert.True(side == 0 ? leaving.Anchor.X < start.X : leaving.Anchor.X > start.X);
        Assert.Equal(0, leaving.Fled);
        Assert.False(world.IsOver);

        // Resuming the march must preserve the destination and the tick on which the last soldier leaves.
        var writer = new SimWriter();
        world.Save(writer);
        var copy = BattleWorld.Create(setup);
        copy.Load(new SimReader(writer.WrittenMemory));
        var original = new Simulation<BattleWorld>(world);
        var resumed = new Simulation<BattleWorld>(copy);
        while (!world.IsOver && world.Tick < BattleWorld.StalemateTicks)
        {
            Assert.Equal(original.Step(), resumed.Step());
            Assert.NotEqual(SquadState.Routing, leaving.State);
            Assert.Equal(leaving.SoldierCount, leaving.Survivors);
        }

        Assert.Equal(1 - side, world.Winner);
        Assert.Equal(0, leaving.Alive);
        Assert.Equal(leaving.SoldierCount, leaving.Fled);
        foreach (Soldier soldier in world.Soldiers.Slice(leaving.FirstSoldier, leaving.SoldierCount))
        {
            Assert.Equal(SoldierState.Fled, soldier.State);
            Assert.Equal(edge, soldier.Position.X);
        }

        // Army B is the one leaving in both field orientations.
        BattleOutcome result = CampaignBattles.Outcome(world, squadsOnLeft: 1, armyBOnLeft: side == 0);
        Assert.Equal(0, result.Winner);
        Assert.Equal(leaving.SoldierCount, Assert.Single(result.SurvivorsB));
        Assert.Equal(world.Squads.Single(q => q.Side != side).SoldierCount, Assert.Single(result.SurvivorsA));
    }

    [Fact]
    public void RetreatHoldsTheRearWhileOnlyTheSelectedSquadLeaves()
    {
        BattleWorld world = BattleWorld.Create(Field(secondSquad: true));
        Squad leaving = world.Squads[0];
        Squad covering = world.Squads[1];
        world.Advance([Order(world, leaving, SquadOrderKind.Extract), Order(world, covering, SquadOrderKind.Retreat)]);
        while (world.Tick < BattleWorld.StalemateTicks / 2 && !world.IsOver)
            world.Advance([]);

        Assert.Equal(leaving.SoldierCount, leaving.Fled);
        Assert.Equal(SquadOrderKind.Retreat, covering.Order);
        Assert.Equal(0, covering.Anchor.X.FloorToInt());
        Assert.Equal(covering.SoldierCount, covering.Alive);
        Assert.Equal(0, covering.Fled);
        Assert.False(world.IsOver);
        Assert.True(world.CanStillFight(0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HoldCancelsAnExtractionOnlyForSoldiersStillOnTheField(bool afterFirstExit)
    {
        BattleWorld world = BattleWorld.Create(Field());
        Squad squad = world.Squads[0];
        FixVec2 start = squad.Anchor;
        world.Advance([Order(world, squad, SquadOrderKind.Extract)]);
        int limit = afterFirstExit ? BattleWorld.StalemateTicks / 2 : SimClock.BattleTicksPerSecond;
        while (world.Tick < limit && squad.Fled == 0 && !world.IsOver)
            world.Advance([]);
        FixVec2 stop = squad.Anchor;
        Assert.True(stop.X < start.X && stop.X > Fix64.Zero);
        int departed = squad.Fled;
        if (afterFirstExit)
            Assert.InRange(departed, 1, squad.SoldierCount - 1);
        else
            Assert.Equal(0, departed);
        world.Advance([Order(world, squad, SquadOrderKind.Hold)]);
        while (world.Tick < BattleWorld.StalemateTicks / 2 && !world.IsOver)
            world.Advance([]);
        Assert.Equal(SquadOrderKind.Hold, squad.Order);
        Assert.Equal(stop, squad.Anchor);
        Assert.Equal(squad.SoldierCount - departed, squad.Alive);
        Assert.Equal(departed, squad.Fled);
        Assert.False(world.IsOver);
    }

    [Fact]
    public void AForbiddenSiegeExtractionDoesNotInterruptEitherSidesPreviousOrders()
    {
        BattleWorld world = BattleWorld.Create(Field(siege: true));
        Assert.True(world.IsSiege);
        foreach (Squad squad in world.Squads)
        {
            world.Advance([Order(world, squad, SquadOrderKind.MoveTo) with { TargetPosition = FixVec2.FromInts(100, 100) }]);
            FixVec2 destination = squad.TargetPosition;
            world.Advance([Order(world, squad, SquadOrderKind.Extract)]);
            Assert.Equal(SquadOrderKind.MoveTo, squad.Order);
            Assert.Equal(destination, squad.TargetPosition);
            Assert.Equal(0, squad.Fled);
        }
    }

    private static SquadOrderCommand Order(BattleWorld world, Squad squad, SquadOrderKind kind) => new()
    {
        Tick = world.Tick, PlayerId = squad.Side, Sequence = world.Tick * 10 + squad.Id, SquadId = squad.Id, Order = kind,
    };

    private static BattleSetup Field(bool secondSquad = false, bool siege = false)
    {
        var left = new SquadSetup(ContentId.Parse("core:unit/hanmoe_infantry"), 24, FixVec2.FromInts(36, 100), Fix64.Zero);
        var right = new SquadSetup(ContentId.Parse("core:unit/cheonwon_infantry"), 32, FixVec2.FromInts(164, 100), Fix64.Pi);
        var squads = new List<SquadSetup> { left };
        if (secondSquad)
            squads.Add(left with { Position = FixVec2.FromInts(20, 120) });
        return new BattleSetup(Content.Value, 19,
            new ArmySetup(0, ContentId.Parse("core:culture/hanmoe"), squads),
            new ArmySetup(1, ContentId.Parse("core:culture/cheonwon"), [right]),
            field: siege ? Battlefield.WithWall(Battlefield.Flat(200), BattleSetup.SiegeWallX) : null);
    }
}
