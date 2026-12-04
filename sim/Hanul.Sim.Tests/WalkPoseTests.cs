using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class WalkPoseTests
{
    [Theory]
    [InlineData(0f, true, 1f, 0, 1)]
    [InlineData(2.99f, true, 1f, 0, 1)]
    [InlineData(3f, true, 1f, 0, 2)]
    [InlineData(23.99f, true, 1f, 0, 8)]
    [InlineData(24f, true, 1f, 0, 1)]
    [InlineData(6f, false, 1f, 0, 2)]
    [InlineData(23.99f, false, 1f, 0, 4)]
    [InlineData(24f, false, 1f, 0, 1)]
    [InlineData(6f, true, 2f, 0, 2)]
    [InlineData(48f, true, 2f, 0, 1)]
    [InlineData(0f, true, 1f, -1, 8)]
    [InlineData(0f, false, 1f, int.MaxValue, 4)]
    [InlineData(0f, true, 1f, int.MinValue, 1)]
    [InlineData(0f, true, 1f, 3, 4)]
    [InlineData(24000000000f, true, 1f, 0, 1)]
    public void SelectsOnlyTheExpectedWalkingPose(float distance, bool directional, float scale, int offset, int expected)
    {
        Assert.Equal(expected, WalkPose.Frame(distance, directional, scale, offset));
    }

    [Theory]
    [InlineData(-1f, 1f)]
    [InlineData(float.NaN, 1f)]
    [InlineData(float.PositiveInfinity, 1f)]
    [InlineData(float.NegativeInfinity, 1f)]
    [InlineData(1f, 0f)]
    [InlineData(1f, -1f)]
    [InlineData(1f, float.NaN)]
    [InlineData(1f, float.PositiveInfinity)]
    public void InvalidSamplesRestInsteadOfSelectingAnUnrelatedPose(float distance, float scale)
    {
        Assert.Equal(0, WalkPose.Frame(distance, true, scale));
        Assert.Equal(0, WalkPose.Frame(distance, false, scale));
    }

    [Fact]
    public void ExtremeFiniteSamplesStayInsideTheWalkingColumns()
    {
        foreach (bool directional in new[] { false, true })
        foreach (float scale in new[] { float.Epsilon, 1f, float.MaxValue })
        foreach (int offset in new[] { int.MinValue, 0, int.MaxValue })
        {
            Assert.InRange(WalkPose.Frame(float.MaxValue, directional, scale, offset), 1, directional ? 8 : 4);
        }
    }
}
