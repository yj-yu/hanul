using System.Text;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign.People;

/// <summary>Builds names from a culture's name rules with the world's random, drawing in a fixed order so every peer agrees.</summary>
public static class PersonNames
{
    /// <summary>A name from one rule: between the rule's minimum and maximum parts, joined, and half the time a suffix when the rule has any.</summary>
    public static string From(NameRule rule, DeterministicRandom random)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(random);
        int count = rule.MinParts >= rule.MaxParts ? rule.MinParts : random.NextInt(rule.MinParts, rule.MaxParts + 1);
        var text = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            if (i > 0)
            {
                text.Append(rule.Joiner);
            }

            text.Append(random.Pick(rule.Parts));
        }

        if (rule.Suffixes.Count > 0 && random.NextBool())
        {
            text.Append(random.Pick(rule.Suffixes));
        }

        return text.ToString();
    }

    public static string Given(Culture culture, DeterministicRandom random)
    {
        ArgumentNullException.ThrowIfNull(culture);
        return From(culture.NameRules.Given, random);
    }

    /// <summary>A house name; a culture without a family rule names its houses after places.</summary>
    public static string Family(Culture culture, DeterministicRandom random)
    {
        ArgumentNullException.ThrowIfNull(culture);
        return From(culture.NameRules.Family ?? culture.NameRules.Place, random);
    }
}
