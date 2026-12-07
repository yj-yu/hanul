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
            .Split("private void ResetFieldTrail()", StringSplitOptions.None)[0];

        Assert.Contains("_fieldHeading = direction;", face);
        Assert.Contains("(_faceLeft, _faceRear) = ProjectedSpriteFacing.Resolve(direction.X, direction.Y, _faceLeft, _faceRear);", face);
        Assert.DoesNotContain("_walked", face);
    }

    [Fact]
    public void CompanionKeepsItsOwnFacingAroundACorner()
    {
        // The leader has already turned right while the companion still walks up the trail.
        var leader = ProjectedSpriteFacing.Resolve(1f, 0f, false, false);
        var companion = ProjectedSpriteFacing.Resolve(0f, -1f, true, false);
        Assert.Equal((false, false), leader);
        Assert.Equal((true, true), companion);
        companion = ProjectedSpriteFacing.Resolve(0.12f, -1f, companion.Left, companion.Rear);
        Assert.Equal((true, true), companion);
        companion = ProjectedSpriteFacing.Resolve(1f, 0f, companion.Left, companion.Rear);
        Assert.Equal((false, true), companion);
    }

    [Fact]
    public void FieldFollowersUseTheirOwnTrailHeadingInBothRenderPaths()
    {
        string root = Path.Combine(RepoPaths.RepoRoot, "client", "src", "Campaign");
        string field = File.ReadAllText(Path.Combine(root, "FieldView.cs"));
        string way = File.ReadAllText(Path.Combine(root, "FieldView.Way.cs"));
        string spatial = File.ReadAllText(Path.Combine(root, "FieldView.Spatial.cs"));

        Assert.Contains("return _trail[index - 1] - _trail[index];", field);
        Assert.Contains("Vector2 latest = _hero - _trail[0];", field);
        Assert.Contains("remembered.Person == person ? remembered.Facing : null", field);
        Assert.Contains("FlatFollowerFacing(c.Id, follower, index)", field);
        Assert.Contains("FlatFollowerFacing(c.Id, follower, index)", way);
        Assert.Contains("person: c, rear: rear", field);
        Assert.Contains("person: c, rear: rear", way);
        Assert.Contains("FieldPersonArt(_run!.World, culture, person, walked, moving, rear)", field);
        Assert.Contains("Vector2 heading = FollowerHeading(index);", spatial);
        Assert.Contains("Array.Clear(_flatFollowerFacings);", field);
        Assert.Contains("Array.Clear(_fieldSpriteFacings);", field);
    }

    [Fact]
    public void SlightHorizontalDriftDoesNotMirrorAnUpwardPose()
    {
        Assert.Equal((true, true), ProjectedSpriteFacing.Resolve(0.08f, -1f, true, false));
        Assert.Equal((false, true), ProjectedSpriteFacing.Resolve(0.35f, -1f, true, true));
        Assert.Equal((true, false), ProjectedSpriteFacing.Resolve(0f, 0f, true, false));
    }
}
