using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>
/// The person a player makes for the hero's road before the world starts: their name, culture, sex, age, the five
/// abilities bought from a fixed budget, two traits and the region they set out from. The world creates them as a
/// drifter once its own people stand, so the same setup always yields the same hero.
/// </summary>
public sealed record HeroSetup
{
    /// <summary>Points the five abilities may add up to; a promising drifter of the world has about 185.</summary>
    public const int PointBudget = 250;

    public const int MinStart = 10;

    public const int MaxStart = 85;

    public const int MinAge = 16;

    public const int MaxAge = 60;

    public const int MaxNameLength = 16;

    public const int StartingSilver = 120;

    public required string GivenName { get; init; }

    public required string FamilyName { get; init; }

    public required ContentId Culture { get; init; }

    public Sex Sex { get; init; } = Sex.Male;

    public int Age { get; init; } = 20;

    /// <summary>Valour, wisdom, command, governance and charm, in <see cref="Ability"/> order.</summary>
    public required IReadOnlyList<int> Abilities { get; init; }

    public CharacterTrait TraitA { get; init; } = CharacterTrait.Brave;

    public CharacterTrait TraitB { get; init; } = CharacterTrait.Ambitious;

    /// <summary>Region the hero starts in, or null for the first land region of their culture on the map.</summary>
    public ContentId? Origin { get; init; }

    public int Silver { get; init; } = StartingSilver;

    /// <summary>The face the player picked: a variant (0..63) for each <see cref="LookGene"/>, -1 to leave one to chance; null leaves the whole face to chance.</summary>
    public IReadOnlyList<int>? Looks { get; init; }

    /// <summary>Why the setup cannot make a person, or null when it can: "name", "family", "culture", "age", "abilities", "points", "traits", "silver", "looks".</summary>
    public string? Validate(ContentDatabase content)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (string.IsNullOrWhiteSpace(GivenName) || GivenName.Length > MaxNameLength)
        {
            return "name";
        }

        if (string.IsNullOrWhiteSpace(FamilyName) || FamilyName.Length > MaxNameLength)
        {
            return "family";
        }

        if (!content.TryGetCulture(Culture, out _))
        {
            return "culture";
        }

        if (Age < MinAge || Age > MaxAge)
        {
            return "age";
        }

        if (Abilities.Count != Character.AbilityCount)
        {
            return "abilities";
        }

        int sum = 0;
        for (int i = 0; i < Abilities.Count; i++)
        {
            if (Abilities[i] < MinStart || Abilities[i] > MaxStart)
            {
                return "abilities";
            }

            sum += Abilities[i];
        }

        if (sum > PointBudget)
        {
            return "points";
        }

        if (TraitA == TraitB)
        {
            return "traits";
        }

        if (Looks is not null)
        {
            if (Looks.Count != People.Looks.GeneCount)
            {
                return "looks";
            }

            for (int i = 0; i < Looks.Count; i++)
            {
                if (Looks[i] < -1 || Looks[i] >= People.Looks.VariantCount)
                {
                    return "looks";
                }
            }
        }

        return Silver < 0 ? "silver" : null;
    }
}
