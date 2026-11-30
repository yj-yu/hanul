namespace Hanul.Shared.Sense;

/// <summary>What a command-bar result points at.</summary>
public enum MeaningKind
{
    /// <summary>A screen or command of the key table.</summary>
    Menu,

    /// <summary>A region of the world.</summary>
    Place,

    /// <summary>A living person.</summary>
    Person,

    /// <summary>An entry of the codex.</summary>
    Lore,

    /// <summary>A book the hero carries.</summary>
    Book,
}

/// <summary>
/// One thing the command bar can find: its name (matched by letters, so a name typed in part still finds it), the
/// sentences that say what it is (matched by meaning), and the caller's handle to act on it.
/// </summary>
/// <param name="Kind">What it is.</param>
/// <param name="Handle">The caller's handle: a hotkey id, a region or person index, a lore index.</param>
/// <param name="Name">What it is called, as shown.</param>
/// <param name="Meanings">Sentences that say what it is or does, embedded by the encoder.</param>
/// <param name="Aliases">Other names, matched by letters only.</param>
public sealed record MeaningEntry(MeaningKind Kind, string Handle, string Name, IReadOnlyList<string> Meanings, IReadOnlyList<string> Aliases);

/// <summary>A found entry and how well it fits (0..1, a whole name typed scores 1).</summary>
public readonly record struct MeaningHit(MeaningEntry Entry, float Score);

/// <summary>
/// Search by meaning across things of different kinds: "the codex story about a fox", "where is my wife", "save the
/// game", "the desert capital". Names are found by their letters (typed whole, in part, or misspelt a little); what a
/// thing is or does is found by the sentence encoder, so words never written in the data still find it. Without an
/// encoder the meanings are matched by letters too. Presentation only.
/// </summary>
public sealed class MeaningIndex
{
    /// <summary>Below this a result is not offered.</summary>
    public const float Floor = 0.42f;

    private readonly ISentenceEncoder? _encoder;
    private readonly (string Name, HashSet<string> NameGrams, List<HashSet<string>> AliasGrams, List<(float[]? Vector, HashSet<string> Grams)> Meanings)[] _facets;

    public MeaningIndex(IReadOnlyList<MeaningEntry> entries, ISentenceEncoder? encoder)
    {
        Entries = entries ?? throw new ArgumentNullException(nameof(entries));
        _encoder = encoder;
        float[][] vectors = encoder?.EmbedMany(entries.SelectMany(e => e.Meanings).ToList()) ?? Array.Empty<float[]>();
        int at = 0;
        _facets = new (string, HashSet<string>, List<HashSet<string>>, List<(float[]?, HashSet<string>)>)[entries.Count];
        for (int i = 0; i < entries.Count; i++)
        {
            MeaningEntry entry = entries[i];
            var meanings = new List<(float[]?, HashSet<string>)>();
            foreach (string text in entry.Meanings)
            {
                meanings.Add((encoder is null ? null : vectors[at++], TextMatch.Grams(text)));
            }

            _facets[i] = (Plain(entry.Name), TextMatch.Grams(entry.Name), entry.Aliases.Select(TextMatch.Grams).ToList(), meanings);
        }
    }

    public IReadOnlyList<MeaningEntry> Entries { get; }

    /// <summary>Whether a sentence encoder reads the meanings.</summary>
    public bool HasModel => _encoder is not null;

    /// <summary>The best entries for the words, best first, at most <paramref name="count"/>, none under <see cref="Floor"/>.</summary>
    public List<MeaningHit> Search(string query, int count = 8, Func<MeaningEntry, bool>? allowed = null)
    {
        var hits = new List<MeaningHit>();
        if (string.IsNullOrWhiteSpace(query))
        {
            return hits;
        }

        string plain = Plain(query);
        HashSet<string> grams = TextMatch.Grams(query);
        float[]? vector = _encoder?.Embed(query);
        for (int i = 0; i < Entries.Count; i++)
        {
            if (allowed is not null && !allowed(Entries[i]))
            {
                continue;
            }

            var facet = _facets[i];
            float score = NameScore(plain, grams, facet.Name, facet.NameGrams);
            foreach (HashSet<string> alias in facet.AliasGrams)
            {
                score = Math.Max(score, 0.8f * TextMatch.Score(grams, alias));
            }

            float best = 0;
            foreach ((float[]? meaning, HashSet<string> letters) in facet.Meanings)
            {
                float s = vector is not null && meaning is not null
                    ? 0.85f * _encoder!.Calibrate(SenseModel.Similarity(vector, meaning)) + 0.25f * TextMatch.Score(grams, letters)
                    : 0.6f * TextMatch.Score(grams, letters);
                best = Math.Max(best, s);
            }

            score = Math.Max(score, best);
            if (score >= Floor)
            {
                hits.Add(new MeaningHit(Entries[i], score));
            }
        }

        // Ties keep the order the entries were given in, so the result never depends on sorting quirks.
        return hits.Select((h, i) => (h, i)).OrderByDescending(x => x.h.Score).ThenBy(x => x.i).Take(count).Select(x => x.h).ToList();
    }

    /// <summary>A name typed whole scores 1; inside the words, or begun, nearly so; otherwise by shared letters.</summary>
    private static float NameScore(string query, HashSet<string> grams, string name, HashSet<string> nameGrams)
    {
        if (name.Length == 0)
        {
            return 0;
        }

        if (query == name)
        {
            return 1f;
        }

        if (name.Length >= 2 && query.Contains(name, StringComparison.Ordinal))
        {
            return 0.92f;
        }

        if (query.Length >= 2 && name.StartsWith(query, StringComparison.Ordinal))
        {
            return 0.85f;
        }

        if (query.Length >= 2 && name.Contains(query, StringComparison.Ordinal))
        {
            return 0.75f;
        }

        return 0.7f * TextMatch.Score(grams, nameGrams);
    }

    private static string Plain(string text) => string.Join(' ', SenseModel.Normalize(text).Split(' ', StringSplitOptions.RemoveEmptyEntries));
}
