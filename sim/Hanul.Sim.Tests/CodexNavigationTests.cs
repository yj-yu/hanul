using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CodexNavigationTests
{
    [Theory]
    [InlineData(0, 3, true, false, -1)]
    [InlineData(2, 3, false, false, -1)]
    [InlineData(1, 3, true, false, 0)]
    [InlineData(1, 3, false, false, 2)]
    [InlineData(0, 3, true, true, 2)]
    [InlineData(2, 3, false, true, 0)]
    [InlineData(0, 1, true, true, -1)]
    [InlineData(0, 1, false, false, -1)]
    [InlineData(-1, 0, false, true, -1)]
    [InlineData(-1, 3, false, false, 0)]
    [InlineData(-1, 3, true, true, 2)]
    [InlineData(4, 3, false, true, 0)]
    public void StepOnlyReturnsAChangedValidIndex(int current, int count, bool back, bool wrap, int expected)
        => Assert.Equal(expected, CodexNavigation.Step(current, count, back, wrap));

    [Theory]
    [InlineData(2, 2, false)]
    [InlineData(2, -1, false)]
    [InlineData(-1, -1, false)]
    [InlineData(-1, 0, true)]
    [InlineData(2, 3, true)]
    public void OnlyRealNewEntriesShouldBeSelected(int selected, int requested, bool expected)
        => Assert.Equal(expected, CodexNavigation.IsNewEntry(selected, requested));
}
