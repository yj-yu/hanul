using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class NextUpQueueTests
{
    private static NextUpItem Row(string text, bool urgent = false, Action? go = null,
        string group = "tasks", string icon = "scroll", string? identity = null) =>
        new(group, icon, text, go ?? (() => { }), urgent, identity);

    [Fact]
    public void UrgentTasksRemainVisibleAheadOfTwelveRoutineTasks()
    {
        var queue = new NextUpQueue();
        var items = Enumerable.Range(0, 12).Select(i => Row($"routine {i}")).ToList();
        items.Insert(4, Row("first urgent", true));
        items.Add(Row("second urgent", true));

        Assert.True(queue.Refresh(items));
        Assert.Equal(14, queue.Count);
        Assert.Equal("first urgent", queue[0].Text);
        Assert.Equal("second urgent", queue[1].Text);
        Assert.Equal("routine 0", queue[2].Text);
        Assert.Equal("routine 11", queue[13].Text);
    }

    [Fact]
    public void IdenticalVisibleRowsUseLatestActionWithoutRebuilding()
    {
        var queue = new NextUpQueue();
        int selected = -1;
        Assert.True(queue.Refresh(new[] { Row("same name", go: () => selected = 1) }));
        Assert.False(queue.Refresh(new[] { Row("same name", go: () => selected = 2) }));
        Assert.True(queue.GoAt(0));
        Assert.Equal(2, selected);
    }

    [Fact]
    public void FirstShortcutUsesSameUrgentOrderingAsRows()
    {
        var queue = new NextUpQueue();
        int selected = -1;
        queue.Refresh(new[] { Row("routine", go: () => selected = 1),
            Row("urgent", true, () => selected = 2) });
        Assert.True(queue.GoAt(0));
        Assert.Equal(2, selected);
        Assert.True(queue.GoAt(1));
        Assert.Equal(1, selected);
    }

    [Theory]
    [InlineData("changed", "scroll", "name", false)]
    [InlineData("tasks", "food", "name", false)]
    [InlineData("tasks", "scroll", "changed", false)]
    [InlineData("tasks", "scroll", "name", true)]
    public void ChangingAnyVisibleFieldRequiresRebuild(string group, string icon, string text, bool urgent)
    {
        var queue = new NextUpQueue();
        queue.Refresh(new[] { Row("name") });
        Assert.True(queue.Refresh(new[] { Row(text, urgent, group: group, icon: icon) }));
    }

    [Fact]
    public void RemovedRowsCannotBeInvoked()
    {
        var queue = new NextUpQueue();
        int calls = 0;
        queue.Refresh(new[] { Row("old", go: () => calls++) });
        Assert.True(queue.Refresh(Array.Empty<NextUpItem>()));
        Assert.False(queue.GoAt(0));
        Assert.False(queue.GoAt(-1));
        Assert.Equal(0, calls);
        Assert.False(queue.Refresh(Array.Empty<NextUpItem>()));
    }

    [Fact]
    public void StaleRowCannotActivateAReplacementTask()
    {
        var queue = new NextUpQueue();
        int selected = 0;
        queue.Refresh(new[] { Row("routine", go: () => selected = 1) });
        long oldRevision = queue.Revision;
        queue.Refresh(new[] { Row("urgent", true, () => selected = 2), Row("routine", go: () => selected = 1) });
        Assert.False(queue.GoAt(0, oldRevision));
        Assert.Equal(0, selected);
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal(2, selected);
    }

    [Fact]
    public void IdenticalRefreshPreservesRowRevisionButUpdatesCallback()
    {
        var queue = new NextUpQueue();
        int selected = 0;
        queue.Refresh(new[] { Row("same", go: () => selected = 1) });
        long revision = queue.Revision;
        Assert.False(queue.Refresh(new[] { Row("same", go: () => selected = 2) }));
        Assert.Equal(revision, queue.Revision);
        Assert.True(queue.GoAt(0, revision));
        Assert.Equal(2, selected);
    }

    [Fact]
    public void AReplacementWithTheSameTextCannotBeOpenedThroughTheOldRow()
    {
        var queue = new NextUpQueue();
        int chosen = -1;
        queue.Refresh(new[] { Row("one day left", go: () => chosen = 1) with { Identity = "offer:1" } });
        long oldRevision = queue.Revision;
        Assert.True(queue.Refresh(new[] { Row("one day left", go: () => chosen = 2) with { Identity = "offer:2" } }));
        Assert.False(queue.GoAt(0, oldRevision));
        Assert.Equal(-1, chosen);
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal(2, chosen);
    }

    [Fact]
    public void RestoringEarlierVisibleRowsDoesNotReviveOldRevision()
    {
        var queue = new NextUpQueue();
        int calls = 0;
        var rows = new[] { Row("old", go: () => calls++) };
        queue.Refresh(rows);
        long oldRevision = queue.Revision;
        queue.Refresh(Array.Empty<NextUpItem>());
        queue.Refresh(rows);
        Assert.False(queue.GoAt(0, oldRevision));
        Assert.Equal(0, calls);
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal(1, calls);
    }
    [Fact]
    public void SameCaptionCannotActivateADifferentArmyAfterRefresh()
    {
        var queue = new NextUpQueue();
        int selected = -1;
        queue.Refresh(new[] { Row("same", go: () => selected = 1, identity: "army:1") });
        long oldRevision = queue.Revision;
        Assert.True(queue.Refresh(new[] { Row("same", go: () => selected = 2, identity: "army:2") }));
        Assert.False(queue.GoAt(0, oldRevision));
        Assert.Equal(-1, selected);
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal(2, selected);
    }

    [Fact]
    public void SameTargetKeepsRevisionAndUsesLatestCallback()
    {
        var queue = new NextUpQueue();
        int selected = -1;
        queue.Refresh(new[] { Row("same", go: () => selected = 1, identity: "army:7") });
        long revision = queue.Revision;
        Assert.False(queue.Refresh(new[] { Row("same", go: () => selected = 2, identity: "army:7") }));
        Assert.True(queue.GoAt(0, revision));
        Assert.Equal(2, selected);
    }

    [Fact]
    public void IdenticalCaptionsAndNumericIdsStillDistinguishTaskKinds()
    {
        var queue = new NextUpQueue();
        queue.Refresh(new[] { Row("same", identity: "saga-question:4") });
        long revision = queue.Revision;
        Assert.True(queue.Refresh(new[] { Row("same", identity: "saga-visit:4") }));
        Assert.False(queue.GoAt(0, revision));
    }
}
