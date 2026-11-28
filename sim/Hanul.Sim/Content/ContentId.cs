namespace Hanul.Sim.Content;

/// <summary>
/// Identifier of a content record in the form <c>namespace:category/name</c>, for example
/// <c>core:culture/hanmoe</c> or <c>core:unit/hanmoe_archer</c>. Namespaces keep packs and mods from
/// colliding; categories keep lookups typed. Only lowercase ASCII letters, digits, underscores and (in the
/// name) hyphens are allowed so ids sort and compare identically everywhere.
/// </summary>
public readonly record struct ContentId : IComparable<ContentId>
{
    private ContentId(string value, int colon, int slash)
    {
        Value = value;
        Namespace = value[..colon];
        Category = value[(colon + 1)..slash];
        Name = value[(slash + 1)..];
    }

    public string Value { get; }

    public string Namespace { get; }

    public string Category { get; }

    public string Name { get; }

    public static ContentId Parse(string text)
    {
        if (!TryParse(text, out ContentId id))
        {
            throw new FormatException($"'{text}' is not a valid content id (expected namespace:category/name).");
        }

        return id;
    }

    public static bool TryParse(string? text, out ContentId id)
    {
        id = default;
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        int colon = text.IndexOf(':', StringComparison.Ordinal);
        int slash = text.IndexOf('/', StringComparison.Ordinal);
        if (colon <= 0 || slash <= colon + 1 || slash == text.Length - 1)
        {
            return false;
        }

        if (text.IndexOf(':', colon + 1) >= 0 || text.IndexOf('/', slash + 1) >= 0)
        {
            return false;
        }

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            bool ok = c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_'
                || (i == colon && c == ':')
                || (i == slash && c == '/')
                || (i > slash && c == '-');
            if (!ok)
            {
                return false;
            }
        }

        id = new ContentId(text, colon, slash);
        return true;
    }

    public int CompareTo(ContentId other) => string.CompareOrdinal(Value, other.Value);

    public override string ToString() => Value;
}
