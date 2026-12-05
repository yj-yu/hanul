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

    [Theory]
    [InlineData(3f, 1f)]
    [InlineData(7f, 1f)]
    [InlineData(3f, -1f)]
    [InlineData(7f, -1f)]
    public void ApproachToRestSlowsBeforeFeetArePlanted(float reach, float direction)
    {
        float edge = MathF.Asin(0.8f);
        var early = EstateWalkerPace.Sample(direction * (edge - 0.02f), reach);
        var near = EstateWalkerPace.Sample(direction * (edge - 0.01f), reach);
        var rest = EstateWalkerPace.Sample(direction * (edge + 0.01f), reach);
        Assert.True(early.Moving);
        Assert.True(near.Moving);
        Assert.False(rest.Moving);
        Assert.Equal(direction * reach, rest.Offset);
        float finalStep = MathF.Abs(rest.Offset - near.Offset);
        Assert.InRange(finalStep, 0f, reach * 0.0002f);
        Assert.True(finalStep < MathF.Abs(near.Offset - early.Offset));
    }

    [Theory]
    [InlineData(3f)]
    [InlineData(7f)]
    public void EasedWalkStaysMonotonicAndWithinWorkplace(float reach)
    {
        float edge = MathF.Asin(0.8f);
        float previous = -reach;
        for (int i = 0; i <= 40; i++)
        {
            float angle = edge * (i / 20f - 1f);
            float offset = EstateWalkerPace.Sample(angle, reach).Offset;
            Assert.InRange(offset, previous - 0.00001f, reach + 0.00001f);
            Assert.Equal(-offset, EstateWalkerPace.Sample(-angle, reach).Offset, 5);
            previous = offset;
        }
    }

    [Theory]
    [InlineData(23f, 2f, true, 1f)]
    [InlineData(23f, 0f, true, 23f)]
    [InlineData(23f, 2f, false, 23f)]
    [InlineData(23f, 33f, true, 23f)]
    [InlineData(23f, 32f, true, 7f)]
    [InlineData(23f, -1f, true, 23f)]
    [InlineData(23f, float.NaN, true, 23f)]
    [InlineData(23f, float.PositiveInfinity, true, 23f)]
    [InlineData(float.NaN, 2f, true, 2f)]
    public void StrideWrapsAndIgnoresDiscontinuousSamples(float previous, float step, bool moving, float expected)
    {
        Assert.Equal(expected, EstateWalkerPace.AdvanceStride(previous, step, moving, 32f));
    }

    [Fact]
    public void SmallStepsStillAdvanceAfterVeryLongSessions()
    {
        // At this magnitude a quarter-pixel step disappears when added to an unbounded float.
        float distance = 16_777_216f;
        Assert.Equal(distance, distance + 0.25f);
        float phase = EstateWalkerPace.AdvanceStride(distance, 0.25f, true, 32f);
        Assert.Equal(distance % 24f + 0.25f, phase);

        for (int i = 0; i < 100_000; i++)
        {
            phase = EstateWalkerPace.AdvanceStride(phase, 0.25f, true, 32f);
            Assert.True(phase >= 0f && phase < 24f);
        }
        float expected = (distance % 24f + 0.25f + 25_000f) % 24f;
        Assert.Equal(expected, phase);
        Assert.Equal(WalkPose.Frame(expected, true), WalkPose.Frame(phase, true));
        Assert.Equal(WalkPose.Frame(expected, false), WalkPose.Frame(phase, false));
    }

    [Fact]
    public void ZeroReachNeverWalks()
    {
        var sample = EstateWalkerPace.Sample(0f, 0f);
        Assert.False(sample.Moving);
        Assert.Equal(0f, sample.Offset);
    }
}
