using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class NextUpCourtEventTests
{
    private static PendingCourtEvent Meeting(int id = 12, string eventId = "core:event/test",
        int subject = 5, int other = 9, int court = 3, int started = 10, int expires = 20) =>
        new(id, ContentId.Parse(eventId), subject, other, court, started, expires);

    private static NextUpCourtEvent? Resolve(PendingCourtEvent? pending, int actor = 5, int player = 3,
        int faction = 3, bool rules = true, int day = 18, bool alive = true, bool hero = false,
        bool ruler = false, bool known = true) =>
        NextUpCourtEvent.Resolve(pending, actor, player, faction, rules, day, alive, hero, ruler, known);

    [Fact]
    public void OwnRoadEventCanBeOpenedWithoutACourt()
    {
        var target = Resolve(Meeting(court: -1), player: CampaignWorld.HeroPlayerId(5),
            faction: -1, rules: false, hero: true)!.Value;
        Assert.Equal(12, target.PendingId);
        Assert.Equal(5, target.Subject);
        Assert.Equal(-1, target.Court);
    }

    [Fact]
    public void RulingHeroCanAnswerOwnEventAndCourtiersButNotAnotherHero()
    {
        Assert.NotNull(Resolve(Meeting(), hero: true, ruler: true));
        Assert.NotNull(Resolve(Meeting(subject: 6)));
        Assert.Null(Resolve(Meeting(subject: 6), hero: true, ruler: true));
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("expired")]
    [InlineData("past")]
    [InlineData("dead")]
    [InlineData("unknown")]
    [InlineData("actor")]
    [InlineData("id")]
    [InlineData("subject")]
    [InlineData("authority")]
    [InlineData("other-court")]
    [InlineData("wrong-player")]
    public void UnavailableEventDoesNotOpen(string reason)
    {
        var result = reason switch
        {
            "missing" => Resolve(null),
            "expired" => Resolve(Meeting(), day: 20),
            "past" => Resolve(Meeting(), day: 21),
            "dead" => Resolve(Meeting(), alive: false),
            "unknown" => Resolve(Meeting(), known: false),
            "actor" => Resolve(Meeting(), actor: -1),
            "id" => Resolve(Meeting(id: -1)),
            "subject" => Resolve(Meeting(subject: -1)),
            "authority" => Resolve(Meeting(subject: 6), rules: false),
            "other-court" => Resolve(Meeting(subject: 6, court: 4)),
            "wrong-player" => Resolve(Meeting(), player: 4),
            _ => throw new System.ArgumentOutOfRangeException(nameof(reason)),
        };
        Assert.Null(result);
    }

    [Theory]
    [InlineData("id")]
    [InlineData("event")]
    [InlineData("subject")]
    [InlineData("other")]
    [InlineData("court")]
    [InlineData("start")]
    [InlineData("expiry")]
    [InlineData("actor")]
    [InlineData("player")]
    [InlineData("faction")]
    [InlineData("rules")]
    public void ChangedContextCannotReuseDisplayedEvent(string change)
    {
        var shown = Resolve(Meeting())!.Value;
        var current = change switch
        {
            "id" => Resolve(Meeting(id: 13)),
            "event" => Resolve(Meeting(eventId: "core:event/replacement")),
            "subject" => Resolve(Meeting(subject: 6)),
            "other" => Resolve(Meeting(other: 10)),
            "court" => Resolve(Meeting(court: 4), player: 4, faction: 4),
            "start" => Resolve(Meeting(started: 11)),
            "expiry" => Resolve(Meeting(expires: 22)),
            "actor" => Resolve(Meeting(), actor: 6),
            "player" => Resolve(Meeting(), player: CampaignWorld.HeroPlayerId(5)),
            "faction" => Resolve(Meeting(), faction: 4),
            "rules" => Resolve(Meeting(), rules: false),
            _ => throw new System.ArgumentOutOfRangeException(nameof(change)),
        };
        Assert.NotNull(current);
        Assert.False(shown.Matches(current));
        Assert.NotEqual(shown.Identity, current!.Value.Identity);
    }

    [Fact]
    public void CountdownDoesNotChangeTargetBeforeExpiry()
    {
        var shown = Resolve(Meeting(), day: 18)!.Value;
        Assert.True(shown.Matches(Resolve(Meeting(), day: 19)));
        Assert.False(shown.Matches(Resolve(Meeting(), day: 20)));
    }

    [Fact]
    public void DelayedQueueActionCannotOpenAnsweredOrReplacedEvent()
    {
        PendingCourtEvent? pending = Meeting();
        var shown = Resolve(pending)!.Value;
        int opened = -1;
        var queue = new NextUpQueue();
        queue.Refresh(new[] { new NextUpItem("court", "scroll", "Court event", () =>
        {
            if (shown.Matches(Resolve(pending)))
                opened = shown.PendingId;
        }, Identity: shown.Identity) });
        pending = null;
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal(-1, opened);
        pending = Meeting(id: 13);
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal(-1, opened);
        pending = Meeting();
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal(12, opened);
    }

    [Fact]
    public void SameCaptionReplacementChangesQueueRevision()
    {
        var shown = Resolve(Meeting())!.Value;
        var replacement = Resolve(Meeting(id: 13))!.Value;
        int opened = -1;
        var queue = new NextUpQueue();
        NextUpItem Row(NextUpCourtEvent target) =>
            new("court", "scroll", "Court event, 2 days left", () => opened = target.PendingId, Identity: target.Identity);
        queue.Refresh(new[] { Row(shown) });
        long revision = queue.Revision;
        Assert.True(queue.Refresh(new[] { Row(replacement) }));
        Assert.False(queue.GoAt(0, revision));
        Assert.Equal(-1, opened);
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal(13, opened);
    }
}
