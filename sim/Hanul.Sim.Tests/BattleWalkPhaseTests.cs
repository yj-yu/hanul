using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class BattleWalkPhaseTests
{
    [Fact]
    public void StationarySnapshotsKeepTheLastDistanceAndStopWalking()
    {
        var phase = new BattleWalkPhase();
        Assert.False(phase.IsMoving);
        phase.Advance(6f);
        Assert.True(phase.IsMoving);
        phase.Advance(0f);
        Assert.False(phase.IsMoving);
        Assert.Equal(6f, phase.DistanceAt(0f));
        Assert.Equal(6f, phase.DistanceAt(1f));
        phase.Advance(0f);
        Assert.Equal(6f, phase.DistanceAt(0.5f));
    }

    [Fact]
    public void ResumingMovementInterpolatesFromTheStoppedDistance()
    {
        var phase = new BattleWalkPhase();
        phase.Advance(6f);
        phase.Advance(0f);
        phase.Advance(4f);
        Assert.True(phase.IsMoving);
        Assert.Equal(6f, phase.DistanceAt(0f));
        Assert.Equal(8f, phase.DistanceAt(0.5f));
        Assert.Equal(10f, phase.DistanceAt(1f));
    }

    [Theory]
    [InlineData(0f, false)]
    [InlineData(0.0005f, false)]
    [InlineData(0.001f, false)]
    [InlineData(0.002f, true)]
    public void TinySnapshotDisplacementsDoNotTriggerWalking(float distance, bool moving)
    {
        var phase = new BattleWalkPhase();
        phase.Advance(distance);
        Assert.Equal(moving, phase.IsMoving);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(0.0005f)]
    [InlineData(0.001f)]
    public void IdleDisplacementsDoNotAdvanceTheNextWalkingPose(float jitter)
    {
        var phase = new BattleWalkPhase();
        phase.Advance(6f);
        for (int i = 0; i < 4096; i++)
        {
            phase.Advance(jitter);
            Assert.False(phase.IsMoving);
            Assert.Equal(6f, phase.DistanceAt(0f));
            Assert.Equal(6f, phase.DistanceAt(0.5f));
            Assert.Equal(6f, phase.DistanceAt(1f));
        }

        phase.Advance(4f);
        Assert.True(phase.IsMoving);
        Assert.Equal(6f, phase.DistanceAt(0f));
        Assert.Equal(8f, phase.DistanceAt(0.5f));
        Assert.Equal(10f, phase.DistanceAt(1f));
    }

    [Fact]
    public void MovementAboveTheIdleThresholdStillAccumulates()
    {
        var phase = new BattleWalkPhase();
        phase.Advance(0.002f);
        phase.Advance(0.002f);
        Assert.True(phase.IsMoving);
        Assert.Equal(0.002f, phase.DistanceAt(0f));
        Assert.Equal(0.004f, phase.DistanceAt(1f));
    }
}
