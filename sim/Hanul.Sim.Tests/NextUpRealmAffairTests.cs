using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class NextUpRealmAffairTests
{
    private static PendingAffair Affair(int id = 12, int kind = 2, int faction = 3, int region = 5,
        int raised = 10, int due = 22) => new(id, kind, faction, region, raised, due);

    private static NextUpRealmAffair? Resolve(PendingAffair? pending, int hero = 7, int player = 3,
        int faction = 3, bool rules = true, int day = 20, int owner = 3, bool known = true) =>
        NextUpRealmAffair.Resolve(pending, hero, player, faction, rules, day, owner, known);

    [Theory]
    [InlineData(-1)]
    [InlineData(7)]
    public void FactionPlayerAndRulingHeroCanAnswer(int hero)
    {
        var target = Resolve(Affair(), hero: hero)!.Value;
        Assert.Equal(hero, target.Hero);
        Assert.Equal(12, target.PendingId);
        Assert.Equal(3, target.Faction);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("expired")]
    [InlineData("past")]
    [InlineData("unknown")]
    [InlineData("id")]
    [InlineData("kind")]
    [InlineData("region")]
    [InlineData("authority")]
    [InlineData("other-court")]
    [InlineData("wrong-player")]
    [InlineData("no-court")]
    [InlineData("lost-region")]
    public void UnavailableAffairCannotBeOpenedOrAnswered(string reason)
    {
        var result = reason switch
        {
            "missing" => Resolve(null),
            "expired" => Resolve(Affair(), day: 22),
            "past" => Resolve(Affair(), day: 23),
            "unknown" => Resolve(Affair(), known: false),
            "id" => Resolve(Affair(id: -1)),
            "kind" => Resolve(Affair(kind: -1)),
            "region" => Resolve(Affair(region: -1)),
            "authority" => Resolve(Affair(), rules: false),
            "other-court" => Resolve(Affair(faction: 4)),
            "wrong-player" => Resolve(Affair(), player: 4),
            "no-court" => Resolve(Affair(), faction: -1),
            "lost-region" => Resolve(Affair(), owner: 4),
            _ => throw new System.ArgumentOutOfRangeException(nameof(reason)),
        };
        Assert.Null(result);
    }

    [Theory]
    [InlineData("id")]
    [InlineData("kind")]
    [InlineData("region")]
    [InlineData("raised")]
    [InlineData("due")]
    [InlineData("hero")]
    [InlineData("court")]
    public void ChangedContextCannotReuseDisplayedAffair(string change)
    {
        var shown = Resolve(Affair())!.Value;
        var current = change switch
        {
            "id" => Resolve(Affair(id: 13)),
            "kind" => Resolve(Affair(kind: 3)),
            "region" => Resolve(Affair(region: 6)),
            "raised" => Resolve(Affair(raised: 11)),
            "due" => Resolve(Affair(due: 23)),
            "hero" => Resolve(Affair(), hero: 8),
            "court" => Resolve(Affair(faction: 4), player: 4, faction: 4, owner: 4),
            _ => throw new System.ArgumentOutOfRangeException(nameof(change)),
        };
        Assert.NotNull(current);
        Assert.False(shown.Matches(current));
        Assert.NotEqual(shown.Identity, current!.Value.Identity);
    }

    [Fact]
    public void CountdownDoesNotChangeIdentityUntilDueDay()
    {
        var shown = Resolve(Affair())!.Value;
        Assert.True(shown.Matches(Resolve(Affair(), day: 21)));
        Assert.False(shown.Matches(Resolve(Affair(), day: 22)));
    }

    [Fact]
    public void SecondRowRemainsSelectedAfterRemovalOrReordering()
    {
        var first = Resolve(Affair())!.Value;
        var second = Resolve(Affair(id: 13))!.Value;
        Assert.Equal(1, NextUpRealmAffair.IndexOf(new[] { first, second }, second));
        Assert.Equal(0, NextUpRealmAffair.IndexOf(new[] { second, first }, second));
        Assert.Equal(0, NextUpRealmAffair.IndexOf(new[] { second }, second));
        Assert.Equal(-1, NextUpRealmAffair.IndexOf(new[] { first }, second));
        Assert.Equal(-1, NextUpRealmAffair.IndexOf(System.Array.Empty<NextUpRealmAffair>(), second));
    }

    [Fact]
    public void SameCaptionReplacementDoesNotAcquireOldSelection()
    {
        var shown = Resolve(Affair())!.Value;
        var replacement = Resolve(Affair(id: 13))!.Value;
        Assert.Equal(-1, NextUpRealmAffair.IndexOf(new[] { replacement }, shown));
        var queue = new NextUpQueue();
        int opened = -1;
        NextUpItem Row(NextUpRealmAffair target) => new("realm", "crown", "Affair, 2 days left",
            () => opened = target.PendingId, Identity: target.Identity);
        queue.Refresh(new[] { Row(shown) });
        long revision = queue.Revision;
        Assert.True(queue.Refresh(new[] { Row(replacement) }));
        Assert.False(queue.GoAt(0, revision));
        Assert.Equal(-1, opened);
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal(13, opened);
    }

    [Fact]
    public void DelayedActionRechecksOwnershipAndPendingIdentity()
    {
        PendingAffair? pending = Affair();
        int owner = 3;
        var shown = Resolve(pending)!.Value;
        int opened = -1;
        var queue = new NextUpQueue();
        queue.Refresh(new[] { new NextUpItem("realm", "crown", "Affair", () =>
        {
            if (shown.Matches(Resolve(pending, owner: owner)))
                opened = shown.PendingId;
        }, Identity: shown.Identity) });
        owner = 4;
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal(-1, opened);
        owner = 3;
        pending = null;
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal(-1, opened);
        pending = Affair(id: 13);
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal(-1, opened);
        pending = Affair();
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal(12, opened);
    }
}
