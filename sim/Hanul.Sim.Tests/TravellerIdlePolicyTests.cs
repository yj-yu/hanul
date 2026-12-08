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
    [InlineData(40, 40, 40, true)] // complete single-row civilian outfit (e.g. Misttower)
    [InlineData(40, 80, 80, true)]
    [InlineData(40, 160, 160, true)]
    [InlineData(40, 40, 160, false)]
    [InlineData(40, 160, 40, false)]
    [InlineData(40, 160, 0, false)]
    [InlineData(40, 0, 40, false)]
    [InlineData(40, 0, 0, false)]
    [InlineData(40, 160, 120, false)]
    [InlineData(40, 161, 161, false)]
    [InlineData(32, 32, 32, false)]
    [InlineData(32, 128, 128, false)]
    [InlineData(0, 0, 0, false)]
    public void PeacefulOutfitTakesPriorityForAllAdultsWhenBothHeadingsMatch(int size, int height, int opposite, bool expected)
    {
        Assert.Equal(expected, TravellerIdlePolicy.PreferStoryTravel(size, height, opposite));
        Assert.Equal(expected, TravellerIdlePolicy.PreferStoryTravel(size, opposite, height));
    }

    private sealed record Sheet(string Outfit, int Height);

    private static Sheet? WithHeight(string outfit, int height) => height > 0 ? new Sheet(outfit, height) : null;

    [Fact]
    public void CompleteStoryPairWinsWithoutLoadingCommonerArt()
    {
        var front = new Sheet("story-front", 40);
        var rear = new Sheet("story-rear", 40);
        var pair = TravellerIdlePolicy.ResolvePeacefulTravel<Sheet>(40,
            heading => heading ? rear : front,
            _ => throw new InvalidOperationException("Unneeded fallback"), sheet => sheet.Height);

        Assert.Same(front, pair.Front);
        Assert.Same(rear, pair.Rear);
    }

    [Theory]
    [InlineData(40, 0)]
    [InlineData(0, 40)]
    [InlineData(40, 160)]
    [InlineData(41, 41)]
    [InlineData(0, 0)]
    public void IncompleteStoryUsesBothLocalCivilianHeadings(int frontHeight, int rearHeight)
    {
        var front = new Sheet("commoner-front", 160);
        var rear = new Sheet("commoner-rear", 160);
        var pair = TravellerIdlePolicy.ResolvePeacefulTravel<Sheet>(40,
            heading => WithHeight("story", heading ? rearHeight : frontHeight),
            heading => heading ? rear : front, sheet => sheet.Height);

        Assert.Same(front, pair.Front);
        Assert.Same(rear, pair.Rear);
    }

    [Theory]
    [InlineData(40, 0)]
    [InlineData(0, 40)]
    [InlineData(40, 160)]
    [InlineData(41, 41)]
    [InlineData(0, 0)]
    public void IncompleteCivilianPairDoesNotMixPeacefulAndBattleHeadings(int frontHeight, int rearHeight)
    {
        var pair = TravellerIdlePolicy.ResolvePeacefulTravel<Sheet>(40,
            _ => null,
            heading => WithHeight("commoner", heading ? rearHeight : frontHeight),
            sheet => sheet.Height);

        Assert.Null(pair.Front);
        Assert.Null(pair.Rear);
    }

    [Fact]
    public void LegacyFrameSizeDoesNotLoadNativePeacefulSheets()
    {
        var pair = TravellerIdlePolicy.ResolvePeacefulTravel<Sheet>(32,
            _ => throw new InvalidOperationException("Native story art"),
            _ => throw new InvalidOperationException("Native commoner art"), sheet => sheet.Height);

        Assert.Null(pair.Front);
        Assert.Null(pair.Rear);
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
