using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class RoadRiderPickingTests
{
    [Fact]
    public void PointerCanChooseTheSecondNearestTraveller()
    {
        Assert.False(RoadRiderPicking.PreferHit(false, 4f, 10f, float.PositiveInfinity));
        Assert.True(RoadRiderPicking.PreferHit(true, 900f, 20f, float.PositiveInfinity));
    }

    [Theory]
    [InlineData(12f, 20f, true)] // spatial: smaller camera depth
    [InlineData(20f, 12f, false)]
    [InlineData(-60f, -40f, true)] // flat: larger feet Y
    [InlineData(-40f, -60f, false)]
    [InlineData(12f, 12f, false)]
    public void OverlappingHitsPreferTheFrontTraveller(float depth, float bestDepth, bool expected)
    {
        Assert.Equal(expected, RoadRiderPicking.PreferHit(true, 100f, depth, bestDepth));
    }

    [Theory]
    [InlineData(0f, true)]
    [InlineData(1023f, true)]
    [InlineData(1024f, false)]
    [InlineData(1025f, false)]
    [InlineData(-1f, false)]
    [InlineData(float.NaN, false)]
    [InlineData(float.PositiveInfinity, false)]
    public void ClickingNeverExtendsTheExistingInteractionReach(float distanceSquared, bool expected)
    {
        Assert.Equal(expected, RoadRiderPicking.CanReach(distanceSquared));
        Assert.Equal(expected, RoadRiderPicking.PreferHit(true, distanceSquared, 0f, float.PositiveInfinity));
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void InvalidDepthCannotWin(float depth)
    {
        Assert.False(RoadRiderPicking.PreferHit(true, 100f, depth, float.PositiveInfinity));
    }
}
