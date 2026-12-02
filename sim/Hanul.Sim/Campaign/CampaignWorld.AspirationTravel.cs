using Hanul.Sim.Campaign.People;
using Hanul.Sim.Content;

namespace Hanul.Sim.Campaign;

public readonly record struct AspirationTravelLead(AspirationGoal Goal, int Region, int Site);

public sealed partial class CampaignWorld
{
    public static bool IsTravelAspiration(AspirationMeasure measure) =>
        measure is AspirationMeasure.Visited or AspirationMeasure.Continents or AspirationMeasure.Landmarks or AspirationMeasure.Delves;

    private static bool RequiresJourney(AspirationDef aspiration) =>
        aspiration.Stages.Any(stage => stage.Goals.Any(goal => goal.Measure is AspirationMeasure.Visited or AspirationMeasure.Continents));

    private void ObserveAspirationJourney(Character person, int where)
    {
        int aspiration = AspirationOf(person.Id);
        if (aspiration < 0 || IsHero(person.Id) || (uint)where >= (uint)RegionCount
            || !person.IsAlive || person.HeldBy >= 0 || person.Post == CharacterPost.Prisoner || IsJailed(person))
        {
            return;
        }

        // Journey aspirations use the same long-term observations as a played explorer.
        if (!RequiresJourney(AspirationDefs[aspiration]))
        {
            return;
        }

        Explorer explorer = ExplorerFor(person);
        if (explorer.LastRegion != where)
        {
            RememberExplorerArrival(person, explorer, where);
        }
    }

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

                    if (TravelGoalAdvancesAt(explorer, goal, region))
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

                if (TravelGoalAdvancesAt(explorer, goal, site))
                {
                    closest = site;
                }
            }
            if (closest is not null)
            {
                return new AspirationTravelLead(goal, closest.Region, closest.Id);
            }
        }
        return NextSeasonalAspirationTravelLead(hero, here, explorer, pending);
    }

    private AspirationTravelLead? NextSeasonalAspirationTravelLead(
        Character hero, int here, Explorer explorer, IReadOnlyList<AspirationGoalState> pending)
    {
        var crossings = TravelLinksOf(here)
            .Where(region => SeasonalCrossingSeason(here, region) is not null)
            .Select(region => (Region: region, Opens: ForecastSeasonalDeparture(hero, region)))
            .Where(crossing => crossing.Opens > Tick)
            .OrderBy(crossing => crossing.Opens)
            .ThenBy(crossing => crossing.Region)
            .ToArray();

        foreach (AspirationGoalState progress in pending)
        {
            AspirationGoal goal = progress.Goal;
            foreach (var crossing in crossings)
            {
                int region = crossing.Region;
                if (goal.Measure is AspirationMeasure.Visited or AspirationMeasure.Continents)
                {
                    if (TravelGoalAdvancesAt(explorer, goal, region))
                    {
                        return new AspirationTravelLead(goal, region, -1);
                    }
                    continue;
                }

                foreach (int siteId in _sitesIn[region])
                {
                    if (explorer.Sites[siteId] != SiteKnowledge.Unknown && TravelGoalAdvancesAt(explorer, goal, _sites[siteId]))
                    {
                        return new AspirationTravelLead(goal, region, siteId);
                    }
                }
            }
        }

        return null;
    }

    private bool TravelGoalAdvancesAt(Explorer explorer, AspirationGoal goal, int region)
    {
        if (goal.Measure == AspirationMeasure.Visited)
        {
            return explorer.Regions[region] == RegionKnowledge.Known;
        }

        int continent = ContinentOf(region);
        return continent >= 0 && !explorer.Continents.Contains(continent);
    }

    private bool TravelGoalAdvancesAt(Explorer explorer, AspirationGoal goal, Site site) =>
        goal.Measure == AspirationMeasure.Landmarks
            ? site.Landmark >= 0 && explorer.Sites[site.Id] == SiteKnowledge.Rumoured
            : RoomsOf(site) > 0 && !IsEmptied(site);
}
