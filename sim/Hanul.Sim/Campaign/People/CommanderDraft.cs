using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign.People;

/// <summary>
/// Shared training plans for court founders, made commanders and road heroes. The plans spend
/// the same budget. A role is read from the actual abilities, never a permanent class or a
/// hidden multiplier. Wounds, training and age can therefore change a person's best role.
/// </summary>
public static class CommanderDraft
{
    // Valour, wisdom, command, governance, charm. Each row adds to HeroSetup.PointBudget.
    private static readonly int[][] Plans =
    [
        [81, 32, 64, 29, 44],
        [47, 79, 61, 35, 28],
        [60, 44, 81, 29, 36],
        [33, 55, 49, 79, 34],
        [39, 42, 53, 36, 80],
    ];

    private static readonly CharacterTrait[][] Traits =
    [
        [CharacterTrait.Brave, CharacterTrait.Ambitious, CharacterTrait.Stubborn],
        [CharacterTrait.Scholarly, CharacterTrait.Cautious, CharacterTrait.Wanderer],
        [CharacterTrait.Loyal, CharacterTrait.Stubborn, CharacterTrait.Brave],
        [CharacterTrait.Cautious, CharacterTrait.Pious, CharacterTrait.Scholarly],
        [CharacterTrait.Charming, CharacterTrait.Kind, CharacterTrait.Ambitious],
    ];

    public static Ability Focus(IReadOnlyList<int> abilities)
    {
        ArgumentNullException.ThrowIfNull(abilities);
        if (abilities.Count != Character.AbilityCount)
        {
            throw new ArgumentException("Expected five abilities.", nameof(abilities));
        }

        int best = 0;
        for (int a = 1; a < abilities.Count; a++)
        {
            if (abilities[a] > abilities[best])
            {
                best = a;
            }
        }

        return (Ability)best;
    }

    /// <summary>Make a distinctive, editable build. Spend points by transfer, without a reroll loop.</summary>
    public static int[] Train(Ability focus, DeterministicRandom random)
    {
        ArgumentNullException.ThrowIfNull(random);
        int primary = (int)focus;
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)primary, (uint)Plans.Length);
        int[] result = (int[])Plans[primary].Clone();
        for (int n = 0; n < 12; n++)
        {
            int from = random.NextInt(result.Length);
            int to = (from + random.NextInt(1, result.Length)) % result.Length;
            int points = random.NextInt(1, 5);
            int min = from == primary ? 74 : 20;
            int max = to == primary ? HeroSetup.MaxStart : 68;
            int transfer = Math.Min(points, Math.Min(result[from] - min, max - result[to]));
            result[from] -= transfer;
            result[to] += transfer;
        }

        return result;
    }

    /// <summary>Keep the second trait independent, while avoiding incompatible generated pairs.</summary>
    public static (CharacterTrait First, CharacterTrait Second) Temperament(Ability focus, DeterministicRandom random)
    {
        ArgumentNullException.ThrowIfNull(random);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)focus, (uint)Traits.Length);
        CharacterTrait first = random.Pick(Traits[(int)focus]);
        CharacterTrait[] possible = Enum.GetValues<CharacterTrait>().Where(t => first != t && (first, t) is not
            ((CharacterTrait.Brave, CharacterTrait.Cautious) or (CharacterTrait.Cautious, CharacterTrait.Brave)
            or (CharacterTrait.Loyal, CharacterTrait.Wanderer) or (CharacterTrait.Wanderer, CharacterTrait.Loyal)
            or (CharacterTrait.Kind, CharacterTrait.Cruel) or (CharacterTrait.Cruel, CharacterTrait.Kind))).ToArray();
        return (first, random.Pick(possible));
    }

    /// <summary>Use the culture's actual surname and naming order in both the editor and candidate rolls.</summary>
    public static (string Family, string Given) Name(Culture culture, DeterministicRandom random)
    {
        ArgumentNullException.ThrowIfNull(culture);
        ArgumentNullException.ThrowIfNull(random);
        string family = PersonNames.Family(culture, random);
        string given = PersonNames.Given(culture, random);
        return (family, RefineName(culture, family, given, random));
    }

    internal static string RefineName(Culture culture, string family, string given,
        DeterministicRandom random, Func<string, bool>? taken = null)
    {
        // Keep the house intact. A very small custom name list may have no alternative.
        for (int n = 0; n < 24; n++)
        {
            bool echo = Repeats(given) || (culture.NameRules.FamilyFirst
                ? SharesBoundary(family, given) : SharesBoundary(given, family));
            if (!echo && taken?.Invoke(given) != true)
            {
                break;
            }

            given = PersonNames.Given(culture, random);
        }

        return given;

        static bool SharesBoundary(string left, string right)
        {
            for (int size = 1; size <= Math.Min(left.Length, right.Length); size++)
            {
                if (left.AsSpan(left.Length - size).SequenceEqual(right.AsSpan(0, size)))
                {
                    return true;
                }
            }

            return false;
        }

        static bool Repeats(string value)
        {
            for (int start = 0; start < value.Length - 1; start++)
            {
                for (int size = 1; start + 2 * size <= value.Length; size++)
                {
                    if (value.AsSpan(start, size).SequenceEqual(value.AsSpan(start + size, size)))
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }

    /// <summary>A reproducible roll for a preview. Use a separate seed so browsing cannot advance campaign time or luck.</summary>
    public static HeroSetup Roll(Culture culture, Ability focus, ulong seed)
    {
        ArgumentNullException.ThrowIfNull(culture);
        var random = new DeterministicRandom(seed);
        int[] abilities = Train(focus, random);
        (CharacterTrait first, CharacterTrait second) = Temperament(focus, random);
        var (family, given) = Name(culture, random);
        return new HeroSetup
        {
            Culture = culture.Id,
            FamilyName = family,
            GivenName = given,
            Age = random.NextInt(20, 46),
            Sex = random.NextBool() ? Sex.Female : Sex.Male,
            Abilities = abilities,
            TraitA = first,
            TraitB = second,
            Looks = Enumerable.Range(0, Looks.GeneCount).Select(_ => random.NextInt(Looks.VariantCount)).ToArray(),
        };
    }

    /// <summary>
    /// The world's ordinary founders lean toward one of three field roles. Combat aptitude, traits and
    /// the previous appointment inform the choice. This consumes no additional world random numbers.
    /// Keep the original rolls as variation around the plan, with a narrower range than five unrelated rolls.
    /// </summary>
    internal static Ability TrainFounder(Character person, Ability? previous)
    {
        int valour = person.Valour + (person.HasTrait(CharacterTrait.Brave) ? 13 : 0);
        int wisdom = person.Wisdom + (person.HasTrait(CharacterTrait.Scholarly) ? 13 : 0);
        int command = person.Command + (person.HasTrait(CharacterTrait.Loyal) ? 13 : 0);
        Span<int> scores = [valour, wisdom, command];
        if (previous is Ability.Valour or Ability.Wisdom or Ability.Command)
        {
            scores[(int)previous] = -1;
        }

        int primary = scores[0] >= scores[1] ? 0 : 1;
        if (scores[2] > scores[primary])
        {
            primary = 2;
        }

        int[] plan = Plans[primary];
        for (int i = 0; i < plan.Length; i++)
        {
            int spread = (person.Get((Ability)i) - 38) / 3;
            int floor = i == primary ? 71 : 17;
            int ceiling = i == primary ? 85 : 68;
            person.Set((Ability)i, Math.Clamp(plan[i] - 4 + spread, floor, ceiling));
        }

        return (Ability)primary;
    }
}
