using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class NextUpFamilyVisitTests
{
    private static ChildhoodEpisode Lesson => new(7, 2, 3, 10, 1, ChildhoodExample.Relief,
        ChildhoodResponse.HearThem, 1);
    private static NextUpFamilyVisit Visit => new(1, 7, 3, 3, 3, Lesson, true, false);

    [Theory]
    [InlineData("hero")]
    [InlineData("person")]
    [InlineData("origin")]
    [InlineData("planned-region")]
    [InlineData("town")]
    [InlineData("contact")]
    [InlineData("counsel")]
    [InlineData("resolved")]
    [InlineData("child")]
    [InlineData("witness")]
    [InlineData("lesson-region")]
    [InlineData("day")]
    [InlineData("stage")]
    [InlineData("example")]
    [InlineData("response")]
    [InlineData("teacher")]
    [InlineData("reunion")]
    public void ChangedContextRejectsDelayedRowWithoutClearingVisit(string change)
    {
        var original = Visit;
        var current = original;
        var queue = new NextUpQueue();
        int opened = 0, cleared = 0;

        NextUpItem Row(NextUpFamilyVisit target) => new("family", "book", "Visit", () =>
        {
            if (target != current)
                return;
            opened++;
            if (target.ClearsVisit)
                cleared++;
        }, Identity: target.Identity);

        Assert.True(queue.Refresh(new[] { Row(original) }));
        long revision = queue.Revision;
        current = change switch
        {
            "hero" => original with { Hero = 4 },
            "person" => original with { Person = 8 },
            "origin" => original with { Here = 4 },
            "planned-region" => original with { PlannedRegion = 5 },
            "town" => original with { Town = 4 },
            "contact" => original with { CanSpeak = false },
            "counsel" => original with { CanSeekCounsel = true },
            "resolved" => original with { ReunionLesson = null },
            "child" => original with { ReunionLesson = Lesson with { Child = 8 } },
            "witness" => original with { ReunionLesson = Lesson with { Witness = 4 } },
            "lesson-region" => original with { ReunionLesson = Lesson with { Region = 4 } },
            "day" => original with { ReunionLesson = Lesson with { Day = 11 } },
            "stage" => original with { ReunionLesson = Lesson with { Stage = 2 } },
            "example" => original with { ReunionLesson = Lesson with { Example = ChildhoodExample.Smithing } },
            "response" => original with { ReunionLesson = Lesson with { Response = ChildhoodResponse.GiveResponsibility } },
            "teacher" => original with { ReunionLesson = Lesson with { Teacher = 4 } },
            "reunion" => original with { ReunionLesson = Lesson with { Reunion = SiblingReunionChoice.RememberOnRoad } },
            _ => original,
        };
        Assert.NotEqual(original, current);
        Assert.NotEqual(original.Identity, current.Identity);
        Assert.True(queue.GoAt(0, revision));
        Assert.Equal(0, opened);
        Assert.Equal(0, cleared);
        Assert.True(queue.Refresh(new[] { Row(current) }));
        Assert.False(queue.GoAt(0, revision));
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal(1, opened);
    }

    [Theory]
    [InlineData(true, true, true, false, false)]
    [InlineData(true, true, false, false, false)]
    [InlineData(true, false, true, true, true)]
    [InlineData(true, false, false, false, true)]
    [InlineData(false, false, false, false, false)]
    [InlineData(false, true, false, false, false)]
    public void UnchangedVisitKeepsExistingActionAndClearingPolicy(bool present, bool reunion, bool canSpeak,
        bool actionMenu, bool clears)
    {
        var current = Visit with { Town = present ? 3 : 4, ReunionLesson = reunion ? Lesson : null, CanSpeak = canSpeak };
        var queue = new NextUpQueue();
        int opened = 0, cleared = 0;
        NextUpItem Row(NextUpFamilyVisit target) => new("family", "book", "Visit", () =>
        {
            if (target != current)
                return;
            opened++;
            if (target.ClearsVisit)
                cleared++;
        }, Identity: target.Identity);

        Assert.Equal(actionMenu, current.OpensActionMenu);
        Assert.Equal(clears, current.ClearsVisit);
        Assert.True(queue.Refresh(new[] { Row(current) }));
        long revision = queue.Revision;
        Assert.False(queue.Refresh(new[] { Row(current) }));
        Assert.True(queue.GoAt(0, revision));
        Assert.Equal(1, opened);
        Assert.Equal(clears ? 1 : 0, cleared);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OrdinaryContactChangeDoesNotOpenOrClearStaleVisit(bool wasAvailable)
    {
        var displayed = Visit with { ReunionLesson = null, CanSpeak = wasAvailable };
        var current = displayed with { CanSpeak = !wasAvailable };
        Assert.NotEqual(displayed, current);
        Assert.NotEqual(displayed.Identity, current.Identity);
    }
}
