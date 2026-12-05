using Hanul.Shared.Faces;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class TravellerIdleTimingTests
{
    [Theory]
    [InlineData(0.0, 0, false, 0)]
    [InlineData(3.17, 0, false, 1)]
    [InlineData(1.5, 0, false, 2)]
    [InlineData(8.4, 0, false, 3)]
    [InlineData(0.0, 5, false, 2)]
    [InlineData(8.4, 0, true, 0)]
    [InlineData(1.5, 0, true, 0)]
    [InlineData(3.17, 0, true, 0)]
    [InlineData(double.NaN, 5, false, 0)]
    [InlineData(double.PositiveInfinity, 5, false, 0)]
    [InlineData(double.NegativeInfinity, 5, false, 0)]
    [InlineData(-1.0, 5, false, 0)]
    [InlineData(1.5, -1, false, 0)]
    public void IdlePoseRespectsMotionSettingsAndValidInputs(double seconds, int personId, bool still, int expected)
    {
        Assert.Equal(expected, TravellerIdleTiming.Frame(seconds, personId, still));
    }

    [Fact]
    public void LargeElapsedTimeDoesNotEraseIndividualOffsets()
    {
        // At this magnitude float addition loses sub-second offsets.
        const float elapsed = 16777216f;
        Assert.Equal(0, TravellerIdleTiming.Frame(elapsed, 0, false));
        Assert.Equal(2, TravellerIdleTiming.Frame(elapsed, 7, false));
        Assert.Equal(0, TravellerIdleTiming.Frame(elapsed, 7, true));
    }
}
