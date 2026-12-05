using Hanul.Client.Campaign;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class FieldDepartureFeedbackTests
{
    [Theory]
    [InlineData(false, false, false, false, false)]
    [InlineData(false, false, false, true, false)]
    [InlineData(false, false, true, false, true)]
    [InlineData(false, false, true, true, false)]
    [InlineData(false, true, false, false, true)]
    [InlineData(false, true, false, true, true)]
    [InlineData(false, true, true, false, true)]
    [InlineData(false, true, true, true, true)]
    [InlineData(true, false, false, false, true)]
    [InlineData(true, false, false, true, true)]
    [InlineData(true, false, true, false, true)]
    [InlineData(true, false, true, true, true)]
    [InlineData(true, true, false, false, true)]
    [InlineData(true, true, false, true, true)]
    [InlineData(true, true, true, false, true)]
    [InlineData(true, true, true, true, true)]
    public void OnlyLandDeparturesUseFootstepFeedback(
        bool fromSea, bool toSea, bool seaTerrain, bool tidalTerrain, bool sailing)
    {
        FieldDepartureFeedback feedback = FieldDepartureFeedback.ForExit(fromSea, toSea, seaTerrain, tidalTerrain);
        Assert.Equal(sailing, feedback.Sailing);
        Assert.Equal(!sailing, feedback.PlayFootstep);
    }
}
