using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class WalkPoseTests
{
    [Theory]
    [InlineData(0f, true, 1f, 0, 1)]
    [InlineData(2.99f, true, 1f, 0, 1)]
    [InlineData(3f, true, 1f, 0, 2)]
    [InlineData(23.99f, true, 1f, 0, 8)]
    [InlineData(24f, true, 1f, 0, 1)]
    [InlineData(6f, false, 1f, 0, 2)]
    [InlineData(23.99f, false, 1f, 0, 4)]
    [InlineData(24f, false, 1f, 0, 1)]
    [InlineData(6f, true, 2f, 0, 2)]
    [InlineData(48f, true, 2f, 0, 1)]
    [InlineData(0f, true, 1f, -1, 8)]
    [InlineData(0f, false, 1f, int.MaxValue, 4)]
    [InlineData(0f, true, 1f, int.MinValue, 1)]
    [InlineData(0f, true, 1f, 3, 4)]
    [InlineData(24000000000f, true, 1f, 0, 1)]
    public void SelectsOnlyTheExpectedWalkingPose(float distance, bool directional, float scale, int offset, int expected)
    {
        Assert.Equal(expected, WalkPose.Frame(distance, directional, scale, offset));
    }

    [Theory]
    [InlineData(-1f, 1f)]
    [InlineData(float.NaN, 1f)]
    [InlineData(float.PositiveInfinity, 1f)]
    [InlineData(float.NegativeInfinity, 1f)]
    [InlineData(1f, 0f)]
    [InlineData(1f, -1f)]
    [InlineData(1f, float.NaN)]
    [InlineData(1f, float.PositiveInfinity)]
    public void InvalidSamplesRestInsteadOfSelectingAnUnrelatedPose(float distance, float scale)
    {
        Assert.Equal(0, WalkPose.Frame(distance, true, scale));
        Assert.Equal(0, WalkPose.Frame(distance, false, scale));
    }

    [Fact]
    public void AnIdleSpliceCannotLeaveAHeadAboveTheWalkingShoulders()
    {
        const int size = 40;
        const int seam = 20;
        byte[] idle = new byte[size * size];
        byte[] walk = new byte[size * size];
        for (int row = 10; row <= 37; row++)
        {
            for (int column = 10; column < 14; column++)
            {
                idle[row * size + column] = 1;
                walk[row * size + column + 5] = 1;
            }
        }

        Assert.False(WalkPose.KeepsUpperBodyConnected(idle, walk, size, seam));
        Assert.True(WalkPose.KeepsUpperBodyConnected(walk, walk, size, seam));

        byte[] accessory = (byte[])walk.Clone();
        accessory[4 * size + 8] = 1;
        Assert.True(WalkPose.KeepsUpperBodyConnected(accessory, walk, size, seam));
    }

    [Theory]
    [InlineData(26, 0, true)]
    [InlineData(26, 1, true)]
    [InlineData(26, 5, false)]
    [InlineData(34, 0, true)]
    [InlineData(34, 5, false)]
    [InlineData(35, 0, true)]
    [InlineData(35, 5, false)]
    public void IdleAnchoredTorsoSplicePreservesTheConnectedWalkingSilhouette(int seam, int shift, bool expected)
    {
        const int size = 40;
        byte[] idle = new byte[size * size];
        byte[] walk = new byte[size * size];
        for (int y = 8; y <= 38; y++)
        {
            for (int x = 10; x < 14; x++)
            {
                idle[y * size + x] = 1;
                walk[y * size + x + shift] = 1;
            }
        }

        Assert.Equal(expected, WalkPose.KeepsUpperBodyConnected(idle, walk, size, seam));
    }

    [Fact]
    public void IdleAnchoredAtlasesUseTheConnectionGuardEvenWithoutArmMotion()
    {
        string source = File.ReadAllText(Path.Combine(RepoPaths.RepoRoot, "client", "src", "UnitSprites.cs"));
        Assert.Contains("bool checkConnection = anchorIdle || preserveArmMotion;", source);
        Assert.Contains("idleMask = checkConnection ?", source);
        Assert.Contains("walkMask = checkConnection ?", source);
        Assert.Contains("!WalkPose.KeepsUpperBodyConnected(idleMask, walkMask, size, seam)", source);
    }

    [Fact]
    public void ExtremeFiniteSamplesStayInsideTheWalkingColumns()
    {
        foreach (bool directional in new[] { false, true })
        foreach (float scale in new[] { float.Epsilon, 1f, float.MaxValue })
        foreach (int offset in new[] { int.MinValue, 0, int.MaxValue })
        {
            Assert.InRange(WalkPose.Frame(float.MaxValue, directional, scale, offset), 1, directional ? 8 : 4);
        }
    }
}
