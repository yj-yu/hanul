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
    public void ShorePathUsesGroundContactsWhileBoatTravelIsSilent()
    {
        // The coast_path wild has sea=true for tidal scenery, but EnterWay sets _sea=false.
        float shorePhase = 0f;
        float boatPhase = 0f;
        Assert.True(FieldStepCadence.Advance(ref shorePhase, 12f, onLand: true));
        Assert.False(FieldStepCadence.Advance(ref boatPhase, 12f, onLand: false));
        Assert.Equal(shorePhase, boatPhase);
    }

    [Fact]
    public void FieldStrideUsesVesselStateRatherThanCoastalScenery()
    {
        string source = File.ReadAllText(Path.Combine(RepoPaths.RepoRoot,
            "client", "src", "Campaign", "FieldView.cs"));
        Assert.Contains("FieldStepCadence.Advance(ref _walked, distance, onLand: !_sea)", source);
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

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    [InlineData(-1f)]
    public void InvalidDistanceDoesNotPoisonTheNextFootContact(float distance)
    {
        float phase = 5f;
        Assert.False(FieldStepCadence.Advance(ref phase, distance, true));
        Assert.Equal(5f, phase);
        Assert.True(FieldStepCadence.Advance(ref phase, 7f, true));
        Assert.Equal(12f, phase);
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(-1f)]
    [InlineData(24f)]
    public void InvalidPhaseRecoversWithoutASpuriousContact(float initial)
    {
        float phase = initial;
        Assert.False(FieldStepCadence.Advance(ref phase, 7f, true));
        Assert.Equal(7f, phase);
        Assert.True(FieldStepCadence.Advance(ref phase, 5f, true));
        Assert.Equal(12f, phase);
    }

    [Theory]
    [InlineData(1099511627776f, 21f)]
    [InlineData(float.MaxValue, 5f)]
    public void HugeDistanceKeepsPhaseAndCoalescesContacts(float distance, float expected)
    {
        float phase = 5f;
        Assert.True(FieldStepCadence.Advance(ref phase, distance, true));
        Assert.Equal(expected, phase);
        Assert.False(FieldStepCadence.Advance(ref phase, 0f, true));

        phase = 5f;
        Assert.False(FieldStepCadence.Advance(ref phase, distance, false));
        Assert.Equal(expected, phase);
    }
}
