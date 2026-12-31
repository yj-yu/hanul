using System.Globalization;
using System.Numerics;

namespace Hanul.Sim.Numerics;

/// <summary>
/// Signed Q32.32 fixed-point number.
/// Every operation is integer-only, so results are bit-identical on every CPU, OS and runtime.
/// The simulation (<c>Hanul.Sim</c>) must never use <see cref="float"/> or <see cref="double"/>
/// in game state; those appear only in presentation code and in test helpers.
/// Arithmetic saturates instead of wrapping, so an overflow degrades gracefully and still
/// deterministically. Division by zero throws, because both sides of a lockstep session would
/// throw at the same tick.
/// </summary>
public readonly struct Fix64 : IEquatable<Fix64>, IComparable<Fix64>
{
    public const int FractionalBits = 32;
    public const long OneRaw = 1L << FractionalBits;
    private const long FractionMask = OneRaw - 1;
    private const long IntegerMask = ~FractionMask;

    public static readonly Fix64 Zero = new(0L);
    public static readonly Fix64 One = new(OneRaw);
    public static readonly Fix64 Two = new(OneRaw * 2);
    public static readonly Fix64 Half = new(OneRaw >> 1);
    public static readonly Fix64 MinusOne = new(-OneRaw);
    public static readonly Fix64 MaxValue = new(long.MaxValue);
    public static readonly Fix64 MinValue = new(long.MinValue);
    public static readonly Fix64 Epsilon = new(1L);

    /// <summary>π rounded to the nearest representable value (13493037705 / 2^32).</summary>
    public static readonly Fix64 Pi = new(13493037705L);
    public static readonly Fix64 TwoPi = new(26986075409L);
    public static readonly Fix64 HalfPi = new(6746518852L);

    // Odd-polynomial arctangent coefficients, |error| < 1.5e-5 rad on [0, 1].
    private static readonly Fix64 AtanC0 = FromFraction(99997726, 100000000);
    private static readonly Fix64 AtanC1 = FromFraction(33262347, 100000000);
    private static readonly Fix64 AtanC2 = FromFraction(19354346, 100000000);
    private static readonly Fix64 AtanC3 = FromFraction(11643287, 100000000);
    private static readonly Fix64 AtanC4 = FromFraction(5265332, 100000000);
    private static readonly Fix64 AtanC5 = FromFraction(1172120, 100000000);

    public long Raw { get; }

    private Fix64(long raw)
    {
        Raw = raw;
    }

    public static Fix64 FromRaw(long raw) => new(raw);

    public static Fix64 FromInt(int value) => new((long)value << FractionalBits);

    /// <summary>Exact rational construction, e.g. <c>FromFraction(1, 20)</c> for a 20 Hz tick.</summary>
    public static Fix64 FromFraction(long numerator, long denominator)
    {
        if (denominator == 0)
        {
            throw new DivideByZeroException("Fix64.FromFraction denominator is zero.");
        }

        if (OperatingSystem.IsBrowser()) return new(BrowserFixed.Divide(numerator, denominator));
        Int128 scaled = ((Int128)numerator << FractionalBits) / denominator;
        return new(Saturate(scaled));
    }

    /// <summary>
    /// Conversion from a floating-point value. Only for tooling, tests and presentation;
    /// never call this from simulation code, because the input itself is not deterministic.
    /// </summary>
    public static Fix64 FromDouble(double value) => new(Saturate((Int128)System.Math.Round(value * OneRaw)));

    /// <summary>Presentation-only conversion; see <see cref="FromDouble"/>.</summary>
    public double ToDouble() => (double)Raw / OneRaw;

    public int Sign => Raw > 0 ? 1 : Raw < 0 ? -1 : 0;

    public bool IsZero => Raw == 0;

    public int FloorToInt() => (int)(Raw >> FractionalBits);

    public int RoundToInt() => (int)((Raw + (OneRaw >> 1)) >> FractionalBits);

    public static Fix64 Floor(Fix64 value) => new(value.Raw & IntegerMask);

    public static Fix64 Ceiling(Fix64 value) =>
        (value.Raw & FractionMask) == 0 ? value : new((value.Raw & IntegerMask) + OneRaw);

    public static Fix64 Round(Fix64 value) => Floor(value + Half);

    public static Fix64 Abs(Fix64 value) =>
        value.Raw == long.MinValue ? MaxValue : new(value.Raw < 0 ? -value.Raw : value.Raw);

    public static Fix64 Min(Fix64 a, Fix64 b) => a.Raw <= b.Raw ? a : b;

    public static Fix64 Max(Fix64 a, Fix64 b) => a.Raw >= b.Raw ? a : b;

    public static Fix64 Clamp(Fix64 value, Fix64 min, Fix64 max) =>
        value.Raw < min.Raw ? min : value.Raw > max.Raw ? max : value;

    public static Fix64 Clamp01(Fix64 value) => Clamp(value, Zero, One);

    public static Fix64 Lerp(Fix64 a, Fix64 b, Fix64 t) => a + (b - a) * t;

    public static Fix64 operator +(Fix64 a, Fix64 b)
    {
        long sum = unchecked(a.Raw + b.Raw);
        // Overflow iff both operands share a sign and the sum does not.
        if (((a.Raw ^ sum) & (b.Raw ^ sum)) < 0)
        {
            return a.Raw > 0 ? MaxValue : MinValue;
        }

        return new(sum);
    }

    public static Fix64 operator -(Fix64 a, Fix64 b)
    {
        long diff = unchecked(a.Raw - b.Raw);
        // Overflow iff operands differ in sign and the result's sign differs from a's.
        if (((a.Raw ^ b.Raw) & (a.Raw ^ diff)) < 0)
        {
            return a.Raw > 0 ? MaxValue : MinValue;
        }

        return new(diff);
    }

    public static Fix64 operator -(Fix64 a) => a.Raw == long.MinValue ? MaxValue : new(-a.Raw);

    public static Fix64 operator *(Fix64 a, Fix64 b) =>
        new(OperatingSystem.IsBrowser() ? BrowserFixed.Product(a.Raw, b.Raw) : Saturate(((Int128)a.Raw * b.Raw) >> FractionalBits));

    public static Fix64 operator *(Fix64 a, int b) =>
        new(OperatingSystem.IsBrowser() ? BrowserFixed.TimesInteger(a.Raw, b) : Saturate((Int128)a.Raw * b));

    public static Fix64 operator *(int a, Fix64 b) => b * a;

    public static Fix64 operator /(Fix64 a, Fix64 b)
    {
        if (b.Raw == 0)
        {
            throw new DivideByZeroException("Fix64 division by zero.");
        }

        if (OperatingSystem.IsBrowser()) return new(BrowserFixed.Divide(a.Raw, b.Raw));
        return new(Saturate(((Int128)a.Raw << FractionalBits) / b.Raw));
    }

    public static Fix64 operator /(Fix64 a, int b)
    {
        if (b == 0)
        {
            throw new DivideByZeroException("Fix64 division by zero.");
        }

        return new(a.Raw / b);
    }

    public static Fix64 operator %(Fix64 a, Fix64 b)
    {
        if (b.Raw == 0)
        {
            throw new DivideByZeroException("Fix64 modulo by zero.");
        }

        return new(a.Raw % b.Raw);
    }

    public static bool operator ==(Fix64 a, Fix64 b) => a.Raw == b.Raw;

    public static bool operator !=(Fix64 a, Fix64 b) => a.Raw != b.Raw;

    public static bool operator <(Fix64 a, Fix64 b) => a.Raw < b.Raw;

    public static bool operator >(Fix64 a, Fix64 b) => a.Raw > b.Raw;

    public static bool operator <=(Fix64 a, Fix64 b) => a.Raw <= b.Raw;

    public static bool operator >=(Fix64 a, Fix64 b) => a.Raw >= b.Raw;

    /// <summary>Exact floor of the square root, computed by integer Newton iteration.</summary>
    public static Fix64 Sqrt(Fix64 value)
    {
        if (value.Raw < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(value), "Fix64.Sqrt of a negative number.");
        }

        if (value.Raw == 0)
        {
            return Zero;
        }

        // Below one, the shifted Q32.32 operand fits in a ulong.
        if (value.Raw < OneRaw)
        {
            ulong operand = (ulong)value.Raw << FractionalBits;
            // Start strictly above the exact root. Integer Newton steps descend until the floor.
            ulong estimate = 1UL << ((BitOperations.Log2(operand) + 2) / 2);
            while (true)
            {
                ulong next = (estimate + operand / estimate) >> 1;
                if (next >= estimate)
                {
                    return new((long)estimate);
                }

                estimate = next;
            }
        }

        // sqrt(raw / 2^32) * 2^32 == sqrt(raw * 2^32); the operand is below 2^95.
        int highestBit = BitOperations.Log2((ulong)value.Raw) + FractionalBits;
        if (OperatingSystem.IsBrowser()) return new(BrowserFixed.Root((ulong)value.Raw, highestBit));
        UInt128 n = (UInt128)(ulong)value.Raw << FractionalBits;
        UInt128 guess = UInt128.One << ((highestBit + 2) / 2);
        while (true)
        {
            UInt128 next = (guess + n / guess) >> 1;
            if (next >= guess)
            {
                return new((long)guess);
            }

            guess = next;
        }
    }

    /// <summary>Sine of an angle in radians. Error is a few units of 2^-32 after range reduction.</summary>
    public static Fix64 Sin(Fix64 radians)
    {
        long x = radians.Raw % TwoPi.Raw;
        if (x > Pi.Raw)
        {
            x -= TwoPi.Raw;
        }
        else if (x < -Pi.Raw)
        {
            x += TwoPi.Raw;
        }

        if (x > HalfPi.Raw)
        {
            x = Pi.Raw - x;
        }
        else if (x < -HalfPi.Raw)
        {
            x = -Pi.Raw - x;
        }

        Fix64 fx = new(x);
        Fix64 x2 = fx * fx;

        // Taylor series to x^15, evaluated with Horner's scheme:
        // sin x = x(1 - x²/6(1 - x²/20(1 - x²/42(1 - x²/72(1 - x²/110(1 - x²/156(1 - x²/210)))))))
        Fix64 t = One - x2 / 210;
        t = One - (x2 * t) / 156;
        t = One - (x2 * t) / 110;
        t = One - (x2 * t) / 72;
        t = One - (x2 * t) / 42;
        t = One - (x2 * t) / 20;
        t = One - (x2 * t) / 6;
        return fx * t;
    }

    public static Fix64 Cos(Fix64 radians) => Sin(radians + HalfPi);

    /// <summary>
    /// Angle of the vector (x, y) in radians, in (-π, π]. Polynomial approximation with an
    /// absolute error below 1.5e-5 rad, which is far below one pixel at battle scale.
    /// Returns zero for the zero vector.
    /// </summary>
    public static Fix64 Atan2(Fix64 y, Fix64 x)
    {
        if (x.Raw == 0 && y.Raw == 0)
        {
            return Zero;
        }

        Fix64 ax = Abs(x);
        Fix64 ay = Abs(y);
        bool swap = ay > ax;
        Fix64 z = swap ? ax / ay : ay / ax;
        Fix64 z2 = z * z;
        Fix64 a = z * (AtanC0 - z2 * (AtanC1 - z2 * (AtanC2 - z2 * (AtanC3 - z2 * (AtanC4 - z2 * AtanC5)))));

        if (swap)
        {
            a = HalfPi - a;
        }

        if (x.Raw < 0)
        {
            a = Pi - a;
        }

        return y.Raw < 0 ? -a : a;
    }

    /// <summary>Parses a decimal literal such as <c>"-12.5"</c>; up to 18 fractional digits are used.</summary>
    public static Fix64 Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!TryParse(text.AsSpan(), out Fix64 value))
        {
            throw new FormatException($"'{text}' is not a valid Fix64 literal.");
        }

        return value;
    }

    public static bool TryParse(ReadOnlySpan<char> text, out Fix64 value)
    {
        value = Zero;
        text = text.Trim();
        if (text.IsEmpty)
        {
            return false;
        }

        bool negative = false;
        if (text[0] == '-' || text[0] == '+')
        {
            negative = text[0] == '-';
            text = text[1..];
        }

        if (text.IsEmpty)
        {
            return false;
        }

        int dot = text.IndexOf('.');
        ReadOnlySpan<char> intText = dot < 0 ? text : text[..dot];
        ReadOnlySpan<char> fracText = dot < 0 ? ReadOnlySpan<char>.Empty : text[(dot + 1)..];
        if (intText.IsEmpty && fracText.IsEmpty)
        {
            return false;
        }

        if (fracText.Length > 18)
        {
            fracText = fracText[..18];
        }

        long intPart = 0;
        foreach (char c in intText)
        {
            if (c < '0' || c > '9')
            {
                return false;
            }

            intPart = intPart * 10 + (c - '0');
            if (intPart > int.MaxValue)
            {
                return false;
            }
        }

        long fracPart = 0;
        long scale = 1;
        foreach (char c in fracText)
        {
            if (c < '0' || c > '9')
            {
                return false;
            }

            fracPart = fracPart * 10 + (c - '0');
            scale *= 10;
        }

        Int128 raw = ((Int128)intPart << FractionalBits) + (((Int128)fracPart << FractionalBits) / scale);
        if (negative)
        {
            raw = -raw;
        }

        value = new(Saturate(raw));
        return true;
    }

    public bool Equals(Fix64 other) => Raw == other.Raw;

    public override bool Equals(object? obj) => obj is Fix64 other && Equals(other);

    public override int GetHashCode() => Raw.GetHashCode();

    public int CompareTo(Fix64 other) => Raw.CompareTo(other.Raw);

    /// <summary>Decimal text with up to nine fractional digits, trailing zeros removed. Round-trips dyadic values.</summary>
    public override string ToString()
    {
        bool negative = Raw < 0;
        UInt128 magnitude = negative ? (UInt128)(-(Int128)Raw) : (UInt128)(ulong)Raw;
        ulong intPart = (ulong)(magnitude >> FractionalBits);
        ulong frac = (ulong)(magnitude & (ulong)FractionMask);
        ulong fracDigits = (ulong)(((UInt128)frac * 1_000_000_000UL) >> FractionalBits);

        string text;
        if (fracDigits == 0)
        {
            text = intPart.ToString(CultureInfo.InvariantCulture);
        }
        else
        {
            string fracText = fracDigits.ToString("D9", CultureInfo.InvariantCulture).TrimEnd('0');
            text = FormattableString.Invariant($"{intPart}.{fracText}");
        }

        return negative ? "-" + text : text;
    }

    private static long Saturate(Int128 value)
    {
        if (value > long.MaxValue)
        {
            return long.MaxValue;
        }

        if (value < long.MinValue)
        {
            return long.MinValue;
        }

        return (long)value;
    }
}
