namespace Hanul.Shared.Sense;

/// <summary>
/// Keyword likeness that needs no model: overlapping letters and letter pairs of two texts (Dice), with the filler of a
/// wish ("…하고 싶다", "I want to") taken out. Used beside <see cref="SenseModel"/>, and alone when the model is absent.
/// </summary>
public static class TextMatch
{
    private static readonly HashSet<string> Filler = new(StringComparer.Ordinal)
    {
        "싶다", "싶어", "싶은데", "싶네", "싶어요", "싶습니다", "하고", "하자", "해", "해줘", "좀", "나", "내가", "나는", "저", "제가", "그냥",
        "어디", "뭐", "뭘", "것", "거", "수", "있을까", "있나", "없나", "할까", "하고싶어", "i", "want", "to", "the", "a", "an", "some",
        "let's", "lets", "me", "my", "please", "can", "go", "do", "need", "would", "like", "will", "should",
    };

    /// <summary>The letters and letter pairs of a text's meaningful words.</summary>
    public static HashSet<string> Grams(string text)
    {
        var grams = new HashSet<string>(StringComparer.Ordinal);
        foreach (string word in Words(text))
        {
            for (int i = 0; i < word.Length; i++)
            {
                grams.Add(word.Substring(i, 1));
                if (i + 1 < word.Length)
                {
                    grams.Add(word.Substring(i, 2));
                }
            }
        }

        return grams;
    }

    /// <summary>The normalized words of a text without the filler.</summary>
    public static IEnumerable<string> Words(string text) =>
        SenseModel.Normalize(text).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => !Filler.Contains(w));

    /// <summary>0..1: how much of the two texts' letters and pairs are shared.</summary>
    public static float Score(HashSet<string> query, HashSet<string> doc)
    {
        if (query.Count == 0 || doc.Count == 0)
        {
            return 0;
        }

        int shared = 0;
        int sharedPairs = 0;
        foreach (string gram in query)
        {
            if (doc.Contains(gram))
            {
                shared++;
                if (gram.Length == 2)
                {
                    sharedPairs++;
                }
            }
        }

        float dice = 2f * shared / (query.Count + doc.Count);
        float pairs = query.Count(g => g.Length == 2) is int qp and > 0 ? (float)sharedPairs / qp : 0;
        return Math.Clamp(0.5f * dice + 0.5f * pairs, 0, 1);
    }
}
