using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class ChronicleRowFilterTests
{
    [Theory]
    [InlineData(0, 0, false, true, true, ChronicleRowKind.AlwaysVisible)]
    [InlineData(0, 3, true, false, true, ChronicleRowKind.Foldable)]
    [InlineData(1, 0, true, false, true, ChronicleRowKind.AlwaysVisible)]
    [InlineData(1, 3, false, false, true, ChronicleRowKind.Excluded)]
    [InlineData(1, 2, false, true, true, ChronicleRowKind.Excluded)]
    [InlineData(2, 0, false, false, true, ChronicleRowKind.Foldable)]
    [InlineData(2, 1, false, false, true, ChronicleRowKind.Excluded)]
    [InlineData(3, 1, false, true, true, ChronicleRowKind.AlwaysVisible)]
    [InlineData(4, 2, true, false, true, ChronicleRowKind.Foldable)]
    [InlineData(5, 3, false, false, true, ChronicleRowKind.Foldable)]
    [InlineData(0, 0, false, false, false, ChronicleRowKind.Excluded)]
    [InlineData(1, 0, true, false, false, ChronicleRowKind.Excluded)]
    [InlineData(5, 3, false, true, false, ChronicleRowKind.Excluded)]
    public void OnlyMatchingRoutineRowsCanBeFolded(int tab, int topic, bool ours, bool headline, bool matchesSearch, ChronicleRowKind expected)
    {
        Assert.Equal(expected, ChronicleRowFilter.Classify(tab, topic, ours, headline, matchesSearch));
    }

    [Theory]
    [InlineData(0, false, true, ChronicleRowKind.AlwaysVisible)]
    [InlineData(5, false, true, ChronicleRowKind.AlwaysVisible)]
    [InlineData(5, false, false, ChronicleRowKind.Excluded)]
    [InlineData(2, false, true, ChronicleRowKind.Excluded)]
    public void ASearchUnfoldsMatchingRoutineNewsWithinTheSelectedTopic(int tab, bool ours, bool match, ChronicleRowKind expected)
    {
        Assert.Equal(expected, ChronicleRowFilter.Classify(tab, 3, ours, headline: false, match, searching: true));
    }

    [Fact]
    public void FoldCountOnlyIncludesSearchMatchesInTheSelectedTopic()
    {
        var rows = new[]
        {
            (Topic: 0, Ours: false, Headline: false, Matches: true, Count: 3),
            (Topic: 0, Ours: true, Headline: false, Matches: true, Count: 2),
            (Topic: 0, Ours: false, Headline: false, Matches: false, Count: 9),
            (Topic: 1, Ours: false, Headline: false, Matches: true, Count: 7),
            (Topic: 0, Ours: true, Headline: true, Matches: true, Count: 4),
        };
        int foldable = 0;
        foreach (var row in rows)
        {
            if (ChronicleRowFilter.Classify(2, row.Topic, row.Ours, row.Headline, row.Matches) == ChronicleRowKind.Foldable)
            {
                foldable += row.Count;
            }
        }

        Assert.Equal(5, foldable);
    }
}
