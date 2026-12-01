using Hanul.Sim.Numerics;
using Xunit;

namespace Hanul.Sim.Tests;

public class Fix64Tests
{
    [Fact]
    public void BasicArithmeticIsExactForDyadicValues()
    {
        Fix64 a = Fix64.FromFraction(3, 2);
        Fix64 b = Fix64.FromInt(2);

        Assert.Equal(Fix64.FromInt(3), a * b);
        Assert.Equal(Fix64.FromFraction(7, 2), a + b);
        Assert.Equal(Fix64.FromFraction(-1, 2), a - b);
        Assert.Equal(Fix64.FromFraction(3, 4), a / b);
        Assert.Equal(Fix64.FromFraction(3, 4), a / 2);
        Assert.Equal(Fix64.FromInt(-3), -(a * b));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("1")]
    [InlineData("-1")]
    [InlineData("12.5")]
    [InlineData("-0.25")]
    [InlineData("0.125")]
    [InlineData("1000000.75")]
    public void ParseAndToStringRoundTripDyadicLiterals(string literal)
    {
        Fix64 value = Fix64.Parse(literal);
        Assert.Equal(literal, value.ToString());
    }

    [Fact]
    public void ParseRejectsGarbage()
    {
        Assert.False(Fix64.TryParse("abc", out _));
        Assert.False(Fix64.TryParse("", out _));
        Assert.False(Fix64.TryParse("-", out _));
        Assert.False(Fix64.TryParse("1.2.3", out _));
        Assert.True(Fix64.TryParse(" 2.5 ", out Fix64 ok));
        Assert.Equal(Fix64.FromFraction(5, 2), ok);
    }

    [Fact]
    public void ParseMatchesFromFraction()
    {
        Assert.Equal(Fix64.FromFraction(1, 10), Fix64.Parse("0.1"));
        Assert.Equal(Fix64.FromFraction(-7, 4), Fix64.Parse("-1.75"));
        Assert.Equal(Fix64.FromFraction(1, 20), Fix64.Parse("0.05"));
    }

    [Fact]
    public void SqrtIsExactForPerfectSquaresAndCloseOtherwise()
    {
        Assert.Equal(Fix64.FromInt(4), Fix64.Sqrt(Fix64.FromInt(16)));
        Assert.Equal(Fix64.FromFraction(3, 2), Fix64.Sqrt(Fix64.FromFraction(9, 4)));
        Assert.Equal(Fix64.Zero, Fix64.Sqrt(Fix64.Zero));

        double root2 = Fix64.Sqrt(Fix64.FromInt(2)).ToDouble();
        Assert.InRange(root2, 1.41421356 - 1e-8, 1.41421356 + 1e-8);

        double big = Fix64.Sqrt(Fix64.FromInt(1_000_000_000)).ToDouble();
        Assert.InRange(big, 31622.7766 - 1e-4, 31622.7766 + 1e-4);

        Assert.Throws<ArgumentOutOfRangeException>(() => Fix64.Sqrt(Fix64.MinusOne));
    }

    [Fact]
    public void SqrtReturnsTheExactFloorAcrossBothOperandSizes()
    {
        for (int bit = 0; bit < 63; bit++)
        {
            long raw = 1L << bit;
            Check(raw - 1);
            Check(raw);
            Check(raw + 1);
        }

        // Values on either side of perfect squares and of the small-operand boundary.
        foreach (long side in new long[] { 1, 2, 17, 256, 65534, 65535, 65536 })
        {
            long square = side * side;
            Check(square - 1);
            Check(square);
            Check(square + 1);
        }
        Check(long.MaxValue);

        var random = new Random(419);
        for (int i = 0; i < 4096; i++)
        {
            Check(random.NextInt64(Fix64.OneRaw));
            Check(random.NextInt64(long.MaxValue));
        }

        static void Check(long input)
        {
            UInt128 operand = (UInt128)input << Fix64.FractionalBits;
            UInt128 root = (UInt128)Fix64.Sqrt(Fix64.FromRaw(input)).Raw;
            Assert.True(root * root <= operand && (root + 1) * (root + 1) > operand,
                $"Wrong integer floor for raw input {input}: {root}");
        }
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(0.5)]
    [InlineData(1.0)]
    [InlineData(1.5707963267948966)]
    [InlineData(3.0)]
    [InlineData(3.141592653589793)]
    [InlineData(4.0)]
    [InlineData(-2.0)]
    [InlineData(10.0)]
    [InlineData(-100.0)]
    public void SinAndCosMatchDoublePrecisionClosely(double radians)
    {
        Fix64 angle = Fix64.FromDouble(radians);
        Assert.InRange(Fix64.Sin(angle).ToDouble(), System.Math.Sin(radians) - 1e-7, System.Math.Sin(radians) + 1e-7);
        Assert.InRange(Fix64.Cos(angle).ToDouble(), System.Math.Cos(radians) - 1e-7, System.Math.Cos(radians) + 1e-7);
    }

    [Theory]
    [InlineData(1.0, 1.0)]
    [InlineData(0.0, 1.0)]
    [InlineData(1.0, 0.0)]
    [InlineData(-1.0, 0.0)]
    [InlineData(0.0, -1.0)]
    [InlineData(-3.0, -4.0)]
    [InlineData(5.0, -0.5)]
    [InlineData(0.001, 100.0)]
    public void Atan2MatchesDoublePrecisionWithinTolerance(double y, double x)
    {
        Fix64 result = Fix64.Atan2(Fix64.FromDouble(y), Fix64.FromDouble(x));
        double expected = System.Math.Atan2(y, x);
        Assert.InRange(result.ToDouble(), expected - 2e-5, expected + 2e-5);
    }

    [Fact]
    public void Atan2OfZeroVectorIsZero()
    {
        Assert.Equal(Fix64.Zero, Fix64.Atan2(Fix64.Zero, Fix64.Zero));
    }

    [Fact]
    public void OverflowSaturatesInsteadOfWrapping()
    {
        Assert.Equal(Fix64.MaxValue, Fix64.MaxValue + Fix64.One);
        Assert.Equal(Fix64.MinValue, Fix64.MinValue - Fix64.One);
        Assert.Equal(Fix64.MaxValue, Fix64.FromInt(int.MaxValue) * Fix64.FromInt(int.MaxValue));
        Assert.Equal(Fix64.MinValue, Fix64.FromInt(int.MaxValue) * Fix64.FromInt(-int.MaxValue));
        Assert.Equal(Fix64.MaxValue, -Fix64.MinValue);
        Assert.Equal(Fix64.MaxValue, Fix64.Abs(Fix64.MinValue));
    }

    [Fact]
    public void DivisionByZeroThrows()
    {
        Assert.Throws<DivideByZeroException>(() => Fix64.One / Fix64.Zero);
        Assert.Throws<DivideByZeroException>(() => Fix64.One / 0);
        Assert.Throws<DivideByZeroException>(() => Fix64.One % Fix64.Zero);
        Assert.Throws<DivideByZeroException>(() => Fix64.FromFraction(1, 0));
    }

    [Fact]
    public void FloorCeilingAndRoundHandleNegatives()
    {
        Fix64 minusOneAndHalf = Fix64.FromFraction(-3, 2);
        Assert.Equal(Fix64.FromInt(-2), Fix64.Floor(minusOneAndHalf));
        Assert.Equal(Fix64.FromInt(-1), Fix64.Ceiling(minusOneAndHalf));
        Assert.Equal(Fix64.FromInt(-1), Fix64.Round(minusOneAndHalf));
        Assert.Equal(-2, minusOneAndHalf.FloorToInt());
        Assert.Equal(-1, minusOneAndHalf.RoundToInt());

        Fix64 twoAndQuarter = Fix64.FromFraction(9, 4);
        Assert.Equal(Fix64.FromInt(2), Fix64.Floor(twoAndQuarter));
        Assert.Equal(Fix64.FromInt(3), Fix64.Ceiling(twoAndQuarter));
        Assert.Equal(Fix64.FromInt(2), Fix64.Round(twoAndQuarter));
        Assert.Equal(Fix64.FromInt(2), Fix64.Ceiling(Fix64.FromInt(2)));
    }

    [Fact]
    public void ComparisonAndClampBehave()
    {
        Fix64 a = Fix64.FromInt(1);
        Fix64 b = Fix64.FromInt(2);
        Assert.True(a < b);
        Assert.True(b > a);
        Assert.True(a <= Fix64.FromInt(1));
        Assert.True(a >= Fix64.FromInt(1));
        Assert.True(a != b);
        Assert.Equal(a, Fix64.Min(a, b));
        Assert.Equal(b, Fix64.Max(a, b));
        Assert.Equal(b, Fix64.Clamp(Fix64.FromInt(5), a, b));
        Assert.Equal(a, Fix64.Clamp(Fix64.FromInt(-5), a, b));
        Assert.Equal(Fix64.FromFraction(3, 2), Fix64.Lerp(a, b, Fix64.Half));
        Assert.Equal(-1, Fix64.MinusOne.Sign);
        Assert.Equal(0, Fix64.Zero.Sign);
    }

    [Fact]
    public void FixVec2LengthAndNormalizeWork()
    {
        var v = FixVec2.FromInts(3, 4);
        Assert.Equal(Fix64.FromInt(5), v.Length);
        Assert.Equal(Fix64.FromInt(25), v.LengthSquared);

        FixVec2 unit = v.Normalized();
        Assert.InRange(unit.Length.ToDouble(), 1 - 1e-8, 1 + 1e-8);
        Assert.Equal(FixVec2.Zero, FixVec2.Zero.Normalized());

        FixVec2 clamped = v.ClampLength(Fix64.FromInt(1));
        Assert.InRange(clamped.Length.ToDouble(), 1 - 1e-8, 1 + 1e-8);
        Assert.Equal(v, v.ClampLength(Fix64.FromInt(10)));

        Assert.Equal(Fix64.FromInt(10), FixVec2.Distance(FixVec2.FromInts(0, 0), FixVec2.FromInts(6, 8)));
        Assert.InRange(FixVec2.FromInts(0, 1).Angle().ToDouble(), System.Math.PI / 2 - 2e-5, System.Math.PI / 2 + 2e-5);
    }
}
