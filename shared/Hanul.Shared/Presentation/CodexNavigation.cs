namespace Hanul.Shared.Presentation;

/// <summary>Navigation decisions only; no-op inputs must not reset the reader's scroll or replay page sounds.</summary>
public static class CodexNavigation
{
    public static bool IsNewEntry(int selected, int requested) => requested >= 0 && requested != selected;

    /// <summary>Clamp a requested book page; return -1 when no page change is needed.</summary>
    public static int SelectPage(int current, int requested, int count)
    {
        if (count <= 0)
        {
            return -1;
        }

        int next = Math.Clamp(requested, 0, count - 1);
        return IsNewEntry(current, next) ? next : -1;
    }

    /// <summary>Returns a new list index, or -1 if the selection would not change.</summary>
    public static int Step(int current, int count, bool back, bool wrap)
    {
        if (count <= 0)
        {
            return -1;
        }

        if (current < 0 || current >= count)
        {
            return back ? count - 1 : 0;
        }

        int next = current + (back ? -1 : 1);
        if (wrap)
        {
            next = next < 0 ? count - 1 : next >= count ? 0 : next;
        }

        return next < 0 || next >= count || next == current ? -1 : next;
    }
}
