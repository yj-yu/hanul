using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class HarbourRoutePageTests
{
    [Theory]
    [InlineData(0, 0, 1, 0, 0)]
    [InlineData(6, 0, 1, 0, 6)]
    [InlineData(7, 0, 2, 0, 4)]
    [InlineData(7, 1, 2, 4, 3)]
    [InlineData(13, 2, 4, 8, 4)]
    [InlineData(13, 3, 4, 12, 1)]
    public void PagesExposeAllDestinations(int count, int index, int pages, int start, int length)
    {
        Assert.Equal(new HarbourRoutePage(index, pages, start, length), HarbourRoutePage.For(count, index, 8));
    }

    [Theory]
    [InlineData(0, 8, 0)]
    [InlineData(5, 4, 0)]
    [InlineData(9, 7, 2)]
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
}
