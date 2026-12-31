using System.Numerics;
using Hanul.Sim.Numerics;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class BrowserFixedTests
{
    [Fact]
    public void ValuesAtLimbAndSaturationBoundariesAgreeWithFullWidthExpressions()
    {
        long[] edges =
        [
            long.MinValue, long.MinValue + 1, -1, 0, 1, long.MaxValue - 1, long.MaxValue,
            .. new[] { 15, 16, 31, 32, 46, 47, 48, 49, 61, 62 }.SelectMany(i =>
                new long[] { (1L << i) - 1, 1L << i, (1L << i) + 1, -(1L << i) - 1, -(1L << i), -(1L << i) + 1 }),
        ];
        foreach (long a in edges)
        {
            foreach (long b in edges) Check(a, b);
        }
        Assert.Throws<DivideByZeroException>(() => BrowserFixed.Divide(1, 0));
    }

    [Fact]
    public void SignedFractionsAndLongOperandsUseTheSameRoundingAsTheSimulation()
    {
        var random = new Random(29);
        for (int i = 0; i < 30000; i++)
        {
            long a = random.NextInt64(long.MinValue, long.MaxValue) >> random.Next(40);
            long b = random.NextInt64(long.MinValue, long.MaxValue) >> random.Next(40);
            Check(a, b);
        }
    }

    private static void Check(long left, long right)
    {
        long Clamp(Int128 value) => (long)Int128.Clamp(value, long.MinValue, long.MaxValue);
        Assert.Equal(Clamp(((Int128)left * right) >> 32), BrowserFixed.Product(left, right));
        int scalar = unchecked((int)right);
        Assert.Equal(Clamp((Int128)left * scalar), BrowserFixed.TimesInteger(left, scalar));
        if (right != 0)
            Assert.Equal(Clamp(((Int128)left << 32) / right), BrowserFixed.Divide(left, right));
        if (left >= Fix64.OneRaw)
            Assert.Equal(Fix64.Sqrt(Fix64.FromRaw(left)).Raw,
                BrowserFixed.Root((ulong)left, BitOperations.Log2((ulong)left) + 32));
    }
}
