using System.Text;
using Hanul.Sim.Hashing;
using Hanul.Sim.Numerics;
using Xunit;

namespace Hanul.Sim.Tests;

public class XxHash64Tests
{
    [Theory]
    [InlineData("", 0xEF46DB3751D8E999UL)]
    [InlineData("a", 0xD24EC4F1A98C6E5BUL)]
    [InlineData("abc", 0x44BC2CF5AD770999UL)]
    public void MatchesReferenceVectors(string input, ulong expected)
    {
        Assert.Equal(expected, XxHash64.Hash(Encoding.UTF8.GetBytes(input)));
    }

    [Fact]
    public void LongInputsExerciseEveryBranchAndStayStable()
    {
        byte[] data = new byte[1000];
        for (int i = 0; i < data.Length; i++)
        {
            data[i] = (byte)(i * 31 + 7);
        }

        ulong first = XxHash64.Hash(data);
        ulong again = XxHash64.Hash(data);
        Assert.Equal(first, again);
        Assert.NotEqual(first, XxHash64.Hash(data.AsSpan(0, 999)));
        Assert.NotEqual(first, XxHash64.Hash(data, seed: 1));

        // 32-byte stripes, an 8-byte tail, a 4-byte tail and single bytes.
        Assert.NotEqual(XxHash64.Hash(data.AsSpan(0, 32)), XxHash64.Hash(data.AsSpan(0, 40)));
        Assert.NotEqual(XxHash64.Hash(data.AsSpan(0, 40)), XxHash64.Hash(data.AsSpan(0, 44)));
        Assert.NotEqual(XxHash64.Hash(data.AsSpan(0, 44)), XxHash64.Hash(data.AsSpan(0, 45)));
    }

    [Fact]
    public void StateHasherMatchesHashOfEquivalentBytes()
    {
        var hasher = new StateHasher();
        hasher.Add(7);
        hasher.Add(Fix64.FromFraction(1, 2));
        hasher.Add(new FixVec2(Fix64.One, Fix64.MinusOne));
        hasher.Add(true);
        hasher.Add("한울");

        var bytes = new List<byte>();
        bytes.AddRange(BitConverter.GetBytes(7));
        bytes.AddRange(BitConverter.GetBytes(Fix64.FromFraction(1, 2).Raw));
        bytes.AddRange(BitConverter.GetBytes(Fix64.One.Raw));
        bytes.AddRange(BitConverter.GetBytes(Fix64.MinusOne.Raw));
        bytes.Add(1);
        byte[] text = Encoding.UTF8.GetBytes("한울");
        bytes.AddRange(BitConverter.GetBytes(text.Length));
        bytes.AddRange(text);

        Assert.Equal(XxHash64.Hash(bytes.ToArray()), hasher.Finish());
        Assert.Equal(bytes.Count, hasher.Length);

        hasher.Reset();
        Assert.Equal(0, hasher.Length);
        Assert.Equal(XxHash64.Hash(ReadOnlySpan<byte>.Empty), hasher.Finish());
    }
}
