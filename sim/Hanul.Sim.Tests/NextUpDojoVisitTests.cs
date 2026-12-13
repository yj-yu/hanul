using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class NextUpDojoVisitTests
{
    private static SavedDojoVisit Plan => new(1, 3, ContentId.Parse("core:dojo/example"), "core:technique/example");

    [Theory]
    [InlineData("region")]
    [InlineData("technique")]
    [InlineData("no-technique")]
    [InlineData("hero")]
    [InlineData("school")]
    [InlineData("cancelled")]
    [InlineData("not-local")]
    public void DelayedSchoolRowCannotOpenAChangedVisit(string change)
    {
        SavedDojoVisit? visit = Plan;
        int school = 2;
        var original = NextUpDojoVisit.Available(visit, school)!.Value;
        var queue = new NextUpQueue();
        int opened = 0;

        NextUpItem Row(NextUpDojoVisit target) => new("tasks", "scroll", "School visit", () =>
        {
            if (NextUpDojoVisit.Available(visit, school) == target)
            {
                opened++;
            }
        }, Identity: target.Identity);

        Assert.True(queue.Refresh(new[] { Row(original) }));
        long revision = queue.Revision;
        switch (change)
        {
            case "region": visit = Plan with { Region = 4 }; break;
            case "technique": visit = Plan with { Technique = "core:technique/other" }; break;
            case "no-technique": visit = Plan with { Technique = null }; break;
            case "hero": visit = Plan with { Hero = 2 }; break;
            case "school": visit = Plan with { School = ContentId.Parse("core:dojo/other") }; school = 3; break;
            case "cancelled": visit = null; break;
            case "not-local": school = -1; break;
        }

        Assert.True(queue.GoAt(0, revision));
        Assert.Equal(0, opened);
        if (NextUpDojoVisit.Available(visit, school) is { } replacement)
        {
            Assert.NotEqual(original.Identity, replacement.Identity);
            Assert.True(queue.Refresh(new[] { Row(replacement) }));
        }
        else
        {
            Assert.True(queue.Refresh(System.Array.Empty<NextUpItem>()));
        }
        Assert.False(queue.GoAt(0, revision));
        visit = Plan;
        school = 2;
        Assert.True(queue.Refresh(new[] { Row(original) }));
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal(1, opened);
    }

    [Theory]
    [InlineData("valid", true)]
    [InlineData("field", false)]
    [InlineData("inn", false)]
    [InlineData("battle-pending", false)]
    [InlineData("auto-resolve", false)]
    [InlineData("course", false)]
    [InlineData("hero", false)]
    [InlineData("town", false)]
    [InlineData("not-stationary", false)]
    [InlineData("invalid-town", false)]
    [InlineData("cancelled", false)]
    [InlineData("no-technique", true)]
    public void SchoolOfferRequiresCurrentLocalContext(string context, bool expected)
    {
        SavedDojoVisit? visit = context switch
        {
            "cancelled" => null,
            "invalid-town" => Plan with { Region = -1 },
            "no-technique" => Plan with { Technique = null },
            _ => Plan,
        };
        int hero = context == "hero" ? 2 : 1;
        int town = context switch { "town" => 4, "not-stationary" or "invalid-town" => -1, _ => 3 };
        bool local = NextUpLocalInteraction.CanInteract(context == "field", context == "inn");
        Assert.Equal(expected, NextUpDojoVisit.CanOffer(visit, hero, town, local,
            context == "battle-pending", context == "auto-resolve", context == "course"));
    }
}
