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

    [Fact]
    public void JournalTabsOnlyTurnToADifferentPage()
    {
        // Mouse tabs and number keys both use the same six-page navigation.
        const int pages = 6;
        for (int current = 0; current < pages; current++)
        {
            for (int requested = 0; requested < pages; requested++)
            {
                Assert.Equal(requested == current ? -1 : requested,
                    CodexNavigation.SelectPage(current, requested, pages));
            }
        }
    }

    [Theory]
    [InlineData(0, -1, 6, -1)]
    [InlineData(5, 6, 6, -1)]
    [InlineData(2, -1, 6, 0)]
    [InlineData(2, 6, 6, 5)]
    [InlineData(0, 0, 1, -1)]
    [InlineData(-1, 0, 0, -1)]
    [InlineData(-1, 0, 6, 0)]
    public void PageSelectionClampsBeforeCheckingForANoOp(int current, int requested, int count, int expected)
        => Assert.Equal(expected, CodexNavigation.SelectPage(current, requested, count));

    [Theory]
    [InlineData(2, 2, false)]
    [InlineData(2, -1, false)]
    [InlineData(-1, -1, false)]
    [InlineData(-1, 0, true)]
    [InlineData(2, 3, true)]
    public void OnlyRealNewEntriesShouldBeSelected(int selected, int requested, bool expected)
        => Assert.Equal(expected, CodexNavigation.IsNewEntry(selected, requested));
}
