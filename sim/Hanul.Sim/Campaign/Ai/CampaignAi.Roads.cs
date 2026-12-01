using Hanul.Sim.Campaign.People;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign.Ai;

/// <summary>
/// The court's roads, once a week: a gate on every highway and road it holds an end of (a dearer one while the treasury
/// is thin), and a reward on every bandit camp on its ways while it has silver to spare.
/// </summary>
public sealed partial class CampaignAi
{
    /// <summary>Treasury under which a court asks the dearer toll.</summary>
    public const int TollThinTreasury = 60;

    /// <summary>Treasury a court keeps after putting up a reward.</summary>
    public const int RewardReserve = 50;

    private void Roads(CampaignWorld world, List<SimCommand> commands)
    {
        IReadOnlyList<Way> ways = world.Ways;
        if (ways.Count == 0 || world.Day % 7 != Faction % 7 || world.RegionsHeld(Faction) == 0)
        {
            return;
        }

        int silver = world.Factions[Faction].Silver;
        for (int i = 0; i < ways.Count; i++)
        {
            Way way = ways[i];
            if (world.Regions[way.A].Owner != Faction && world.Regions[way.B].Owner != Faction)
            {
                continue;
            }

            int rate = !world.Gateable(way) ? 0 : way.Paved && silver < TollThinTreasury ? 2 : 1;
            while (rate > 0 && world.TollBlocksFoodSupply(Faction, way, rate))
            {
                rate--;
            }

            int current = world.HasActiveToll(way) ? way.Toll : 0;
            if (rate != current && world.TollObstacle(Faction, i, rate) is null)
            {
                commands.Add(new SetTollCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, Way = i, Rate = rate });
            }

            int reward = 10 + (way.Camp * 5);
            if (way.Camp > 0 && way.Reward == 0 && silver - reward >= RewardReserve && world.RewardObstacle(Faction, i, reward) is null)
            {
                commands.Add(new PostRewardCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, Way = i, Silver = reward });
                silver -= reward;
            }
        }
    }
}
