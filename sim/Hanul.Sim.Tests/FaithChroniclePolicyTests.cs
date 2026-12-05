using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class FaithChroniclePolicyTests
{
    [Theory]
    [InlineData(-1, 42, -1, 42, true)]
    [InlineData(-1, 43, -1, 42, false)]
    [InlineData(-1, -1, -1, -1, false)]
    [InlineData(2, 43, 2, 42, true)]
    [InlineData(2, 43, 2, -1, true)]
    [InlineData(3, 43, 2, 42, false)]
    [InlineData(3, 42, 2, 42, true)]
    public void PersonalAndRealmNoticesRequireARealMatchingIdentity(
        int faction, int person, int viewFaction, int hero, bool expected)
    {
        Assert.Equal(expected, FaithChroniclePolicy.IsOwnEvent(faction, person, viewFaction, hero));
    }

    [Theory]
    [InlineData(-1, -1, false)]
    [InlineData(2, -1, false)]
    [InlineData(-1, 2, false)]
    [InlineData(2, 2, true)]
    [InlineData(3, 2, false)]
    public void HolyWarDefenderMustBeAnActualPlayerFaction(int defender, int viewFaction, bool expected)
    {
        Assert.Equal(expected, FaithChroniclePolicy.IsOwnFaction(defender, viewFaction));
    }

    [Theory]
    [InlineData(2, -1, -1, 2, true)]
    [InlineData(3, -1, -1, 2, false)]
    [InlineData(-1, -1, -1, -1, false)]
    [InlineData(2, -1, 2, -1, false)]
    [InlineData(2, 0, 2, 3, true)]
    [InlineData(3, 0, 2, 3, false)]
    [InlineData(3, 0, -1, 3, false)]
    [InlineData(-1, 0, -1, -1, false)]
    public void FaithLeadershipNewsUsesTheIndependentHeroOrTheCourtFaith(
        int eventFaith, int viewFaction, int courtFaith, int heroFaith, bool expected)
    {
        Assert.Equal(expected, FaithChroniclePolicy.IsRelevantFaithHead(eventFaith, viewFaction, courtFaith, heroFaith));
    }
}
