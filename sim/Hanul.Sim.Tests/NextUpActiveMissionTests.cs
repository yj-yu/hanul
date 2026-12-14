using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign.People;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class NextUpActiveMissionTests
{
    private static Mission Errand(int id = 12, int issuer = 3, MissionKind kind = MissionKind.HuntOutlaws,
        int region = 7, int due = 20, int assignee = 5, MissionState state = MissionState.Taken) =>
        new Mission(id, kind, issuer, region, 42, 10, due, 100, 4, 2)
        {
            Assignee = assignee,
            State = state,
        };

    private static NextUpActiveMission? Resolve(Mission? mission, int hero = 5, int day = 18,
        bool pending = false, bool auto = false, bool inn = false) =>
        NextUpActiveMission.Resolve(hero, mission, day, pending, auto, inn);

    [Theory]
    [InlineData(MissionKind.HuntOutlaws)]
    [InlineData(MissionKind.DriveOut)]
    [InlineData(MissionKind.TakeRegion)]
    [InlineData(MissionKind.Courier)]
    [InlineData(MissionKind.Escort)]
    [InlineData(MissionKind.Introduce)]
    [InlineData(MissionKind.DeliverRelief)]
    public void ActiveErrandNamesExactIssuerAndMission(MissionKind kind)
    {
        var target = Resolve(Errand(kind: kind))!.Value;
        Assert.Equal(5, target.Hero);
        Assert.Equal(12, target.MissionId);
        Assert.Equal(3, target.Issuer);
        Assert.Equal(kind, target.Kind);
        Assert.Equal(7, target.Region);
        Assert.Equal(20, target.DueDay);
        Assert.True(target.Matches(Resolve(Errand(kind: kind), day: 20)));
    }

    [Theory]
    [InlineData(MissionState.Open)]
    [InlineData(MissionState.Done)]
    [InlineData(MissionState.Failed)]
    [InlineData(MissionState.Withdrawn)]
    public void NonActiveErrandIsNotOffered(MissionState state) =>
        Assert.Null(Resolve(Errand(state: state)));

    [Theory]
    [InlineData("missing")]
    [InlineData("assignee")]
    [InlineData("hero")]
    [InlineData("deadline")]
    [InlineData("battle")]
    [InlineData("auto")]
    [InlineData("inn")]
    [InlineData("invalid-id")]
    [InlineData("invalid-issuer")]
    [InlineData("invalid-region")]
    [InlineData("invalid-hero")]
    public void UnavailableErrandIsNotOffered(string change)
    {
        var current = change switch
        {
            "missing" => Resolve(null),
            "assignee" => Resolve(Errand(assignee: 6)),
            "hero" => Resolve(Errand(), hero: 6),
            "deadline" => Resolve(Errand(), day: 21),
            "battle" => Resolve(Errand(), pending: true),
            "auto" => Resolve(Errand(), auto: true),
            "inn" => Resolve(Errand(), inn: true),
            "invalid-id" => Resolve(Errand(id: -1)),
            "invalid-issuer" => Resolve(Errand(issuer: -1)),
            "invalid-region" => Resolve(Errand(region: -1)),
            "invalid-hero" => Resolve(Errand(assignee: -1), hero: -1),
            _ => throw new System.ArgumentOutOfRangeException(nameof(change)),
        };
        Assert.Null(current);
    }

    [Theory]
    [InlineData("id")]
    [InlineData("issuer")]
    [InlineData("kind")]
    [InlineData("region")]
    [InlineData("due")]
    [InlineData("hero")]
    public void ChangedTargetCannotExecuteOldRow(string change)
    {
        var shown = Resolve(Errand())!.Value;
        var current = change switch
        {
            "id" => Resolve(Errand(id: 13)),
            "issuer" => Resolve(Errand(issuer: 4)),
            "kind" => Resolve(Errand(kind: MissionKind.Courier)),
            "region" => Resolve(Errand(region: 8)),
            "due" => Resolve(Errand(due: 22)),
            "hero" => Resolve(Errand(assignee: 6), hero: 6),
            _ => throw new System.ArgumentOutOfRangeException(nameof(change)),
        };
        Assert.NotNull(current);
        Assert.False(shown.Matches(current));
        Assert.NotEqual(shown.Identity, current!.Value.Identity);
    }

    [Fact]
    public void RoamingOutlawDoesNotMutateTheDisplayedSnapshot()
    {
        var mission = Errand();
        var shown = Resolve(mission)!.Value;
        mission.Region = 8;
        Assert.Equal(7, shown.Region);
        Assert.False(shown.Matches(Resolve(mission)));
    }

    [Fact]
    public void DelayedQueueActionRejectsClosedOrMovedMissionAndOpensUnchangedIssuer()
    {
        var mission = Errand();
        var shown = Resolve(mission)!.Value;
        (int Issuer, int MissionId)? opened = null;
        var queue = new NextUpQueue();
        queue.Refresh(new[] { new NextUpItem("tasks", "scroll", "Hunt", () =>
        {
            if (shown.Matches(Resolve(mission)))
                opened = (shown.Issuer, shown.MissionId);
        }, Identity: shown.Identity) });
        mission.Region = 8;
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Null(opened);
        mission.Region = 7;
        mission.State = MissionState.Done;
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Null(opened);
        mission.State = MissionState.Taken;
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal<(int, int)?>((3, 12), opened);
    }

    [Fact]
    public void SameCaptionReplacementInvalidatesOldQueueRevision()
    {
        var shown = Resolve(Errand())!.Value;
        var replacement = Resolve(Errand(id: 13, issuer: 4))!.Value;
        var queue = new NextUpQueue();
        NextUpActiveMission? opened = null;
        NextUpItem Row(NextUpActiveMission target) =>
            new("tasks", "scroll", "Hunt, 2 days left", () => opened = target, Identity: target.Identity);
        queue.Refresh(new[] { Row(shown) });
        long revision = queue.Revision;
        Assert.True(queue.Refresh(new[] { Row(replacement) }));
        Assert.False(queue.GoAt(0, revision));
        Assert.Null(opened);
        Assert.True(queue.GoAt(0, queue.Revision));
        Assert.Equal<NextUpActiveMission?>(replacement, opened);
    }
}
