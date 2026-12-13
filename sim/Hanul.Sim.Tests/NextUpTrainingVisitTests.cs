using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Content;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class NextUpTrainingVisitTests
{
    private static SavedTrainingVisit Plan => new(1, 3, ContentId.Parse("core:activity/drill_arms"), "core:technique/example");

    [Theory]
    [InlineData(false, 2, null, false)]
    [InlineData(true, -1, null, false)]
    [InlineData(true, 2, 2, false)]
    [InlineData(true, 2, 3, true)]
    [InlineData(true, 2, null, true)]
    public void OnlyALocalPlanWithoutAMatchingReadyAppointmentIsOffered(bool hasPlan, int lesson, int? ready, bool expected)
    {
        var available = NextUpTrainingVisit.Available(hasPlan ? Plan : null, lesson, ready);
        Assert.Equal(expected, available.HasValue);
        if (expected)
        {
            Assert.Equal(new NextUpTrainingVisit(Plan, lesson), available.GetValueOrDefault());
        }
    }

    [Theory]
    [InlineData("region")]
    [InlineData("technique")]
    [InlineData("no-technique")]
    [InlineData("hero")]
    [InlineData("activity")]
    [InlineData("ready")]
    [InlineData("cancelled")]
    [InlineData("not-local")]
    public void ADisplayedPlanCannotOpenAfterItsTargetOrAvailabilityChanges(string change)
    {
        SavedTrainingVisit? plan = Plan;
        int lesson = 2;
        int? ready = null;
        var original = NextUpTrainingVisit.Available(plan, lesson, ready)!.Value;
        var queue = new NextUpQueue();
        int opened = 0;

        NextUpItem Row(NextUpTrainingVisit target) => new("tasks", "sprout", "Planned training", () =>
        {
            if (NextUpTrainingVisit.Available(plan, lesson, ready) == target)
            {
                opened++;
            }
        }, Identity: target.Identity);

        queue.Refresh(new[] { Row(original) });
        long revision = queue.Revision;
        switch (change)
        {
            case "region": plan = Plan with { Region = 4 }; break;
            case "technique": plan = Plan with { Technique = "core:technique/other" }; break;
            case "no-technique": plan = Plan with { Technique = null }; break;
            case "hero": plan = Plan with { Hero = 2 }; break;
            case "activity": plan = Plan with { Activity = ContentId.Parse("core:activity/read") }; lesson = 3; break;
            case "ready": ready = lesson; break;
            case "cancelled": plan = null; break;
            case "not-local": lesson = -1; break;
        }

        Assert.True(queue.GoAt(0, revision));
        Assert.Equal(0, opened);
        if (NextUpTrainingVisit.Available(plan, lesson, ready) is { } replacement)
        {
            Assert.NotEqual(original.Identity, replacement.Identity);
            Assert.True(queue.Refresh(new[] { Row(replacement) }));
        }
        else
        {
            Assert.True(queue.Refresh(System.Array.Empty<NextUpItem>()));
        }
        Assert.False(queue.GoAt(0, revision));

        plan = Plan;
        lesson = 2;
        ready = null;
        Assert.True(queue.Refresh(new[] { Row(original) }));
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal(1, opened);
    }
}
