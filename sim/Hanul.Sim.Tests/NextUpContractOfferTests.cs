using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class NextUpContractOfferTests
{
    [Theory]
    [InlineData(1, 2, -1, 3, null, true)]
    [InlineData(4, 2, -1, 3, null, false)]
    [InlineData(1, 5, -1, 3, null, false)]
    [InlineData(1, 2, -1, 6, null, false)]
    [InlineData(1, 2, 3, 3, null, false)]
    [InlineData(1, 2, 6, 3, null, false)]
    [InlineData(1, 2, -1, 3, "peace", false)]
    [InlineData(1, 2, -1, 3, "silver", false)]
    [InlineData(1, 2, -1, 3, "band", false)]
    [InlineData(-1, 2, -1, 3, null, false)]
    [InlineData(1, -1, -1, 3, null, false)]
    [InlineData(1, 2, -1, -1, null, false)]
    public void InvitationCanOnlyAcceptTheStillAvailableOriginalOffer(
        int hero, int army, int employer, int faction, string? obstacle, bool expected)
    {
        var offered = new NextUpContractOffer(1, 2, 3);
        var current = NextUpContractOffer.Create(hero, army, employer, faction, obstacle);
        Assert.Equal(expected, offered.Matches(current));
    }

    [Fact]
    public void AReplacementWithTheSameCourtNameInvalidatesTheOldRow()
    {
        var queue = new NextUpQueue();
        var original = new NextUpContractOffer(1, 2, 3);
        var replacement = new NextUpContractOffer(1, 2, 4);
        int accepted = -1;
        NextUpItem Row(NextUpContractOffer offer) =>
            new("tasks", "scroll", "Same court", () => accepted = offer.FactionId,
                Identity: $"contract:{offer.HeroId}:{offer.ArmyId}:{offer.FactionId}");

        queue.Refresh(new[] { Row(original) });
        long revision = queue.Revision;
        Assert.True(queue.Refresh(new[] { Row(replacement) }));
        Assert.False(queue.GoAt(0, revision));
        Assert.Equal(-1, accepted);
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal(4, accepted);
    }
}
