using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class NextUpPilgrimAccountIdentityTests
{
    private const int Hero = 1;
    private static PilgrimAccountOffer Offer => new(7, 4, 10, 12, 3);

    private static NextUpItem Row(int hero, PilgrimAccountOffer offer, Action go) =>
        new("travel", "scroll", "Hear account", go, Identity: NextUpPilgrimAccountIdentity.For(hero, offer));

    [Theory]
    [InlineData("hero")]
    [InlineData("witness")]
    [InlineData("shrine")]
    [InlineData("completed-day")]
    [InlineData("lore")]
    [InlineData("meeting")]
    public void AChangedAccountRejectsADelayedPressEvenWithTheSameLabel(string change)
    {
        var original = Offer;
        int hero = change == "hero" ? 2 : Hero;
        var replacement = change switch
        {
            "witness" => original with { Witness = 8 },
            "shrine" => original with { Shrine = 5 },
            "completed-day" => original with { CompletedDay = 11 },
            "lore" => original with { Lore = 13 },
            "meeting" => original with { Meeting = 6 },
            _ => original,
        };
        var queue = new NextUpQueue();
        int oldCalls = 0;
        int newCalls = 0;

        Assert.True(queue.Refresh(new[] { Row(Hero, original, () => oldCalls++) }));
        long revision = queue.Revision;
        Assert.NotEqual(NextUpPilgrimAccountIdentity.For(Hero, original),
            NextUpPilgrimAccountIdentity.For(hero, replacement));
        Assert.True(queue.Refresh(new[] { Row(hero, replacement, () => newCalls++) }));
        Assert.False(queue.GoAt(0, revision));
        Assert.Equal(0, oldCalls);
        Assert.Equal(0, newCalls);
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal(0, oldCalls);
        Assert.Equal(1, newCalls);
    }

    [Fact]
    public void TheSameAccountKeepsItsRevisionAndRefreshesItsAction()
    {
        var queue = new NextUpQueue();
        int oldCalls = 0;
        int newCalls = 0;
        Assert.True(queue.Refresh(new[] { Row(Hero, Offer, () => oldCalls++) }));
        long revision = queue.Revision;
        Assert.False(queue.Refresh(new[] { Row(Hero, Offer, () => newCalls++) }));
        Assert.Equal(revision, queue.Revision);
        Assert.True(queue.GoAt(0, revision));
        Assert.Equal(0, oldCalls);
        Assert.Equal(1, newCalls);
    }

    [Fact]
    public void AnAccountThatDisappearsCannotBeHeardByItsOldRow()
    {
        var queue = new NextUpQueue();
        int calls = 0;
        var row = Row(Hero, Offer, () => calls++);
        Assert.True(queue.Refresh(new[] { row }));
        long revision = queue.Revision;
        Assert.True(queue.Refresh(System.Array.Empty<NextUpItem>()));
        Assert.False(queue.GoAt(0, revision));
        Assert.True(queue.Refresh(new[] { row }));
        Assert.False(queue.GoAt(0, revision));
        Assert.Equal(0, calls);
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal(1, calls);
    }
}
