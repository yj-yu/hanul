using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class WaterfallAmbiencePolicyTests
{
    [Theory]
    [InlineData(0f, false, false)]
    [InlineData(0.0019f, true, false)]
    [InlineData(0.002f, true, true)]
    [InlineData(0.002f, false, false)]
    [InlineData(0.0099f, false, false)]
    [InlineData(0.0099f, true, true)]
    [InlineData(0.01f, false, true)]
    [InlineData(1f, false, true)]
    [InlineData(float.NaN, true, false)]
    [InlineData(float.PositiveInfinity, false, false)]
    public void UsesSeparateStartAndStopThresholds(float gain, bool playing, bool expected)
    {
        Assert.Equal(expected, WaterfallAmbiencePolicy.ShouldPlay(gain, playing));
    }

    [Fact]
    public void HoveringAtTheQuietEdgeDoesNotRestartTheLoop()
    {
        bool playing = false;
        foreach (float gain in new[] { 0.003f, 0.001f, 0.003f, 0.008f })
        {
            playing = WaterfallAmbiencePolicy.ShouldPlay(gain, playing);
            Assert.False(playing);
        }
        playing = WaterfallAmbiencePolicy.ShouldPlay(0.02f, playing);
        Assert.True(playing);
        foreach (float gain in new[] { 0.009f, 0.003f, 0.008f })
        {
            playing = WaterfallAmbiencePolicy.ShouldPlay(gain, playing);
            Assert.True(playing);
        }
        Assert.False(WaterfallAmbiencePolicy.ShouldPlay(0.001f, playing));
    }

    [Fact]
    public void SmallFadeInStepsCanAccumulateToTheStartThreshold()
    {
        float gain = 0f;
        bool playing = false;
        for (int i = 0; i < 20; i++)
        {
            gain += 0.001f;
            playing = WaterfallAmbiencePolicy.ShouldPlay(gain, playing);
        }
        Assert.True(playing);
    }
}
