namespace Hanul.Shared.Presentation;

/// <summary>Keep a book or riddle selected by identity when its displayed order changes.</summary>
public static class BookRowSelection
{
    /// <summary>Returns -1 when no real page can be turned, including empty or stale selections.</summary>
    public static int StepPage(int page, int count, bool back) =>
        page < 0 || page >= count ? -1 : CodexNavigation.Step(page, count, back, wrap: false);

    public static (int Index, int Page) Restore(IReadOnlyList<int> rows, int selectedId, int oldIndex, int page)
    {
        if (selectedId >= 0)
        {
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i] == selectedId)
                {
                    return (i, Math.Max(0, page));
                }
            }
        }

        // A new list starts at the first row; a removed item falls back to a nearby row.
        return (selectedId < 0 ? 0 : Math.Clamp(oldIndex, 0, Math.Max(0, rows.Count - 1)), 0);
    }
}
