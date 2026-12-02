using Hanul.Shared.Faces;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class TravellerIdlePolicyTests
{
    [Theory]
    [InlineData(true, 40, 9, true)]
    [InlineData(false, 40, 20, false)]
    [InlineData(false, 40, 9, false)]
    [InlineData(true, 40, 20, false)]
    [InlineData(true, 32, 9, false)]
    public void OnlyAuthoredTravelSheetsReceiveIdleDetails(bool travel, int size, int columns, bool expected)
    {
        Assert.Equal(expected, TravellerIdlePolicy.CanRegister(travel, size, columns));
    }

    [Theory]
    [InlineData(1f, 1f, true)]
    [InlineData(0f, 1f, false)]
    [InlineData(1f, 0f, false)]
    [InlineData(0f, 0f, false)]
    [InlineData(0.5f, 1f, false)]
    [InlineData(1f, 0.5f, false)]
    public void IdleDetailsNeverPaintOrMoveTransparentPixels(float first, float second, bool expected)
    {
        Assert.Equal(expected, TravellerIdlePolicy.CanMoveDetail(first, second));
    }
}
