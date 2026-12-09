using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class MisttowerTravelAlignmentTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(-8, 8)]
    [InlineData(3, -3)]
    public void MovingWaistReturnsToRestAnchor(int drift, int expected)
    {
        Assert.Equal(expected, MisttowerTravelAlignment.HorizontalOffset(Pose(0), Pose(drift)));
    }

    [Fact]
    public void FaintOutlinePixelsLimitTranslationWithoutCropping()
    {
        byte[] walk = Pose(-8);
        walk[15 * 40 + 38] = 1;
        Assert.Equal(1, MisttowerTravelAlignment.HorizontalOffset(Pose(0), walk));

        walk = Pose(3);
        walk[15 * 40] = 1;
        Assert.Equal(0, MisttowerTravelAlignment.HorizontalOffset(Pose(0), walk));
    }

    [Fact]
    public void UnknownGeometryOrMissingWaistLeavesTheArtUnchanged()
    {
        Assert.Equal(0, MisttowerTravelAlignment.HorizontalOffset(new byte[1599], Pose(-8)));
        Assert.Equal(0, MisttowerTravelAlignment.HorizontalOffset(Pose(0), new byte[1600]));
        Assert.Equal(0, MisttowerTravelAlignment.HorizontalOffset(new byte[1600], Pose(-8)));
    }

    private static byte[] Pose(int drift)
    {
        byte[] alpha = new byte[1600];
        for (int y = 24; y <= 25; y++)
        {
            for (int x = 21; x <= 33; x++)
            {
                alpha[y * 40 + x + drift] = 255;
            }
        }

        return alpha;
    }
}
