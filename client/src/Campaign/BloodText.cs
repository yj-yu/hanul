using System.Collections.Generic;
using System.Text;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

/// <summary>Korean words for the blood: aptitudes, blood traits and what a match would give the children.</summary>
public static class BloodText
{
    private static string[] AbilityShort => new[] { Loc.T("무"), Loc.T("지"), Loc.T("통"), Loc.T("정"), Loc.T("매") };

    public static string Name(CampaignWorld world, int trait) =>
        trait >= 0 && trait < world.BloodTraitDefs.Count ? world.BloodTraitDefs[trait].Names.Local() : "?";

    /// <summary>"무7 지5 통6 정4 매8": the aptitudes a person lives with.</summary>
    public static string Aptitudes(CampaignWorld world, Character person)
    {
        var text = new StringBuilder();
        for (int x = 0; x < Character.AbilityCount; x++)
        {
            text.Append(x > 0 ? " " : string.Empty).Append(AbilityShort[x]).Append(world.EffectiveAptitude(person, (Ability)x));
        }

        return text.ToString();
    }

    public static string Traits(CampaignWorld world, List<int> traits)
    {
        var names = new List<string>();
        foreach (int trait in traits)
        {
            names.Add(Name(world, trait));
        }

        return string.Join(", ", names);
    }

    /// <summary>One line of what the children of the two would be like: mean aptitudes, the likeliest traits, twins and kinship.</summary>
    public static string Forecast(CampaignWorld world, BloodForecast forecast)
    {
        var text = new StringBuilder(Loc.T("자질 "));
        for (int x = 0; x < Character.AbilityCount; x++)
        {
            int mean = forecast.AptitudeMean[x];
            text.Append(x > 0 ? " " : string.Empty).Append(AbilityShort[x]).Append(mean / 10).Append('.').Append(mean % 10);
        }

        var traits = new List<(int Trait, int Percent)>(forecast.Traits);
        traits.Sort((a, b) => b.Percent != a.Percent ? b.Percent.CompareTo(a.Percent) : a.Trait.CompareTo(b.Trait));
        for (int i = 0; i < traits.Count && i < 5; i++)
        {
            text.Append(" · ").Append(Name(world, traits[i].Trait)).Append(' ').Append(traits[i].Percent).Append('%');
        }

        if (forecast.Twins > 0)
        {
            text.Append(Loc.T(" · 쌍둥이 ")).Append(forecast.Twins).Append('%');
        }

        if (forecast.Kinship > 0)
        {
            text.Append(Loc.T(" · 근친 ")).Append(forecast.Kinship / 100).Append('.').Append(forecast.Kinship % 100 / 10).Append('%');
        }

        return text.ToString();
    }
}
