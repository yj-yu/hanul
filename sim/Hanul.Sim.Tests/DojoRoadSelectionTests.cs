using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Hanul.Sim.Campaign.People;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class DojoRoadSelectionTests
{
    private static readonly DojoRoadSelection Shown = new(7, Ability.Command, new DojoJourney(12, 3, 40));

    [Theory]
    [InlineData(7, Ability.Command, true)]
    [InlineData(8, Ability.Command, false)]
    [InlineData(7, Ability.Wisdom, false)]
    [InlineData(8, Ability.Wisdom, false)]
    public void OnlyTheOriginalHeroAndFilterCanActivateTheRow(int hero, Ability ability, bool expected)
    {
        Assert.Equal(expected, Shown.MatchesContext(hero, ability));
    }

    [Theory]
    [InlineData(12, 3, 40, true)]
    [InlineData(12, 3, 70, true)]
    [InlineData(13, 3, 40, false)]
    [InlineData(12, 4, 40, false)]
    [InlineData(13, 4, 40, false)]
    public void RouteIdentityMustStillBeOfferedButEtaCanChange(int region, int dojo, int ticks, bool expected)
    {
        Assert.Equal(expected, Shown.IsOffered(new[] { new DojoJourney(region, dojo, ticks) }));
    }

    [Fact]
    public void NoCurrentOffersCannotActivateAnOldRow()
    {
        Assert.False(Shown.IsOffered(Array.Empty<DojoJourney>()));
    }

    [Fact]
    public void TheOriginalOfferMayMoveWithinTheList()
    {
        Assert.True(Shown.IsOffered(new[] { new DojoJourney(13, 3, 20), new DojoJourney(12, 3, 70) }));
    }
}
