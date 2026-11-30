namespace Hanul.Sim.Campaign.People;

/// <summary>
/// How a person weighs choices when the court or an army decides for them: nine values from -100 to 100 read off their
/// temperament, traits and wits, in the manner of the great dynasty games. Bold rulers fight at worse odds, the
/// compassionate shrink from murder, the greedy hoard, the honourable keep faith, the vengeful remember. Acting against
/// one's own nature (a gentle soul ordering a killing) costs stress.
/// </summary>
public readonly record struct AiPersonality(
    int Boldness,
    int Compassion,
    int Greed,
    int Honor,
    int Rationality,
    int Sociability,
    int Vengefulness,
    int Zeal,
    int Energy)
{
    /// <summary>Nobody in particular: every value zero.</summary>
    public static AiPersonality Plain => default;
}
