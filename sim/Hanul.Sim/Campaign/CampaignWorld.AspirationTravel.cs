using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

public readonly record struct AspirationTravelLead(AspirationGoal Goal, int Region, int Site);

public sealed partial class CampaignWorld
{
    public static bool IsTravelAspiration(AspirationMeasure measure) =>
        measure is AspirationMeasure.Visited or AspirationMeasure.Continents or AspirationMeasure.Landmarks or AspirationMeasure.Delves;

    /// <summary>Finds a charted opportunity for the first reachable unmet travel goal in the current stage.</summary>
    public AspirationTravelLead? NextAspirationTravelLead(Character hero)
    {
        ArgumentNullException.ThrowIfNull(hero);
        int here = LocationOf(hero);
        if (here < 0 || hero.TravelTo >= 0 || !IsHero(hero.Id) || !MayTravel(hero)
            || ExplorerOf(hero.Id) is not { } explorer)
        {
            return null;
        }

        AspirationGoalState[] pending = AspirationGoals(hero).Where(g => !g.Met && IsTravelAspiration(g.Goal.Measure)).ToArray();
        if (pending.Length == 0)
        {
            return null;
        }

        (int[] ticks, _, _) = KnownRoads(hero, here, explorer);
        foreach (AspirationGoalState progress in pending)
        {
            AspirationGoal goal = progress.Goal;
            if (goal.Measure is AspirationMeasure.Visited or AspirationMeasure.Continents)
            {
                int best = -1;
                for (int region = 0; region < ticks.Length; region++)
                {
                    if (region == here || ticks[region] == int.MaxValue || explorer.Regions[region] == RegionKnowledge.Unknown
                        || IsSea(region) || (best >= 0 && ticks[best] <= ticks[region]))
                    {
                        continue;
                    }

                    int continent = ContinentOf(region);
                    bool advances = goal.Measure == AspirationMeasure.Visited
                        ? explorer.Regions[region] == RegionKnowledge.Known
                        : continent >= 0 && !explorer.Continents.Contains(continent);
                    if (advances)
                    {
                        best = region;
                    }
                }
                if (best >= 0)
                {
                    return new AspirationTravelLead(goal, best, -1);
                }
                continue;
            }

            Site? closest = null;
            foreach (Site site in _sites)
            {
                if (ticks[site.Region] == int.MaxValue || explorer.Sites[site.Id] == SiteKnowledge.Unknown
                    || (closest is not null && ticks[closest.Region] <= ticks[site.Region]))
                {
                    continue;
                }

                bool advances = goal.Measure == AspirationMeasure.Landmarks
                    ? site.Landmark >= 0 && explorer.Sites[site.Id] == SiteKnowledge.Rumoured
                    : RoomsOf(site) > 0 && !IsEmptied(site);
                if (advances)
                {
                    closest = site;
                }
            }
            if (closest is not null)
            {
                return new AspirationTravelLead(goal, closest.Region, closest.Id);
            }
        }
        return null;
    }
}
