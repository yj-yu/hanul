using System.Buffers;
using System.Buffers.Binary;
using System.Text;
using Hanul.Sim.Numerics;

namespace Hanul.Sim.Hashing;

/// <summary>
/// Accumulates simulation state in a fixed, little-endian byte layout and hashes it with xxHash64.
/// Worlds feed their state into this in a fixed order (sorted by entity id, never dictionary order)
/// so that two machines holding the same state produce the same hash.
/// </summary>
public sealed class StateHasher
{
    private readonly ArrayBufferWriter<byte> _buffer = new(4096);
    private readonly ulong _seed;

    public StateHasher(ulong seed = 0)
    {
        _seed = seed;
    }

    public int Length => _buffer.WrittenCount;

    public void Reset() => _buffer.Clear();

    public void Add(bool value) => Add(value ? (byte)1 : (byte)0);

    public void Add(byte value)
    {
        _buffer.GetSpan(1)[0] = value;
        _buffer.Advance(1);
    }

    public void Add(int value)
    {
        BinaryPrimitives.WriteInt32LittleEndian(_buffer.GetSpan(4), value);
        _buffer.Advance(4);
    }

    public void Add(uint value)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(_buffer.GetSpan(4), value);
        _buffer.Advance(4);
    }

    public void Add(long value)
    {
        BinaryPrimitives.WriteInt64LittleEndian(_buffer.GetSpan(8), value);
        _buffer.Advance(8);
    }

    public void Add(ulong value)
    {
        BinaryPrimitives.WriteUInt64LittleEndian(_buffer.GetSpan(8), value);
        _buffer.Advance(8);
    }

    public void Add(Fix64 value) => Add(value.Raw);

    public void Add(FixVec2 value)
    {
        Add(value.X.Raw);
        Add(value.Y.Raw);
    }

    public void Add(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        int byteCount = Encoding.UTF8.GetByteCount(value);
        Add(byteCount);
        Span<byte> span = _buffer.GetSpan(byteCount);
        Encoding.UTF8.GetBytes(value, span);
        _buffer.Advance(byteCount);
    }

    public void Add(ReadOnlySpan<byte> bytes)
    {
        Add(bytes.Length);
        bytes.CopyTo(_buffer.GetSpan(bytes.Length));
        _buffer.Advance(bytes.Length);
    }

    public ulong Finish() => XxHash64.Hash(_buffer.WrittenSpan, _seed);
}
