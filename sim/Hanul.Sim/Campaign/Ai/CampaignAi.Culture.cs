using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign.Ai;

/// <summary>
/// The court's traditions, once a month: with a free slot and renown to spare, the ruler takes up the tradition that
/// suits the realm best: one bound to ground the court holds much of, a martial one in war, one that eases foreign
/// rule when the court holds many strangers, and otherwise the cheapest.
/// </summary>
public sealed partial class CampaignAi
{
    /// <summary>Renown a ruler keeps after paying for a tradition.</summary>
    public const int TraditionRenownReserve = 20;

    private void Culture(CampaignWorld world, List<SimCommand> commands)
    {
        if (world.TraditionList.Count == 0 || world.Day % CampaignWorld.CultureMonth != (Faction * 7) % CampaignWorld.CultureMonth
            || world.RegionsHeld(Faction) == 0 || world.RulerOf(Faction) is not { } ruler
            || world.TraditionsOf(Faction).Count >= world.TraditionSlotsOf(Faction))
        {
            return;
        }

        bool war = world.AtWarWithAnyone(Faction);
        int strangers = world.ForeignCulturesOf(Faction).Count;
        int best = -1;
        int bestScore = int.MinValue;
        for (int t = 0; t < world.TraditionList.Count; t++)
        {
            if (world.TraditionObstacle(Faction, t) is not null || ruler.Fame - world.TraditionCostOf(Faction, t) < TraditionRenownReserve)
            {
                continue;
            }

            TraditionDef def = world.TraditionList[t];
            int score = 100 - world.TraditionCostOf(Faction, t) / 2;
            if (def.NeedsTerrain is { } ground)
            {
                score += 6 * Math.Min(5, world.HeldOfTerrain(Faction, ground));
            }

            if (war && def.Pillar == TraditionPillar.Martial)
            {
                score += 20;
            }

            for (int k = 0; k < def.Effects.Count; k++)
            {
                if (def.Effects[k].Stat is RealmStat.Acceptance or RealmStat.ForeignOrder)
                {
                    score += 5 * Math.Min(4, strangers);
                }
            }

            if (score > bestScore)
            {
                bestScore = score;
                best = t;
            }
        }

        if (best >= 0)
        {
            commands.Add(new AdoptTraditionCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, Tradition = world.TraditionList[best].Id });
        }
    }
}
