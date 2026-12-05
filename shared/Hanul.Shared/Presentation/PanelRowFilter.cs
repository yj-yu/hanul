namespace Hanul.Shared.Presentation;

/// <summary>A list filter that can be reused for every row, including queries pasted with Unicode whitespace.</summary>
public sealed class PanelRowFilter
{
    private readonly string[] _words;

    public PanelRowFilter(string? filter)
    {
        _words = string.IsNullOrWhiteSpace(filter)
            ? Array.Empty<string>()
            : filter.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
    }

    public bool IsEmpty => _words.Length == 0;

    public bool Matches(IReadOnlyList<string> cells)
    {
        foreach (string word in _words)
        {
            bool found = false;
            foreach (string cell in cells)
            {
                if (cell.Contains(word, StringComparison.OrdinalIgnoreCase))
                {
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                return false;
            }
        }

        return true;
    }
}
