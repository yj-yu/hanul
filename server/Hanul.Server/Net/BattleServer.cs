using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Hanul.Shared.Protocol;
using Hanul.Sim.Battle;
using Hanul.Sim.Battle.Ai;
using Hanul.Sim.Content;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;
using LiteNetLib;
using LiteNetLib.Utils;

namespace Hanul.Server.Net;

public sealed record BattleServerOptions(int Port, int InputDelayTicks = 2, int MaxPlayers = 2);

/// <summary>
/// Authoritative lockstep battle host. Runs the simulation at 20 Hz, restamps every client command onto a
/// future tick, broadcasts each tick's command list with the resulting state hash, and answers resync
/// requests with snapshots. Sides without a player are driven by <see cref="BattleAi"/>. Single-threaded:
/// call <see cref="Tick"/> and <see cref="Poll"/> from one thread, or let <see cref="Run"/> do it.
/// </summary>
public sealed class BattleServer : INetEventListener, IDisposable
{
    private const int FirstPlayerId = 100;

    private readonly ContentDatabase _content;
    private readonly BattleDescriptor _descriptor;
    private readonly BattleServerOptions _options;
    private readonly NetManager _net;
    private readonly Simulation<BattleWorld> _simulation;
    private readonly Dictionary<int, PlayerSlot> _players = new();
    private readonly List<NetPeer> _resyncRequests = new();
    private readonly BattleAi?[] _ai;
    private readonly List<ulong> _hashes = new();
    private int _nextPlayerId = FirstPlayerId;

    public BattleServer(ContentDatabase content, BattleDescriptor descriptor, BattleServerOptions options)
    {
        _content = content ?? throw new ArgumentNullException(nameof(content));
        _descriptor = descriptor ?? throw new ArgumentNullException(nameof(descriptor));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _simulation = new Simulation<BattleWorld>(BattleWorld.Create(descriptor.ToSetup(content)));
        _ai = new BattleAi?[2];
        for (int side = 0; side < 2; side++)
        {
            _ai[side] = new BattleAi(side, playerId: side, descriptor.Seed ^ (ulong)(0xA1 + side * 0x11));
        }

        _net = new NetManager(this) { AutoRecycle = true, DisconnectTimeout = 10000 };
    }

    public BattleWorld World => _simulation.World;

    public int CurrentTick => _simulation.World.Tick;

    public ulong LastHash => _simulation.LastHash;

    /// <summary>Hash after every tick since start; index = tick.</summary>
    public IReadOnlyList<ulong> Hashes => _hashes;

    public int PlayerCount => _players.Count;

    public int Port { get; private set; }

    public event Action<string>? Log;

    public void Start()
    {
        if (!_net.Start(_options.Port))
        {
            throw new InvalidOperationException($"Could not open UDP port {_options.Port}.");
        }

        Port = _net.LocalPort;
        Log?.Invoke($"battle server listening on udp/{Port}, seed {_descriptor.Seed}, {_descriptor.LeftCulture} vs {_descriptor.RightCulture}");
    }

    public void Stop()
    {
        _net.Stop();
    }

    /// <summary>Processes network events without advancing time.</summary>
    public void Poll() => _net.PollEvents();

    /// <summary>Advances the battle by one tick and broadcasts it.</summary>
    public void Tick()
    {
        _net.PollEvents();
        if (_simulation.World.IsOver)
        {
            return;
        }

        int tick = _simulation.World.Tick;
        for (int side = 0; side < _ai.Length; side++)
        {
            if (_ai[side] is BattleAi ai && !SideHasPlayer(side))
            {
                foreach (SimCommand command in ai.Think(_simulation.World))
                {
                    _simulation.Submit(command);
                }
            }
        }

        ulong hash = _simulation.Step();
        _hashes.Add(hash);

        if (_players.Count > 0)
        {
            byte[] packet = MessageCodec.Encode(new TickCommandsMessage(tick, _simulation.LastCommands, hash));
            foreach (PlayerSlot player in _players.Values)
            {
                player.Peer.Send(packet, DeliveryMethod.ReliableOrdered);
            }
        }

        if (_resyncRequests.Count > 0)
        {
            byte[] snapshot = MessageCodec.Encode(new SnapshotMessage(_simulation.World.Tick, Snapshot()));
            foreach (NetPeer peer in _resyncRequests)
            {
                if (peer.ConnectionState == ConnectionState.Connected)
                {
                    peer.Send(snapshot, DeliveryMethod.ReliableOrdered);
                }
            }

            _resyncRequests.Clear();
        }
    }

    /// <summary>Runs ticks at battle rate until the battle ends (plus a grace period) or cancellation.</summary>
    public void Run(CancellationToken cancellation, TimeSpan? graceAfterEnd = null)
    {
        double tickSeconds = 1.0 / SimClock.BattleTicksPerSecond;
        var clock = Stopwatch.StartNew();
        double next = tickSeconds;
        double endedAt = -1;
        while (!cancellation.IsCancellationRequested)
        {
            double now = clock.Elapsed.TotalSeconds;
            if (now >= next)
            {
                Tick();
                next += tickSeconds;
                if (now - next > 1.0)
                {
                    next = now; // fell far behind (debugger, stall): do not burst
                }
            }
            else
            {
                _net.PollEvents();
                Thread.Sleep(1);
            }

            if (_simulation.World.IsOver)
            {
                if (endedAt < 0)
                {
                    endedAt = now;
                    Log?.Invoke($"battle over at tick {_simulation.World.EndTick}: winner {_simulation.World.Winner}");
                }
                else if (now - endedAt >= (graceAfterEnd ?? TimeSpan.FromSeconds(10)).TotalSeconds)
                {
                    return;
                }
            }
        }
    }

    public void Dispose() => Stop();

    private bool SideHasPlayer(int side)
    {
        foreach (PlayerSlot player in _players.Values)
        {
            if (player.Side == side)
            {
                return true;
            }
        }

        return false;
    }

    private byte[] Snapshot()
    {
        var writer = new SimWriter(64 * 1024);
        _simulation.World.Save(writer);
        return writer.ToArray();
    }

    private void HandleHello(NetPeer peer, HelloMessage hello)
    {
        if (!ProtocolVersion.IsCompatible(hello.ProtocolMajor))
        {
            Reject(peer, $"protocol {hello.ProtocolMajor}.{hello.ProtocolMinor} is not {ProtocolVersion.Current}");
            return;
        }

        if (_players.ContainsKey(peer.Id))
        {
            return;
        }

        if (_players.Count >= _options.MaxPlayers)
        {
            Reject(peer, "battle is full");
            return;
        }

        int side = hello.PreferredSide is 0 or 1 && !SideHasPlayer(hello.PreferredSide)
            ? hello.PreferredSide
            : !SideHasPlayer(0) ? 0 : !SideHasPlayer(1) ? 1 : -1;
        if (side < 0)
        {
            Reject(peer, "both sides already have a player");
            return;
        }

        int generalId = -1;
        for (int i = 0; i < _simulation.World.Generals.Count; i++)
        {
            if (_simulation.World.Generals[i].Side == side)
            {
                generalId = i;
                break;
            }
        }

        var slot = new PlayerSlot(peer, _nextPlayerId++, side, generalId, hello.PlayerName);
        _players[peer.Id] = slot;
        var welcome = new WelcomeMessage(
            slot.PlayerId,
            side,
            generalId,
            _options.InputDelayTicks,
            _content.Fingerprint,
            _descriptor,
            _simulation.World.Tick,
            Snapshot());
        peer.Send(MessageCodec.Encode(welcome), DeliveryMethod.ReliableOrdered);
        Log?.Invoke($"player {slot.PlayerId} '{slot.Name}' joined side {side} (general {generalId}) at tick {_simulation.World.Tick}");
    }

    private void HandleCommand(PlayerSlot player, SimCommand command)
    {
        // Players may only drive their own general and squads; anything else is dropped.
        bool allowed = command switch
        {
            GeneralInputCommand g => g.GeneralId == player.GeneralId,
            // Only a local campaign battle can exchange the field for returning troops.
            SquadOrderCommand o => o.Order != SquadOrderKind.Extract && OwnsSquad(player, o.SquadId)
                && (o.Order is not (SquadOrderKind.BurnEngine or SquadOrderKind.SabotageEngine or SquadOrderKind.RecallSortie or SquadOrderKind.BraceGate) || player.Side == 1),
            SiegeEngineOrderCommand e => player.Side == 0 && _simulation.World.EngineById(e.EngineId) is { Stands: true },
            SquadFormationCommand f => OwnsSquad(player, f.SquadId),
            SquadFaceCommand f => OwnsSquad(player, f.SquadId),
            _ => false,
        };
        if (!allowed)
        {
            return;
        }

        int tick = _simulation.World.Tick + Math.Max(1, _options.InputDelayTicks);
        _simulation.Submit(CommandCodec.Restamp(command, tick, player.PlayerId, player.NextSequence++));
    }

    private bool OwnsSquad(PlayerSlot player, int squadId) =>
        squadId >= 0 && squadId < _simulation.World.Squads.Count && _simulation.World.Squads[squadId].Side == player.Side;

    private void Reject(NetPeer peer, string reason)
    {
        Log?.Invoke($"rejecting {peer.Id}: {reason}");
        peer.Send(MessageCodec.Encode(new RejectMessage(reason)), DeliveryMethod.ReliableOrdered);
        peer.Disconnect();
    }

    void INetEventListener.OnPeerConnected(NetPeer peer) => Log?.Invoke($"peer {peer.Id} connected");

    void INetEventListener.OnPeerDisconnected(NetPeer peer, DisconnectInfo disconnectInfo)
    {
        if (_players.Remove(peer.Id, out PlayerSlot? slot))
        {
            Log?.Invoke($"player {slot.PlayerId} '{slot.Name}' left ({disconnectInfo.Reason}); AI takes side {slot.Side}");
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
            Log?.Invoke($"bad packet from {peer.Id}: {ex.Message}");
            return;
        }

        switch (message)
        {
            case HelloMessage hello:
                HandleHello(peer, hello);
                break;
            case CommandMessage command when _players.TryGetValue(peer.Id, out PlayerSlot? player):
                HandleCommand(player, command.Command);
                break;
            case ResyncRequestMessage resync when _players.ContainsKey(peer.Id):
                Log?.Invoke($"peer {peer.Id} asks for resync at tick {resync.Tick} (hash {resync.MyHash:x16})");
                if (!_resyncRequests.Contains(peer))
                {
                    _resyncRequests.Add(peer);
                }

                break;
            default:
                break;
        }
    }

    void INetEventListener.OnNetworkReceiveUnconnected(IPEndPoint remoteEndPoint, NetPacketReader reader, UnconnectedMessageType messageType)
    {
    }

    void INetEventListener.OnNetworkLatencyUpdate(NetPeer peer, int latency)
    {
    }

    void INetEventListener.OnConnectionRequest(ConnectionRequest request)
    {
        if (_net.ConnectedPeersCount >= _options.MaxPlayers + 2)
        {
            request.Reject();
            return;
        }

        request.AcceptIfKey(ProtocolVersion.ConnectionKey);
    }

    void INetEventListener.OnMessageDelivered(NetPeer peer, object userData)
    {
    }

    void INetEventListener.OnNtpResponse(NtpPacket packet)
    {
    }

    void INetEventListener.OnPeerAddressChanged(NetPeer peer, IPEndPoint newEndPoint)
    {
    }

    private sealed class PlayerSlot(NetPeer peer, int playerId, int side, int generalId, string name)
    {
        public NetPeer Peer { get; } = peer;

        public int PlayerId { get; } = playerId;

        public int Side { get; } = side;

        public int GeneralId { get; } = generalId;

        public string Name { get; } = name;

        public int NextSequence { get; set; }
    }
}
