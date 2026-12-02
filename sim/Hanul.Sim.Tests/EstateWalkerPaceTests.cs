using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class EstateWalkerPaceTests
{
    [Theory]
    [InlineData(3f)]
    [InlineData(7f)]
    public void RestAtEachEndKeepsFeetPlanted(float reach)
    {
        foreach (float direction in new[] { 1f, -1f })
        {
            foreach (float angle in new[] { 1f, 1.3f, 1.57f, 1.9f, 2.1f })
            {
                var sample = EstateWalkerPace.Sample(direction * angle, reach);
                Assert.False(sample.Moving);
                Assert.Equal(direction * reach, sample.Offset);
            }
        }
    }

    [Fact]
    public void MovingPoseTracksTravelDirection()
    {
        var outward = EstateWalkerPace.Sample(0.5f, 7f);
        var returning = EstateWalkerPace.Sample(MathF.PI - 0.5f, 7f);
        Assert.True(outward.Moving);
        Assert.True(returning.Moving);
        Assert.False(outward.Left);
        Assert.True(returning.Left);
        Assert.Equal(outward.Offset, returning.Offset, 5);
    }

    [Fact]
    public void ZeroReachNeverWalks()
    {
        var sample = EstateWalkerPace.Sample(0f, 0f);
        Assert.False(sample.Moving);
        Assert.Equal(0f, sample.Offset);
    }
}
