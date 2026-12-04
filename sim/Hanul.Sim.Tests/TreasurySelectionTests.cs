using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class TreasurySelectionTests
{
    private static Item Gear(int id) => new(id, ContentId.Parse("core:item/test_gear"), 0);

    [Fact]
    public void ReorderingKeepsTheSameInstanceEvenForIdenticalItemDefinitions()
    {
        Item[] before = [Gear(10), Gear(20), Gear(30)];
        Item[] after = [before[2], before[0], before[1]];
        Assert.Equal(1, TreasurySelection.Find(before, 20));
        Assert.Equal(2, TreasurySelection.Find(after, 20));
        Assert.Equal(2, TreasurySelection.Resolve(after, 20, 1));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(2, 1)]
    [InlineData(-1, 0)]
    public void MissingItemMaySelectANearbyRowButNeverTargetsItForAnAction(int oldIndex, int expected)
    {
        Item[] remaining = [Gear(10), Gear(30)];
        Assert.Equal(-1, TreasurySelection.Find(remaining, 20));
        Assert.Equal(expected, TreasurySelection.Resolve(remaining, 20, oldIndex));
    }

    [Fact]
    public void EmptyInventoryHasNoSelection()
    {
        Item[] empty = [];
        Assert.Equal(-1, TreasurySelection.Find(empty, 20));
        Assert.Equal(-1, TreasurySelection.Resolve(empty, 20, 2));
    }

    [Fact]
    public void UnselectedInventoryCanDisplayTheFirstItemWithoutTargetingIt()
    {
        Item[] pieces = [Gear(0)];
        Assert.Equal(-1, TreasurySelection.Find(pieces, -1));
        Assert.Equal(0, TreasurySelection.Resolve(pieces, -1, 0));
        Assert.Equal(0, TreasurySelection.Find(pieces, 0));
    }
}
