using Hanul.Shared.Mind;
using Xunit;

namespace Hanul.Sim.Tests;

/// <summary>The optional local mind: it only ever talks to this machine, and it is off unless the player switches it on.</summary>
public sealed class LocalMindTests
{
    [Theory]
    [InlineData("http://127.0.0.1:11434/v1")]
    [InlineData("http://localhost:8080/v1")]
    [InlineData("http://[::1]:8080/v1")]
    public void ALocalEndpointIsAccepted(string endpoint) => Assert.True(LocalModelMind.CheckLocal(endpoint).IsLoopback);

    [Theory]
    [InlineData("https://api.example.com/v1")]
    [InlineData("http://192.168.0.10:11434/v1")]
    [InlineData("ftp://localhost/v1")]
    [InlineData("not a url")]
    public void AnyEndpointOffThisMachineIsRefused(string endpoint) => Assert.Throws<ArgumentException>(() => LocalModelMind.CheckLocal(endpoint));

    [Fact]
    public void TheMindIsRuleBasedUnlessALocalModelIsSwitchedOn()
    {
        Assert.False(LocalModelMind.From(new LocalMindSettings()).HasModel);
        Assert.False(LocalModelMind.From(new LocalMindSettings { Enabled = true, Endpoint = "https://api.example.com/v1" }).HasModel);
        Assert.False(LocalMindSettings.Load(Path.Combine(Path.GetTempPath(), "no-such-hanul-mind.json")).Enabled);
        IWorldMind local = LocalModelMind.From(new LocalMindSettings { Enabled = true, Endpoint = "http://127.0.0.1:9/v1" });
        Assert.True(local.HasModel);
        (local as IDisposable)?.Dispose();
    }
}
