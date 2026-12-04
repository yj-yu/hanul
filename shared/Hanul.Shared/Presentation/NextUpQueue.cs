namespace Hanul.Shared.Presentation;

/// <summary>One pending task and the action that currently leads to it.</summary>
public sealed record NextUpItem(string Group, string Icon, string Text, Action Go, bool Urgent = false, (string Kind, int Id)? Target = null);

/// <summary>Presentation-only task list. Urgent tasks come first, retaining source order within each tier.</summary>
public sealed class NextUpQueue
{
    private List<NextUpItem> _items = new();
    private List<NextUpItem> _incoming = new();

    public int Count => _items.Count;
    public long Revision { get; private set; }
    public NextUpItem this[int index] => _items[index];

    /// <summary>Refresh actions every time; return true when visible row data or its action target changes.</summary>
    public bool Refresh(IReadOnlyList<NextUpItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        _incoming.Clear();
        for (int tier = 0; tier < 2; tier++)
        {
            bool urgent = tier == 0;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].Urgent == urgent)
                {
                    _incoming.Add(items[i]);
                }
            }
        }

        bool changed = _items.Count != _incoming.Count;
        for (int i = 0; !changed && i < _items.Count; i++)
        {
            NextUpItem old = _items[i];
            NextUpItem next = _incoming[i];
            changed = old.Group != next.Group || old.Icon != next.Icon || old.Text != next.Text
                || old.Urgent != next.Urgent || old.Target != next.Target;
        }

        (_items, _incoming) = (_incoming, _items);
        _incoming.Clear();
        if (changed)
        {
            Revision++;
        }

        return changed;
    }

    /// <summary>Reject a delayed row press if the visible task ordering, text or target changed.</summary>
    public bool GoAt(int index, long revision) => revision == Revision && GoAt(index);

    public bool GoAt(int index)
    {
        if (index < 0 || index >= _items.Count)
        {
            return false;
        }

        _items[index].Go();
        return true;
    }
}
