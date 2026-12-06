using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class SceneryGaitTests
{
    [Theory]
    [InlineData(-1f, 1f, false, true)]
    [InlineData(1f, 1f, true, false)]
    [InlineData(-0.04f, 1f, false, false)]
    [InlineData(0.04f, 1f, true, true)]
    [InlineData(0f, 1f, true, true)]
    [InlineData(0f, 0f, false, false)]
    [InlineData(float.NaN, 1f, true, true)]
    [InlineData(1f, float.PositiveInfinity, true, true)]
    public void FacingFollowsThePathExceptNearVertical(float horizontal, float distance, bool previous, bool expected)
    {
        Assert.Equal(expected, SceneryGait.FaceLeftAlong(horizontal, distance, previous));
    }

    [Theory]
    [InlineData(0.01f)]
    [InlineData(1f)]
    [InlineData(100f)]
    public void FacingDoesNotDependOnTheLengthOfTheRemainingPath(float scale)
    {
        Assert.True(SceneryGait.FaceLeftAlong(-0.2f * scale, scale, false));
        Assert.False(SceneryGait.FaceLeftAlong(0.2f * scale, scale, true));
        Assert.True(SceneryGait.FaceLeftAlong(0.02f * scale, scale, true));
        Assert.False(SceneryGait.FaceLeftAlong(-0.02f * scale, scale, false));
    }

    [Theory]
    [InlineData(12f)]
    [InlineData(16f)]
    [InlineData(30f)]
    [InlineData(14f)]
    public void NominalMovementKeepsTheAtlasPlaybackRate(float speed)
    {
        Assert.Equal(0.5f, SceneryGait.LoopSeconds(speed * 0.5, speed, 0f, 2f));
    }

    [Fact]
    public void SplitStepsAndPausesDoNotChangeTheGait()
    {
        double distance = 0;
        foreach (float step in new[] { 1f, 0f, 2f, 0f, 5f })
        {
            distance += step;
        }
        Assert.Equal(SceneryGait.LoopSeconds(8, 16f, 0.25f, 1f),
            SceneryGait.LoopSeconds(distance, 16f, 0.25f, 1f));
        Assert.Equal(0.75f, SceneryGait.LoopSeconds(distance, 16f, 0.25f, 1f));
    }

    [Fact]
    public void ShortFinalStepAdvancesOnlyByTheDistanceMoved()
    {
        Assert.Equal(0.125f, SceneryGait.LoopSeconds(2, 16f, 0f, 1f));
    }

    [Fact]
    public void LongJourneysWrapAndKeepIndividualPhase()
    {
        Assert.Equal(0.25f, SceneryGait.LoopSeconds(16000004, 16f, 0f, 1f));
        Assert.Equal(0.75f, SceneryGait.LoopSeconds(16000004, 16f, 0.5f, 1f));
    }

    [Theory]
    [InlineData(0f, 1f)]
    [InlineData(16f, 0f)]
    public void MissingAnimationOrSpeedReturnsFirstFrame(float speed, float duration)
    {
        Assert.Equal(0f, SceneryGait.LoopSeconds(8, speed, 0.25f, duration));
    }

    [Fact]
    public void VeryLongJourneysDoNotLoseIndividualPhase()
    {
        Assert.Equal(0.25f, SceneryGait.LoopSeconds(1152921504606846976d, 16f, 0.25f, 1f));
        Assert.Equal(0.75f, SceneryGait.LoopSeconds(1152921504606846976d, 16f, 0.75f, 1f));
        Assert.Equal(0.25f, SceneryGait.LoopSeconds(double.MaxValue, 1f, 0.25f, 1f));
    }

    [Theory]
    [InlineData(0d, -0.25f, 0.75f)]
    [InlineData(4d, -0.5f, 0.75f)]
    [InlineData(4d, 3.75f, 0f)]
    public void PhaseOffsetsWrapIntoTheCurrentCycle(double distance, float phase, float expected)
    {
        Assert.Equal(expected, SceneryGait.LoopSeconds(distance, 16f, phase, 1f));
    }

    [Fact]
    public void RoundingNearTheEndDoesNotReturnTheEndOfTheCycle()
    {
        Assert.Equal(System.MathF.BitDecrement(1f),
            SceneryGait.LoopSeconds(1d - 1e-9, 1f, 0f, 1f));
    }

    [Theory]
    [InlineData(double.NaN, 16f, 0f, 1f)]
    [InlineData(double.PositiveInfinity, 16f, 0f, 1f)]
    [InlineData(-1d, 16f, 0f, 1f)]
    [InlineData(8d, float.NaN, 0f, 1f)]
    [InlineData(8d, float.PositiveInfinity, 0f, 1f)]
    [InlineData(8d, -1f, 0f, 1f)]
    [InlineData(8d, 16f, float.NaN, 1f)]
    [InlineData(8d, 16f, float.PositiveInfinity, 1f)]
    [InlineData(8d, 16f, 0f, float.NaN)]
    [InlineData(8d, 16f, 0f, float.PositiveInfinity)]
    [InlineData(8d, 16f, 0f, -1f)]
    public void InvalidSamplesReturnTheFirstFrame(double distance, float speed, float phase, float duration)
    {
        Assert.Equal(0f, SceneryGait.LoopSeconds(distance, speed, phase, duration));
    }
}
