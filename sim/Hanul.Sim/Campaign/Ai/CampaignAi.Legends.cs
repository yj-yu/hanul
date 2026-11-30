using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign.Ai;

/// <summary>
/// A court has its ruler's legend told now and then: on a day of its own each month, when the ruler has none spreading
/// and the treasury can spare several times the cost, it picks the kind that suits the ruler best (the house's origin
/// for a ruler with a house of standing, a deed of arms for a famous one, a folk tale otherwise).
/// </summary>
public sealed partial class CampaignAi
{
    /// <summary>The treasury must hold this many times a legend's cost before the court pays for one.</summary>
    public const int LegendPurse = 4;

    private void Legends(CampaignWorld world, List<SimCommand> commands, int silver)
    {
        // Not in the first month: a new court settles its errands and wages before it pays for its ruler's fame.
        if (world.LegendDefs.Count == 0 || world.Day < CampaignWorld.LegendMonth || (world.Day + Faction * 7) % CampaignWorld.LegendMonth != 0
            || world.CharacterById(world.Factions[Faction].Ruler) is not { IsAlive: true } ruler)
        {
            return;
        }

        LegendDef? best = null;
        int bestScore = int.MinValue;
        for (int i = 0; i < world.LegendDefs.Count; i++)
        {
            LegendDef def = world.LegendDefs[i];
            if (silver < def.Cost * LegendPurse || world.LegendObstacle(ruler, def, silver) is not null)
            {
                continue;
            }

            int score = world.LegendStrength(ruler, def) + def.Regions + def.Theme switch
            {
                LegendTheme.Lineage => world.HouseOf(ruler) is { Prestige: >= House.NotablePrestige } ? 30 : 0,
                LegendTheme.Valour => ruler.Fame / 5,
                LegendTheme.Wisdom => ruler.Wisdom / 5,
                _ => 0,
            } + ((ruler.Id + i) % 5);
            if (score > bestScore)
            {
                best = def;
                bestScore = score;
            }
        }

        if (best is not null)
        {
            commands.Add(new TellLegendCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, Legend = best.Id });
        }
    }
}
