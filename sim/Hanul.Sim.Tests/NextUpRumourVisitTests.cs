using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class NextUpRumourVisitTests
{
    [Theory]
    [InlineData(1, 7, 3, true, true)]
    [InlineData(2, 7, 3, true, false)]
    [InlineData(1, 8, 3, true, false)]
    [InlineData(1, 7, 4, true, false)]
    [InlineData(-1, 7, 3, true, false)]
    [InlineData(1, -1, 3, true, false)]
    [InlineData(1, 7, -1, true, false)]
    [InlineData(1, 7, 3, false, false)]
    public void OnlyTheOriginalReadableVisitMatches(int hero, int rumour, int town, bool canRead, bool expected)
    {
        var original = new NextUpRumourVisit(1, 7, 3);
        Assert.Equal(expected, original.Matches(NextUpRumourVisit.Create(hero, rumour, town, canRead)));
    }

    [Fact]
    public void StaleRowCannotOpenAnotherVisitOrAnUnavailableDossier()
    {
        var queue = new NextUpQueue();
        var original = new NextUpRumourVisit(1, 7, 3);
        NextUpRumourVisit? current = original;
        int opened = 0;
        queue.Refresh(new[] { new NextUpItem("tasks", "scroll", "Investigate", () =>
        {
            if (original.Matches(current))
            {
                opened++;
            }
        }, Identity: original.Identity) });

        long revision = queue.Revision;
        current = new NextUpRumourVisit(1, 7, 4);
        Assert.True(queue.GoAt(0, revision));
        Assert.Equal(0, opened);
        current = new NextUpRumourVisit(2, 7, 3);
        Assert.True(queue.GoAt(0, revision));
        Assert.Equal(0, opened);
        current = NextUpRumourVisit.Create(1, 7, 3, false);
        Assert.True(queue.GoAt(0, revision));
        Assert.Equal(0, opened);
        current = null;
        Assert.True(queue.GoAt(0, revision));
        Assert.Equal(0, opened);
        current = original;
        Assert.True(queue.GoAt(0, revision));
        Assert.Equal(1, opened);
    }

    [Theory]
    [InlineData(2, 7, 3)]
    [InlineData(1, 8, 3)]
    [InlineData(1, 7, 4)]
    public void SameCaptionWithAnotherVisitRejectsOldRevision(int hero, int rumour, int town)
    {
        var queue = new NextUpQueue();
        var original = new NextUpRumourVisit(1, 7, 3);
        var replacement = new NextUpRumourVisit(hero, rumour, town);
        NextUpRumourVisit? opened = null;
        NextUpItem Row(NextUpRumourVisit visit) =>
            new("tasks", "scroll", "Investigate", () => opened = visit, Identity: visit.Identity);

        queue.Refresh(new[] { Row(original) });
        long revision = queue.Revision;
        Assert.True(queue.Refresh(new[] { Row(replacement) }));
        Assert.False(queue.GoAt(0, revision));
        Assert.Null(opened);
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal<NextUpRumourVisit?>(replacement, opened);
    }
}
