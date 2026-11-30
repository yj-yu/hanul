using System.Text;

namespace Hanul.Shared.Sense;

/// <summary>
/// An encoder that remembers the vectors it has made, so the many fixed phrases of the content (ways of saying each
/// topic and intent) are encoded once per machine: the cache is saved to a file and read back on the next start. It is
/// keyed by the encoder's name, so a new model starts afresh. Thread-safe.
/// </summary>
public sealed class CachedEncoder : ISentenceEncoder
{
    private static readonly byte[] Magic = "HSNC"u8.ToArray();
    private readonly ISentenceEncoder _inner;
    private readonly Dictionary<string, float[]> _vectors = new(StringComparer.Ordinal);
    private readonly object _gate = new();

    public CachedEncoder(ISentenceEncoder inner)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
    }

    public string Name => _inner.Name;

    public int Dimensions => _inner.Dimensions;

    public float Baseline => _inner.Baseline;

    /// <summary>Phrases remembered.</summary>
    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _vectors.Count;
            }
        }
    }

    /// <summary>Whether anything was added since the cache was read or last saved.</summary>
    public bool Changed { get; private set; }

    public float[] Embed(string text) => EmbedMany(new[] { text })[0];

    public float[][] EmbedMany(IReadOnlyList<string> texts)
    {
        ArgumentNullException.ThrowIfNull(texts);
        var result = new float[texts.Count][];
        var missing = new List<string>();
        lock (_gate)
        {
            for (int i = 0; i < texts.Count; i++)
            {
                if (_vectors.TryGetValue(texts[i], out float[]? known))
                {
                    result[i] = known;
                }
                else if (!missing.Contains(texts[i]))
                {
                    missing.Add(texts[i]);
                }
            }
        }

        if (missing.Count > 0)
        {
            float[][] made = _inner.EmbedMany(missing);
            lock (_gate)
            {
                for (int i = 0; i < missing.Count; i++)
                {
                    _vectors[missing[i]] = made[i];
                }

                Changed = true;
                for (int i = 0; i < texts.Count; i++)
                {
                    result[i] ??= _vectors[texts[i]];
                }
            }
        }

        return result;
    }

    /// <summary>Writes every remembered vector (for this encoder) to a stream.</summary>
    public void Save(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        lock (_gate)
        {
            writer.Write(Magic);
            writer.Write(Name);
            writer.Write(Dimensions);
            writer.Write(_vectors.Count);
            foreach ((string text, float[] vector) in _vectors.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                writer.Write(text);
                foreach (float x in vector)
                {
                    writer.Write(x);
                }
            }

            Changed = false;
        }
    }

    /// <summary>Reads vectors saved earlier; a cache of another encoder or a broken file is ignored. Returns how many were read.</summary>
    public int Load(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        try
        {
            using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
            if (!reader.ReadBytes(4).AsSpan().SequenceEqual(Magic) || reader.ReadString() != Name || reader.ReadInt32() != Dimensions)
            {
                return 0;
            }

            int count = reader.ReadInt32();
            var read = new List<(string, float[])>(Math.Max(0, count));
            for (int i = 0; i < count; i++)
            {
                string text = reader.ReadString();
                var vector = new float[Dimensions];
                for (int d = 0; d < Dimensions; d++)
                {
                    vector[d] = reader.ReadSingle();
                }

                read.Add((text, vector));
            }

            lock (_gate)
            {
                foreach ((string text, float[] vector) in read)
                {
                    _vectors[text] = vector;
                }
            }

            return read.Count;
        }
        catch (EndOfStreamException)
        {
            return 0;
        }
        catch (IOException)
        {
            return 0;
        }
    }
}
