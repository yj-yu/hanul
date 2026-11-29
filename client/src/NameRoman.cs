using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Client;

/// <summary>
/// Shows generated names in Latin letters for English play. The sim builds names by joining Korean parts from a
/// culture's name rules; the content gives each part an English spelling (<c>partsEn</c>), so a name is cut back
/// into its parts (fewest pieces wins) and each piece is swapped for its spelling. Anything no rule knows falls
/// back to a plain Revised Romanization of the Hangul, syllable by syllable.
/// </summary>
public static class NameRoman
{
    private static readonly Dictionary<string, Dictionary<string, string>> _byCulture = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, string> _any = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, string> _cache = new(StringComparer.Ordinal);
    private static ContentDatabase? _content;

    /// <summary>Learns the name parts of every culture in the content. Safe to call again with the same content.</summary>
    public static void Use(ContentDatabase content)
    {
        if (ReferenceEquals(content, _content))
        {
            return;
        }

        _content = content;
        _byCulture.Clear();
        _any.Clear();
        _cache.Clear();
        foreach (Culture culture in System.Linq.Enumerable.OrderBy(content.Cultures, c => c.Id.ToString(), StringComparer.Ordinal))
        {
            var parts = new Dictionary<string, string>(StringComparer.Ordinal);
            NameRules rules = culture.NameRules;
            foreach (NameRule? rule in new[] { rules.Given, rules.Family, rules.Place })
            {
                if (rule is null)
                {
                    continue;
                }

                Learn(parts, rule.Parts, rule.PartsEn);
                Learn(parts, rule.Suffixes, rule.SuffixesEn);
            }

            _byCulture[culture.Id.ToString()] = parts;
            foreach ((string korean, string latin) in parts)
            {
                _any.TryAdd(korean, latin);
            }
        }
    }

    /// <summary>A person's full name in English order and spacing: given and house always split by a space.</summary>
    public static string Person(Character person)
    {
        string culture = person.Culture.ToString();
        string given = Romanize(person.GivenName, culture);
        string family = Romanize(person.FamilyName, culture);
        if (family.Length == 0)
        {
            return given;
        }

        return person.FamilyFirst ? family + " " + given : given + " " + family;
    }

    /// <summary>Latin spelling of a generated name, using that culture's parts first when it is known.</summary>
    public static string Romanize(string name, string? culture = null)
    {
        if (string.IsNullOrEmpty(name) || !HasHangul(name))
        {
            return name ?? string.Empty;
        }

        string cacheKey = (culture ?? string.Empty) + "|" + name;
        if (_cache.TryGetValue(cacheKey, out string? cached))
        {
            return cached;
        }

        Dictionary<string, string>? own = culture is not null && _byCulture.TryGetValue(culture, out var found) ? found : null;
        var result = new StringBuilder(name.Length * 2);
        int start = 0;
        for (int i = 0; i <= name.Length; i++)
        {
            if (i == name.Length || !IsHangul(name[i]))
            {
                if (i > start)
                {
                    result.Append(Capitalize(Word(name[start..i], own)));
                }

                if (i < name.Length)
                {
                    result.Append(name[i]);
                }

                start = i + 1;
            }
        }

        string latin = result.ToString();
        _cache[cacheKey] = latin;
        return latin;
    }

    /// <summary>One run of Hangul: the fewest known parts that cover it, unknown syllables romanized one by one.</summary>
    private static string Word(string word, Dictionary<string, string>? own)
    {
        int n = word.Length;
        var cost = new int[n + 1];
        var choice = new string[n + 1];
        var from = new int[n + 1];
        for (int i = 1; i <= n; i++)
        {
            cost[i] = int.MaxValue;
        }

        for (int end = 1; end <= n; end++)
        {
            for (int begin = 0; begin < end; begin++)
            {
                if (cost[begin] == int.MaxValue)
                {
                    continue;
                }

                string piece = word[begin..end];
                string? latin = null;
                int price;
                if (own is not null && own.TryGetValue(piece, out string? mine))
                {
                    latin = mine;
                    price = 10;
                }
                else if (_any.TryGetValue(piece, out string? other))
                {
                    latin = other;
                    price = 12;
                }
                else if (end - begin == 1)
                {
                    latin = Syllable(piece[0]);
                    price = 25;
                }
                else
                {
                    continue;
                }

                if (cost[begin] + price < cost[end])
                {
                    cost[end] = cost[begin] + price;
                    choice[end] = latin;
                    from[end] = begin;
                }
            }
        }

        var pieces = new List<string>();
        for (int at = n; at > 0; at = from[at])
        {
            pieces.Add(choice[at]);
        }

        pieces.Reverse();
        var joined = new StringBuilder();
        foreach (string piece in pieces)
        {
            joined.Append(piece.ToLowerInvariant());
        }

        return joined.ToString();
    }

    private static readonly string[] Initials = { "g", "kk", "n", "d", "tt", "r", "m", "b", "pp", "s", "ss", "", "j", "jj", "ch", "k", "t", "p", "h" };

    private static readonly string[] Medials = { "a", "ae", "ya", "yae", "eo", "e", "yeo", "ye", "o", "wa", "wae", "oe", "yo", "u", "wo", "we", "wi", "yu", "eu", "ui", "i" };

    private static readonly string[] Finals = { "", "k", "k", "k", "n", "n", "n", "t", "l", "k", "m", "l", "l", "l", "p", "l", "m", "p", "p", "t", "t", "ng", "t", "t", "k", "t", "p", "t" };

    /// <summary>Revised Romanization of one Hangul syllable, without the sound changes across syllables.</summary>
    public static string Syllable(char c)
    {
        if (!IsHangul(c))
        {
            return c.ToString();
        }

        int index = c - 0xAC00;
        int initial = index / (21 * 28);
        int medial = index % (21 * 28) / 28;
        int final = index % 28;
        return Initials[initial] + Medials[medial] + Finals[final];
    }

    private static void Learn(Dictionary<string, string> into, IReadOnlyList<string> korean, IReadOnlyList<string> latin)
    {
        for (int i = 0; i < korean.Count && i < latin.Count; i++)
        {
            into.TryAdd(korean[i], latin[i]);
        }
    }

    private static string Capitalize(string word) =>
        word.Length == 0 ? word : char.ToUpper(word[0], CultureInfo.InvariantCulture) + word[1..];

    private static bool IsHangul(char c) => c is >= '가' and <= '힣';

    private static bool HasHangul(string text)
    {
        foreach (char c in text)
        {
            if (IsHangul(c))
            {
                return true;
            }
        }

        return false;
    }
}
