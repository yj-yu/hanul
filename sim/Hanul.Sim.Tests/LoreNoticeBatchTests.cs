using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class LoreNoticeBatchTests
{
    [Fact]
    public void FirstDiscoveryChimesAndRapidDiscoveriesOnlyExtendTheNotice()
    {
        var batch = new LoreNoticeBatch();
        Assert.False(batch.Visible);
        Assert.True(batch.Announce());
        batch.Advance(1f);
        Assert.False(batch.Announce());
        Assert.False(batch.Announce());
        Assert.Equal(2, batch.Extra);
        Assert.Equal(LoreNoticeBatch.ShowSeconds, batch.Remaining);
        Assert.True(batch.Visible);
        Assert.Equal(1f, batch.Opacity);
    }

    [Fact]
    public void ExpiredBatchAllowsANewChime()
    {
        var batch = new LoreNoticeBatch();
        Assert.True(batch.Announce());
        Assert.False(batch.Announce());
        batch.Advance(LoreNoticeBatch.ShowSeconds);
        Assert.False(batch.Visible);
        Assert.Equal(0f, batch.Opacity);
        Assert.True(batch.Announce());
        Assert.Equal(0, batch.Extra);
    }

    [Fact]
    public void DismissalAllowsANewChime()
    {
        var batch = new LoreNoticeBatch();
        batch.Announce();
        batch.Announce();
        batch.Dismiss();
        Assert.False(batch.Visible);
        Assert.True(batch.Announce());
        Assert.Equal(0, batch.Extra);
    }

    [Fact]
    public void CoveredDiscoveriesAreSilentAndWaitUntilUncovered()
    {
        var batch = new LoreNoticeBatch();
        batch.SetCovered(true);
        Assert.False(batch.Announce());
        Assert.False(batch.Announce());
        batch.Advance(20f);
        Assert.False(batch.Visible);
        Assert.Equal(LoreNoticeBatch.ShowSeconds, batch.Remaining);
        batch.SetCovered(false);
        Assert.True(batch.Visible);
        Assert.Equal(1f, batch.Opacity);
        Assert.Equal(1, batch.Extra);
        Assert.False(batch.Announce());
    }

    [Fact]
    public void CoveringAnArrivalRetainsFullOpacityForReveal()
    {
        var batch = new LoreNoticeBatch();
        batch.Announce();
        batch.Advance(0.1f);
        batch.SetCovered(true);
        float remaining = batch.Remaining;
        batch.Advance(5f);
        batch.SetCovered(false);
        Assert.True(batch.Visible);
        Assert.Equal(remaining, batch.Remaining);
        Assert.Equal(1f, batch.Opacity);
    }

    [Fact]
    public void CoveringAFadingNoticePreservesItsRemainingFade()
    {
        var batch = new LoreNoticeBatch();
        batch.Announce();
        batch.Advance(LoreNoticeBatch.ShowSeconds - 0.3f);
        Assert.InRange(batch.Opacity, 0.49f, 0.51f);
        float opacity = batch.Opacity;
        batch.SetCovered(true);
        batch.Advance(10f);
        batch.SetCovered(false);
        Assert.Equal(opacity, batch.Opacity);
        batch.Advance(0.4f);
        Assert.False(batch.Visible);
    }

    [Fact]
    public void DiscoveryDuringFadeRestoresFullTimeWithoutAnotherChime()
    {
        var batch = new LoreNoticeBatch();
        batch.Announce();
        batch.Advance(4.3f);
        Assert.InRange(batch.Opacity, 0.3f, 0.35f);
        Assert.False(batch.Announce());
        Assert.Equal(1f, batch.Opacity);
        Assert.Equal(LoreNoticeBatch.ShowSeconds, batch.Remaining);
    }
}
