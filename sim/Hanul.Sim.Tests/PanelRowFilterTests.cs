using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class PanelRowFilterTests
{
    [Theory]
    [InlineData("백수관 caravan")]
    [InlineData("백수관\tCARAVAN")]
    [InlineData("백수관\u3000Caravan")]
    [InlineData("백수관\u00a0Caravan")]
    [InlineData("  백수관\r\ncaravan  ")]
    [InlineData("caravan   백수관")]
    public void WordsCanMatchDifferentCellsRegardlessOfWhitespaceOrCase(string text)
    {
        var query = new PanelRowFilter(text);
        Assert.False(query.IsEmpty);
        Assert.True(query.Matches(new[] { "백수관 시장", "Relief Caravan" }));
        Assert.False(query.Matches(new[] { "백수관 시장", "Relief Wagon" }));
        Assert.False(query.Matches(new[] { "Cloudtower", "Relief Caravan" }));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \t\r\n\u3000\u00a0")]
    public void EmptyQueryShowsEveryRowIncludingRowsWithoutText(string? text)
    {
        var query = new PanelRowFilter(text);
        Assert.True(query.IsEmpty);
        Assert.True(query.Matches(Array.Empty<string>()));
        Assert.True(query.Matches(new[] { "any row" }));
    }

    [Fact]
    public void AReusedQueryDoesNotCarryMatchesOverToTheNextRow()
    {
        var query = new PanelRowFilter("road north");
        Assert.True(query.Matches(new[] { "Road to", "North" }));
        Assert.False(query.Matches(new[] { "Road to", "South" }));
        Assert.False(query.Matches(Array.Empty<string>()));
        Assert.True(query.Matches(new[] { "NORTH ROAD" }));
    }

    [Fact]
    public void AWordCannotBeSplitAcrossCells()
    {
        var query = new PanelRowFilter("caravan");
        Assert.False(query.Matches(new[] { "cara", "van" }));
        Assert.True(query.Matches(new[] { "Caravans" }));
    }
}
