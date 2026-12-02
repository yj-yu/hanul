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

    [Fact]
    public void ArmyUsesFittedDistanceWithoutCameraZoom()
    {
        Assert.Equal(30f, MapWalkDistance.AtProgress(120f, 0.25f));
        Assert.Equal(0f, MapWalkDistance.AtProgress(0f, 0.25f));
        Assert.Equal(0f, MapWalkDistance.AtProgress(-10f, 0.25f));
    }
}
