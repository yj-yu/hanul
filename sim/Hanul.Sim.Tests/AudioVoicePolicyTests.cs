using Hanul.Client;
using Xunit;
using Voice = Hanul.Client.AudioVoicePolicy.VoiceState;

namespace Hanul.Sim.Tests;

public sealed class AudioVoicePolicyTests
{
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
