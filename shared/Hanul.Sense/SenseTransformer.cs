using System.Buffers.Binary;
using System.Text;
using Hanul.Shared.Sense;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace Hanul.Sense;

/// <summary>
/// The multilingual sentence transformer (e5-small, Korean-tuned; client/assets/sense/sense.onnx with its cut-down
/// vocabulary sense.vocab, made by tools/sense/transformer.py) run on the CPU with ONNX Runtime: the sentence is split by
/// the same Viterbi segmentation as the teacher's unigram tokenizer over the kept pieces, prefixed "query: ", encoded and
/// mean-pooled. Far better at meaning than the distilled table, a few milliseconds a sentence. Thread-safe.
/// Presentation only: the simulation never reads it.
/// </summary>
public sealed class SenseTransformer : ISentenceEncoder, IDisposable
{
    private const string Space = "▁";
    private const long Begin = 0;
    private const long End = 2;
    private const long Unknown = 3;
    private const int MaxTokens = 64;
    private static readonly byte[] Magic = "HSNV"u8.ToArray();

    private readonly InferenceSession _session;
    private readonly CancellationToken _shutdown;
    private readonly Dictionary<string, int> _index = new(StringComparer.Ordinal);
    private readonly float[] _scores;
    private readonly long[] _prefix;
    private readonly int _longest;
    private readonly bool _types;

    private SenseTransformer(InferenceSession session, string[] pieces, float[] scores, CancellationToken shutdown)
    {
        _session = session;
        _shutdown = shutdown;
        _scores = scores;
        int longest = 1;
        for (int k = 4; k < pieces.Length; k++)
        {
            _index.TryAdd(pieces[k], k);
            longest = Math.Max(longest, pieces[k].Length);
        }

        _longest = longest;
        _prefix = new[] { "▁que", "ry", ":" }.Select(p => _index.TryGetValue(p, out int k) ? (long)k : Unknown).ToArray();
        _types = session.InputMetadata.ContainsKey("token_type_ids");
        Dimensions = session.OutputMetadata.First().Value.Dimensions[^1];
        Name = $"e5-{Dimensions}-{pieces.Length}";
    }

    public string Name { get; }

    public int Dimensions { get; }

    /// <summary>e5 puts most sentences fairly close together; unrelated ones sit near this cosine.</summary>
    public float Baseline => 0.35f;

    /// <summary>Opens the model and its vocabulary; throws when either is missing or broken, or ONNX Runtime cannot load.</summary>
    public static SenseTransformer Load(byte[] model, ReadOnlySpan<byte> vocab, int threads = 1) =>
        Load(model, vocab, threads, default);

    /// <summary>Stops preparing new batches on shutdown. Join all callers before disposing the session.</summary>
    public static SenseTransformer Load(byte[] model, ReadOnlySpan<byte> vocab, int threads, CancellationToken shutdown)
    {
        shutdown.ThrowIfCancellationRequested();
        if (vocab.Length < 12 || !vocab[..4].SequenceEqual(Magic))
        {
            throw new InvalidDataException("not a sense vocabulary");
        }

        int count = BinaryPrimitives.ReadInt32LittleEndian(vocab[8..]);
        var pieces = new string[count];
        var scores = new float[count];
        int at = 12;
        for (int k = 0; k < count; k++)
        {
            int length = vocab[at++];
            pieces[k] = Encoding.UTF8.GetString(vocab.Slice(at, length));
            at += length;
            scores[k] = BinaryPrimitives.ReadSingleLittleEndian(vocab[at..]);
            at += 4;
        }

        shutdown.ThrowIfCancellationRequested();
        using var options = new SessionOptions { IntraOpNumThreads = Math.Max(1, threads), InterOpNumThreads = 1 };
        options.GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL;
        var session = new InferenceSession(model, options);
        try
        {
            shutdown.ThrowIfCancellationRequested();
            return new SenseTransformer(session, pieces, scores, shutdown);
        }
        catch
        {
            session.Dispose();
            throw;
        }
    }

    /// <summary>The piece numbers of a text: the begin mark, the "query: " prefix, the pieces, the end mark.</summary>
    public List<long> Tokenize(string text)
    {
        _shutdown.ThrowIfCancellationRequested();
        var ids = new List<long> { Begin };
        ids.AddRange(_prefix);
        foreach (string raw in SenseModel.Normalize(text ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string w = Space + raw;
            int n = w.Length;
            var best = new double[n + 1];
            var from = new int[n + 1];
            var piece = new int[n + 1];
            for (int e = 1; e <= n; e++)
            {
                best[e] = best[e - 1] - 100.0;
                from[e] = e - 1;
                piece[e] = (int)Unknown;
                for (int s = Math.Max(0, e - _longest); s < e; s++)
                {
                    if (_index.TryGetValue(w[s..e], out int k) && best[s] + _scores[k] > best[e])
                    {
                        best[e] = best[s] + _scores[k];
                        from[e] = s;
                        piece[e] = k;
                    }
                }
            }

            int mark = ids.Count;
            for (int e = n; e > 0; e = from[e])
            {
                ids.Add(piece[e]);
            }

            ids.Reverse(mark, ids.Count - mark);
            if (ids.Count >= MaxTokens - 1)
            {
                ids.RemoveRange(MaxTokens - 1, ids.Count - (MaxTokens - 1));
                break;
            }
        }

        ids.Add(End);
        return ids;
    }

    public float[] Embed(string text) => EmbedMany(new[] { text })[0];

    /// <summary>Vectors of many texts, run in batches of like length (much faster than one by one).</summary>
    public float[][] EmbedMany(IReadOnlyList<string> texts) => EmbedMany(texts, 32);

    /// <summary>Vectors of many texts in batches of <paramref name="batch"/>.</summary>
    public float[][] EmbedMany(IReadOnlyList<string> texts, int batch)
    {
        ArgumentNullException.ThrowIfNull(texts);
        var tokens = texts.Select(Tokenize).ToArray();
        var order = Enumerable.Range(0, texts.Count).OrderBy(i => tokens[i].Count).ToArray();
        var result = new float[texts.Count][];
        for (int start = 0; start < order.Length; start += batch)
        {
            _shutdown.ThrowIfCancellationRequested();
            int[] group = order.Skip(start).Take(batch).ToArray();
            int width = group.Max(i => tokens[i].Count);
            var ids = new DenseTensor<long>(new[] { group.Length, width });
            var mask = new DenseTensor<long>(new[] { group.Length, width });
            var types = new DenseTensor<long>(new[] { group.Length, width });
            for (int b = 0; b < group.Length; b++)
            {
                List<long> t = tokens[group[b]];
                for (int j = 0; j < width; j++)
                {
                    ids[b, j] = j < t.Count ? t[j] : 1;
                    mask[b, j] = j < t.Count ? 1 : 0;
                }
            }

            var inputs = new List<NamedOnnxValue>
            {
                NamedOnnxValue.CreateFromTensor("input_ids", ids),
                NamedOnnxValue.CreateFromTensor("attention_mask", mask),
            };
            if (_types)
            {
                inputs.Add(NamedOnnxValue.CreateFromTensor("token_type_ids", types));
            }

            // The host waits for this batch, including disposal of its
            // native tensors. Never close the session from a cancellation callback.
            _shutdown.ThrowIfCancellationRequested();
            using IDisposableReadOnlyCollection<DisposableNamedOnnxValue> outputs = _session.Run(inputs);
            _shutdown.ThrowIfCancellationRequested();
            Tensor<float> hidden = outputs.First().AsTensor<float>();
            for (int b = 0; b < group.Length; b++)
            {
                int length = tokens[group[b]].Count;
                var v = new float[Dimensions];
                for (int j = 0; j < length; j++)
                {
                    for (int d = 0; d < Dimensions; d++)
                    {
                        v[d] += hidden[b, j, d];
                    }
                }

                float norm = 0;
                for (int d = 0; d < Dimensions; d++)
                {
                    norm += v[d] * v[d];
                }

                float inv = norm > 0 ? 1f / MathF.Sqrt(norm) : 0f;
                for (int d = 0; d < Dimensions; d++)
                {
                    v[d] *= inv;
                }

                result[group[b]] = v;
            }
        }

        return result;
    }

    public void Dispose() => _session.Dispose();
}
