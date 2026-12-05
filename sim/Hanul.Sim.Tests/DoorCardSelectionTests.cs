using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class DoorCardSelectionTests
{
    [Theory]
    [InlineData(0, 1, 8, 0)]
    [InlineData(7, 0, 8, 7)]
    [InlineData(1, 0, 2, 1)]
    [InlineData(-1, 0, 1, -1)]
    [InlineData(8, 2, 3, -1)]
    public void OnlyOldAndNewVisibleRowsNeedRepainting(int current, int requested, int count, int previous)
        => Assert.Equal<(int Previous, int Current)?>((previous, requested), DoorCardSelection.Change(current, requested, count));

    [Theory]
    [InlineData(0, 0, 1)]
    [InlineData(7, 7, 8)]
    [InlineData(0, -1, 8)]
    [InlineData(0, 8, 8)]
    [InlineData(0, 0, 0)]
    public void InvalidOrUnchangedSelectionsNeedNoRepaint(int current, int requested, int count)
        => Assert.Null(DoorCardSelection.Change(current, requested, count));

    [Theory]
    [InlineData(0, 3, true, 2)]
    [InlineData(2, 3, false, 0)]
    [InlineData(0, 1, true, -1)]
    [InlineData(0, 0, false, -1)]
    public void KeyboardWrapsOnlyWhenAChangeIsPossible(int current, int count, bool back, int expected)
        => Assert.Equal(expected, CodexNavigation.Step(current, count, back, wrap: true));
}
