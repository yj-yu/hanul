using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class WaypointTravelBudgetTests
{
    [Fact]
    public void CoincidentWaypointDoesNotStopOrSpendMovement()
    {
        var budget = new WaypointTravelBudget(5f);
        Assert.Equal(0f, budget.Take(0f, out bool reached));
        Assert.True(reached);
        Assert.Equal(5f, budget.Remaining);
        Assert.Equal(5f, budget.Take(10f, out reached));
        Assert.False(reached);
        Assert.Equal(0f, budget.Remaining);
    }

    [Fact]
    public void LeftoverMovementContinuesThroughSeveralWaypoints()
    {
        var budget = new WaypointTravelBudget(12f);
        Assert.Equal(2f, budget.Take(2f, out bool reached));
        Assert.True(reached);
        Assert.Equal(4f, budget.Take(4f, out reached));
        Assert.True(reached);
        Assert.Equal(6f, budget.Take(10f, out reached));
        Assert.False(reached);
        Assert.Equal(0f, budget.Remaining);
    }

    [Fact]
    public void ExactArrivalConsumesTheBudget()
    {
        var budget = new WaypointTravelBudget(3f);
        Assert.Equal(3f, budget.Take(3f, out bool reached));
        Assert.True(reached);
        Assert.Equal(0f, budget.Remaining);
    }

    [Fact]
    public void NearWaypointIsTraversedRatherThanSkipped()
    {
        var budget = new WaypointTravelBudget(1f);
        Assert.Equal(0.5f, budget.Take(0.5f, out bool reached));
        Assert.True(reached);
        Assert.Equal(0.5f, budget.Remaining);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void InvalidFrameBudgetCannotMoveCart(float distance)
    {
        var budget = new WaypointTravelBudget(distance);
        Assert.Equal(0f, budget.Take(1f, out bool reached));
        Assert.False(reached);
        Assert.Equal(0f, budget.Remaining);
    }

    [Theory]
    [InlineData(-1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void InvalidWaypointDoesNotSpendBudget(float distance)
    {
        var budget = new WaypointTravelBudget(2f);
        Assert.Equal(0f, budget.Take(distance, out bool reached));
        Assert.False(reached);
        Assert.Equal(2f, budget.Remaining);
    }
}
