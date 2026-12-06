using Hanul.Shared.Presentation;
using Hanul.Sim.Campaign;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class MarchPreviewDurationTests
{
    private const int H = CampaignWorld.TicksPerHour;
    private const int D = CampaignWorld.TicksPerDay;

    [Theory]
    [InlineData(-1, 0, 0)]
    [InlineData(0, 0, 0)]
    [InlineData(1, 0, 1)]
    [InlineData(H, 0, 1)]
    [InlineData(H + 1, 0, 2)]
    [InlineData(D - H, 0, 23)]
    [InlineData(D - H + 1, 1, 0)]
    [InlineData(D - 1, 1, 0)]
    [InlineData(D, 1, 0)]
    [InlineData(D + 1, 1, 1)]
    [InlineData(2 * D - 1, 2, 0)]
    [InlineData(2 * D + H, 2, 1)]
    public void RoundsBeforeSplittingDaysAndHours(int ticks, int days, int hours)
    {
        Assert.Equal((days, hours), MarchPreviewDuration.FromTicks(ticks));
    }

    [Fact]
    public void MaximumTickCountDoesNotOverflow()
    {
        var (days, hours) = MarchPreviewDuration.FromTicks(int.MaxValue);
        Assert.InRange(hours, 0, 23);
        long roundedTicks = (long)days * D + (long)hours * H;
        Assert.InRange(roundedTicks - int.MaxValue, 0L, H - 1L);
    }
}
