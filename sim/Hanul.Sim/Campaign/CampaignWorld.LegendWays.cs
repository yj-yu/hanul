using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>
/// Where legends meet the court's culture and its wars: a legend about someone is stronger when their court keeps
/// traditions of the pillar that legend's theme draws on, and every battle a general wins carries their spreading
/// legend one town farther, taking the field's town from a beaten general's legend. No state of its own.
/// </summary>
public sealed partial class CampaignWorld
{
    /// <summary>Legend strength each kept tradition of a matching pillar adds.</summary>
    public const int LegendTraditionStrength = 2;

    /// <summary>Strength the traditions of the person's court add to a legend of this theme about them.</summary>
    public int TraditionLegendStrength(Character person, LegendTheme theme)
    {
        ArgumentNullException.ThrowIfNull(person);
        if (person.Faction < 0)
        {
            return 0;
        }

        int sum = 0;
        foreach (int t in TraditionsOf(person.Faction))
        {
            if (FeedsTheme(TraditionList[t].Pillar, theme))
            {
                sum += LegendTraditionStrength;
            }
        }

        return sum;
    }

    /// <summary>Whether a tradition of this pillar makes legends of this theme ring truer.</summary>
    public static bool FeedsTheme(TraditionPillar pillar, LegendTheme theme) => theme switch
    {
        LegendTheme.Valour => pillar is TraditionPillar.Martial,
        LegendTheme.Lineage => pillar is TraditionPillar.Court,
        LegendTheme.Folk => pillar is TraditionPillar.Land or TraditionPillar.Roam or TraditionPillar.Sea,
        _ => pillar is TraditionPillar.Spirit or TraditionPillar.Craft,
    };

    /// <summary>
    /// A won battle feeds the tale: a legend about the victor that is still spreading takes the field's town from a
    /// beaten general's legend and reaches one town more.
    /// </summary>
    internal void LegendsAfterBattle(int winnerGeneral, int loserGeneral, int region)
    {
        if (CharacterById(winnerGeneral) is not { IsAlive: true } general || SpreadingLegendOf(general.Id) is not { } legend)
        {
            return;
        }

        EnsureLegendMap();
        LegendDef def = LegendDefOf(legend);
        if (region >= 0 && region < _legendAt.Length && loserGeneral >= 0 && _legendAt[region] >= 0
            && _spreadLegends[_legendAt[region]].Subject == loserGeneral)
        {
            TakeTown(legend, region);
        }

        if (legend.Regions.Count < def.Regions && NextTown(legend) is var next and >= 0)
        {
            TakeTown(legend, next);
        }

        if (legend.Regions.Count >= def.Regions)
        {
            CompleteLegend(legend, def);
        }
    }
}
