using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class HarbourRoutePageTests
{
    [Theory]
    [InlineData(0, 0, 1, 0, 0)]
    [InlineData(6, 0, 1, 0, 6)]
    [InlineData(7, 0, 2, 0, 5)]
    [InlineData(7, 1, 2, 5, 2)]
    [InlineData(9, 1, 2, 5, 4)]
    [InlineData(10, 1, 2, 5, 5)]
    [InlineData(11, 1, 3, 5, 4)]
    [InlineData(11, 2, 3, 9, 2)]
    [InlineData(13, 2, 3, 9, 4)]
    [InlineData(14, 2, 3, 9, 5)]
    [InlineData(15, 3, 4, 13, 2)]
    public void PagesExposeAllDestinations(int count, int index, int pages, int start, int length)
    {
        Assert.Equal(new HarbourRoutePage(index, pages, start, length), HarbourRoutePage.For(count, index, 8));
    }

    [Theory]
    [InlineData(0, 8, 0)]
    [InlineData(5, 4, 0)]
    [InlineData(9, 7, 1)]
    [InlineData(9, -1, 0)]
    public void RefreshClampsPageWhenChartedRoutesChange(int count, int requested, int expected)
    {
        Assert.Equal(expected, HarbourRoutePage.For(count, requested, 8).Index);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(13)]
    [InlineData(50)]
    public void EveryDestinationAppearsOnceAndActionsAlwaysFit(int count)
    {
        var shown = new List<int>();
        int pages = HarbourRoutePage.For(count, 0, 8).PageCount;
        for (int index = 0; index < pages; index++)
        {
            HarbourRoutePage page = HarbourRoutePage.For(count, index, 8);
            int navigation = (index > 0 ? 1 : 0) + (index + 1 < pages ? 1 : 0);
            Assert.InRange(page.Length + navigation + 2, 2, 8);
            shown.AddRange(Enumerable.Range(page.Start, page.Length));
        }

        Assert.Equal(Enumerable.Range(0, count), shown);
    }

    [Fact]
    public void PagesUseTheMinimumNumberOfClicksWithoutDroppingRoutesOrActions()
    {
        for (int maxChoices = 5; maxChoices <= 16; maxChoices++)
        for (int count = 0; count <= 128; count++)
        {
            int pages = HarbourRoutePage.For(count, 0, maxChoices).PageCount;
            int expectedPages = 1;
            while (count > expectedPages * (maxChoices - 4) + 2)
            {
                expectedPages++;
            }
            Assert.Equal(expectedPages, pages);

            int consumed = 0;
            for (int index = 0; index < pages; index++)
            {
                HarbourRoutePage page = HarbourRoutePage.For(count, index, maxChoices);
                Assert.Equal(index, page.Index);
                Assert.Equal(pages, page.PageCount);
                Assert.Equal(consumed, page.Start);
                int navigation = (index > 0 ? 1 : 0) + (index + 1 < pages ? 1 : 0);
                Assert.InRange(page.Length, count == 0 ? 0 : 1, maxChoices - 2 - navigation);
                consumed += page.Length;
            }
            Assert.Equal(count, consumed);
            Assert.Equal(0, HarbourRoutePage.For(count, int.MinValue, maxChoices).Index);
            Assert.Equal(pages - 1, HarbourRoutePage.For(count, int.MaxValue, maxChoices).Index);
        }
    }
}
