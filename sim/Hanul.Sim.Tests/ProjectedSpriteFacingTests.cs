using Hanul.Shared.Presentation;
using Xunit;
using static Hanul.Sim.Tests.ClientSource;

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
        string face = CampaignMethod("FieldView.cs", "private void FaceTravel(");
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
        string heading = CampaignMethod("FieldView.cs", "private Vector2 FollowerHeading(");
        Assert.Contains("return _trail[index - 1] - _trail[index];", heading);
        Assert.Contains("Vector2 latest = _hero - _trail[0];", heading);
        Assert.Contains("return latest.LengthSquared() > 0.000001f ? latest : _fieldHeading;", heading);

        // Both flat passes now enqueue their walkers through the same depth-sorted list.
        string field = CampaignMethod("FieldView.cs", "public override void _Draw(");
        string way = CampaignMethod("FieldView.Way.cs", "private void DrawWay(");
        Assert.Contains("DrawWay();", field);
        Assert.Contains("if (!_sea) OrderFieldCompany(order, o, hero);", field);
        Assert.Contains("OrderFieldCompany(order, o, hero);", way);
        string company = CampaignMethod("FieldView.Companions.cs", "private void OrderFieldCompany(");
        Assert.Contains("var facing = FlatFollowerFacing(person.Id, slot, motion.Index);", company);
        Assert.Contains("Order(person, motion.Feet, facing.Left, facing.Rear,", company);
        Assert.Contains("DrawPerson(person.Culture, feet, left, stride, moving, person: person, rear: rear);", company);
        string draw = CampaignMethod("FieldView.cs", "private void DrawPerson(");
        Assert.Contains("FieldPersonArt(_run!.World, culture, person, walked, moving, rear)", draw);

        string flat = CampaignMethod("FieldView.cs", "private (bool Left, bool Rear) FlatFollowerFacing(");
        Assert.Contains("Vector2 direction = FollowerHeading(index).Normalized();", flat);
        Assert.Contains("var remembered = _flatFollowerFacings[slot];", flat);
        Assert.Contains("_flatFollowerFacings[slot] = (person, facing);", flat);
        string spatial = CampaignMethod("FieldView.Spatial.cs", "private void StageFieldActors(");
        Assert.Contains("int index = motion.Index;", spatial);
        Assert.Contains("Vector2 heading = FollowerHeading(index);", spatial);
        Assert.Contains("AddActor(person, follower, feet, heading,", spatial);
        Assert.Contains("(bool left, bool rear) = ProjectFacing(person.Id, slot, heading);", spatial);
        Assert.Contains("Vector2 direction = view.FieldDirection(heading.Normalized());", spatial);
        Assert.Contains("var remembered = _fieldSpriteFacings[slot];", spatial);
        Assert.Contains("_fieldSpriteFacings[slot] = (person, facing);", spatial);
        Assert.Contains("FieldPersonArt(world, person.Culture, person, walked, moving, rear)", spatial);
        foreach (string source in new[] { flat, spatial })
        {
            Assert.Contains("remembered.Person == person ? remembered.Facing : null", source);
            Assert.Contains("ProjectedSpriteFacing.Resolve(direction.X, direction.Y, left, rear)", source);
        }

        string reset = CampaignMethod("FieldView.cs", "private void ResetFieldTrail(");
        Assert.Contains("Array.Clear(_flatFollowerFacings);", reset);
        Assert.Contains("Array.Clear(_fieldSpriteFacings);", reset);
    }

    [Fact]
    public void JoiningAndMarchingFollowersFaceTheirOwnStepBeforeTheyHaveATrail()
    {
        string heading = CampaignMethod("FieldView.cs", "private Vector2 FollowerHeading(");
        Assert.Contains("if (index < 0) return _joiningFeet[-index].Heading;", heading);
        string joining = CampaignMethod("FieldView.Companions.cs", "private (Vector2 Feet, int Index) JoiningFollower(");
        Assert.Contains("place.Goal - place.Start.Value", joining);
        Assert.Contains("_trail.Count > 0 ? origin - feet : Vector2.Down;", joining);
        Assert.Contains("return (feet, -slot);", joining);
        string reunion = CampaignMethod("FieldView.Reunion.cs", "private (Vector2 Feet, int Index) JoinCompanyStep(");
        Assert.Contains("place.Heading = next - from;", reunion);
        Assert.Contains("return (feet, -slot);", reunion);
        string motion = CampaignMethod("FieldView.cs", "private bool UpdateFollowerMotion(");
        Assert.Contains("if (MarchCompanion(rank, station) is not { } pose)", motion);
        Assert.Contains("_joiningFeet[slot].Heading = pose.Heading;", motion);
        Assert.Contains("motion.Index = -slot;", motion);
        Assert.Contains("motion.Gait.Update(person.Id, pose.Feet.X, pose.Feet.Y);", motion);
    }

    [Fact]
    public void SlightHorizontalDriftDoesNotMirrorAnUpwardPose()
    {
        Assert.Equal((true, true), ProjectedSpriteFacing.Resolve(0.08f, -1f, true, false));
        Assert.Equal((false, true), ProjectedSpriteFacing.Resolve(0.35f, -1f, true, true));
        Assert.Equal((true, false), ProjectedSpriteFacing.Resolve(0f, 0f, true, false));
    }
}
