namespace Hanul.Shared.Presentation;

public enum FaithSiteAction
{
    None,
    Rite,
    Route,
    HolyWar,
}

/// <summary>Presentation only: choose a truthful site action, without changing faith or travel rules.</summary>
public static class FaithSiteActionPolicy
{
    /// <summary>Resolve the selected region, never substitute a different shrine for a missing one.</summary>
    public static int SiteIndex(IReadOnlyList<int> sites, int region)
    {
        for (int i = 0; i < sites.Count; i++)
        {
            if (sites[i] == region)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Move to the adjacent shrine, or select the first when the previous shrine is gone.</summary>
    public static int StepSite(IReadOnlyList<int> sites, int region, int direction)
    {
        if (sites.Count == 0)
        {
            return -1;
        }

        int index = SiteIndex(sites, region);
        return index < 0 ? sites[0] : sites[(index + (direction < 0 ? -1 : 1) + sites.Count) % sites.Count];
    }

    public static bool CanPlanRoute(bool walker, bool travelling, string? pilgrimageObstacle) =>
        walker && !travelling && pilgrimageObstacle == "there";

    public static bool CanDeclareHolyWar(bool rulesCourt, string? holyWarObstacle) =>
        rulesCourt && holyWarObstacle is null;

    public static string[] HiddenFooterKeys(bool rulesCourt, bool minePage) =>
        rulesCourt ? new[] { "Tab" } : minePage ? new[] { "Tab", "R", "H", "A" } : new[] { "Tab", "Enter" };

    /// <summary>A displayed pilgrimage button must not silently change from planning to spending silver, or vice versa.</summary>
    public static bool MatchesPilgrimageOffer(FaithSiteAction shown, bool walker, bool travelling, bool rulesCourt,
        string? pilgrimageObstacle) =>
        (shown is FaithSiteAction.Rite or FaithSiteAction.Route)
        && shown == Choose(walker, travelling, rulesCourt, pilgrimageObstacle, "target");

    public static FaithSiteAction Choose(bool walker, bool travelling, bool rulesCourt,
        string? pilgrimageObstacle, string? holyWarObstacle)
    {
        if ((walker || rulesCourt) && pilgrimageObstacle is null)
        {
            return FaithSiteAction.Rite;
        }

        if (CanPlanRoute(walker, travelling, pilgrimageObstacle))
        {
            return FaithSiteAction.Route;
        }

        return CanDeclareHolyWar(rulesCourt, holyWarObstacle) ? FaithSiteAction.HolyWar : FaithSiteAction.None;
    }
}
