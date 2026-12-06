using System.Buffers.Binary;
using System.Text;

namespace Hanul.Shared.Sense;

/// <summary>
/// The small offline sentence-embedding model the game ships (client/assets/sense/sense.bin): a static table of sub-word
/// pieces distilled from a multilingual transformer by tools/sense/distill.py. A sentence's vector is the weighted mean
/// of its pieces, found by the same Viterbi segmentation the distiller used, so no neural runtime is needed and the
/// result is the same on every machine. Presentation only: the simulation never reads it.
/// </summary>
public sealed class SenseModel : ISentenceEncoder
{
    private const string Space = "▁";
    private static readonly byte[] Magic = "HSNS"u8.ToArray();

    private readonly Dictionary<string, int> _index = new(StringComparer.Ordinal);
    private readonly float[] _scores;
    private readonly float[] _weights;
    private readonly float[] _scales;
    private readonly sbyte[] _table;
    private readonly int _longest;

    private SenseModel(int dims, int count)
    {
        Dimensions = dims;
        _scores = new float[count];
        _weights = new float[count];
        _scales = new float[count];
        _table = new sbyte[dims * count];
    }

    /// <summary>Length of every vector.</summary>
    public int Dimensions { get; }

    /// <summary>The distilled table's name for vector caches.</summary>
    public string Name => $"table-{Dimensions}-{Count}";

    /// <summary>The table's cosines are used as they are.</summary>
    public float Baseline => 0f;

    /// <summary>Pieces in the table.</summary>
    public int Count => _scores.Length;

    /// <summary>Reads a sense.bin; throws <see cref="InvalidDataException"/> when the bytes are not one.</summary>
    public static SenseModel Load(ReadOnlySpan<byte> data)
    {
        if (data.Length < 16 || !data[..4].SequenceEqual(Magic))
        {
            throw new InvalidDataException("not a sense model");
        }

        int version = BinaryPrimitives.ReadInt32LittleEndian(data[4..]);
        int dims = BinaryPrimitives.ReadInt32LittleEndian(data[8..]);
        int count = BinaryPrimitives.ReadInt32LittleEndian(data[12..]);
        if (version != 1 || dims <= 0 || dims > 4096 || count <= 0)
        {
            throw new InvalidDataException($"unsupported sense model (version {version}, {dims} dims, {count} pieces)");
        }

        var model = new SenseModel(dims, count);
        int at = 16;
        int longest = 1;
        for (int k = 0; k < count; k++)
        {
            int length = data[at++];
            string piece = Encoding.UTF8.GetString(data.Slice(at, length));
            at += length;
            model._index.TryAdd(piece, k);
            longest = Math.Max(longest, piece.Length);
            model._scores[k] = BinaryPrimitives.ReadSingleLittleEndian(data[at..]);
            model._weights[k] = BinaryPrimitives.ReadSingleLittleEndian(data[(at + 4)..]);
            model._scales[k] = BinaryPrimitives.ReadSingleLittleEndian(data[(at + 8)..]);
            at += 12;
            for (int d = 0; d < dims; d++)
            {
                model._table[k * dims + d] = unchecked((sbyte)data[at + d]);
            }

            at += dims;
        }

        if (at != data.Length)
        {
            throw new InvalidDataException("sense model has trailing bytes");
        }

        return new SenseModel(model, longest);
    }

    private SenseModel(SenseModel loaded, int longest)
    {
        Dimensions = loaded.Dimensions;
        _index = loaded._index;
        _scores = loaded._scores;
        _weights = loaded._weights;
        _scales = loaded._scales;
        _table = loaded._table;
        _longest = longest;
    }

    /// <summary>Lowercases and turns everything but letters, digits, apostrophes and hyphens into spaces, as the distiller does.</summary>
    public static string Normalize(string text)
    {
        string folded;
        try
        {
            folded = text.Normalize(NormalizationForm.FormKC);
        }
        catch (PlatformNotSupportedException)
        {
            folded = text;
        }

        var builder = new StringBuilder(folded.Length);
        foreach (char value in folded)
        {
            // In invariant globalization, compatibility normalization may leave full-width ASCII unchanged.
            char c = value is >= '\uFF01' and <= '\uFF5E' ? (char)(value - 0xFEE0) : value;
            builder.Append(char.IsLetterOrDigit(c) || c is '\'' or '-' ? char.ToLowerInvariant(c) : ' ');
        }

        return builder.ToString();
    }

    /// <summary>The piece numbers of a text, by the highest-scoring segmentation of each word.</summary>
    public List<int> Tokenize(string text)
    {
        var pieces = new List<int>();
        var word = new List<int>();
        foreach (string raw in Normalize(text).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string w = Space + raw;
            int n = w.Length;
            var best = new double[n + 1];
            var from = new int[n + 1];
            var piece = new int[n + 1];
            best[0] = 0;
            for (int e = 1; e <= n; e++)
            {
                best[e] = best[e - 1] - 100.0;
                from[e] = e - 1;
                piece[e] = -1;
                for (int s = Math.Max(0, e - _longest); s < e; s++)
                {
                    if (_index.TryGetValue(w[s..e], out int k))
                    {
                        double score = best[s] + _scores[k];
                        if (score > best[e])
                        {
                            best[e] = score;
                            from[e] = s;
                            piece[e] = k;
                        }
                    }
                }
            }

            word.Clear();
            for (int e = n; e > 0; e = from[e])
            {
                if (piece[e] >= 0)
                {
                    word.Add(piece[e]);
                }
            }

            word.Reverse();
            pieces.AddRange(word);
        }

        return pieces;
    }

    /// <summary>The unit-length vector of a text, or all zeros when none of it is known.</summary>
    public float[] Embed(string text)
    {
        var vector = new float[Dimensions];
        foreach (int k in Tokenize(text))
        {
            float w = _weights[k] * _scales[k];
            int row = k * Dimensions;
            for (int d = 0; d < Dimensions; d++)
            {
                vector[d] += _table[row + d] * w;
            }
        }

        float norm = 0;
        foreach (float x in vector)
        {
            norm += x * x;
        }

        if (norm > 0)
        {
            float inv = 1f / MathF.Sqrt(norm);
            for (int d = 0; d < Dimensions; d++)
            {
                vector[d] *= inv;
            }
        }

        return vector;
    }

    /// <summary>Cosine of two unit vectors.</summary>
    public static float Similarity(float[] a, float[] b)
    {
        float sum = 0;
        int n = Math.Min(a.Length, b.Length);
        for (int i = 0; i < n; i++)
        {
            sum += a[i] * b[i];
        }

        return sum;
    }
}
