using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class MapWalkDistanceTests
{
    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(0.25f, 24f)]
    [InlineData(0.5f, 48f)]
    [InlineData(0.75f, 72f)]
    [InlineData(1f, 96f)]
    [InlineData(-1f, 0f)]
    [InlineData(2f, 96f)]
    public void TravellerPhaseUsesMonotonicRouteProgress(float progress, float expected)
    {
        Assert.Equal(expected, MapWalkDistance.AtProgress(96f, 1f, progress));
    }

    [Theory]
    [InlineData(true, false, false, false, false, true)] // walking on land
    [InlineData(false, false, false, false, false, false)] // no journey
    [InlineData(true, false, false, true, false, false)] // stopped on the road
    [InlineData(true, false, false, false, true, false)] // sleeping on the road
    [InlineData(true, false, true, false, false, false)] // embarking
    [InlineData(true, true, false, false, false, false)] // disembarking
    [InlineData(true, true, true, false, false, false)] // at sea
    public void TravellerWalksOnlyOnAnUninterruptedLandJourney(bool travelling, bool fromSea, bool toSea,
        bool halted, bool resting, bool expected)
    {
        Assert.Equal(expected, MapWalkDistance.ShouldWalk(travelling, fromSea, toSea, halted, resting));
    }

    [Fact]
    public void ArmyUsesFittedDistanceWithoutCameraZoom()
    {
        Assert.Equal(30f, MapWalkDistance.AtProgress(120f, 0.25f));
        Assert.Equal(0f, MapWalkDistance.AtProgress(0f, 0.25f));
        Assert.Equal(0f, MapWalkDistance.AtProgress(-10f, 0.25f));
    }
}
