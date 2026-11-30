using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

/// <summary>
/// 문화의 전통: every culture keeps the traditions that name it. Their realm modifiers count in
/// <see cref="FactionStat"/> for the courts of that culture; a legend about one of its people gains their legend
/// strength; and when one of its generals wins a battle, their name and their legend go farther. Every victory carries
/// a victor's spreading legend one town (and takes the field's town from a beaten general's legend); traditions add more.
/// Traditions are content, so they keep no state of their own.
/// </summary>
public sealed partial class CampaignWorld
{
    private TraditionDef[]? _traditionDefs;
    private int[][]? _factionTraditions;

    /// <summary>The cultural traditions, in id order.</summary>
    public IReadOnlyList<TraditionDef> TraditionDefs => _traditionDefs ??= Content.Traditions.ToArray();

    /// <summary>Indices into <see cref="TraditionDefs"/> of the traditions a culture keeps, in id order.</summary>
    public int[] TraditionsOf(ContentId culture)
    {
        var list = new List<int>();
        for (int i = 0; i < TraditionDefs.Count; i++)
        {
            if (TraditionDefs[i].Cultures.Contains(culture))
            {
                list.Add(i);
            }
        }

        return list.ToArray();
    }

    /// <summary>The traditions a court keeps, by its culture.</summary>
    public int[] TraditionsOfFaction(int faction)
    {
        if (_factionTraditions is null || _factionTraditions.Length != _factions.Length)
        {
            _factionTraditions = new int[_factions.Length][];
            for (int f = 0; f < _factions.Length; f++)
            {
                _factionTraditions[f] = TraditionsOf(_factions[f].Culture);
            }
        }

        return _factionTraditions[faction];
    }

    /// <summary>What a court's traditions add to a realm stat.</summary>
    private int TraditionStat(int faction, RealmStat stat)
    {
        if (!ValidFaction(faction))
        {
            return 0;
        }

        int sum = 0;
        foreach (int t in TraditionsOfFaction(faction))
        {
            IReadOnlyList<RealmModifier> effects = TraditionDefs[t].Effects;
            for (int k = 0; k < effects.Count; k++)
            {
                if (effects[k].Stat == stat)
                {
                    sum += effects[k].Value;
                }
            }
        }

        return sum;
    }

    /// <summary>Strength the person's culture's traditions add to a legend of this theme about them.</summary>
    public int TraditionLegendStrength(Character person, LegendTheme theme)
    {
        ArgumentNullException.ThrowIfNull(person);
        int sum = 0;
        foreach (int t in TraditionsOf(person.Culture))
        {
            TraditionDef def = TraditionDefs[t];
            if (def.LegendTheme is null || def.LegendTheme == theme)
            {
                sum += def.LegendStrength;
            }
        }

        return sum;
    }

    /// <summary>
    /// A won battle feeds the tale: the victor's traditions raise their renown, and a legend about them that is still
    /// spreading takes the field's town from a beaten general's legend and reaches one town more (and more by tradition).
    /// </summary>
    /// <summary>The fame a general of this culture gains from its traditions for every battle won.</summary>
    public int TraditionVictoryFame(ContentId culture)
    {
        int fame = 0;
        foreach (int t in TraditionsOf(culture))
        {
            fame += TraditionDefs[t].VictoryFame;
        }

        return fame;
    }

    internal void LegendsAfterBattle(int winnerGeneral, int loserGeneral, int region)
    {
        if (CharacterById(winnerGeneral) is not { IsAlive: true } general)
        {
            return;
        }

        int fame = 0;
        int towns = 1;
        foreach (int t in TraditionsOf(general.Culture))
        {
            fame += TraditionDefs[t].VictoryFame;
            towns += TraditionDefs[t].VictorySpread;
        }

        general.Fame += fame;
        if (SpreadingLegendOf(general.Id) is not { } legend)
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

        for (int i = 0; i < towns && legend.Regions.Count < def.Regions; i++)
        {
            int next = NextTown(legend);
            if (next < 0)
            {
                break;
            }

            TakeTown(legend, next);
        }

        if (legend.Regions.Count >= def.Regions)
        {
            CompleteLegend(legend, def);
        }
    }
}
