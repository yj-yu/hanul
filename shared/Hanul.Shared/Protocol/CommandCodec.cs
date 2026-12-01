using Hanul.Sim.Battle;
using Hanul.Sim.Core;
using Hanul.Sim.Serialization;

namespace Hanul.Shared.Protocol;

/// <summary>
/// Binary form of every command the battle simulation accepts. The server relays commands to all
/// clients in this form, so adding a command type means adding a case here and bumping the protocol.
/// </summary>
public static class CommandCodec
{
    private const byte GeneralInputKind = 1;
    private const byte SquadOrderKind = 2;
    private const byte SquadFormationKind = 3;
    private const byte SquadFaceKind = 4;
    private const byte SquadFireKind = 5;
    private const byte SiegeEngineKind = 6;

    public static void Write(SimWriter writer, SimCommand command)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(command);
        writer.WriteInt32(command.Tick);
        writer.WriteInt32(command.PlayerId);
        writer.WriteInt32(command.Sequence);
        switch (command)
        {
            case GeneralInputCommand g:
                writer.WriteByte(GeneralInputKind);
                writer.WriteInt32(g.GeneralId);
                writer.WriteFixVec2(g.Move);
                writer.WriteFixVec2(g.Aim);
                writer.WriteByte((byte)g.Buttons);
                break;
            case SquadOrderCommand o:
                writer.WriteByte(SquadOrderKind);
                writer.WriteInt32(o.SquadId);
                writer.WriteByte((byte)o.Order);
                writer.WriteFixVec2(o.TargetPosition);
                writer.WriteInt32(o.TargetSquadId);
                writer.WriteInt32(o.SortieExitRow);
                break;
            case SquadFormationCommand f:
                writer.WriteByte(SquadFormationKind);
                writer.WriteInt32(f.SquadId);
                writer.WriteByte((byte)f.Formation);
                break;
            case SquadFaceCommand face:
                writer.WriteByte(SquadFaceKind);
                writer.WriteInt32(face.SquadId);
                writer.WriteFix64(face.Facing);
                break;
            case SquadFireCommand fire:
                writer.WriteByte(SquadFireKind);
                writer.WriteInt32(fire.SquadId);
                writer.WriteBool(fire.Fire);
                break;
            case SiegeEngineOrderCommand engine:
                writer.WriteByte(SiegeEngineKind);
                writer.WriteInt32(engine.EngineId);
                writer.WriteByte((byte)engine.Order);
                writer.WriteInt32(engine.Row);
                break;
            default:
                throw new NotSupportedException($"Command type {command.GetType().Name} has no wire format.");
        }
    }

    public static SimCommand Read(SimReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        int tick = reader.ReadInt32();
        int playerId = reader.ReadInt32();
        int sequence = reader.ReadInt32();
        byte kind = reader.ReadByte();
        return kind switch
        {
            GeneralInputKind => new GeneralInputCommand
            {
                Tick = tick,
                PlayerId = playerId,
                Sequence = sequence,
                GeneralId = reader.ReadInt32(),
                Move = reader.ReadFixVec2(),
                Aim = reader.ReadFixVec2(),
                Buttons = (GeneralButtons)reader.ReadByte(),
            },
            SquadOrderKind => new SquadOrderCommand
            {
                Tick = tick,
                PlayerId = playerId,
                Sequence = sequence,
                SquadId = reader.ReadInt32(),
                Order = (Sim.Battle.SquadOrderKind)reader.ReadByte(),
                TargetPosition = reader.ReadFixVec2(),
                TargetSquadId = reader.ReadInt32(),
                SortieExitRow = reader.ReadInt32(),
            },
            SquadFormationKind => new SquadFormationCommand
            {
                Tick = tick,
                PlayerId = playerId,
                Sequence = sequence,
                SquadId = reader.ReadInt32(),
                Formation = (FormationKind)reader.ReadByte(),
            },
            SquadFaceKind => new SquadFaceCommand
            {
                Tick = tick,
                PlayerId = playerId,
                Sequence = sequence,
                SquadId = reader.ReadInt32(),
                Facing = reader.ReadFix64(),
            },
            SquadFireKind => new SquadFireCommand
            {
                Tick = tick,
                PlayerId = playerId,
                Sequence = sequence,
                SquadId = reader.ReadInt32(),
                Fire = reader.ReadBool(),
            },
            SiegeEngineKind => new SiegeEngineOrderCommand
            {
                Tick = tick,
                PlayerId = playerId,
                Sequence = sequence,
                EngineId = reader.ReadInt32(),
                Order = (SiegeEngineOrderKind)reader.ReadByte(),
                Row = reader.ReadInt32(),
            },
            _ => throw new InvalidDataException($"Unknown command kind {kind}."),
        };
    }

    /// <summary>Copies a command with a new schedule and owner; used by the server to restamp client input.</summary>
    public static SimCommand Restamp(SimCommand command, int tick, int playerId, int sequence)
    {
        ArgumentNullException.ThrowIfNull(command);
        return command switch
        {
            GeneralInputCommand g => g with { Tick = tick, PlayerId = playerId, Sequence = sequence },
            SquadOrderCommand o => o with { Tick = tick, PlayerId = playerId, Sequence = sequence },
            SquadFormationCommand f => f with { Tick = tick, PlayerId = playerId, Sequence = sequence },
            SquadFaceCommand face => face with { Tick = tick, PlayerId = playerId, Sequence = sequence },
            SquadFireCommand fire => fire with { Tick = tick, PlayerId = playerId, Sequence = sequence },
            SiegeEngineOrderCommand engine => engine with { Tick = tick, PlayerId = playerId, Sequence = sequence },
            _ => throw new NotSupportedException($"Command type {command.GetType().Name} cannot be restamped."),
        };
    }
}
