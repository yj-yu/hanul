using System.Buffers.Binary;
using System.Numerics;

namespace Hanul.Sim.Hashing;

/// <summary>
/// Reference xxHash64 (one-shot). Used for per-tick state hashes so that clients, servers and replays can
/// compare simulation state cheaply. Implemented here rather than taken from a package so the simulation
/// core stays dependency-free and the hash definition is frozen with the game.
/// </summary>
public static class XxHash64
{
    private const ulong Prime1 = 11400714785074694791UL;
    private const ulong Prime2 = 14029467366897019727UL;
    private const ulong Prime3 = 1609587929392839161UL;
    private const ulong Prime4 = 9650029242287828579UL;
    private const ulong Prime5 = 2870177450012600261UL;

    public static ulong Hash(ReadOnlySpan<byte> data, ulong seed = 0)
    {
        int length = data.Length;
        int position = 0;
        ulong h64;

        if (length >= 32)
        {
            ulong v1 = seed + Prime1 + Prime2;
            ulong v2 = seed + Prime2;
            ulong v3 = seed;
            ulong v4 = seed - Prime1;

            do
            {
                v1 = Round(v1, BinaryPrimitives.ReadUInt64LittleEndian(data.Slice(position, 8)));
                position += 8;
                v2 = Round(v2, BinaryPrimitives.ReadUInt64LittleEndian(data.Slice(position, 8)));
                position += 8;
                v3 = Round(v3, BinaryPrimitives.ReadUInt64LittleEndian(data.Slice(position, 8)));
                position += 8;
                v4 = Round(v4, BinaryPrimitives.ReadUInt64LittleEndian(data.Slice(position, 8)));
                position += 8;
            }
            while (position <= length - 32);

            h64 = BitOperations.RotateLeft(v1, 1) + BitOperations.RotateLeft(v2, 7)
                + BitOperations.RotateLeft(v3, 12) + BitOperations.RotateLeft(v4, 18);
            h64 = MergeRound(h64, v1);
            h64 = MergeRound(h64, v2);
            h64 = MergeRound(h64, v3);
            h64 = MergeRound(h64, v4);
        }
        else
        {
            h64 = seed + Prime5;
        }

        h64 += (ulong)length;

        while (position + 8 <= length)
        {
            ulong k1 = Round(0, BinaryPrimitives.ReadUInt64LittleEndian(data.Slice(position, 8)));
            h64 ^= k1;
            h64 = BitOperations.RotateLeft(h64, 27) * Prime1 + Prime4;
            position += 8;
        }

        if (position + 4 <= length)
        {
            h64 ^= BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(position, 4)) * Prime1;
            h64 = BitOperations.RotateLeft(h64, 23) * Prime2 + Prime3;
            position += 4;
        }

        while (position < length)
        {
            h64 ^= data[position] * Prime5;
            h64 = BitOperations.RotateLeft(h64, 11) * Prime1;
            position++;
        }

        h64 ^= h64 >> 33;
        h64 *= Prime2;
        h64 ^= h64 >> 29;
        h64 *= Prime3;
        h64 ^= h64 >> 32;
        return h64;
    }

    private static ulong Round(ulong acc, ulong input)
    {
        acc += input * Prime2;
        acc = BitOperations.RotateLeft(acc, 31);
        acc *= Prime1;
        return acc;
    }

    private static ulong MergeRound(ulong acc, ulong value)
    {
        value = Round(0, value);
        acc ^= value;
        acc = acc * Prime1 + Prime4;
        return acc;
    }
}
