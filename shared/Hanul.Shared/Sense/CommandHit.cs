using Hanul.Shared.Actions;

namespace Hanul.Shared.Sense;

/// <summary>One line of the command bar: what it is, what it shows, how sure the search was, and what choosing it does.</summary>
public sealed record CommandHit(MeaningKind? Kind, string Text, string Detail, float Score, MeaningEntry? Entry, ActionOption? Option)
{
    /// <summary>Keep the best label for each actual destination, not each spelling of the same command.
    /// Ties keep input order. Apply both row limits after deduplication, so duplicate labels do not crowd out other results.</summary>
    public static List<CommandHit> RankDistinct(IEnumerable<CommandHit> hits, int count, int actionLimit)
    {
        ArgumentNullException.ThrowIfNull(hits);
        var result = new List<CommandHit>();
        if (count <= 0)
        {
            return result;
        }

        var seen = new HashSet<(MeaningKind? Kind, string Handle, int Person)>();
        int actions = 0;
        foreach (CommandHit hit in hits.OrderByDescending(h => h.Score))
        {
            if (hit.Option is not null && actions >= actionLimit)
            {
                continue;
            }

            if (hit.Destination() is { } key && !seen.Add(key))
            {
                continue;
            }

            result.Add(hit);
            if (hit.Option is not null)
            {
                actions++;
            }

            if (result.Count == count)
            {
                break;
            }
        }

        return result;
    }

    /// <summary>Whether these results open the same screen or target, including action aliases.</summary>
    public bool SameDestination(CommandHit other) => Destination() is { } key && other.Destination() == key;

    private (MeaningKind? Kind, string Handle, int Person)? Destination()
    {
        if (Option is { } option)
        {
            // RunAction hands these to the exact same hotkey handler as a menu result.
            if (option.Entry.Builtin?.Hotkey is { } hotkey)
            {
                return (MeaningKind.Menu, hotkey, -1);
            }

            return (null, option.Entry.Key, option.Person);
        }

        return Entry is { } entry ? (entry.Kind, entry.Handle, -1) : null;
    }
}
