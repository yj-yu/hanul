using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class SceneryGaitTests
{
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
}
