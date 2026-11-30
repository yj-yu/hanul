namespace Hanul.Shared.Sense;

/// <summary>
/// Turns a sentence into a unit vector whose cosine with another says how alike they mean: the distilled table
/// (<see cref="SenseModel"/>) or the sentence transformer itself (Hanul.Sense.SenseTransformer). Vectors of two
/// encoders never mix. Presentation only: the simulation never reads them.
/// </summary>
public interface ISentenceEncoder
{
    /// <summary>A name that changes whenever the vectors would (a cache of vectors is keyed by it).</summary>
    string Name { get; }

    /// <summary>Length of every vector.</summary>
    int Dimensions { get; }

    /// <summary>The cosine two unrelated sentences typically reach; <see cref="Calibrate"/> maps it to 0.</summary>
    float Baseline { get; }

    /// <summary>The unit-length vector of a text (all zeros when nothing of it is known).</summary>
    float[] Embed(string text);

    /// <summary>Vectors of many texts at once (an encoder may batch them).</summary>
    float[][] EmbedMany(IReadOnlyList<string> texts) => texts.Select(Embed).ToArray();
}

/// <summary>Helpers shared by every encoder.</summary>
public static class SentenceEncoders
{
    /// <summary>A cosine moved onto one scale for every encoder: 0 for unrelated sentences, 1 for the same.</summary>
    public static float Calibrate(this ISentenceEncoder encoder, float cosine) =>
        encoder.Baseline <= 0f ? cosine : (cosine - encoder.Baseline) / (1f - encoder.Baseline);
}
