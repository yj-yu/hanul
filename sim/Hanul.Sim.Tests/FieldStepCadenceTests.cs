using Hanul.Client.Campaign;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class FieldStepCadenceTests
{
    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    [InlineData(false, true, false)]
    public void PassengerPoseDoesNotWalkOnADeck(bool moving, bool atSea, bool walking)
    {
        Assert.Equal(walking, FieldStepCadence.IsWalking(moving, atSea));
    }

    [Fact]
    public void StepsFollowActualDistanceAndWrapWithTheGait()
    {
        float phase = 0f;
        Assert.False(FieldStepCadence.Advance(ref phase, 0f, true));
        Assert.False(FieldStepCadence.Advance(ref phase, 11f, true));
        Assert.True(FieldStepCadence.Advance(ref phase, 1f, true));
        Assert.Equal(12f, phase);
        Assert.False(FieldStepCadence.Advance(ref phase, 0f, true));
        Assert.False(FieldStepCadence.Advance(ref phase, 11f, true));
        Assert.True(FieldStepCadence.Advance(ref phase, 1f, true));
        Assert.Equal(0f, phase);
    }

    [Fact]
    public void LongFrameRetainsRemainderWithoutQueuingSounds()
    {
        float phase = 5f;
        Assert.True(FieldStepCadence.Advance(ref phase, 48f, true));
        Assert.Equal(5f, phase);
        Assert.False(FieldStepCadence.Advance(ref phase, 0f, true));
        Assert.True(FieldStepCadence.Advance(ref phase, 7f, true));
    }

    [Fact]
    public void WaterAdvancesVisualPhaseButDoesNotPlayFootsteps()
    {
        float phase = 0f;
        Assert.False(FieldStepCadence.Advance(ref phase, 15f, false));
        Assert.Equal(15f, phase);
        Assert.False(FieldStepCadence.Advance(ref phase, 8f, true));
        Assert.True(FieldStepCadence.Advance(ref phase, 1f, true));
    }
}
