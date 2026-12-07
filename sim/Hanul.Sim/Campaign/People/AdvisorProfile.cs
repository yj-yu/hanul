namespace Hanul.Sim.Campaign.People;

/// <summary>Stable, bounded preferences for an appointed player's advisor.</summary>
public readonly record struct AdvisorProfile(int Skill, int Temper, int Loyalty)
{
    public static AdvisorProfile From(Character person, Ability ability) =>
        new(person.Get(ability), TemperOf(person.TraitA) + TemperOf(person.TraitB), person.Loyalty);

    // Skilled and bold officers accept more immediate risk. Loyalty gives greater weight to keeping troops and towns safe.
    private int Risk => Math.Clamp(Temper + (Skill - 50) / 8 - (Loyalty - 50) / 7, -18, 18);

    public int RetreatMorale => Math.Clamp(32 - Risk, 20, 46);
    public int ReturnMorale => Math.Max(RetreatMorale + 5, 47 - (Skill - 50) / 12);
    public int LowTaxOrder => Math.Clamp(38 - Risk, 28, 50);
    public int ReliefReserve(int baseReserve) =>
        Math.Max(baseReserve / 2, baseReserve + 5 * Temper - (Skill - 50) - (Loyalty - 50));
    public int BuildReserve(int baseReserve) =>
        Math.Max(baseReserve * 3 / 4, baseReserve - 5 * Risk);

    private static int TemperOf(CharacterTrait trait) => trait switch
    {
        CharacterTrait.Brave => 8,
        CharacterTrait.Ambitious => 6,
        CharacterTrait.Greedy or CharacterTrait.Cruel => 5,
        CharacterTrait.Cautious => -8,
        CharacterTrait.Kind => -6,
        CharacterTrait.Loyal or CharacterTrait.Pious or CharacterTrait.Scholarly => -4,
        _ => 0,
    };
}
