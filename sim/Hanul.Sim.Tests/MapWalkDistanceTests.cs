using System.Numerics;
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

    // Exhaust the combinations, including retained journey flags during simultaneous rest and halt.
    [Theory]
    [InlineData(false, false, false, false, false, false)]
    [InlineData(true, false, false, false, false, true)]
    [InlineData(false, true, false, false, false, false)]
    [InlineData(true, true, false, false, false, false)]
    [InlineData(false, false, true, false, false, false)]
    [InlineData(true, false, true, false, false, false)]
    [InlineData(false, true, true, false, false, false)]
    [InlineData(true, true, true, false, false, false)]
    [InlineData(false, false, false, true, false, false)]
    [InlineData(true, false, false, true, false, false)]
    [InlineData(false, true, false, true, false, false)]
    [InlineData(true, true, false, true, false, false)]
    [InlineData(false, false, true, true, false, false)]
    [InlineData(true, false, true, true, false, false)]
    [InlineData(false, true, true, true, false, false)]
    [InlineData(true, true, true, true, false, false)]
    [InlineData(false, false, false, false, true, false)]
    [InlineData(true, false, false, false, true, false)]
    [InlineData(false, true, false, false, true, false)]
    [InlineData(true, true, false, false, true, false)]
    [InlineData(false, false, true, false, true, false)]
    [InlineData(true, false, true, false, true, false)]
    [InlineData(false, true, true, false, true, false)]
    [InlineData(true, true, true, false, true, false)]
    [InlineData(false, false, false, true, true, false)]
    [InlineData(true, false, false, true, true, false)]
    [InlineData(false, true, false, true, true, false)]
    [InlineData(true, true, false, true, true, false)]
    [InlineData(false, false, true, true, true, false)]
    [InlineData(true, false, true, true, true, false)]
    [InlineData(false, true, true, true, true, false)]
    [InlineData(true, true, true, true, true, false)]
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
    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(0.25f, 24f)]
    [InlineData(0.5f, 48f)]
    [InlineData(1f, 96f)]
    [InlineData(-1f, 0f)]
    [InlineData(2f, 96f)]
    public void StraightCurveKeepsTheExistingDistance(float progress, float expected)
    {
        Assert.Equal(expected, MapWalkDistance.AlongCurve(Vector2.Zero, new(48f, 0f), new(96f, 0f), progress));
    }

    [Fact]
    public void BentRoadUsesItsTravelledLengthInsteadOfItsChord()
    {
        Vector2 start = Vector2.Zero;
        Vector2 control = new(48f, 48f);
        Vector2 end = new(96f, 0f);
        float total = MapWalkDistance.AlongCurve(start, control, end, 1f);
        Assert.InRange(total, 110.1f, 110.3f);
        Assert.InRange(MapWalkDistance.AlongCurve(start, control, end, 0.5f), 55f, 55.2f);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(24f)]
    [InlineData(96f)]
    public void DistanceNeverRewindsAndAgreesWhenRoadIsReversed(float bend)
    {
        Vector2 start = Vector2.Zero;
        Vector2 control = new(48f, bend);
        Vector2 end = new(96f, 0f);
        float total = MapWalkDistance.AlongCurve(start, control, end, 1f);
        float previous = 0f;
        for (int i = 0; i <= 100; i++)
        {
            float progress = i / 100f;
            float forward = MapWalkDistance.AlongCurve(start, control, end, progress);
            float reverse = MapWalkDistance.AlongCurve(end, control, start, 1f - progress);
            Assert.InRange(forward, previous, total);
            Assert.InRange(MathF.Abs(forward + reverse - total), 0f, 0.001f);
            previous = forward;
        }
    }
}
