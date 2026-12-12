using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class NextUpManorOfferTests
{
    [Theory]
    [InlineData(1, 20, 3, false, null, true)]
    [InlineData(2, 20, 3, false, null, false)]
    [InlineData(1, 21, 3, false, null, false)]
    [InlineData(1, 20, 4, false, null, false)]
    [InlineData(1, 20, 3, true, null, false)]
    [InlineData(1, 20, 3, false, "silver", false)]
    [InlineData(1, 20, 3, false, "taken", false)]
    [InlineData(1, 20, 3, false, "here", false)]
    [InlineData(1, 20, 3, false, "place", false)]
    [InlineData(-1, 20, 3, false, null, false)]
    [InlineData(1, 20, -1, false, null, false)]
    public void FoundingRecommendationRequiresTheOriginalStillAvailableOffer(
        int hero, int player, int region, bool hasManor, string? obstacle, bool expected)
    {
        var offered = new NextUpManorOffer(1, 20, 3);
        Assert.Equal(expected, offered.Matches(NextUpManorOffer.Create(hero, player, region, hasManor, obstacle)));
    }

    [Fact]
    public void ChangedRegionBeforeRefreshCannotSpendSilverThroughOldRecommendation()
    {
        var queue = new NextUpQueue();
        var offered = new NextUpManorOffer(1, 20, 3);
        NextUpManorOffer? current = offered;
        int founded = -1;
        queue.Refresh(new[] { new NextUpItem("tasks", "crown", "Found manor", () =>
        {
            if (offered.Matches(current))
            {
                founded = offered.RegionId;
            }
        }, Identity: offered.Identity) });

        current = new NextUpManorOffer(1, 20, 4);
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal(-1, founded);
        current = null;
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal(-1, founded);
        current = offered;
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal(3, founded);
    }

    [Theory]
    [InlineData(2, 20, 3)]
    [InlineData(1, 21, 3)]
    [InlineData(1, 20, 4)]
    public void ReplacementWithIdenticalCaptionRejectsOldRow(int hero, int player, int region)
    {
        var queue = new NextUpQueue();
        var original = new NextUpManorOffer(1, 20, 3);
        var replacement = new NextUpManorOffer(hero, player, region);
        NextUpManorOffer? selected = null;
        NextUpItem Row(NextUpManorOffer offer) =>
            new("tasks", "crown", "Same place", () => selected = offer, Identity: offer.Identity);

        queue.Refresh(new[] { Row(original) });
        long revision = queue.Revision;
        Assert.True(queue.Refresh(new[] { Row(replacement) }));
        Assert.False(queue.GoAt(0, revision));
        Assert.Null(selected);
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal<NextUpManorOffer?>(replacement, selected);
    }
}
