using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Hanul.Sim.Serialization;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class GuardRendezvousTests
{
    private static readonly Lazy<ContentDatabase> Content = new(() => ContentDatabase.LoadDirectory(RepoPaths.ContentRoot));
    private static readonly FixVec2 Leader = FixVec2.FromInts(80, 100);

    [Theory]
    [InlineData(1, FormationKind.Column, 1)]
    [InlineData(2, FormationKind.Line, 2)]
    [InlineData(30, FormationKind.Column, 3)]
    [InlineData(30, FormationKind.Loose, 2)]
    public void GuardsCanJoinInTheirAssignedRanks(int size, FormationKind formation, int needed)
    {
        BattleWorld world = Arena(size, formation, -3);
        Squad squad = world.Squads[0];
        squad.Order = SquadOrderKind.Follow;
        squad.TargetSquadId = 0;
        squad.TargetPosition = FixVec2.FromInts(-3, 0);
        GuardRendezvous report = Assess(world);
        Assert.Equal(needed, report.Needed);
        Assert.True(report.Joined);
        Assert.False(report.Engaged);
    }

    [Fact]
    public void AnEarlyRunnerAndAnAdvancedAnchorDoNotHideTheMenStillOutsideFourTiles()
    {
        BattleWorld world = Arena(3, FormationKind.Column, -4);
        world.Squads[0].Anchor = Leader;
        GuardRendezvous report = Assess(world);
        Assert.Equal(1, report.Present);
        Assert.Equal(3, report.Needed);
        Assert.False(report.Joined);
        // The two flanking soldiers are tied. The first occupies the second slot in the distance order.
        Assert.Equal(world.Soldiers[2].Position, report.MeetingPoint);
        world.Generals[0].Position = report.MeetingPoint;
        Assert.True(Assess(world).Joined);
    }

    [Fact]
    public void ADispersedEscortDoesNotCountAsReadyWithZeroGuards()
    {
        BattleWorld world = Arena(3, FormationKind.Column, -1);
        Assert.True(Assess(world).Joined);
        world.Squads[0].State = SquadState.Routing;
        GuardRendezvous report = Assess(world);
        Assert.Equal(0, report.Present);
        Assert.Equal(0, report.Needed);
        Assert.False(report.Joined);
        Assert.Equal(Leader, report.MeetingPoint);
    }

    [Fact]
    public void ContactNeedsAVisibleTargetInReachAndObservationLeavesTheSavedBattleAlone()
    {
        BattleWorld world = Arena(1, FormationKind.Line, 15, enemyOffset: 16);
        Assert.False(Assess(world).Engaged);
        world.Advance(Array.Empty<SimCommand>());
        ulong before = Hash(world);
        GuardRendezvous report = Assess(world);
        Assert.True(report.Engaged);
        Assert.False(report.Joined);
        Assert.Equal(before, Hash(world));

        var writer = new SimWriter();
        world.Save(writer);
        BattleWorld resumed = Arena(1, FormationKind.Line, 15, enemyOffset: 16);
        resumed.Load(new SimReader(writer.WrittenMemory));
        Assert.Equal(report, Assess(resumed));
        Assert.Equal(before, Hash(resumed));
        resumed.Squads[1].Hidden = true;
        Assert.False(Assess(resumed).Engaged);
    }

    [Fact]
    public void ChasingBeyondMeleeReachIsNotContact()
    {
        BattleWorld world = Arena(1, FormationKind.Line, 15, enemyOffset: 17);
        world.Advance(Array.Empty<SimCommand>());
        Assert.Equal(1, world.Soldiers[0].TargetId);
        Assert.False(Assess(world).Engaged);
    }

    private static GuardRendezvous Assess(BattleWorld world) =>
        GuardRendezvous.Assess(world, world.Squads[0], world.Generals[0]);

    private static ulong Hash(BattleWorld world)
    {
        var hash = new StateHasher();
        world.WriteHash(hash);
        return hash.Finish();
    }

    private static BattleWorld Arena(int size, FormationKind formation, int offset, int enemyOffset = 80) =>
        BattleWorld.Create(new BattleSetup(Content.Value, 777,
            new ArmySetup(0, ContentId.Parse("core:culture/hanmoe"),
                [new SquadSetup(ContentId.Parse("core:unit/hanmoe_infantry"), size,
                    Leader + FixVec2.FromInts(offset, 0), Fix64.Zero, formation)]),
            new ArmySetup(1, ContentId.Parse("core:culture/cheonwon"),
                [new SquadSetup(ContentId.Parse("core:unit/cheonwon_infantry"), 1,
                    Leader + FixVec2.FromInts(enemyOffset, 0), Fix64.Pi)]),
            [new GeneralSetup(0, 0, Leader, Fix64.Zero)]));
}
