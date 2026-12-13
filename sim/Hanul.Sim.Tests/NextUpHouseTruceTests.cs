using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class NextUpHouseTruceTests
{
    private static NextUpHouseTruce Visit => new(1, 3, 7, 4, 30, (4, 10, 2, 3), 100);

    [Theory]
    [InlineData("hero")]
    [InlineData("origin")]
    [InlineData("person")]
    [InlineData("region")]
    [InlineData("deadline")]
    [InlineData("trail-region")]
    [InlineData("trail-day")]
    [InlineData("trail-source")]
    [InlineData("trail-heard-in")]
    [InlineData("local")]
    public void ChangedInvitationRejectsDelayedRow(string change)
    {
        var original = Visit;
        var current = original;
        var queue = new NextUpQueue();
        int opened = 0;

        NextUpItem Row(NextUpHouseTruce target) => new("family", "scroll", "Truce", () =>
        {
            if (target.Matches(current))
            {
                opened++;
            }
        }, Identity: target.Identity);

        Assert.True(queue.Refresh(new[] { Row(original) }));
        long revision = queue.Revision;
        current = change switch
        {
            "hero" => original with { Hero = 2 },
            "origin" => original with { Here = 5 },
            "person" => original with { Person = 8 },
            "region" => original with { Region = 5 },
            "deadline" => original with { Ends = 31 },
            "trail-region" => original with { Trail = (5, 10, 2, 3) },
            "trail-day" => original with { Trail = (4, 11, 2, 3) },
            "trail-source" => original with { Trail = (4, 10, 1, 3) },
            "trail-heard-in" => original with { Trail = (4, 10, 2, 6) },
            "local" => original with { Trail = null },
            _ => original,
        };

        Assert.False(original.Matches(current));
        Assert.NotEqual(original.Identity, current.Identity);
        Assert.True(queue.GoAt(0, revision));
        Assert.Equal(0, opened);
        Assert.True(queue.Refresh(new[] { Row(current) }));
        Assert.False(queue.GoAt(0, revision));
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal(1, opened);
    }

    [Fact]
    public void TravelEstimateDoesNotInvalidateAnUnchangedInvitation()
    {
        var original = Visit;
        var current = original with { TravelTicks = 120 };
        var queue = new NextUpQueue();
        int opened = 0;
        NextUpItem Row(NextUpHouseTruce target) => new("family", "scroll", "Truce", () =>
        {
            if (target.Matches(current))
            {
                opened++;
            }
        }, Identity: target.Identity);

        Assert.True(original.Matches(current));
        Assert.Equal(original.Identity, current.Identity);
        Assert.True(queue.Refresh(new[] { Row(original) }));
        long revision = queue.Revision;
        Assert.False(queue.Refresh(new[] { Row(current) }));
        Assert.Equal(revision, queue.Revision);
        Assert.True(queue.GoAt(0, revision));
        Assert.Equal(1, opened);
    }

    [Fact]
    public void AnotherInvitationCannotStandInForTheDisplayedOne()
    {
        var original = Visit;
        var other = original with { Person = 8 };
        var same = original with { TravelTicks = 99 };
        Assert.DoesNotContain(new[] { other }, original.Matches);
        Assert.Contains(new[] { other, same }, original.Matches);
        Assert.DoesNotContain(System.Array.Empty<NextUpHouseTruce>(), original.Matches);
    }

    [Theory]
    [InlineData("valid", true)]
    [InlineData("field", false)]
    [InlineData("inn", false)]
    [InlineData("battle", false)]
    [InlineData("auto-resolve", false)]
    [InlineData("not-stationary", false)]
    public void TruceRecommendationRequiresAvailableTownContext(string context, bool expected)
    {
        int town = context == "not-stationary" ? -1 : 3;
        bool local = NextUpLocalInteraction.CanInteract(context == "field", context == "inn");
        Assert.Equal(expected, NextUpHouseTruce.CanOffer(town, local,
            context == "battle", context == "auto-resolve"));
    }
}
