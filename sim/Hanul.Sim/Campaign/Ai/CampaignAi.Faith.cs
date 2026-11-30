using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Sim.Campaign.Ai;

/// <summary>
/// The court's faith, every few days, led by how zealous its ruler is: atone when cast out, hold a great rite when the
/// clergy grumble or piety runs low and silver allows, go on pilgrimage in a quiet year, and call a holy war on a holy
/// site or the faithful held by a heathen neighbour no stronger than a fifth over the court's own strength.
/// </summary>
public sealed partial class CampaignAi
{
    /// <summary>Silver a court keeps back before it pays for rites and pilgrimages.</summary>
    public const int FaithSilverReserve = 300;

    private void Faith(CampaignWorld world, List<SimCommand> commands)
    {
        if (world.FaithList.Count == 0 || world.RegionsHeld(Faction) == 0 || world.Day % 6 != Faction % 6 || world.RulerOf(Faction) is not { } ruler)
        {
            return;
        }

        int faith = world.FaithOf(ruler);
        int zeal = world.SoulOf(ruler.Id) is { Tempered: true } soul ? soul.FacetOf(Facet.Piety) : 0;
        int silver = world.Factions[Faction].Silver;
        int piety = world.PietyOf(ruler);
        bool war = world.AtWarWithAnyone(Faction);

        if (world.IsExcommunicated(ruler))
        {
            if (piety >= CampaignWorld.AtonePiety && silver >= CampaignWorld.AtoneSilver + FaithSilverReserve / 2)
            {
                commands.Add(new AtoneCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++ });
            }

            return;
        }

        int clergy = PiousBlocApproval(world);
        if (world.Day - world.LastRiteOf(Faction) >= CampaignWorld.RiteCooldown && silver >= CampaignWorld.RiteSilver + FaithSilverReserve
            && (clergy < 55 || world.PietyLevelOf(ruler) < 2 || zeal >= CampaignWorld.ZealousFacet))
        {
            commands.Add(new HoldRiteCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++ });
            return;
        }

        FaithDef def = world.FaithList[faith];
        if (!war && def.Pilgrimage != PilgrimageRule.Forbidden && (zeal >= 0 || def.Pilgrimage == PilgrimageRule.Duty) && silver >= CampaignWorld.PilgrimageSilver + FaithSilverReserve)
        {
            IReadOnlyList<int> sites = world.HolySitesOf(faith);
            for (int i = 0; i < sites.Count; i++)
            {
                if (world.PilgrimageObstacle(ruler, sites[i], hero: false) is null)
                {
                    commands.Add(new PilgrimageCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, Site = world.RegionData(sites[i]).Id });
                    return;
                }
            }
        }

        if (war || zeal < -10 || world.WearinessOf(Faction) >= 20)
        {
            return;
        }

        int mine = Math.Max(1, world.Strength(Faction));
        List<int> targets = world.HolyWarTargetsOf(Faction);
        for (int i = 0; i < targets.Count; i++)
        {
            int region = targets[i];
            int owner = world.Regions[region].Owner;
            if (world.HolyWarObstacle(Faction, region) is null && world.Strength(owner) * 10 <= mine * 12 && Borders(world, region))
            {
                commands.Add(new HolyWarCommand { Tick = world.Tick, PlayerId = PlayerId, Sequence = _sequence++, Region = world.RegionData(region).Id });
                return;
            }
        }
    }

    /// <summary>The lowest approval among the estates that mind the crown's faith (100 when none do).</summary>
    private int PiousBlocApproval(CampaignWorld world)
    {
        int low = 100;
        FactionState state = world.StateOf(Faction);
        for (int b = 0; b < world.BlocList.Count; b++)
        {
            if (world.BlocList[b].Piety > 0)
            {
                low = Math.Min(low, state.Approval[b]);
            }
        }

        return low;
    }
}
