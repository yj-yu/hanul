using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;

namespace Hanul.Client.Campaign;

internal static class RearGuard
{
    // Read only the town just left. A passing army on an adjacent road can
    // share a battle's region without ever reaching the town itself.
    internal static string? Report(CampaignRun run, Army own, int home, out bool threatened)
    {
        threatened = false;
        CampaignWorld world = run.World;
        if (own.Node >= 0 || own.EdgeFrom != home || own.Faction < 0
            || (uint)home >= (uint)world.Regions.Count || world.Regions[home].Owner != own.Faction
            || run.Explorer is { } explorer && ((uint)home >= (uint)explorer.Regions.Length
                || explorer.Regions[home] == RegionKnowledge.Unknown))
            return null;

        bool en = Loc.IsEnglish;
        Army? guard = null;
        bool fighting = false;
        bool intruder = false;
        for (int i = 0; i < world.Armies.Count; i++)
        {
            Army army = world.Armies[i];
            if (!army.IsAlive || army.Node != home) continue;
            if (world.SideOf(army) != own.Faction)
            {
                intruder |= world.Hostile(own, army);
                continue;
            }
            if (army.State == ArmyState.InBattle)
            {
                threatened = true;
                if (army.Militia)
                    return Name(en ? $"{army.Strength} militia fighting" : $"향병 {army.Strength}명 교전");
                fighting = true;
            }
            else if (army.Militia && army.Victories > 0) guard = army;
        }

        // A relief battle suspends capture without clearing accumulated ticks.
        if (fighting) return Name(en ? "Defenders fighting" : "수비대 교전");
        RegionState town = world.Regions[home];
        if (town.CaptureTicks > 0 && town.CapturingFaction >= 0 && world.AtWar(own.Faction, town.CapturingFaction))
        {
            threatened = true;
            return Name(en ? "Enemy occupying" : "적이 점령 중");
        }

        // Victories are cumulative. Report the surviving watch, never the
        // time or outcome of a particular battle we did not witness.
        if (guard != null && !intruder)
            return Name(en ? $"{guard.Strength} militia on guard" : $"향병 {guard.Strength}명 수비 중");
        return null;

        string Name(string status) => $"{run.RegionName(home)} · {status}";
    }
}
