namespace Hanul.Sim.Numerics;

/// <summary>
/// The browser interpreter has fast 64-bit integer operations, but every Int128
/// operation is a managed call. These paths evaluate the same Q32.32 expressions
/// over the usual map and battlefield ranges, including negative fractions.
/// </summary>
internal static class BrowserFixed
{
    private const long HalfRange = 1L << 47;
    internal const long DenominatorLimit = 1L << 48;

    internal static long Product(long a, long b)
    {
        // Both integer parts fit in 16 signed bits. No term, nor their sum,
        // can reach 2^63. The low limbs are unsigned even for negative values.
        if (a is >= -HalfRange and < HalfRange && b is >= -HalfRange and < HalfRange)
        {
            long ah = a >> 32, bh = b >> 32;
            uint al = unchecked((uint)a), bl = unchecked((uint)b);
            return ((ah * bh) << 32) + ah * bl + bh * al + (long)(((ulong)al * bl) >> 32);
        }

        return Saturate(((Int128)a * b) >> 32);
    }

    internal static long TimesInteger(long a, int b) =>
        a is >= -HalfRange and < HalfRange && b is >= short.MinValue and <= short.MaxValue
            ? a * b : Saturate((Int128)a * b);

    internal static long Divide(long dividend, long divisor)
    {
        if (divisor is < -DenominatorLimit or > DenominatorLimit)
            return Saturate(((Int128)dividend << 32) / divisor);

        ulong n = dividend < 0 ? unchecked((ulong)-dividend) : (ulong)dividend;
        ulong d = (ulong)(divisor < 0 ? -divisor : divisor);
        ulong whole = n / d;
        bool negative = (dividend ^ divisor) < 0;
        if (whole >= 1UL << 31) return negative ? long.MinValue : long.MaxValue;
        long magnitude = (long)Quotient(n, d, whole);
        return negative ? -magnitude : magnitude;
    }

    // Bring down 16 fractional bits at a time. Each remainder is less than d,
    // so its shift fits in a ulong even when d is exactly 2^48.
    private static ulong Quotient(ulong n, ulong d, ulong whole)
    {
        ulong middle = (n - d * whole) << 16;
        ulong top = middle / d;
        ulong low = (middle - d * top) << 16;
        return (whole << 32) + (top << 16) + low / d;
    }

    /// <summary>Newton steps for a positive Q32.32 value of at least one.</summary>
    internal static long Root(ulong raw, int highestBit)
    {
        // highestBit is the high bit of raw << 32 (at most 94), so the
        // decreasing estimate never exceeds the denominator bound.
        ulong guess = 1UL << ((highestBit + 2) / 2);
        while (true)
        {
            ulong next = (guess + Quotient(raw, guess, raw / guess)) >> 1;
            if (next >= guess) return (long)guess;
            guess = next;
        }
    }

    private static long Saturate(Int128 value) =>
        value > long.MaxValue ? long.MaxValue : value < long.MinValue ? long.MinValue : (long)value;
}
