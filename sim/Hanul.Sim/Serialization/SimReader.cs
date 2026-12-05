using System.Buffers.Binary;
using System.Text;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Serialization;

/// <summary>Counterpart of <see cref="SimWriter"/>. Reads sequentially and throws when data runs out.</summary>
public sealed class SimReader
{
    private readonly ReadOnlyMemory<byte> _data;
    private int _position;

    public SimReader(ReadOnlyMemory<byte> data)
    {
        _data = data;
    }

    public int Position => _position;

    public int Remaining => _data.Length - _position;

    public bool EndOfData => _position >= _data.Length;

    public bool ReadBool() => ReadByte() != 0;

    public byte ReadByte()
    {
        EnsureAvailable(1);
        byte value = _data.Span[_position];
        _position += 1;
        return value;
    }

    public int ReadInt32()
    {
        EnsureAvailable(4);
        int value = BinaryPrimitives.ReadInt32LittleEndian(_data.Span.Slice(_position, 4));
        _position += 4;
        return value;
    }

    public uint ReadUInt32()
    {
        EnsureAvailable(4);
        uint value = BinaryPrimitives.ReadUInt32LittleEndian(_data.Span.Slice(_position, 4));
        _position += 4;
        return value;
    }

    /// <summary>Consumes a section tag if present, leaving the reader untouched when another section follows.</summary>
    public bool TryReadTag(uint expected)
    {
        if (Remaining < sizeof(uint)
            || BinaryPrimitives.ReadUInt32LittleEndian(_data.Span.Slice(_position, sizeof(uint))) != expected)
        {
            return false;
        }

        _position += sizeof(uint);
        return true;
    }

    public long ReadInt64()
    {
        EnsureAvailable(8);
        long value = BinaryPrimitives.ReadInt64LittleEndian(_data.Span.Slice(_position, 8));
        _position += 8;
        return value;
    }

    public ulong ReadUInt64()
    {
        EnsureAvailable(8);
        ulong value = BinaryPrimitives.ReadUInt64LittleEndian(_data.Span.Slice(_position, 8));
        _position += 8;
        return value;
    }

    public Fix64 ReadFix64() => Fix64.FromRaw(ReadInt64());

    public FixVec2 ReadFixVec2()
    {
        long x = ReadInt64();
        long y = ReadInt64();
        return new FixVec2(Fix64.FromRaw(x), Fix64.FromRaw(y));
    }

    public string ReadString() => ReadString(int.MaxValue);

    public string ReadString(int maxBytes)
    {
        int byteCount = ReadInt32();
        if (byteCount < 0)
        {
            throw new InvalidDataException("Negative string length in snapshot.");
        }

        if (byteCount > maxBytes)
        {
            throw new InvalidDataException("String length exceeds its snapshot limit.");
        }

        EnsureAvailable(byteCount);
        string value = Encoding.UTF8.GetString(_data.Span.Slice(_position, byteCount));
        _position += byteCount;
        return value;
    }

    public byte[] ReadBytes()
    {
        int length = ReadInt32();
        if (length < 0)
        {
            throw new InvalidDataException("Negative byte array length in snapshot.");
        }

        EnsureAvailable(length);
        byte[] value = _data.Span.Slice(_position, length).ToArray();
        _position += length;
        return value;
    }

    private void EnsureAvailable(int count)
    {
        if (count > Remaining)
        {
            throw new InvalidDataException(
                $"Snapshot ended early: needed {count} bytes at offset {_position}, only {Remaining} remain.");
        }
    }
}
