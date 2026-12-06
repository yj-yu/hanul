namespace Hanul.Shared.Presentation;

/// <summary>Explicit codex links override a search, but can only select entries in the resulting shelf.</summary>
public static class CodexShelfSelection
{
    public static string FilterFor(string? filter, int requested) =>
        requested >= 0 ? string.Empty : filter ?? string.Empty;

    public static int FirstEntry(IReadOnlyList<int> entries, int requested)
    {
        if (requested >= 0 && entries.Contains(requested))
        {
            return requested;
        }

        return entries.Count > 0 ? entries[0] : -1;
    }
}
