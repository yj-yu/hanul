using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class BookRowSelectionTests
{
    [Fact]
    public void NewlyReadBookDoesNotReplaceTheOpenBookOrPage()
    {
        Assert.Equal((2, 3), BookRowSelection.Restore(new[] { 12, 8, 4 }, 4, 1, 3));
    }

    [Fact]
    public void AnsweredRiddleStaysSelectedWhenItMovesToTheEnd()
    {
        Assert.Equal((2, 0), BookRowSelection.Restore(new[] { 4, 9, 2 }, 2, 0, 0));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(8, 1)]
    [InlineData(-1, 0)]
    public void RemovedSelectionFallsBackWithoutKeepingItsPage(int oldIndex, int expectedIndex)
    {
        Assert.Equal((expectedIndex, 0), BookRowSelection.Restore(new[] { 5, 6 }, 10, oldIndex, 3));
    }

    [Fact]
    public void FreshShelfStartsAtNewestBook()
    {
        Assert.Equal((0, 0), BookRowSelection.Restore(new[] { 12, 8, 4 }, -1, 2, 3));
    }

    [Fact]
    public void EmptyShelfClearsPageAndRow()
    {
        Assert.Equal((0, 0), BookRowSelection.Restore(System.Array.Empty<int>(), 4, 2, 3));
    }

    [Fact]
    public void FirstBookIdIsValidAndNegativePageIsClamped()
    {
        Assert.Equal((1, 0), BookRowSelection.Restore(new[] { 5, 0 }, 0, 0, -1));
    }
}
