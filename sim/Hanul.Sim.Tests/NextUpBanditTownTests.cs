using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class NextUpBanditTownTests
{
    [Theory]
    [InlineData(1, 3, false, false, false, false, true)]
    [InlineData(2, 3, false, false, false, false, false)]
    [InlineData(1, 4, false, false, false, false, false)]
    [InlineData(-1, 3, false, false, false, false, false)]
    [InlineData(1, -1, false, false, false, false, false)]
    [InlineData(1, 3, true, false, false, false, false)]
    [InlineData(1, 3, false, true, false, false, false)]
    [InlineData(1, 3, false, false, true, false, false)]
    [InlineData(1, 3, false, false, false, true, false)]
    public void RecommendationMatchesOnlyItsOriginalAvailableContext(int hero, int town, bool field, bool inn,
        bool battle, bool autoResolve, bool expected)
    {
        var original = new NextUpBanditTown(1, 3);
        Assert.Equal(expected, original.Matches(NextUpBanditTown.Create(hero, town, field, inn, battle, autoResolve)));
    }

    [Fact]
    public void StaleRowCannotOpenBountiesInAnotherTownOrWhenOffersDisappear()
    {
        var queue = new NextUpQueue();
        var original = new NextUpBanditTown(1, 3);
        NextUpBanditTown? current = original;
        int openedTown = -1;
        queue.Refresh(new[] { new NextUpItem("tasks", "scroll", "Bounties", () =>
        {
            if (original.Matches(current))
            {
                openedTown = original.Town;
            }
        }, Identity: original.Identity) });

        current = new NextUpBanditTown(1, 4);
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal(-1, openedTown);
        current = null;
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal(-1, openedTown);
        current = original;
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal(3, openedTown);
    }

    [Theory]
    [InlineData(2, 3)]
    [InlineData(1, 4)]
    public void SameCaptionWithDifferentTargetInvalidatesPreviousRevision(int hero, int town)
    {
        var queue = new NextUpQueue();
        var original = new NextUpBanditTown(1, 3);
        var replacement = new NextUpBanditTown(hero, town);
        NextUpBanditTown? opened = null;
        NextUpItem Row(NextUpBanditTown offer) =>
            new("tasks", "scroll", "Bounties", () => opened = offer, Identity: offer.Identity);

        queue.Refresh(new[] { Row(original) });
        long revision = queue.Revision;
        Assert.True(queue.Refresh(new[] { Row(replacement) }));
        Assert.False(queue.GoAt(0, revision));
        Assert.Null(opened);
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal<NextUpBanditTown?>(replacement, opened);
    }
}
