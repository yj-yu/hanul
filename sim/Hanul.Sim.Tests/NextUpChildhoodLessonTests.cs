using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class NextUpChildhoodLessonTests
{
    private static ChildhoodEpisode Episode => new(7, 2, 3, 10, 1, ChildhoodExample.Relief);

    [Theory]
    [InlineData(null, -1, false, true, true)]
    [InlineData(null, 4, true, true, true)]
    [InlineData("family_apart", 4, false, true, false)]
    [InlineData("family_apart", 4, true, false, false)]
    [InlineData("family_apart", -1, false, false, false)]
    [InlineData("state", 4, false, false, false)]
    [InlineData("family_field", 4, false, false, false)]
    [InlineData("busy", 4, false, false, false)]
    public void ResolvePreservesTeachingAndTravelEligibility(string? obstacle, int town, bool reroute,
        bool offered, bool teachNow)
    {
        var target = NextUpChildhoodLesson.Resolve(1, 3, Episode, obstacle, town, reroute);
        Assert.Equal(offered, target.HasValue);
        if (target is { } shown)
        {
            Assert.Equal(teachNow, shown.TeachNow);
            Assert.Equal(teachNow ? -1 : town, shown.Town);
        }
    }

    [Theory]
    [InlineData("teach-to-travel")]
    [InlineData("travel-to-teach")]
    [InlineData("destination")]
    [InlineData("origin")]
    [InlineData("parent")]
    [InlineData("child")]
    [InlineData("witness")]
    [InlineData("region")]
    [InlineData("day")]
    [InlineData("stage")]
    [InlineData("example")]
    [InlineData("resolved")]
    [InlineData("reroute")]
    [InlineData("unreachable")]
    [InlineData("blocked")]
    public void DelayedRowNeverSwitchesToADifferentAction(string change)
    {
        var shown = NextUpChildhoodLesson.Resolve(1, 3, Episode,
            change == "teach-to-travel" ? null : "family_apart", 4, false)!.Value;
        NextUpChildhoodLesson? live = shown;
        var queue = new NextUpQueue();
        int teach = 0, travel = 0;
        NextUpItem Row(NextUpChildhoodLesson target) => new("family", target.TeachNow ? "scroll" : "map", "Lesson", () =>
        {
            if (target != live)
                return;
            if (target.TeachNow)
                teach++;
            else
                travel++;
        }, Identity: target.Identity);

        Assert.True(queue.Refresh(new[] { Row(shown) }));
        long revision = queue.Revision;
        live = change switch
        {
            "teach-to-travel" => NextUpChildhoodLesson.Resolve(1, 3, Episode, "family_apart", 4, false),
            "travel-to-teach" => NextUpChildhoodLesson.Resolve(1, 3, Episode, null, -1, false),
            "destination" => shown with { Town = 5 },
            "origin" => shown with { Origin = 2 },
            "parent" => shown with { Parent = 2 },
            "child" => shown with { Episode = Episode with { Child = 8 } },
            "witness" => shown with { Episode = Episode with { Witness = 5 } },
            "region" => shown with { Episode = Episode with { Region = 5 } },
            "day" => shown with { Episode = Episode with { Day = 11 } },
            "stage" => shown with { Episode = Episode with { Stage = 0 } },
            "example" => shown with { Episode = Episode with { Example = ChildhoodExample.Smithing } },
            "resolved" => NextUpChildhoodLesson.Resolve(1, 3,
                Episode with { Response = ChildhoodResponse.HearThem }, null, -1, false),
            "reroute" => NextUpChildhoodLesson.Resolve(1, 3, Episode, "family_apart", 4, true),
            "unreachable" => NextUpChildhoodLesson.Resolve(1, 3, Episode, "family_apart", -1, false),
            _ => null,
        };

        Assert.True(queue.GoAt(0, revision));
        Assert.Equal(0, teach);
        Assert.Equal(0, travel);
        if (live is { } current)
        {
            Assert.NotEqual(shown.Identity, current.Identity);
            Assert.True(queue.Refresh(new[] { Row(current) }));
            Assert.False(queue.GoAt(0, revision));
            Assert.True(queue.GoAt(0, queue.Revision));
            Assert.Equal(current.TeachNow ? 1 : 0, teach);
            Assert.Equal(current.TeachNow ? 0 : 1, travel);
        }
        else
        {
            Assert.True(queue.Refresh(System.Array.Empty<NextUpItem>()));
            Assert.False(queue.GoAt(0, revision));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void StableTargetKeepsItsOriginalAction(bool teachNow)
    {
        var original = NextUpChildhoodLesson.Resolve(1, 3, Episode, teachNow ? null : "family_apart", 4, false)!.Value;
        var current = NextUpChildhoodLesson.Resolve(1, 3, Episode, teachNow ? null : "family_apart", 4, false);
        Assert.True(original == current);
        Assert.Equal(teachNow, original.TeachNow);
        Assert.Equal(original.Identity, current!.Value.Identity);
    }
}
