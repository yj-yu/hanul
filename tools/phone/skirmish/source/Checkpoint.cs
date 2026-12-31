using System.Buffers.Binary;
using System.Runtime.InteropServices.JavaScript;
using Hanul.Sim.Battle.Ai;
using Hanul.Sim.Hashing;
using Hanul.Sim.Serialization;

internal static partial class Program
{
    private const uint CheckpointVersion = 0x48420101;

    // The world already has a snapshot format. Bundle the opposing field
    // commander's private decisions, the phone aim and the world between ticks.
    // No button is restored as held after an interruption.
    [JSExport]
    public static string Checkpoint()
    {
        if (World.IsOver || World.IsSiege)
        {
            return "";
        }

        var writer = new SimWriter(84000);
        writer.WriteUInt32(CheckpointVersion);
        writer.WriteInt32(_sequence);
        writer.WriteFixVec2(_aim);
        writer.WriteInt32(_aimUntil);
        _opponent.SaveFieldCommander(writer);
        World.Save(writer);
        writer.WriteUInt64(XxHash64.Hash(writer.WrittenMemory.Span));
        return Convert.ToBase64String(writer.WrittenMemory.Span);
    }

    [JSExport]
    public static void Restore(string checkpoint)
    {
        if (checkpoint.Length is < 128 or > 2000000 || World.Tick != 0)
        {
            throw new InvalidDataException("This checkpoint needs a new copy of its original field.");
        }

        byte[] data = Convert.FromBase64String(checkpoint);
        var bytes = data.AsMemory(0, data.Length - sizeof(ulong));
        ulong checksum = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(bytes.Length));
        if (checksum != XxHash64.Hash(bytes.Span))
        {
            throw new InvalidDataException("Incomplete checkpoint.");
        }

        var reader = new SimReader(bytes);
        if (reader.ReadUInt32() != CheckpointVersion)
        {
            throw new InvalidDataException("Different checkpoint version.");
        }

        _sequence = reader.ReadInt32();
        _aim = reader.ReadFixVec2();
        _aimUntil = reader.ReadInt32();
        _opponent = new BattleAi(1, 1, reader, World.Squads.Count);
        World.Load(reader);
        if (!reader.EndOfData || World.IsOver || World.Tick < 0)
        {
            throw new InvalidDataException("Invalid field state.");
        }
    }
}
