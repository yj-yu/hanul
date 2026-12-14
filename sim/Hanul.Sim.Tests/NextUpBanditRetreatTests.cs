using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign.People;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class NextUpBanditRetreatTests
{
    private static readonly JournalEntry Retreat = new(10, JournalKind.BanditRetreat, 3, 120, 7);

    private static NextUpBanditRetreat? Resolve(int hero = 1, int origin = 3, JournalEntry? entry = null,
        int blocked = 4, int[]? stops = null, int leg = -1, bool pending = false, bool auto = false, bool inn = false) =>
        NextUpBanditRetreat.Resolve(hero, origin, entry ?? Retreat, blocked, stops, leg, pending, auto, inn);

    [Fact]
    public void DirectRetreatNamesTheBlockedStop()
    {
        var target = Resolve()!.Value;
        Assert.Equal(4, target.Destination);
        Assert.Null(target.PinnedStops);
        Assert.True(target.Matches(Resolve()));
    }

    [Fact]
    public void PinnedRetreatNamesTheFinalStopAndIgnoresCompletedLegs()
    {
        var target = Resolve(stops: new[] { 3, 4, 5, 6 }, leg: 1)!.Value;
        Assert.Equal(6, target.Destination);
        Assert.Equal("4,5,6", target.PinnedStops);
        var current = Resolve(stops: new[] { 4, 5, 6 }, leg: 0);
        Assert.True(target.Matches(current));
        Assert.Equal(target.Identity, current!.Value.Identity);
    }

    [Theory]
    [InlineData("hero")]
    [InlineData("origin")]
    [InlineData("direction")]
    [InlineData("travel")]
    [InlineData("battle")]
    [InlineData("auto")]
    [InlineData("inn")]
    [InlineData("way")]
    [InlineData("day")]
    [InlineData("departure")]
    [InlineData("kind")]
    [InlineData("cleared")]
    [InlineData("different-final")]
    [InlineData("different-route")]
    [InlineData("reversed")]
    [InlineData("off-route")]
    public void ChangedContextCannotExecuteTheOldComparison(string change)
    {
        var offered = Resolve(stops: new[] { 4, 5, 6 }, leg: 0)!.Value;
        NextUpBanditRetreat? current = change switch
        {
            "hero" => Resolve(hero: 2, stops: new[] { 4, 5, 6 }, leg: 0),
            "origin" => Resolve(origin: 4, entry: Retreat with { Region = 4 }, blocked: 3),
            "direction" => Resolve(blocked: 2),
            "travel" => Resolve(blocked: -1),
            "battle" => Resolve(pending: true, stops: new[] { 4, 5, 6 }, leg: 0),
            "auto" => Resolve(auto: true, stops: new[] { 4, 5, 6 }, leg: 0),
            "inn" => Resolve(inn: true, stops: new[] { 4, 5, 6 }, leg: 0),
            "way" => Resolve(entry: Retreat with { Value = 8 }, stops: new[] { 4, 5, 6 }, leg: 0),
            "day" => Resolve(entry: Retreat with { Day = 11 }, stops: new[] { 4, 5, 6 }, leg: 0),
            "departure" => Resolve(entry: Retreat with { Site = 121 }, stops: new[] { 4, 5, 6 }, leg: 0),
            "kind" => Resolve(entry: Retreat with { Kind = JournalKind.BanditReportRetreat }, stops: new[] { 4, 5, 6 }, leg: 0),
            "cleared" => Resolve(),
            "different-final" => Resolve(stops: new[] { 4, 5, 8 }, leg: 0),
            "different-route" => Resolve(stops: new[] { 4, 7, 6 }, leg: 0),
            "reversed" => Resolve(stops: new[] { 6, 5, 4 }, leg: 0),
            "off-route" => Resolve(stops: new[] { 4, 5, 6 }, leg: -1),
            _ => offered,
        };
        Assert.False(offered.Matches(current));
        if (current is { } replacement)
            Assert.NotEqual(offered.Identity, replacement.Identity);
    }

    [Theory]
    [InlineData(-1, 3, 4)]
    [InlineData(1, -1, 4)]
    [InlineData(1, 3, -1)]
    [InlineData(1, 3, 3)]
    [InlineData(1, 4, 3)]
    public void InvalidDirectionOrTravellerIsNotOffered(int hero, int origin, int blocked) =>
        Assert.Null(Resolve(hero: hero, origin: origin, blocked: blocked));

    [Fact]
    public void AReportWithoutARecentRetreatIsNotOffered()
    {
        Assert.Null(Resolve(entry: Retreat with { Kind = JournalKind.BanditReport }));
        Assert.Null(Resolve(entry: Retreat with { Value = -1 }));
    }

    [Fact]
    public void DirectAndPinnedComparisonDifferEvenWhenTheCaptionIsTheSame()
    {
        var direct = Resolve()!.Value;
        var pinned = Resolve(stops: new[] { 4 }, leg: 0)!.Value;
        Assert.Equal(direct.Destination, pinned.Destination);
        Assert.False(direct.Matches(pinned));
        Assert.NotEqual(direct.Identity, pinned.Identity);
        Assert.True(direct.Matches(Resolve(stops: new[] { 8, 9 }, leg: 0)));
    }

    [Fact]
    public void DelayedQueueActionRejectsChangedPlanAndAllowsUnchangedPlan()
    {
        var offered = Resolve(stops: new[] { 4, 5, 6 }, leg: 0)!.Value;
        NextUpBanditRetreat? live = offered;
        int opened = 0;
        var queue = new NextUpQueue();
        queue.Refresh(new[] { new NextUpItem("tasks", "map", "Compare", () =>
        {
            if (offered.Matches(live))
                opened++;
        }, Identity: offered.Identity) });
        live = Resolve(stops: new[] { 4, 7, 6 }, leg: 0);
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal(0, opened);
        live = null;
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal(0, opened);
        live = Resolve(stops: new[] { 4, 5, 6 }, leg: 0);
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal(1, opened);
    }

    [Fact]
    public void SameCaptionWithNewRouteInvalidatesOldQueueRevision()
    {
        var original = Resolve(stops: new[] { 4, 5, 6 }, leg: 0)!.Value;
        var replacement = Resolve(stops: new[] { 4, 7, 6 }, leg: 0)!.Value;
        var queue = new NextUpQueue();
        NextUpBanditRetreat? opened = null;
        NextUpItem Row(NextUpBanditRetreat target) =>
            new("tasks", "map", "Compare", () => opened = target, Identity: target.Identity);
        queue.Refresh(new[] { Row(original) });
        long revision = queue.Revision;
        Assert.True(queue.Refresh(new[] { Row(replacement) }));
        Assert.False(queue.GoAt(0, revision));
        Assert.Null(opened);
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal<NextUpBanditRetreat?>(replacement, opened);
    }
}
