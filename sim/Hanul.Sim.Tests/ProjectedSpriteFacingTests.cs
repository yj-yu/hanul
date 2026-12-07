using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class ProjectedSpriteFacingTests
{
    [Fact]
    public void RearPoseSurvivesSidewaysTurnUntilHeadingFacesForward()
    {
        var facing = ProjectedSpriteFacing.Resolve(0.4f, -1f, true, false);
        Assert.Equal((false, true), facing);
        facing = ProjectedSpriteFacing.Resolve(1f, 0.05f, facing.Left, facing.Rear);
        Assert.Equal((false, true), facing);
        facing = ProjectedSpriteFacing.Resolve(1f, 0.35f, facing.Left, facing.Rear);
        Assert.Equal((false, false), facing);
    }

    [Fact]
    public void NearAxisCorrectionsKeepFacingUntilARealTurn()
    {
        var facing = ProjectedSpriteFacing.Resolve(0f, -1f, true, false);
        foreach (float drift in new[] { 0.15f, -0.15f, 0.18f, -0.18f })
        {
            facing = ProjectedSpriteFacing.Resolve(drift, -1f, facing.Left, facing.Rear);
            Assert.Equal((true, true), facing);
        }

        facing = ProjectedSpriteFacing.Resolve(1f, 0.15f, facing.Left, facing.Rear);
        Assert.Equal((false, true), facing);
        facing = ProjectedSpriteFacing.Resolve(1f, 0.3f, facing.Left, facing.Rear);
        Assert.Equal((false, false), facing);
    }

    [Fact]
    public void FlatFieldUsesSharedFacingWithoutResettingDistancePhase()
    {
        string source = File.ReadAllText(Path.Combine(RepoPaths.RepoRoot,
            "client", "src", "Campaign", "FieldView.cs"));
        string face = source.Split("private void FaceTravel(Vector2 movement)", StringSplitOptions.None)[1]
            .Split("private void Arrived()", StringSplitOptions.None)[0];

        Assert.Contains("_fieldHeading = direction;", face);
        Assert.Contains("(_faceLeft, _faceRear) = ProjectedSpriteFacing.Resolve(direction.X, direction.Y, _faceLeft, _faceRear);", face);
        Assert.DoesNotContain("_walked", face);
    }

    [Fact]
    public void SlightHorizontalDriftDoesNotMirrorAnUpwardPose()
    {
        Assert.Equal((true, true), ProjectedSpriteFacing.Resolve(0.08f, -1f, true, false));
        Assert.Equal((false, true), ProjectedSpriteFacing.Resolve(0.35f, -1f, true, true));
        Assert.Equal((true, false), ProjectedSpriteFacing.Resolve(0f, 0f, true, false));
    }
}
