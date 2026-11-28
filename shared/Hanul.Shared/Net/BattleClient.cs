using System.Net;
using System.Net.Sockets;
using Hanul.Shared.Protocol;
using Hanul.Sim.Battle;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using LiteNetLib;
using LiteNetLib.Utils;

namespace Hanul.Shared.Net;

public enum BattleClientState
{
    Disconnected,
    Connecting,
    Joining,
    Playing,
    Rejected,
}

/// <summary>
/// Client side of a lockstep battle: connects to a battle server, receives a snapshot and then runs the
/// shared simulation one tick at a time as the server's per-tick command lists arrive. Every tick's hash
/// is compared with the server's; on a mismatch the client asks for a fresh snapshot. Used by the Godot
/// client, the bot and the server tests alike. Call <see cref="Poll"/> from the owning thread regularly.
/// </summary>
public sealed class BattleClient : INetEventListener, IDisposable
{
    private readonly ContentDatabase _content;
    private readonly NetManager _net;
    private readonly string _playerName;
    private readonly int _preferredSide;
    private readonly Queue<TickCommandsMessage> _pendingTicks = new();
    private NetPeer? _server;
    private Simulation<BattleWorld>? _simulation;
    private int _resyncRequestedAtTick = -1;

    public BattleClient(ContentDatabase content, string playerName, int preferredSide = -1)
    {
        _content = content ?? throw new ArgumentNullException(nameof(content));
        _playerName = playerName ?? throw new ArgumentNullException(nameof(playerName));
        _preferredSide = preferredSide;
        _net = new NetManager(this) { AutoRecycle = true, DisconnectTimeout = 10000 };
    }

    public BattleClientState State { get; private set; } = BattleClientState.Disconnected;

    public string? RejectReason { get; private set; }

    public int PlayerId { get; private set; } = -1;

    public int Side { get; private set; } = -1;

    public int GeneralId { get; private set; } = -1;

    public int InputDelayTicks { get; private set; }

    public BattleDescriptor? Battle { get; private set; }

    /// <summary>The simulated world once joined; null before the welcome arrives.</summary>
    public BattleWorld? World => _simulation?.World;

    public ulong LastHash => _simulation?.LastHash ?? 0;

    public int Tick => _simulation?.World.Tick ?? -1;

    /// <summary>Round-trip time to the server in milliseconds.</summary>
    public int Ping => _server?.Ping ?? -1;

    /// <summary>Ticks whose hash differed from the server's. Each one triggers a resync.</summary>
    public int DesyncCount { get; private set; }

    public int ResyncCount { get; private set; }

    /// <summary>Ticks received but not yet simulated (grows when the client falls behind).</summary>
    public int QueuedTicks => _pendingTicks.Count;

    public event Action<string>? Log;

    public void Connect(string host, int port)
    {
        if (State != BattleClientState.Disconnected)
        {
            throw new InvalidOperationException("Already connected or connecting.");
        }

        _net.Start();
        _server = _net.Connect(host, port, ProtocolVersion.ConnectionKey);
        State = BattleClientState.Connecting;
    }

    public void Disconnect()
    {
        _net.Stop();
        _server = null;
        State = BattleClientState.Disconnected;
    }

    /// <summary>Sends a command to the server; its tick, player and sequence are assigned there.</summary>
    public void Submit(SimCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (State != BattleClientState.Playing || _server is null)
        {
            return;
        }

        _server.Send(MessageCodec.Encode(new CommandMessage(command)), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Pumps the network and advances the simulation through every complete tick received.</summary>
    public void Poll()
    {
        _net.PollEvents();
        while (_simulation is not null && _pendingTicks.Count > 0)
        {
            TickCommandsMessage next = _pendingTicks.Dequeue();
            ApplyTick(next);
        }
    }

    public void Dispose() => Disconnect();

    private void ApplyTick(TickCommandsMessage message)
    {
        Simulation<BattleWorld> sim = _simulation!;
        if (_resyncRequestedAtTick >= 0)
        {
            // Simulating on while a snapshot is on its way only piles up divergence (and desync counts
            // that depend on round-trip timing); the snapshot replaces every tick from here anyway.
            return;
        }

        int tick = sim.World.Tick;
        if (message.Tick < tick)
        {
            return; // already covered by a snapshot
        }

        if (message.Tick > tick)
        {
            Log?.Invoke($"gap: expected tick {tick}, got {message.Tick}; requesting resync");
            RequestResync();
            return;
        }

        foreach (SimCommand command in message.Commands)
        {
            sim.Submit(command);
        }

        ulong hash = sim.Step();
        if (hash != message.HashAfter)
        {
            DesyncCount++;
            Log?.Invoke($"desync at tick {message.Tick}: mine {hash:x16} server {message.HashAfter:x16}");
            RequestResync();
        }
    }

    private void RequestResync()
    {
        if (_server is null || _simulation is null)
        {
            return;
        }

        // One request per divergence; later ticks are dropped until the snapshot lands.
        if (_resyncRequestedAtTick >= 0)
        {
            _pendingTicks.Clear();
            return;
        }

        _resyncRequestedAtTick = _simulation.World.Tick;
        _pendingTicks.Clear();
        _server.Send(MessageCodec.Encode(new ResyncRequestMessage(_simulation.World.Tick, _simulation.LastHash)), DeliveryMethod.ReliableOrdered);
    }

    private void LoadSnapshot(int tick, byte[] snapshot)
    {
        Simulation<BattleWorld> sim = _simulation ?? throw new InvalidOperationException("No world to load into.");
        sim.World.Load(new SimReader(snapshot));
        sim.Commands.Clear();
        if (sim.World.Tick != tick)
        {
            throw new InvalidDataException($"Snapshot says tick {tick} but the world loaded tick {sim.World.Tick}.");
        }

        _resyncRequestedAtTick = -1;
    }

    void INetEventListener.OnPeerConnected(NetPeer peer)
    {
        State = BattleClientState.Joining;
        peer.Send(
            MessageCodec.Encode(new HelloMessage(ProtocolVersion.Major, ProtocolVersion.Minor, _playerName, _preferredSide)),
            DeliveryMethod.ReliableOrdered);
    }

    void INetEventListener.OnPeerDisconnected(NetPeer peer, DisconnectInfo disconnectInfo)
    {
        Log?.Invoke($"disconnected: {disconnectInfo.Reason}");
        if (State != BattleClientState.Rejected)
        {
            State = BattleClientState.Disconnected;
        }
    }

    void INetEventListener.OnNetworkError(IPEndPoint endPoint, SocketError socketError) =>
        Log?.Invoke($"network error {socketError} from {endPoint}");

    void INetEventListener.OnNetworkReceive(NetPeer peer, NetPacketReader reader, byte channelNumber, DeliveryMethod deliveryMethod)
    {
        Message message;
        try
        {
            message = MessageCodec.Decode(reader.GetRemainingBytes());
        }
        catch (Exception ex) when (ex is InvalidDataException or FormatException or ArgumentOutOfRangeException)
        {
            Log?.Invoke($"bad packet: {ex.Message}");
            return;
        }

        switch (message)
        {
            case WelcomeMessage welcome:
                if (welcome.ContentFingerprint != _content.Fingerprint)
                {
                    RejectReason = $"content mismatch: server {welcome.ContentFingerprint:x16}, mine {_content.Fingerprint:x16}";
                    State = BattleClientState.Rejected;
                    _net.Stop();
                    return;
                }

                PlayerId = welcome.PlayerId;
                Side = welcome.Side;
                GeneralId = welcome.GeneralId;
                InputDelayTicks = welcome.InputDelayTicks;
                Battle = welcome.Battle;
                _simulation = new Simulation<BattleWorld>(BattleWorld.Create(welcome.Battle.ToSetup(_content)));
                LoadSnapshot(welcome.SnapshotTick, welcome.Snapshot);
                State = BattleClientState.Playing;
                Log?.Invoke($"joined as player {PlayerId} side {Side} general {GeneralId} at tick {welcome.SnapshotTick}");
                break;
            case RejectMessage reject:
                RejectReason = reject.Reason;
                State = BattleClientState.Rejected;
                break;
            case TickCommandsMessage tickCommands:
                if (_simulation is not null)
                {
                    _pendingTicks.Enqueue(tickCommands);
                }

                break;
            case SnapshotMessage snapshot:
                if (_simulation is not null)
                {
                    LoadSnapshot(snapshot.Tick, snapshot.Snapshot);
                    ResyncCount++;
                    Log?.Invoke($"resynced at tick {snapshot.Tick}");
                }

                break;
            default:
                Log?.Invoke($"unexpected {message.Kind} from server");
                break;
        }
    }

    void INetEventListener.OnNetworkReceiveUnconnected(IPEndPoint remoteEndPoint, NetPacketReader reader, UnconnectedMessageType messageType)
    {
    }

    void INetEventListener.OnNetworkLatencyUpdate(NetPeer peer, int latency)
    {
    }

    void INetEventListener.OnConnectionRequest(ConnectionRequest request) => request.Reject();

    void INetEventListener.OnMessageDelivered(NetPeer peer, object userData)
    {
    }

    void INetEventListener.OnNtpResponse(NtpPacket packet)
    {
    }

    void INetEventListener.OnPeerAddressChanged(NetPeer peer, IPEndPoint newEndPoint)
    {
    }
}
