using Hanul.Sim.Core;
using Hanul.Sim.Numerics;
using Xunit;

namespace Hanul.Sim.Tests;

public class DeterministicRandomTests
{
    [Fact]
    public void SameSeedProducesSameSequence()
    {
        var a = new DeterministicRandom(12345);
        var b = new DeterministicRandom(12345);
        for (int i = 0; i < 1000; i++)
        {
            Assert.Equal(a.NextUInt64(), b.NextUInt64());
        }
    }

    [Fact]
    public void DifferentSeedsDiverge()
    {
        var a = new DeterministicRandom(1);
        var b = new DeterministicRandom(2);
        int same = 0;
        for (int i = 0; i < 64; i++)
        {
            if (a.NextUInt64() == b.NextUInt64())
            {
                same++;
            }
        }

        Assert.Equal(0, same);
    }

    [Fact]
    public void NextIntStaysInRangeAndCoversAllValues()
    {
        var rng = new DeterministicRandom(99);
        var seen = new bool[7];
        for (int i = 0; i < 5000; i++)
        {
            int v = rng.NextInt(7);
            Assert.InRange(v, 0, 6);
            seen[v] = true;
        }

        Assert.All(seen, Assert.True);

        for (int i = 0; i < 5000; i++)
        {
            Assert.InRange(rng.NextInt(-3, 4), -3, 3);
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => rng.NextInt(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => rng.NextInt(5, 5));
    }

    [Fact]
    public void NextFix64IsWithinUnitInterval()
    {
        var rng = new DeterministicRandom(7);
        for (int i = 0; i < 5000; i++)
        {
            Fix64 v = rng.NextFix64();
            Assert.True(v >= Fix64.Zero && v < Fix64.One, v.ToString());
        }

        Fix64 lo = Fix64.FromInt(-5);
        Fix64 hi = Fix64.FromInt(5);
        for (int i = 0; i < 5000; i++)
        {
            Fix64 v = rng.NextFix64(lo, hi);
            Assert.True(v >= lo && v < hi, v.ToString());
        }
    }

    [Fact]
    public void StateRoundTripResumesExactly()
    {
        var original = new DeterministicRandom(4242);
        for (int i = 0; i < 17; i++)
        {
            original.NextUInt64();
        }

        RandomState state = original.State;
        DeterministicRandom resumed = DeterministicRandom.FromState(state);
        for (int i = 0; i < 100; i++)
        {
            Assert.Equal(original.NextUInt64(), resumed.NextUInt64());
        }

        Assert.Throws<ArgumentException>(() => DeterministicRandom.FromState(new RandomState(0, 0, 0, 0)));
    }

    [Fact]
    public void ShuffleAndPickAreDeterministic()
    {
        var a = new DeterministicRandom(5);
        var b = new DeterministicRandom(5);
        var listA = Enumerable.Range(0, 50).ToList();
        var listB = Enumerable.Range(0, 50).ToList();
        a.Shuffle(listA);
        b.Shuffle(listB);
        Assert.Equal(listA, listB);
        Assert.NotEqual(Enumerable.Range(0, 50).ToList(), listA);
        Assert.Equal(a.Pick(listA), b.Pick(listB));
    }

    [Fact]
    public void ChanceRespectsProbabilityRoughly()
    {
        var rng = new DeterministicRandom(2026);
        int hits = 0;
        for (int i = 0; i < 20000; i++)
        {
            if (rng.Chance(Fix64.FromFraction(1, 4)))
            {
                hits++;
            }
        }

        Assert.InRange(hits, 4600, 5400);
    }
}
