using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class TownWalkDistanceTests
{
    [Theory]
    [InlineData(15, 52f)]
    [InlineData(30, 52f)]
    [InlineData(60, 52f)]
    [InlineData(120, 52f)]
    [InlineData(30, 41.6f)]
    public void HeldDirectionMovesAtWorldSpeedAcrossFrameRates(int fps, float speed)
    {
        float distance = 0f;
        for (int frame = 0; frame < fps; frame++)
        {
            distance += TownWalkDistance.Step(speed, 1f / fps, 1f, heldDirection: true);
        }

        Assert.InRange(distance, speed - 0.001f, speed + 0.001f);
    }

    [Theory]
    [InlineData(0.1f, 2.5f, 2.5f)]
    [InlineData(0.025f, 8f, 1.3f)]
    [InlineData(0.1f, 0.25f, 0.25f)]
    [InlineData(0.1f, 0f, 0f)]
    public void ClickMovementNeverOvershoots(float delta, float remaining, float expected)
    {
        float distance = TownWalkDistance.Step(52f, delta, remaining, heldDirection: false);
        Assert.InRange(distance, expected - 0.0001f, expected + 0.0001f);
    }

    [Fact]
    public void LongFrameDoesNotProduceALargeHeldKeyCollisionStep()
    {
        Assert.Equal(4f, TownWalkDistance.Step(52f, 1f, 1f, heldDirection: true));
        Assert.Equal(0f, TownWalkDistance.Step(52f, 0f, 1f, heldDirection: true));
        Assert.Equal(0f, TownWalkDistance.Step(52f, 0.1f, 0f, heldDirection: true));
    }
}
