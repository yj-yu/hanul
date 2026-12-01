using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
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

    [Theory]
    [InlineData("2", 1)]
    [InlineData("2. An invented account", null)]
    [InlineData("3", null)]
    public async Task TheLocalModelMayOnlySelectAnAuthoredWitnessReaction(string answer, int? selected)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(6));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var local = new LocalModelMind(new LocalMindSettings { Enabled = true, Endpoint = $"http://127.0.0.1:{port}/v1" });
        Task reply = RespondWithModelAnswer(listener, answer, timeout.Token);
        int? result = await local.PickWitnessReactionAsync(
            new WitnessCard("porter", "A shipment arrived.", new[] { "Good news.", "The road held." }, English: true), timeout.Token);
        await reply;
        Assert.Equal(selected, result);
    }

    [Theory]
    [InlineData("2", 1)]
    [InlineData("3", null)]
    [InlineData("2. Ride now", null)]
    public async Task AModelMayOnlyRecommendAnAvailableRoadLead(string answer, int? selected)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(6));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var local = new LocalModelMind(new LocalMindSettings { Enabled = true, Endpoint = $"http://127.0.0.1:{port}/v1" });
        Task reply = RespondWithModelAnswer(listener, answer, timeout.Token);
        int? result = await local.PickRoadLeadAsync(new RoadAdviceCard("Help people",
            new[] { "A courier's commitment is due tomorrow.", "A village needs provisions." }, English: true), timeout.Token);
        await reply;
        Assert.Equal(selected, result);
    }

    private static async Task RespondWithModelAnswer(TcpListener listener, string answer, CancellationToken cancel)
    {
        using TcpClient client = await listener.AcceptTcpClientAsync(cancel);
        await using NetworkStream stream = client.GetStream();
        using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
        while (await reader.ReadLineAsync(cancel) is { Length: > 0 })
        {
        }

        string json = JsonSerializer.Serialize(new { choices = new[] { new { message = new { content = answer } } } });
        byte[] body = Encoding.UTF8.GetBytes(json);
        byte[] headers = Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync(headers, cancel);
        await stream.WriteAsync(body, cancel);
    }
}
