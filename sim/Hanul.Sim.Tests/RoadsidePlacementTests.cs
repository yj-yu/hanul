using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class RoadsidePlacementTests
{
    [Fact]
    public void PrefersSafeOffRoadOverEarlierSafeShoulder()
    {
        Assert.True(RoadsidePlacement.TryChoose(new[] { 1, 2, 3 },
            p => p != 2, p => p >= 2, out int spot));
        Assert.Equal(3, spot);
    }

    [Fact]
    public void KeepsFirstSafeFallbackWhenClearanceIsImpossible()
    {
        Assert.True(RoadsidePlacement.TryChoose(new[] { 1, 2, 3, 4 },
            p => p is 2 or 3, p => p == 4, out int spot));
        Assert.Equal(2, spot);
    }

    [Fact]
    public void RejectsAllUnsafeCandidates()
    {
        Assert.False(RoadsidePlacement.TryChoose(new[] { 1, 2 },
            _ => false, _ => true, out int _));
    }

    [Fact]
    public void StopsSamplingOncePreferredSafeSpotIsFound()
    {
        IEnumerable<int> Candidates()
        {
            yield return 1;
            yield return 2;
            throw new InvalidOperationException("No further random draws are needed.");
        }

        Assert.True(RoadsidePlacement.TryChoose(Candidates(), _ => true, p => p == 2, out int spot));
        Assert.Equal(2, spot);
    }
}
