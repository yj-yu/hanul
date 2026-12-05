using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CaravanFacingTests
{
    [Theory]
    [InlineData(0f)]
    [InlineData(0.005f)]
    [InlineData(0.5f)]
    [InlineData(0.995f)]
    [InlineData(1f)]
    public void RoadSamplesStayInsideTheLegAndNeverCollapseAtItsEnds(float progress)
    {
        (float earlier, float later) = CaravanFacing.SampleWindow(progress);
        Assert.InRange(earlier, 0f, progress);
        Assert.InRange(later, progress, 1f);
        Assert.True(later > earlier);
    }

    [Theory]
    [InlineData(10.10f, 10.11f, false, false)]
    [InlineData(10.10f, 10.11f, true, true)]
    [InlineData(10.11f, 10.10f, false, true)]
    [InlineData(10.11f, 10.10f, true, false)]
    [InlineData(10f, 10f, false, false)]
    [InlineData(10f, 10f, true, false)]
    public void SubpixelMovementAndReverseTravelChooseTheCorrectFacing(
        float earlierX, float laterX, bool back, bool expected)
    {
        Assert.Equal(expected, CaravanFacing.FacesLeft(earlierX, laterX, back));
    }

    [Theory]
    [InlineData(0f, false, false)]
    [InlineData(0.25f, false, false)]
    [InlineData(0.75f, false, true)]
    [InlineData(1f, false, true)]
    [InlineData(0f, true, true)]
    [InlineData(1f, true, false)]
    public void ACurvedRoadCanTurnEvenAtItsEndpoints(float progress, bool back, bool expected)
    {
        (float earlier, float later) = CaravanFacing.SampleWindow(progress);
        // Quadratic road with equal endpoint X and a rightward control point.
        static float X(float t) => 20f * t * (1f - t);
        Assert.Equal(expected, CaravanFacing.FacesLeft(X(earlier), X(later), back));
    }
}
