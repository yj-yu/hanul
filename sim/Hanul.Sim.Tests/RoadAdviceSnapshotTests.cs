using Hanul.Shared.Mind;
using Hanul.Sim.Campaign;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class RoadAdviceSnapshotTests
{
    private readonly object _campaign = new();
    private readonly RoadLead[] _leads =
    {
        new(default, 7, 2, 4, 2, null),
        new(default, 9, 3, 8, 3, 12),
    };
    private readonly string[] _facts = { "A", "B" };

    private RoadAdviceSnapshot Snapshot() => new(_campaign, 1, 0, RoadIntent.Explore, false, _leads, _facts);

    [Fact]
    public void IdenticalFactsResolveTheOriginalIndex()
    {
        Assert.Equal<RoadLead?>(_leads[1], Snapshot().Resolve(_campaign, 1, 0, RoadIntent.Explore, false, _leads, _facts, 1));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    public void OutOfRangeModelIndexIsRejected(int index)
    {
        Assert.Null(Snapshot().Resolve(_campaign, 1, 0, RoadIntent.Explore, false, _leads, _facts, index));
    }

    [Fact]
    public void IdenticalIdsInAnotherCampaignDoNotReuseAdvice()
    {
        Assert.Null(Snapshot().Resolve(new object(), 1, 0, RoadIntent.Explore, false, _leads, _facts, 1));
    }

    [Theory]
    [InlineData(2, 0, RoadIntent.Explore, false)]
    [InlineData(1, 4, RoadIntent.Explore, false)]
    [InlineData(1, 0, RoadIntent.HelpPeople, false)]
    [InlineData(1, 0, RoadIntent.Explore, true)]
    public void ChangedContextInvalidatesAdvice(int hero, int place, RoadIntent intent, bool english)
    {
        Assert.Null(Snapshot().Resolve(_campaign, hero, place, intent, english, _leads, _facts, 1));
    }

    [Fact]
    public void ChangedFactsOrLeadOrderInvalidateAdvice()
    {
        RoadAdviceSnapshot snapshot = Snapshot();
        Assert.Null(snapshot.Resolve(_campaign, 1, 0, RoadIntent.Explore, false, _leads, new[] { "A", "B changed" }, 1));
        Assert.Null(snapshot.Resolve(_campaign, 1, 0, RoadIntent.Explore, false, _leads.Reverse().ToArray(), _facts.Reverse().ToArray(), 1));
        Assert.Null(snapshot.Resolve(_campaign, 1, 0, RoadIntent.Explore, false, Array.Empty<RoadLead>(), Array.Empty<string>(), 1));
    }

    [Fact]
    public void SnapshotKeepsOriginalFactsEvenIfCallerReusesArrays()
    {
        RoadAdviceSnapshot snapshot = Snapshot();
        _facts[1] = "Updated";
        _leads[1] = _leads[1] with { TravelHours = 11 };
        Assert.Null(snapshot.Resolve(_campaign, 1, 0, RoadIntent.Explore, false, _leads, _facts, 1));
    }
}
