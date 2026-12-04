using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class FaithSiteActionPolicyTests
{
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
