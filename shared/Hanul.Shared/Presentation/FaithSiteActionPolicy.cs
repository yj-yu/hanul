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
