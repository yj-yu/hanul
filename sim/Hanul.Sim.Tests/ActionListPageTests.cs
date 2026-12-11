using Hanul.Shared.Actions;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class ActionListPageTests
{
    [Theory]
    [InlineData(true, false, true, ActionListEmptyState.NoSearchMatches)]
    [InlineData(true, false, false, ActionListEmptyState.NoActions)]
    [InlineData(false, true, true, ActionListEmptyState.FindOtherActions)]
    [InlineData(false, true, false, ActionListEmptyState.NoActions)]
    [InlineData(false, false, true, ActionListEmptyState.NoActions)]
    [InlineData(false, false, false, ActionListEmptyState.NoActions)]
    public void EmptySearchDoesNotClaimThatOtherOfferedActionsAreGone(
        bool directSearch, bool recommended, bool hasOffers, ActionListEmptyState expected)
    {
        Assert.Equal(expected, ActionListPage.EmptyState(directSearch, recommended, hasOffers));
        ActionListPage page = ActionListPage.Create(0, 7, 2);
        Assert.Equal(-1, page.DefaultSelection(selectFirst: true));
        Assert.Equal(-1, page.MoveSelection(-1, 1));
    }

    [Theory]
    [InlineData(true, false, false, false, false, true)]
    [InlineData(true, false, false, false, true, true)]
    [InlineData(false, true, true, false, false, false)]
    [InlineData(false, true, true, false, true, false)]
    [InlineData(false, true, false, false, false, true)]
    [InlineData(false, true, false, false, true, true)]
    [InlineData(false, false, false, true, false, false)]
    [InlineData(false, false, false, true, true, false)]
    [InlineData(false, false, false, false, false, false)]
    [InlineData(false, false, false, false, true, true)]
    public void RefreshLeavesAnEmptyCategoryButPreservesDirectSearch(
        bool recommended, bool categorySelected, bool categoryHasOffers, bool directSearch, bool afterSuccess, bool expected)
    {
        Assert.Equal(expected, ActionListPage.ShouldReturnToRecommendations(recommended, categorySelected,
            categoryHasOffers, directSearch, afterSuccess));
    }

    [Theory]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, false)]
    [InlineData(false, false, false)]
    public void OnlyAnExpiredSingleOfferShortcutReturnsToRecommendations(
        bool offeredVerbView, bool hasRemainingOffers, bool expected)
    {
        Assert.Equal(expected, ActionListPage.ShouldLeaveExpiredOffer(offeredVerbView, hasRemainingOffers));
    }

    [Theory]
    [InlineData(false, 0, ActionListEmptyState.NoActions)]
    [InlineData(true, 0, ActionListEmptyState.FindOtherActions)]
    [InlineData(true, 3, ActionListEmptyState.FindOtherActions)]
    public void ExpiredShortcutNeverArmsAnotherAction(bool hasOffers, int recommendations, ActionListEmptyState empty)
    {
        Assert.True(ActionListPage.ShouldLeaveExpiredOffer(offeredVerbView: true, hasRemainingOffers: false));
        Assert.True(ActionListPage.ShouldReturnToRecommendations(recommended: true, categorySelected: false,
            categoryHasOffers: false, directSearch: false, afterSuccess: false));
        ActionListPage page = ActionListPage.Create(recommendations, 7, 0);
        Assert.Equal(-1, page.DefaultSelection(selectFirst: false));
        if (recommendations == 0)
        {
            Assert.Equal(empty, ActionListPage.EmptyState(directSearch: false, recommended: true, hasOffers: hasOffers));
        }
    }

    [Theory]
    [InlineData(0, true, -1)]
    [InlineData(3, true, 0)]
    [InlineData(3, false, -1)]
    public void ConversationLeavesNoActionSelected(int items, bool selectFirst, int expected)
    {
        Assert.Equal(expected, ActionListPage.Create(items, 7, 0).DefaultSelection(selectFirst));
    }

    [Theory]
    [InlineData(0, -1, 1, -1)]
    [InlineData(3, -1, 1, 0)]
    [InlineData(3, -1, -1, 2)]
    [InlineData(3, 0, -1, 0)]
    [InlineData(3, 0, 1, 1)]
    [InlineData(3, 2, 1, 2)]
    public void NavigationRequiresAnExplicitSelectionAfterSpeech(int items, int selected, int delta, int expected)
    {
        Assert.Equal(expected, ActionListPage.Create(items, 7, 0).MoveSelection(selected, delta));
    }

    [Theory]
    [InlineData(0, 0, 0, 1, 0, 0)]
    [InlineData(7, 1, 0, 1, 0, 7)]
    [InlineData(8, -1, 0, 2, 0, 7)]
    [InlineData(8, 1, 1, 2, 7, 1)]
    [InlineData(14, 2, 1, 2, 7, 7)]
    [InlineData(15, 2, 2, 3, 14, 1)]
    [InlineData(15, 99, 2, 3, 14, 1)]
    public void PageClampsToExistingCards(int items, int requested, int index, int count, int start, int length)
    {
        Assert.Equal(new ActionListPage(index, count, start, length), ActionListPage.Create(items, 7, requested));
    }

    [Theory]
    [InlineData(15, 2, 2)]
    [InlineData(14, 2, 1)]
    [InlineData(8, 1, 1)]
    [InlineData(7, 1, 0)]
    [InlineData(0, 2, 0)]
    public void RefreshedCategoryRetainsAvailablePageWithoutArmingAnotherAction(int remaining, int previousPage, int expectedPage)
    {
        ActionListPage page = ActionListPage.Create(remaining, 7, previousPage);
        Assert.Equal(expectedPage, page.Index);
        int selected = page.DefaultSelection(selectFirst: false);
        Assert.Equal(-1, selected);
        Assert.Equal(remaining == 0 ? -1 : 0, page.MoveSelection(selected, 1));
        Assert.Equal(page.Length - 1, page.MoveSelection(selected, -1));
    }

    [Fact]
    public void ConversationShortcutOnlyRefersToTheCurrentlyArmedCard()
    {
        string[] shown = { "drink", "chat", "advice" };
        ActionListPage page = ActionListPage.Create(shown.Length, 7, 0);
        int selected = page.DefaultSelection(selectFirst: true);
        Assert.Equal("drink", page.SelectedItem(shown, selected));
        Assert.Equal("chat", page.SelectedItem(shown, page.MoveSelection(selected, 1)));
        Assert.Null(page.SelectedItem(shown, page.DefaultSelection(selectFirst: false)));
        Assert.Null(page.SelectedItem(shown, 3));
        Assert.Null(page.SelectedItem(new[] { "drink" }, 1));
        Assert.Null(ActionListPage.Create(0, 7, 0).SelectedItem(shown, 0));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(29)]
    public void EveryActionAppearsExactlyOnceInOrder(int items)
    {
        int[] actions = Enumerable.Range(0, items).ToArray();
        int pages = ActionListPage.Create(items, 7, 0).Count;
        var shown = new List<int>();
        for (int index = 0; index < pages; index++)
        {
            ActionListPage page = ActionListPage.Create(items, 7, index);
            shown.AddRange(actions.Skip(page.Start).Take(page.Length));
        }

        Assert.Equal(actions, shown.ToArray());
    }
}
