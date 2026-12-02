using System.Collections.Generic;
using Hanul.Client;
using Xunit;
using Voice = Hanul.Client.AudioVoicePolicy.VoiceState;

namespace Hanul.Sim.Tests;

public sealed class AudioVoicePolicyTests
{
    [Fact]
    public void ConfirmAndRandomClickShareAQuietMinimumGap()
    {
        var played = new Dictionary<string, ulong>();
        int confirmGap = AudioVoicePolicy.ClickGap(180);
        int randomGap = AudioVoicePolicy.ClickGap(0);
        Assert.Equal(180, randomGap);
        Assert.Equal(250, AudioVoicePolicy.ClickGap(250));
        Assert.Equal(-20f, AudioVoicePolicy.ClickVolume(-8f));
        Assert.Equal(-28f, AudioVoicePolicy.ClickVolume(-28f));

        AudioVoicePolicy.RecordPlayed(played, "click_003", AudioVoicePolicy.ClickGroup, 1000);
        Assert.False(AudioVoicePolicy.CanPlay(played, "click_001", AudioVoicePolicy.ClickGroup, 1179, randomGap));
        Assert.True(AudioVoicePolicy.CanPlay(played, "click_001", AudioVoicePolicy.ClickGroup, 1180, randomGap));
        AudioVoicePolicy.RecordPlayed(played, "click_001", AudioVoicePolicy.ClickGroup, 1180);
        Assert.False(AudioVoicePolicy.CanPlay(played, "click_003", AudioVoicePolicy.ClickGroup, 1359, confirmGap));
        Assert.True(AudioVoicePolicy.CanPlay(played, "click_003", AudioVoicePolicy.ClickGroup, 1360, confirmGap));
    }

    [Theory]
    [InlineData("click_001", true)]
    [InlineData("click_002", true)]
    [InlineData("click_003", true)]
    [InlineData("knifeSlice1", false)]
    [InlineData("footstep00", false)]
    [InlineData("error_004", false)]
    public void OnlyNamedInterfaceClicksUseTheQuietClickPolicy(string name, bool expected)
    {
        Assert.Equal(expected, AudioVoicePolicy.IsClickClip(name));
    }

    [Fact]
    public void NamedBuilderClicksShareCooldownWithConfirmAndDoNotInterrupt()
    {
        const string builderClick = "click_002";
        Assert.True(AudioVoicePolicy.IsClickClip(builderClick));
        var played = new Dictionary<string, ulong>();
        int gap = AudioVoicePolicy.ClickGap(60);
        Assert.Equal(-20f, AudioVoicePolicy.ClickVolume(-14f));
        AudioVoicePolicy.RecordPlayed(played, builderClick, AudioVoicePolicy.ClickGroup, 1000);
        Assert.False(AudioVoicePolicy.CanPlay(played, "click_003", AudioVoicePolicy.ClickGroup, 1179, gap));
        Assert.True(AudioVoicePolicy.CanPlay(played, "click_003", AudioVoicePolicy.ClickGroup, 1180, gap));
        AudioVoicePolicy.RecordPlayed(played, "click_003", AudioVoicePolicy.ClickGroup, 1180);
        Assert.False(AudioVoicePolicy.CanPlay(played, builderClick, AudioVoicePolicy.ClickGroup, 1359, gap));
        Assert.True(AudioVoicePolicy.CanPlay(played, builderClick, AudioVoicePolicy.ClickGroup, 1360, gap));
        Assert.Equal(-1, AudioVoicePolicy.Select(0, new[] { Voice.Busy }, mayInterrupt: false));
    }

    [Theory]
    [InlineData(-6f, 100, -28f, 180)]
    [InlineData(-8f, 120, -28f, 180)]
    [InlineData(-28f, 160, -28f, 180)]
    [InlineData(-34f, 250, -34f, 250)]
    public void WalkingFeedbackRespectsTheQuietCeilingAndMinimumGap(float volume, int gap, float expectedVolume, int expectedGap)
    {
        Assert.True(AudioVoicePolicy.IsFootstepFamily("footstep0"));
        Assert.False(AudioVoicePolicy.IsFootstepFamily("knifeSlice"));
        Assert.False(AudioVoicePolicy.IsFootstepFamily("bookFlip"));
        Assert.Equal(expectedVolume, AudioVoicePolicy.FootstepVolume(volume));
        Assert.Equal(expectedGap, AudioVoicePolicy.FootstepGap(gap));
    }

    [Fact]
    public void WalkingFeedbackDoesNotStealAVoiceFromOtherSounds()
    {
        Voice[] voices = [Voice.Busy, Voice.Busy];
        Assert.Equal(-1, AudioVoicePolicy.Select(0, voices, mayInterrupt: !AudioVoicePolicy.IsFootstepFamily("footstep0")));
        Assert.Equal(0, AudioVoicePolicy.Select(0, voices, mayInterrupt: !AudioVoicePolicy.IsFootstepFamily("knifeSlice")));
        voices[1] = Voice.Free;
        Assert.Equal(1, AudioVoicePolicy.Select(0, voices, mayInterrupt: !AudioVoicePolicy.IsFootstepFamily("footstep0")));
    }

    [Fact]
    public void DifferentFootstepVariantsShareTheRequestedGap()
    {
        var played = new Dictionary<string, ulong>();
        Assert.True(AudioVoicePolicy.CanPlay(played, "footstep00", "one:footstep0", 1000, 160));
        AudioVoicePolicy.RecordPlayed(played, "footstep00", "one:footstep0", 1000);

        Assert.False(AudioVoicePolicy.CanPlay(played, "footstep01", "one:footstep0", 1159, 160));
        Assert.True(AudioVoicePolicy.CanPlay(played, "footstep01", "one:footstep0", 1160, 160));
    }

    [Fact]
    public void OtherFamiliesAndZeroGapAreNotThrottled()
    {
        var played = new Dictionary<string, ulong>();
        AudioVoicePolicy.RecordPlayed(played, "click_001", "interface:click", 1000);

        Assert.True(AudioVoicePolicy.CanPlay(played, "bookFlip1", "one:bookFlip", 1001, 180));
        Assert.True(AudioVoicePolicy.CanPlay(played, "click_002", "interface:click", 1001, 0));
        Assert.False(AudioVoicePolicy.CanPlay(played, "click_001", null, 1001, 180));
        Assert.False(AudioVoicePolicy.CanPlay(played, "click_002", "interface:click", 1001, 180));
    }

    [Fact]
    public void DirectClipPlaybackStillLimitsTheSameClipInAVariationFamily()
    {
        var played = new Dictionary<string, ulong>();
        AudioVoicePolicy.RecordPlayed(played, "footstep00", null, 1000);

        Assert.False(AudioVoicePolicy.CanPlay(played, "footstep00", "one:footstep0", 1001, 160));
        Assert.True(AudioVoicePolicy.CanPlay(played, "footstep01", "one:footstep0", 1001, 160));
    }

    [Fact]
    public void FreeVoiceWinsOverBusyVoiceEvenAfterWrapping()
    {
        Voice[] voices = [Voice.Free, Voice.Busy, Voice.Busy];
        Assert.Equal(0, AudioVoicePolicy.Select(1, voices, mayInterrupt: true));
        Assert.Equal(0, AudioVoicePolicy.Select(1, voices, mayInterrupt: false));
    }

    [Fact]
    public void MultipleFreeVoicesKeepRoundRobinOrder()
    {
        Voice[] voices = [Voice.Free, Voice.Busy, Voice.Free];
        Assert.Equal(2, AudioVoicePolicy.Select(1, voices, mayInterrupt: true));
    }

    [Fact]
    public void QuietConfirmationDoesNotInterruptWhenPoolIsBusy()
    {
        Voice[] voices = [Voice.Busy, Voice.Busy];
        Assert.Equal(-1, AudioVoicePolicy.Select(1, voices, mayInterrupt: false));
        Assert.Equal(1, AudioVoicePolicy.Select(1, voices, mayInterrupt: true));
    }

    [Fact]
    public void InvalidVoicesAreNeverSelected()
    {
        Voice[] voices = [Voice.Unavailable, Voice.Busy, Voice.Unavailable];
        Assert.Equal(1, AudioVoicePolicy.Select(2, voices, mayInterrupt: true));
        Assert.Equal(-1, AudioVoicePolicy.Select(2, voices, mayInterrupt: false));
        Assert.Equal(-1, AudioVoicePolicy.Select(0, new[] { Voice.Unavailable }, mayInterrupt: true));
        Assert.Equal(-1, AudioVoicePolicy.Select(0, Array.Empty<Voice>(), mayInterrupt: true));
    }
}
