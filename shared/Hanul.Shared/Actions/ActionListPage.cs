namespace Hanul.Shared.Actions;

/// <summary>A bounded, zero-based window of an action list; even an empty list has one empty page.</summary>
public readonly record struct ActionListPage(int Index, int Count, int Start, int Length)
{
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
