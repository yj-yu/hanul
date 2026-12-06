using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class EscortWaitSelectionTests
{
    [Theory]
    [InlineData(0, 0, null, null, true)]
    [InlineData(3, 3, 9, 9, true)]
    [InlineData(3, 3, null, 9, false)]
    [InlineData(3, 3, 9, null, false)]
    [InlineData(3, 3, 9, 4, false)]
    [InlineData(3, 8, null, null, false)]
    [InlineData(3, 8, 9, 9, false)]
    [InlineData(-1, -1, null, null, false)]
    public void OnlyTheOfferedTravellerAndUnchangedWaitMayApply(
        int offeredHero, int currentHero, int? offeredWait, int? currentWait, bool expected)
    {
        Assert.Equal(expected, EscortWaitSelection.CanApply(offeredHero, currentHero, offeredWait, currentWait));
    }
}
