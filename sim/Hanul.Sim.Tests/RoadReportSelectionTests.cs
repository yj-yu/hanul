using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class RoadReportSelectionTests
{
    [Theory]
    [InlineData(3, 3, 9, 9, true)]
    [InlineData(0, 0, 0, 0, true)]
    [InlineData(3, 3, 9, 4, false)]
    [InlineData(3, 3, 9, -1, false)]
    [InlineData(3, 8, 9, 9, false)]
    [InlineData(3, 3, -1, -1, false)]
    [InlineData(-1, -1, 9, 9, false)]
    public void ComparisonRequiresTheOriginallyOfferedHeroAndDestination(
        int offeredHero, int currentHero, int offeredDestination, int currentDestination, bool expected)
    {
        Assert.Equal(expected, RoadReportSelection.CanCompare(offeredHero, currentHero, offeredDestination, currentDestination));
    }
}
