using Godot;
using Hanul.Shared.Net;
using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Hanul.Sim.Core;

namespace Hanul.Client.Session;

/// <summary>Online battle: a lockstep client that follows a battle server's tick stream.</summary>
public sealed class NetBattleSession : IBattleSession
{
    private readonly ContentDatabase _content;
    private readonly BattleClient _client;
    private readonly string _endpoint;
    private BattleSetup? _setup;
    private int _lastInputTick = -1;

    public NetBattleSession(ContentDatabase content, string host, int port, string playerName, int preferredSide)
    {
        _content = content ?? throw new ArgumentNullException(nameof(content));
        _endpoint = $"{host}:{port}";
        _client = new BattleClient(content, playerName, preferredSide);
        _client.Log += line => GD.Print($"net: {line}");
        _client.Connect(host, port);
    }

    public bool Ready => _client.State == BattleClientState.Playing && _client.World is not null;

    public BattleWorld World => _client.World ?? throw new InvalidOperationException("Not joined yet.");

    public BattleSetup Setup => _setup ??= (_client.Battle ?? throw new InvalidOperationException("Not joined yet.")).ToSetup(_content);

    public int LocalSide => _client.Side;

    public int LocalGeneralId => _client.GeneralId;

    public ulong LastHash => _client.LastHash;

    public string Status => _client.State switch
    {
        BattleClientState.Playing => $"online {_endpoint}  ping {_client.Ping}ms  queued {_client.QueuedTicks}  desync {_client.DesyncCount}/{_client.ResyncCount}",
        BattleClientState.Rejected => $"rejected by {_endpoint}: {_client.RejectReason}",
        BattleClientState.Disconnected => $"disconnected from {_endpoint}",
        _ => $"connecting to {_endpoint}...",
    };

    public bool AcceptsInput => Ready && _client.GeneralId >= 0;

    /// <summary>Lockstep ticks arrive when they arrive; the scene draws the latest one.</summary>
    public float TickFraction => 1f;

    public void Update(double delta, Func<GeneralInputCommand> sampleInput)
    {
        ArgumentNullException.ThrowIfNull(sampleInput);
        _client.Poll();
        if (!Ready || _client.GeneralId < 0)
        {
            return;
        }

        // One input per simulated tick, sent as soon as the previous tick has been applied.
        int tick = World.Tick;
        if (tick != _lastInputTick)
        {
            _lastInputTick = tick;
            _client.Submit(sampleInput());
        }
    }

    public void Submit(SimCommand command) => _client.Submit(command);

    public void Dispose() => _client.Dispose();
}
