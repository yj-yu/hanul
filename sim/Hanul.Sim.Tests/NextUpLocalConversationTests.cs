using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class NextUpLocalConversationTests
{
    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, true, false)]
    public void OnlyAnUnobstructedLocalContextAllowsTheRecommendation(bool field, bool inn, bool expected)
    {
        Assert.Equal(expected, NextUpLocalConversation.CanInteract(field, inn));
    }

    [Theory]
    [InlineData("pilgrim-account:1:7:3:10", false, true)]
    [InlineData("pilgrim-account:1:7:3:10", true, false)]
    [InlineData("pilgrim-account:1:7:3:10", true, true)]
    [InlineData("road-directions-reunion:1:7:3:5:10", false, true)]
    [InlineData("road-directions-reunion:1:7:3:5:10", true, false)]
    [InlineData("road-directions-reunion:1:7:3:5:10", true, true)]
    public void ADisplayedConversationCannotStartAfterEnteringABlockedContext(string identity, bool field, bool inn)
    {
        var queue = new NextUpQueue();
        bool walkingField = false;
        bool innOpen = false;
        int started = 0;
        NextUpItem row = new("tasks", "scroll", "Travel conversation", () =>
        {
            if (NextUpLocalConversation.CanInteract(walkingField, innOpen))
            {
                started++;
            }
        }, Identity: identity);

        Assert.True(NextUpLocalConversation.CanInteract(walkingField, innOpen));
        queue.Refresh(new[] { row });
        long revision = queue.Revision;

        walkingField = field;
        innOpen = inn;
        Assert.False(NextUpLocalConversation.CanInteract(walkingField, innOpen));
        Assert.True(queue.GoAt(0, revision));
        Assert.Equal(0, started);

        // A refresh removes the unavailable recommendation and rejects its old row revision.
        Assert.True(queue.Refresh(System.Array.Empty<NextUpItem>()));
        Assert.False(queue.GoAt(0, revision));

        walkingField = false;
        innOpen = false;
        Assert.True(NextUpLocalConversation.CanInteract(walkingField, innOpen));
        Assert.True(queue.Refresh(new[] { row }));
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal(1, started);
    }
}
