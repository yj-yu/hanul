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
    public void WorkshopMakerRemainsTheSameAfterSkillRankingChanges()
    {
        int[] before = [-1, 10, 20, 30];
        int[] after = [-1, 30, 10, 20];
        Assert.Equal(2, TreasurySelection.FindArtisan(before, 20));
        Assert.Equal(3, TreasurySelection.FindArtisan(after, 20));
        Assert.Equal(-1, TreasurySelection.NextArtisan(after, 20));
        Assert.Equal(20, TreasurySelection.NextArtisan(after, 10));
    }

    [Theory]
    [InlineData(-1, 0, 10)]
    [InlineData(10, 1, 30)]
    [InlineData(30, 2, -1)]
    [InlineData(20, -1, -1)]
    [InlineData(0, -1, -1)]
    public void WorkshopSelectionNeverFindsASubstitute(int selected, int index, int next)
    {
        int[] roster = [-1, 10, 30];
        Assert.Equal(index, TreasurySelection.FindArtisan(roster, selected));
        Assert.Equal(next, TreasurySelection.NextArtisan(roster, selected));
    }

    [Fact]
    public void WorkshopHandlesEmptyAndMasterOnlyRosters()
    {
        Assert.Equal(-1, TreasurySelection.FindArtisan(Array.Empty<int>(), -1));
        Assert.Equal(-1, TreasurySelection.NextArtisan(Array.Empty<int>(), 10));
        Assert.Equal(0, TreasurySelection.FindArtisan(new[] { -1 }, -1));
        Assert.Equal(-1, TreasurySelection.NextArtisan(new[] { -1 }, -1));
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
