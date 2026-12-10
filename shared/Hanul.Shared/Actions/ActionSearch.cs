using Hanul.Shared.Sense;

namespace Hanul.Shared.Actions;

/// <summary>One answer of a typed search: an option and how close it came, and the intent it was found through, if any.</summary>
public sealed record ActionMatch(ActionOption Option, float Score, int Intent);

/// <summary>
/// The typed "무엇을 하고 싶나요?" search: the player's words are matched against every catalog entry's name and
/// description and against the many ways of saying each intent, by the embedding model when it is there and by shared
/// letters always (so it still works, more bluntly, without the model). An intent hit lifts every action that serves it.
/// </summary>
public sealed class ActionSearch
{
    /// <summary>Below this a match is not offered.</summary>
    public const float Floor = 0.30f;

    private readonly Dictionary<ActionEntry, int> _entryIndex;
    private readonly ISentenceEncoder? _model;
    private readonly List<Facet>[] _entryFacets;
    private readonly List<Facet>[] _intentFacets;

    public ActionSearch(ActionCatalog catalog, ISentenceEncoder? model)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        // The catalog is static for this world, just like the precomputed facets.
        _entryIndex = new Dictionary<ActionEntry, int>(catalog.Entries.Count);
        for (int i = 0; i < catalog.Entries.Count; i++)
        {
            _entryIndex[catalog.Entries[i]] = i;
        }
        _model = model;
        var entryTexts = catalog.Entries.Select(e => e.SearchText(false).Concat(e.SearchText(true)).ToList()).ToList();
        var intentTexts = catalog.Intents.Select(i => new[] { i.Names.Ko, i.Names.En }.Concat(i.Examples.Ko).Concat(i.Examples.En).ToList()).ToList();
        float[][] vectors = model?.EmbedMany(entryTexts.Concat(intentTexts).SelectMany(x => x).ToList()) ?? Array.Empty<float[]>();
        int at = 0;
        List<Facet> Facets(List<string> texts) => texts.Select(t => new Facet(model is null ? null : vectors[at++], TextMatch.Grams(t))).ToList();
        _entryFacets = entryTexts.Select(Facets).ToArray();
        _intentFacets = intentTexts.Select(Facets).ToArray();
    }

    /// <summary>Whether the embedding model is in use (otherwise letters only).</summary>
    public bool HasModel => _model is not null;

    /// <summary>How close the query is to each intent, 0..1.</summary>
    public float[] IntentScores(string query)
    {
        if (!HasSearchText(query ?? string.Empty))
        {
            return new float[_intentFacets.Length];
        }

        Facet q = MakeFacet(query ?? string.Empty);
        return _intentFacets.Select(f => Best(q, f)).ToArray();
    }

    /// <summary>The options that best answer the query, open ones first within a near tie.</summary>
    public List<ActionMatch> Search(string query, IReadOnlyList<ActionOption> options, int count = 6)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (count <= 0 || options.Count == 0 || string.IsNullOrWhiteSpace(query))
        {
            return new List<ActionMatch>();
        }

        // A punctuation-only or filler-only wish has no action meaning. A neural encoder
        // can still give it a strong vector; wait for a meaningful word before inference.
        if (!HasSearchText(query))
        {
            return new List<ActionMatch>();
        }

        string nameQuery = NameKey(query);
        Facet q = MakeFacet(query);
        float[] intents = _intentFacets.Select(f => Best(q, f)).ToArray();

        var matches = new List<ActionMatch>();
        foreach (ActionOption option in options)
        {
            float direct = Best(q, _entryFacets[_entryIndex[option.Entry]]);
            float through = 0;
            int intent = -1;
            foreach (int i in option.Entry.Intents)
            {
                if (intents[i] - 0.04f > through)
                {
                    through = intents[i] - 0.04f;
                    intent = i;
                }
            }

            float score = Math.Max(direct, through);
            if (direct >= through)
            {
                intent = -1;
            }

            // A player who types the actual action label is asking for that action, not a related
            // intent. Keep it first even if it is blocked, so the menu can explain why.
            // Ordinary semantic scores reach at most 1.15 before the small context bonuses.
            if (nameQuery.Length > 0 && (nameQuery == NameKey(option.Entry.Names.Ko) || nameQuery == NameKey(option.Entry.Names.En)))
            {
                score = Math.Max(score, 1.25f);
                intent = -1;
            }

            // Availability and current needs may rank relevant results, but must never turn
            // a weak textual match into a suggestion unrelated to the player's query.
            if (score < Floor)
            {
                continue;
            }

            score += option.Open ? 0.03f : 0f;
            score += Math.Min(option.Score, 100) * 0.0004f;
            matches.Add(new ActionMatch(option, score, intent));
        }

        return matches.OrderByDescending(m => m.Score).Take(count).ToList();
    }

    /// <summary>Keep the explicit list in its original order, using only offers that still exist.
    /// Do not run another search or introduce unrelated actions when the world changes.</summary>
    public static List<ActionOption> RefreshResults(IReadOnlyList<ActionOption> previous, IReadOnlyList<ActionOption> offered)
    {
        Dictionary<ActionEntry, ActionOption> current = offered.ToDictionary(o => o.Entry);
        return previous.Where(o => current.ContainsKey(o.Entry)).Select(o => current[o.Entry]).ToList();
    }

    /// <summary>Whether typed results genuinely answer the wish and may arm their first card.
    /// Recommendations shown instead of a match must wait for an explicit selection.</summary>
    public static (int BestIntent, bool SelectFirst) PresentationFor(float[] intents,
        IReadOnlyList<ActionOption> options, IReadOnlyList<ActionMatch> matches)
    {
        int best = intents.Length == 0 ? -1 : Array.IndexOf(intents, intents.Max());
        bool elsewhere = best >= 0 && intents[best] >= Floor && !options.Any(o => o.Entry.Intents.Contains(best))
            && (matches.Count == 0 || intents[best] >= matches[0].Score - 0.02f);
        return (best, matches.Count > 0 && !elsewhere);
    }

    private static string NameKey(string text) =>
        string.Join(" ", SenseModel.Normalize(text).Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private static bool HasSearchText(string text) =>
        TextMatch.Words(text).Any(word => word.Any(char.IsLetterOrDigit));

    private Facet MakeFacet(string text) => new(_model?.Embed(text), TextMatch.Grams(text));

    private float Best(Facet q, List<Facet> facets)
    {
        float best = 0;
        foreach (Facet f in facets)
        {
            float letters = TextMatch.Score(q.Grams, f.Grams);
            float score = q.Vector is { } qv && f.Vector is { } fv
                ? 0.85f * _model!.Calibrate(SenseModel.Similarity(qv, fv)) + 0.3f * letters
                : 0.75f * letters;
            best = Math.Max(best, score);
        }

        return best;
    }

    private sealed record Facet(float[]? Vector, HashSet<string> Grams);
}
