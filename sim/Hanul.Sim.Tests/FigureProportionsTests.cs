using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class FigureProportionsTests
{
    [Fact]
    public void TheFittedGeneralKeepsTheBootLineAndSharesOneSkeletonAcrossCostumes()
    {
        byte[] guards = Figure(20);
        byte[] personal = (byte[])guards.Clone();
        byte[] road = Figure(9);
        Assert.True(FigureProportions.Fit("directional40/general_cheonwon_front.png", guards, 800, 40));
        Assert.True(FigureProportions.Fit("general_cheonwon_f_rear", personal, 800, 40));
        Assert.True(FigureProportions.Fit("story_cheonwon_f_front", road, 360, 40));
        Assert.Equal(guards, personal);
        for (int y = 0; y < 40; y++)
        {
            Assert.True(guards.AsSpan(y * 3200, 1440).SequenceEqual(road.AsSpan(y * 1440, 1440)));
        }

        Assert.Equal(255, guards[(39 * 800 + 21) * 4 + 3]);
        Assert.Equal(0, guards[(10 * 800 + 12) * 4 + 3]);
        Assert.Equal(255, guards[(10 * 800 + 21) * 4 + 3]);
        Assert.Equal(150, guards[(23 * 800 + 21) * 4 + 1]);
        for (int pose = 0; pose < 20; pose++)
        {
            Assert.Contains(Enumerable.Range(0, 40), x => guards[(39 * 800 + pose * 40 + x) * 4 + 3] > 0);
        }
    }

    [Fact]
    public void InvalidOrUnregisteredSheetsDoNotChangeAndRowsCannotBleed()
    {
        byte[] single = Figure(20);
        byte[] sheet = [.. single, .. new byte[single.Length]];
        Assert.False(FigureProportions.Fit("general_hanmoe_front", sheet, 800, 80));
        Assert.False(FigureProportions.Fit("general_cheonwon_front", sheet, 400, 160));
        Assert.False(FigureProportions.Fit("general_cheonwon_front", sheet, 800, 120));
        Assert.Equal(single, sheet[..single.Length]);
        Assert.True(FigureProportions.Fit("general_cheonwon_front", sheet, 800, 80));
        Assert.DoesNotContain(sheet[single.Length..], value => value != 0);
    }

    private static byte[] Figure(int columns)
    {
        byte[] input = new byte[columns * 40 * 40 * 4];
        for (int col = 0; col < columns; col++)
        {
            for (int y = 6; y < 40; y++)
            {
                for (int x = 12; x < 30; x++)
                {
                    int offset = ((y * columns + col) * 40 + x) * 4;
                    input[offset + (y < 24 ? 0 : 1)] = 150;
                    input[offset + 3] = 255;
                }
            }
        }

        return input;
    }
}
