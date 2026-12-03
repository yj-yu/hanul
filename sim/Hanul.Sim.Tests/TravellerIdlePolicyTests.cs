using Hanul.Shared.Faces;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class TravellerIdlePolicyTests
{
    [Theory]
    [InlineData(true, 40, 9, true)]
    [InlineData(false, 40, 20, false)]
    [InlineData(false, 40, 9, false)]
    [InlineData(true, 40, 20, false)]
    [InlineData(true, 32, 9, false)]
    public void OnlyAuthoredTravelSheetsReceiveIdleDetails(bool travel, int size, int columns, bool expected)
    {
        Assert.Equal(expected, TravellerIdlePolicy.CanRegister(travel, size, columns));
    }


    [Theory]
    [InlineData(40, 360, 40, true)] // authored Misttower story sheet
    [InlineData(40, 800, 160, false)] // generic Misttower battle fallback
    [InlineData(40, 360, 160, true)]
    [InlineData(40, 361, 40, false)]
    [InlineData(40, 360, 41, false)]
    [InlineData(40, 360, 0, false)]
    [InlineData(32, 288, 32, false)]
    public void RegistrationRejectsWrongImageGeometry(int size, int width, int height, bool expected)
    {
        Assert.Equal(expected, TravellerIdlePolicy.HasTravelGeometry(size, width, height));
    }

    [Theory]
    [InlineData(40, 40, 40, true)]
    [InlineData(40, 160, 160, true)]
    [InlineData(40, 40, 160, false)]
    [InlineData(40, 160, 40, false)]
    [InlineData(40, 40, 0, false)]
    [InlineData(40, 0, 40, false)]
    [InlineData(40, 0, 0, false)]
    [InlineData(40, 41, 41, false)]
    [InlineData(32, 64, 64, true)]
    [InlineData(0, 0, 0, false)]
    public void FallbackRequiresCompleteMatchingRowsInBothHeadings(int size, int height, int opposite, bool expected)
    {
        Assert.Equal(expected, TravellerIdlePolicy.HasMatchingRows(size, height, opposite));
        Assert.Equal(expected, TravellerIdlePolicy.HasMatchingRows(size, opposite, height));
    }

    [Theory]
    [InlineData(40, 160, 160, true)]
    [InlineData(40, 80, 80, true)]
    [InlineData(40, 40, 40, false)]
    [InlineData(40, 160, 40, false)]
    [InlineData(40, 40, 160, false)]
    [InlineData(40, 160, 0, false)]
    [InlineData(40, 160, 120, false)]
    [InlineData(40, 161, 161, false)]
    [InlineData(32, 128, 128, false)]
    public void OtherAdultsUseTravelArtOnlyWithMatchingPaletteRows(int size, int height, int opposite, bool expected)
    {
        Assert.Equal(expected, TravellerIdlePolicy.CanUseVariedTravel(size, height, opposite));
    }

    [Theory]
    [InlineData(true, 40, 40, true)]
    [InlineData(true, 40, 160, false)]
    [InlineData(true, 40, 0, false)]
    [InlineData(false, 40, 40, false)]
    [InlineData(false, 80, 80, true)]
    [InlineData(false, 160, 160, true)]
    [InlineData(false, 160, 120, false)]
    [InlineData(false, 0, 0, false)]
    public void StoryPreferenceIsConsistentWhenTurning(bool authoredCharacter, int height, int opposite, bool expected)
    {
        Assert.Equal(expected, TravellerIdlePolicy.PreferStoryTravel(authoredCharacter, 40, height, opposite));
        Assert.Equal(expected, TravellerIdlePolicy.PreferStoryTravel(authoredCharacter, 40, opposite, height));
    }

    [Theory]
    [InlineData(1f, 1f, true)]
    [InlineData(0f, 1f, false)]
    [InlineData(1f, 0f, false)]
    [InlineData(0f, 0f, false)]
    [InlineData(0.5f, 1f, false)]
    [InlineData(1f, 0.5f, false)]
    public void IdleDetailsNeverPaintOrMoveTransparentPixels(float first, float second, bool expected)
    {
        Assert.Equal(expected, TravellerIdlePolicy.CanMoveDetail(first, second));
    }
}
