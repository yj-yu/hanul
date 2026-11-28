namespace Hanul.Sim.Content;

/// <summary>Display text in the two launch languages. Other languages arrive through language packs later.</summary>
public sealed record LocalizedText
{
    public required string Ko { get; init; }

    public required string En { get; init; }

    /// <summary>Returns the text for a BCP-47-ish language tag, falling back to English.</summary>
    public string Get(string language) =>
        language.StartsWith("ko", StringComparison.OrdinalIgnoreCase) ? Ko : En;

    public override string ToString() => Ko;
}
