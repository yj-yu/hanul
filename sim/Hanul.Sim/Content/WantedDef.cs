namespace Hanul.Sim.Content;

/// <summary>
/// The wording of a court's wanted notice: which courts post it, the words nailed to the gate, and how much more (or
/// less) than the plain bounty the court offers. Notices name an outlaw chief whose band troubles the court's land.
/// </summary>
public sealed record WantedDef
{
    public required ContentId Id { get; init; }

    public required LocalizedText Names { get; init; }

    /// <summary>The words of the notice; {name} is the wanted chief.</summary>
    public required LocalizedText Text { get; init; }

    /// <summary>Cultures whose courts post this notice; empty for every court.</summary>
    public IReadOnlyList<ContentId> Cultures { get; init; } = Array.Empty<ContentId>();

    /// <summary>Percent of the band's plain bounty the court offers for the chief (100 or more).</summary>
    public int RewardPercent { get; init; } = 200;

    /// <summary>Days the notice stays on the gate.</summary>
    public int Days { get; init; } = 60;
}
