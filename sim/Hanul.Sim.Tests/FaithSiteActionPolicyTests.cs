using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class FaithSiteActionPolicyTests
{
    [Fact]
    public void ClosingAnEarlierGuestShrineKeepsTheSelectedRegion()
    {
        int[] before = [2, 8, 13, 19];
        int[] after = [2, 8, 19];
        Assert.Equal(3, FaithSiteActionPolicy.SiteIndex(before, 19));
        Assert.Equal(2, FaithSiteActionPolicy.SiteIndex(after, 19));
        Assert.Equal(-1, FaithSiteActionPolicy.SiteIndex(after, 13));
        Assert.Equal(-1, FaithSiteActionPolicy.SiteIndex(Array.Empty<int>(), 19));
    }

    [Theory]
    [InlineData(19, 1, 2)]
    [InlineData(2, -1, 19)]
    [InlineData(8, 1, 19)]
    [InlineData(19, -1, 8)]
    [InlineData(13, 1, 2)]
    [InlineData(13, -1, 2)]
    public void NavigationUsesRegionIdentityAfterTheSiteListChanges(int region, int direction, int expected)
    {
        Assert.Equal(expected, FaithSiteActionPolicy.StepSite(new[] { 2, 8, 19 }, region, direction));
        Assert.Equal(-1, FaithSiteActionPolicy.StepSite(Array.Empty<int>(), region, direction));
    }

    [Theory]
    [InlineData(true, false, false, "there", null, FaithSiteAction.Route)]
    [InlineData(true, true, false, "there", null, FaithSiteAction.None)]
    [InlineData(true, false, false, "silver", null, FaithSiteAction.None)]
    [InlineData(true, false, false, "held", null, FaithSiteAction.None)]
    [InlineData(true, false, false, "army", null, FaithSiteAction.None)]
    [InlineData(true, false, false, null, null, FaithSiteAction.Rite)]
    [InlineData(false, false, true, null, null, FaithSiteAction.Rite)]
    [InlineData(false, false, true, "recent", null, FaithSiteAction.HolyWar)]
    [InlineData(false, false, true, "recent", "piety", FaithSiteAction.None)]
    [InlineData(false, false, false, "recent", null, FaithSiteAction.None)]
    [InlineData(false, false, false, null, null, FaithSiteAction.None)]
    [InlineData(true, false, false, "there", "target", FaithSiteAction.Route)]
    [InlineData(true, true, false, "there", "target", FaithSiteAction.None)]
    [InlineData(false, false, true, "recent", "target", FaithSiteAction.None)]
    public void SiteOfferRespectsThePilgrimAndCourtAuthority(bool walker, bool travelling, bool rulesCourt,
        string? pilgrimageObstacle, string? holyWarObstacle, FaithSiteAction expected)
    {
        Assert.Equal(expected, FaithSiteActionPolicy.Choose(walker, travelling, rulesCourt, pilgrimageObstacle, holyWarObstacle));
        Assert.Equal(expected == FaithSiteAction.Route,
            FaithSiteActionPolicy.CanPlanRoute(walker, travelling, pilgrimageObstacle));
    }

    [Theory]
    [InlineData(FaithSiteAction.Route, true, false, false, "there", true)]
    [InlineData(FaithSiteAction.Route, true, false, false, null, false)]
    [InlineData(FaithSiteAction.Route, true, true, false, "there", false)]
    [InlineData(FaithSiteAction.Route, true, false, false, "held", false)]
    [InlineData(FaithSiteAction.Rite, true, false, false, null, true)]
    [InlineData(FaithSiteAction.Rite, false, false, true, null, true)]
    [InlineData(FaithSiteAction.Rite, true, false, false, "there", false)]
    [InlineData(FaithSiteAction.Rite, true, false, false, "silver", false)]
    [InlineData(FaithSiteAction.Rite, false, false, false, null, false)]
    [InlineData(FaithSiteAction.Rite, true, false, false, "site", false)]
    [InlineData(FaithSiteAction.None, false, false, false, "held", false)]
    [InlineData(FaithSiteAction.HolyWar, false, false, true, "recent", false)]
    public void DisplayedPilgrimageButtonMustStillMeanTheSameAction(FaithSiteAction shown, bool walker,
        bool travelling, bool rulesCourt, string? obstacle, bool expected)
    {
        Assert.Equal(expected, FaithSiteActionPolicy.MatchesPilgrimageOffer(shown, walker, travelling, rulesCourt, obstacle));
    }

    [Theory]
    [InlineData(true, true, "Tab")]
    [InlineData(true, false, "Tab")]
    [InlineData(false, true, "Tab,R,H,A")]
    [InlineData(false, false, "Tab,Enter")]
    public void FooterHidesOnlyUnavailableCourtKeys(bool rulesCourt, bool minePage, string expected)
    {
        Assert.Equal(expected.Split(','), FaithSiteActionPolicy.HiddenFooterKeys(rulesCourt, minePage));
    }

    [Theory]
    [InlineData(false, null, false)]
    [InlineData(false, "piety", false)]
    [InlineData(true, "piety", false)]
    [InlineData(true, null, true)]
    public void HolyWarHintRequiresBothAuthorityAndAnUnblockedTarget(bool rulesCourt, string? obstacle, bool expected)
    {
        Assert.Equal(expected, FaithSiteActionPolicy.CanDeclareHolyWar(rulesCourt, obstacle));
    }
}
