using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class CodexShelfSelectionTests
{
    [Theory]
    [InlineData("순례", 0, "")]
    [InlineData("pilgrimage", 27, "")]
    [InlineData("순례", -1, "순례")]
    [InlineData("pilgrimage", -1, "pilgrimage")]
    [InlineData(null, 2, "")]
    [InlineData(null, -1, "")]
    public void ExplicitLinksClearOnlyTheOldSearch(string? filter, int requested, string expected)
        => Assert.Equal(expected, CodexShelfSelection.FilterFor(filter, requested));

    [Theory]
    [InlineData(7, 7)]
    [InlineData(0, 0)]
    [InlineData(99, 5)]
    [InlineData(-1, 5)]
    public void SelectionMustBelongToTheDisplayedShelf(int requested, int expected)
        => Assert.Equal(expected, CodexShelfSelection.FirstEntry(new[] { 5, 7, 0 }, requested));

    [Theory]
    [InlineData(-1)]
    [InlineData(7)]
    public void EmptyAndPlaceholderShelvesDoNotOpenUnlistedEntries(int requested)
    {
        Assert.Equal(-1, CodexShelfSelection.FirstEntry(Array.Empty<int>(), requested));
        Assert.Equal(-1, CodexShelfSelection.FirstEntry(new[] { -1 }, requested));
    }
}
