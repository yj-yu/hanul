namespace Hanul.Shared.Actions;

/// <summary>Why the current action list is empty, independent of its localized wording.</summary>
public enum ActionListEmptyState
{
    NoActions,
    NoSearchMatches,
    FindOtherActions,
}

/// <summary>A bounded, zero-based window of an action list; even an empty list has one empty page.</summary>
public readonly record struct ActionListPage(int Index, int Count, int Start, int Length)
{
    /// <summary>Distinguish a missing search match from a venue with no offers at all.</summary>
    public static ActionListEmptyState EmptyState(bool directSearch, bool recommended, bool hasOffers) =>
        !hasOffers ? ActionListEmptyState.NoActions
        : directSearch ? ActionListEmptyState.NoSearchMatches
        : recommended ? ActionListEmptyState.FindOtherActions
        : ActionListEmptyState.NoActions;

    /// <summary>Keep a category only while it has offers; keep direct searches even when their matches disappear.
    /// Other temporary lists return to recommendations after a successful action, not on passive or blocked refreshes.</summary>
    public static bool ShouldReturnToRecommendations(bool recommended, bool categorySelected,
        bool categoryHasOffers, bool directSearch, bool afterSuccess) =>
        recommended || (categorySelected ? !categoryHasOffers : afterSuccess && !directSearch);

    /// <summary>Only an explicit single-offer shortcut returns to recommendations when its offer disappears.
    /// A typed search or a conversation's temporary list must keep its own refresh behavior.</summary>
    public static bool ShouldLeaveExpiredOffer(bool offeredVerbView, bool hasRemainingOffers) =>
        offeredVerbView && !hasRemainingOffers;

    /// <summary>Conversation-only replies leave the cards visible without arming an action for Enter.</summary>
    public int DefaultSelection(bool selectFirst) => selectFirst && Length > 0 ? 0 : -1;

    /// <summary>Keyboard navigation selects a card explicitly, even after a conversation cleared the selection.</summary>
    public int MoveSelection(int selected, int delta) => Length == 0 ? -1
        : selected < 0 ? (delta < 0 ? Length - 1 : 0)
        : Math.Clamp(selected + delta, 0, Length - 1);

    /// <summary>The armed card, or null after a list refresh or when the selection is out of bounds.</summary>
    public T? SelectedItem<T>(IReadOnlyList<T> shown, int selected) where T : class =>
        selected >= 0 && selected < Length && selected < shown.Count ? shown[selected] : null;

    public static ActionListPage Create(int itemCount, int pageSize, int requestedPage)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(itemCount);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);
        int count = itemCount == 0 ? 1 : 1 + (itemCount - 1) / pageSize;
        int index = Math.Clamp(requestedPage, 0, count - 1);
        int start = index * pageSize;
        return new ActionListPage(index, count, start, Math.Min(pageSize, itemCount - start));
    }
}
