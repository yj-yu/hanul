using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class NextUpPilgrimAccountTests
{
    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, true, false)]
    public void OnlyAnUnobstructedLocalContextAllowsTheRecommendation(bool field, bool inn, bool expected)
    {
        Assert.Equal(expected, NextUpPilgrimAccount.CanHear(field, inn));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ADisplayedAccountCannotBeHeardAfterEnteringABlockedContext(bool field, bool inn)
    {
        var queue = new NextUpQueue();
        bool walkingField = false;
        bool innOpen = false;
        int heard = 0;
        NextUpItem row = new("tasks", "scroll", "Hear account", () =>
        {
            if (NextUpPilgrimAccount.CanHear(walkingField, innOpen))
            {
                heard++;
            }
        }, Identity: "pilgrim-account:1:7:3:10");

        Assert.True(NextUpPilgrimAccount.CanHear(walkingField, innOpen));
        queue.Refresh(new[] { row });
        long revision = queue.Revision;

        walkingField = field;
        innOpen = inn;
        Assert.False(NextUpPilgrimAccount.CanHear(walkingField, innOpen));
        Assert.True(queue.GoAt(0, revision));
        Assert.Equal(0, heard);

        // A refresh removes the unavailable recommendation and rejects its old row revision.
        Assert.True(queue.Refresh(System.Array.Empty<NextUpItem>()));
        Assert.False(queue.GoAt(0, revision));

        walkingField = false;
        innOpen = false;
        Assert.True(NextUpPilgrimAccount.CanHear(walkingField, innOpen));
        Assert.True(queue.Refresh(new[] { row }));
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal(1, heard);
    }
}
