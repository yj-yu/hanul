using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class MusicFadePolicyTests
{
    [Theory]
    [InlineData(0f, -80f)]
    [InlineData(-8f, -80f)]
    [InlineData(-30f, -80f)]
    [InlineData(-40f, -80f)]
    [InlineData(-60f, -80f)]
    [InlineData(-80f, -80f)]
    [InlineData(-88f, -88f)] // title theme at music volume zero
    [InlineData(-100f, -100f)]
    public void FadeNeverRaisesVolume(float start, float expected)
    {
        float target = MusicFadePolicy.TargetDb(start);
        Assert.Equal(expected, target);
        Assert.True(target <= start);
        Assert.True(target <= -80f);
    }
}
