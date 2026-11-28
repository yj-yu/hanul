using Hanul.Sim.Core;
using Hanul.Sim.Serialization;

namespace Hanul.Shared.Protocol;

/// <summary>Wire message ids. The first byte of every packet.</summary>
public enum MessageKind : byte
{
    Hello = 1,
    Welcome = 2,
    Reject = 3,
    Command = 4,
    TickCommands = 5,
    ResyncRequest = 6,
    Snapshot = 7,
}

/// <summary>A packet body; <see cref="MessageCodec"/> frames it with its kind.</summary>
public abstract record Message
{
    public abstract MessageKind Kind { get; }

    protected internal abstract void WriteBody(SimWriter writer);
}

/// <summary>Client to server, right after the transport connects.</summary>
public sealed record HelloMessage(int ProtocolMajor, int ProtocolMinor, string PlayerName, int PreferredSide) : Message
{
    public override MessageKind Kind => MessageKind.Hello;

    protected internal override void WriteBody(SimWriter writer)
    {
        writer.WriteInt32(ProtocolMajor);
        writer.WriteInt32(ProtocolMinor);
        writer.WriteString(PlayerName);
        writer.WriteInt32(PreferredSide);
    }

    internal static HelloMessage Read(SimReader r) => new(r.ReadInt32(), r.ReadInt32(), r.ReadString(), r.ReadInt32());
}

/// <summary>Server to client: seat assignment plus a snapshot of the battle as it stands.</summary>
public sealed record WelcomeMessage(
    int PlayerId,
    int Side,
    int GeneralId,
    int InputDelayTicks,
    ulong ContentFingerprint,
    BattleDescriptor Battle,
    int SnapshotTick,
    byte[] Snapshot) : Message
{
    public override MessageKind Kind => MessageKind.Welcome;

    protected internal override void WriteBody(SimWriter writer)
    {
        writer.WriteInt32(PlayerId);
        writer.WriteInt32(Side);
        writer.WriteInt32(GeneralId);
        writer.WriteInt32(InputDelayTicks);
        writer.WriteUInt64(ContentFingerprint);
        Battle.Write(writer);
        writer.WriteInt32(SnapshotTick);
        writer.WriteBytes(Snapshot);
    }

    internal static WelcomeMessage Read(SimReader r) => new(
        r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadUInt64(), BattleDescriptor.Read(r), r.ReadInt32(), r.ReadBytes());
}

/// <summary>Server to client: the connection is refused (wrong version, full battle, bad content).</summary>
public sealed record RejectMessage(string Reason) : Message
{
    public override MessageKind Kind => MessageKind.Reject;

    protected internal override void WriteBody(SimWriter writer) => writer.WriteString(Reason);

    internal static RejectMessage Read(SimReader r) => new(r.ReadString());
}

/// <summary>Client to server: one command. The server restamps tick, player and sequence.</summary>
public sealed record CommandMessage(SimCommand Command) : Message
{
    public override MessageKind Kind => MessageKind.Command;

    protected internal override void WriteBody(SimWriter writer) => CommandCodec.Write(writer, Command);

    internal static CommandMessage Read(SimReader r) => new(CommandCodec.Read(r));
}

/// <summary>Server to every client, once per tick: what ran at that tick and the hash afterwards.</summary>
public sealed record TickCommandsMessage(int Tick, IReadOnlyList<SimCommand> Commands, ulong HashAfter) : Message
{
    public override MessageKind Kind => MessageKind.TickCommands;

    protected internal override void WriteBody(SimWriter writer)
    {
        writer.WriteInt32(Tick);
        writer.WriteUInt64(HashAfter);
        writer.WriteInt32(Commands.Count);
        foreach (SimCommand command in Commands)
        {
            CommandCodec.Write(writer, command);
        }
    }

    internal static TickCommandsMessage Read(SimReader r)
    {
        int tick = r.ReadInt32();
        ulong hash = r.ReadUInt64();
        int count = r.ReadInt32();
        if (count < 0 || count > 65536)
        {
            throw new InvalidDataException($"Unreasonable command count {count}.");
        }

        var commands = new List<SimCommand>(count);
        for (int i = 0; i < count; i++)
        {
            commands.Add(CommandCodec.Read(r));
        }

        return new TickCommandsMessage(tick, commands, hash);
    }
}

/// <summary>Client to server: my state diverged, send a snapshot.</summary>
public sealed record ResyncRequestMessage(int Tick, ulong MyHash) : Message
{
    public override MessageKind Kind => MessageKind.ResyncRequest;

    protected internal override void WriteBody(SimWriter writer)
    {
        writer.WriteInt32(Tick);
        writer.WriteUInt64(MyHash);
    }

    internal static ResyncRequestMessage Read(SimReader r) => new(r.ReadInt32(), r.ReadUInt64());
}

/// <summary>Server to client: full state at a tick; the client replaces its world and continues.</summary>
public sealed record SnapshotMessage(int Tick, byte[] Snapshot) : Message
{
    public override MessageKind Kind => MessageKind.Snapshot;

    protected internal override void WriteBody(SimWriter writer)
    {
        writer.WriteInt32(Tick);
        writer.WriteBytes(Snapshot);
    }

    internal static SnapshotMessage Read(SimReader r) => new(r.ReadInt32(), r.ReadBytes());
}

/// <summary>Frames messages as [kind byte][body]; bodies use the simulation's own binary writer.</summary>
public static class MessageCodec
{
    public static byte[] Encode(Message message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var writer = new SimWriter(256);
        writer.WriteByte((byte)message.Kind);
        message.WriteBody(writer);
        return writer.ToArray();
    }

    public static Message Decode(ReadOnlyMemory<byte> packet)
    {
        if (packet.Length == 0)
        {
            throw new InvalidDataException("Empty packet.");
        }

        var reader = new SimReader(packet);
        var kind = (MessageKind)reader.ReadByte();
        Message message = kind switch
        {
            MessageKind.Hello => HelloMessage.Read(reader),
            MessageKind.Welcome => WelcomeMessage.Read(reader),
            MessageKind.Reject => RejectMessage.Read(reader),
            MessageKind.Command => CommandMessage.Read(reader),
            MessageKind.TickCommands => TickCommandsMessage.Read(reader),
            MessageKind.ResyncRequest => ResyncRequestMessage.Read(reader),
            MessageKind.Snapshot => SnapshotMessage.Read(reader),
            _ => throw new InvalidDataException($"Unknown message kind {(byte)kind}."),
        };

        if (!reader.EndOfData)
        {
            throw new InvalidDataException($"{kind} packet has {reader.Remaining} trailing bytes.");
        }

        return message;
    }
}
