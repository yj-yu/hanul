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

    [Theory]
    [InlineData("footstep00")]
    [InlineData("footstep01")]
    [InlineData("footstep02")]
    [InlineData("footstep03")]
    public void NamedWalkingClipsUseQuietPolicy(string name)
    {
        var policy = AudioVoicePolicy.ForClip(name, -12f, 60, true, null);
        Assert.Equal(-28f, policy.VolumeDb);
        Assert.Equal(180, policy.GapMs);
        Assert.False(policy.MayInterrupt);
        Assert.Equal(AudioVoicePolicy.FootstepGroup, policy.Group);
        Assert.Equal(-1, AudioVoicePolicy.Select(0, new[] { Voice.Busy }, policy.MayInterrupt));

        // Already quiet variation requests are unchanged.
        var quiet = AudioVoicePolicy.ForClip(name, -34f, 250, false, AudioVoicePolicy.FootstepGroup);
        Assert.Equal((-34f, 250, false, AudioVoicePolicy.FootstepGroup), quiet);
    }

    [Fact]
    public void NamedAndRandomFootstepsShareCooldownInBothDirections()
    {
        var played = new Dictionary<string, ulong>();
        var named = AudioVoicePolicy.ForClip("footstep01", -12f, 60, true, null);
        var random = AudioVoicePolicy.ForClip("footstep02", -28f, 180, false, AudioVoicePolicy.FootstepGroup);
        AudioVoicePolicy.RecordPlayed(played, "footstep01", named.Group, 1000);
        Assert.False(AudioVoicePolicy.CanPlay(played, "footstep02", random.Group, 1179, random.GapMs));
        Assert.True(AudioVoicePolicy.CanPlay(played, "footstep02", random.Group, 1180, random.GapMs));

        AudioVoicePolicy.RecordPlayed(played, "footstep02", random.Group, 1180);
        Assert.False(AudioVoicePolicy.CanPlay(played, "footstep01", named.Group, 1359, named.GapMs));
        Assert.True(AudioVoicePolicy.CanPlay(played, "footstep01", named.Group, 1360, named.GapMs));
    }

    [Theory]
    [InlineData("knifeSlice1")]
    [InlineData("bookFlip4")]
    [InlineData("footstep04")]
    public void OtherClipsKeepTheirRequestedPolicy(string name)
    {
        var policy = AudioVoicePolicy.ForClip(name, -12f, 60, true, "other");
        Assert.Equal((-12f, 60, true, "other"), policy);
    }

    [Theory]
    [InlineData("click_001")]
    [InlineData("click_002")]
    [InlineData("click_003")]
    public void NamedClicksUseTheSamePolicyAsInterfaceConfirm(string name)
    {
        var direct = AudioVoicePolicy.ForClip(name, -14f, 60, true, "other");
        Assert.Equal((-20f, 180, false, AudioVoicePolicy.ClickGroup), direct);
        var quiet = AudioVoicePolicy.ForClip(name, -30f, 250, false, AudioVoicePolicy.ClickGroup);
        Assert.Equal((-30f, 250, false, AudioVoicePolicy.ClickGroup), quiet);
        Assert.Equal(-1, AudioVoicePolicy.Select(0, new[] { Voice.Busy }, direct.MayInterrupt));
    }

    [Fact]
    public void NamedClicksShareConfirmCooldownButNotFootstepCooldown()
    {
        var played = new Dictionary<string, ulong>();
        var click = AudioVoicePolicy.ForClip("click_002", -14f, 60, true, null);
        var confirm = AudioVoicePolicy.ForClip("click_003", -20f, 180, false, AudioVoicePolicy.ClickGroup);
        var step = AudioVoicePolicy.ForClip("footstep00", -12f, 60, true, null);
        AudioVoicePolicy.RecordPlayed(played, "click_002", click.Group, 1000);
        Assert.False(AudioVoicePolicy.CanPlay(played, "click_003", confirm.Group, 1179, confirm.GapMs));
        Assert.True(AudioVoicePolicy.CanPlay(played, "click_003", confirm.Group, 1180, confirm.GapMs));
        Assert.True(AudioVoicePolicy.CanPlay(played, "footstep00", step.Group, 1001, step.GapMs));
        AudioVoicePolicy.RecordPlayed(played, "footstep00", step.Group, 1001);
        Assert.True(AudioVoicePolicy.CanPlay(played, "click_003", confirm.Group, 1180, confirm.GapMs));
        Assert.False(AudioVoicePolicy.CanPlay(played, "footstep01", step.Group, 1180, step.GapMs));
        AudioVoicePolicy.RecordPlayed(played, "click_003", confirm.Group, 1180);
        Assert.False(AudioVoicePolicy.CanPlay(played, "click_002", click.Group, 1359, click.GapMs));
        Assert.True(AudioVoicePolicy.CanPlay(played, "click_002", click.Group, 1360, click.GapMs));
    }

    [Theory]
    [InlineData("error_001", -12f, 100, -18f, 300)]
    [InlineData("error_004", -6f, 200, -18f, 300)]
    [InlineData("error_004", -24f, 500, -24f, 500)]
    public void RefusalsStayQuietAndNeverInterruptOtherSounds(string name, float volume, int gap,
        float expectedVolume, int expectedGap)
    {
        var policy = AudioVoicePolicy.ForClip(name, volume, gap, true, null);
        Assert.Equal((expectedVolume, expectedGap, false, AudioVoicePolicy.RefusalGroup), policy);
        Assert.Equal(-1, AudioVoicePolicy.Select(0, new[] { Voice.Busy }, policy.MayInterrupt));
        Assert.Equal(1, AudioVoicePolicy.Select(0, new[] { Voice.Busy, Voice.Free }, policy.MayInterrupt));
    }

    [Fact]
    public void DifferentRefusalsShareCooldownWithoutSuppressingClicksOrFootsteps()
    {
        var played = new Dictionary<string, ulong>();
        var first = AudioVoicePolicy.ForClip("error_001", -10f, 100, true, null);
        var second = AudioVoicePolicy.ForClip("error_004", -12f, 120, true, null);
        AudioVoicePolicy.RecordPlayed(played, "error_001", first.Group, 1000);

        Assert.False(AudioVoicePolicy.CanPlay(played, "error_004", second.Group, 1299, second.GapMs));
        Assert.True(AudioVoicePolicy.CanPlay(played, "error_004", second.Group, 1300, second.GapMs));
        Assert.True(AudioVoicePolicy.CanPlay(played, "click_003", AudioVoicePolicy.ClickGroup, 1001, 180));
        Assert.True(AudioVoicePolicy.CanPlay(played, "footstep00", AudioVoicePolicy.FootstepGroup, 1001, 180));

        AudioVoicePolicy.RecordPlayed(played, "error_004", second.Group, 1300);
        Assert.False(AudioVoicePolicy.CanPlay(played, "error_001", first.Group, 1599, first.GapMs));
        Assert.True(AudioVoicePolicy.CanPlay(played, "error_001", first.Group, 1600, first.GapMs));
    }

    [Theory]
    [InlineData("bookFlip1", -6f, 60, -20f, 240)]
    [InlineData("bookFlip2", -10f, 100, -20f, 240)]
    [InlineData("bookFlip3", -14f, 900, -20f, 900)]
    [InlineData("bookFlip3", -26f, 500, -26f, 500)]
    public void PageTurnsStayQuietAndDoNotInterrupt(string name, float volume, int gap,
        float expectedVolume, int expectedGap)
    {
        var policy = AudioVoicePolicy.ForClip(name, volume, gap, true, null);
        Assert.Equal((expectedVolume, expectedGap, false, AudioVoicePolicy.PageTurnGroup), policy);
        Assert.Equal(-1, AudioVoicePolicy.Select(0, new[] { Voice.Busy }, policy.MayInterrupt));
        Assert.Equal(1, AudioVoicePolicy.Select(0, new[] { Voice.Busy, Voice.Free }, policy.MayInterrupt));
    }

    [Fact]
    public void NamedAndRandomPageTurnsShareCooldownWithoutBlockingOtherFamilies()
    {
        var played = new Dictionary<string, ulong>();
        var named = AudioVoicePolicy.ForClip("bookFlip1", -10f, 60, true, null);
        var random = AudioVoicePolicy.ForClip("bookFlip2", -14f, 900, true, "one:bookFlip");
        AudioVoicePolicy.RecordPlayed(played, "bookFlip1", named.Group, 1000);

        Assert.False(AudioVoicePolicy.CanPlay(played, "bookFlip2", random.Group, 1899, random.GapMs));
        Assert.True(AudioVoicePolicy.CanPlay(played, "bookFlip2", random.Group, 1900, random.GapMs));
        Assert.True(AudioVoicePolicy.CanPlay(played, "click_003", AudioVoicePolicy.ClickGroup, 1001, 180));
        Assert.True(AudioVoicePolicy.CanPlay(played, "footstep00", AudioVoicePolicy.FootstepGroup, 1001, 180));
        Assert.True(AudioVoicePolicy.CanPlay(played, "error_004", AudioVoicePolicy.RefusalGroup, 1001, 300));

        AudioVoicePolicy.RecordPlayed(played, "bookFlip2", random.Group, 1900);
        Assert.False(AudioVoicePolicy.CanPlay(played, "bookFlip1", named.Group, 2139, named.GapMs));
        Assert.True(AudioVoicePolicy.CanPlay(played, "bookFlip1", named.Group, 2140, named.GapMs));
    }

    [Theory]
    [InlineData("confirmation_001", -6f, 80, -18f, 240)]
    [InlineData("confirmation_002", -6f, 200, -18f, 240)]
    [InlineData("confirmation_002", -24f, 300, -24f, 300)]
    public void SuccessfulActionsStayQuietAndDoNotInterrupt(string name, float volume, int gap,
        float expectedVolume, int expectedGap)
    {
        var policy = AudioVoicePolicy.ForClip(name, volume, gap, true, null);
        Assert.Equal((expectedVolume, expectedGap, false, AudioVoicePolicy.SuccessGroup), policy);
        Assert.Equal(-1, AudioVoicePolicy.Select(0, new[] { Voice.Busy }, policy.MayInterrupt));
        Assert.Equal(1, AudioVoicePolicy.Select(0, new[] { Voice.Busy, Voice.Free }, policy.MayInterrupt));
    }

    [Fact]
    public void SuccessVariantsShareCooldownButNotOtherFeedback()
    {
        var played = new Dictionary<string, ulong>();
        var first = AudioVoicePolicy.ForClip("confirmation_001", -6f, 80, true, null);
        var second = AudioVoicePolicy.ForClip("confirmation_002", -6f, 200, true, "interface:confirmation");
        AudioVoicePolicy.RecordPlayed(played, "confirmation_001", first.Group, 1000);

        Assert.False(AudioVoicePolicy.CanPlay(played, "confirmation_002", second.Group, 1239, second.GapMs));
        Assert.True(AudioVoicePolicy.CanPlay(played, "confirmation_002", second.Group, 1240, second.GapMs));
        Assert.True(AudioVoicePolicy.CanPlay(played, "click_003", AudioVoicePolicy.ClickGroup, 1001, 180));
        Assert.True(AudioVoicePolicy.CanPlay(played, "error_004", AudioVoicePolicy.RefusalGroup, 1001, 300));
        Assert.True(AudioVoicePolicy.CanPlay(played, "footstep00", AudioVoicePolicy.FootstepGroup, 1001, 180));
        Assert.True(AudioVoicePolicy.CanPlay(played, "bookFlip1", AudioVoicePolicy.PageTurnGroup, 1001, 240));

        AudioVoicePolicy.RecordPlayed(played, "confirmation_002", second.Group, 1240);
        Assert.False(AudioVoicePolicy.CanPlay(played, "confirmation_001", first.Group, 1479, first.GapMs));
        Assert.True(AudioVoicePolicy.CanPlay(played, "confirmation_001", first.Group, 1480, first.GapMs));
    }

    [Theory]
    [InlineData("bookOpen", -6f, 100, -20f, 180)]
    [InlineData("bookClose", -8f, 60, -20f, 180)]
    [InlineData("bookOpen", -26f, 400, -26f, 400)]
    [InlineData("bookClose", -26f, 400, -26f, 400)]
    public void BookTransitionsStayQuietAndNeverInterrupt(string name, float volume, int gap,
        float expectedVolume, int expectedGap)
    {
        var policy = AudioVoicePolicy.ForClip(name, volume, gap, true, "other");
        Assert.Equal((expectedVolume, expectedGap, false, AudioVoicePolicy.BookTransitionGroup), policy);
        Assert.Equal(-1, AudioVoicePolicy.Select(0, new[] { Voice.Busy }, policy.MayInterrupt));
        Assert.Equal(1, AudioVoicePolicy.Select(0, new[] { Voice.Busy, Voice.Free }, policy.MayInterrupt));
    }

    [Fact]
    public void BookTransitionsShareCooldownWithoutSuppressingPageTurnsOrOtherFeedback()
    {
        var played = new Dictionary<string, ulong>();
        var open = AudioVoicePolicy.ForClip("bookOpen", -8f, 100, true, null);
        var close = AudioVoicePolicy.ForClip("bookClose", -8f, 60, true, null);
        AudioVoicePolicy.RecordPlayed(played, "bookOpen", open.Group, 1000);
        Assert.False(AudioVoicePolicy.CanPlay(played, "bookClose", close.Group, 1179, close.GapMs));
        Assert.True(AudioVoicePolicy.CanPlay(played, "bookClose", close.Group, 1180, close.GapMs));
        Assert.True(AudioVoicePolicy.CanPlay(played, "bookFlip1", AudioVoicePolicy.PageTurnGroup, 1001, 240));
        Assert.True(AudioVoicePolicy.CanPlay(played, "click_003", AudioVoicePolicy.ClickGroup, 1001, 180));
        Assert.True(AudioVoicePolicy.CanPlay(played, "footstep00", AudioVoicePolicy.FootstepGroup, 1001, 180));
        AudioVoicePolicy.RecordPlayed(played, "bookClose", close.Group, 1180);
        Assert.False(AudioVoicePolicy.CanPlay(played, "bookOpen", open.Group, 1359, open.GapMs));
        Assert.True(AudioVoicePolicy.CanPlay(played, "bookOpen", open.Group, 1360, open.GapMs));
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
