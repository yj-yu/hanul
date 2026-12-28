using System.Numerics;
using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class FieldFollowerMotionTests
{
    private static (Vector2 Feet, int Index) Sample(Vector2 leader, IReadOnlyList<Vector2> trail, float behind) =>
        FieldFollowerMotion.Sample(leader, trail, behind, Vector2.Distance, Vector2.Lerp);

    [Fact]
    public void FollowerMovesBetweenSamplesInsteadOfWaitingForTheNextBreadcrumb()
    {
        var trail = new List<Vector2> { Vector2.Zero };
        for (int x = 1; x <= 60; x++)
        {
            Vector2 leader = new(x, 0);
            if (Vector2.Distance(leader, trail[0]) > 6f)
            {
                trail.Insert(0, leader);
            }
            var follower = Sample(leader, trail, 24f);
            Assert.Equal(Math.Max(0, x - 24), follower.Feet.X, 4);
        }
    }

    [Fact]
    public void ShortDepartureTrailSharesTheAvailableSpaceInOrder()
    {
        Vector2[] trail = [Vector2.Zero];
        for (int x = 1; x <= 100; x++)
        {
            Vector2 leader = new(x, 0);
            float spacing = FieldFollowerMotion.Spacing(leader, trail, 3, 24f, Vector2.Distance);
            Assert.Equal(Math.Min(24f, x / 3f), spacing, 4);
            float last = x;
            for (int slot = 1; slot <= 3; slot++)
            {
                float feet = Sample(leader, trail, slot * spacing).Feet.X;
                Assert.True(feet < last);
                Assert.Equal(Math.Max(0f, x - slot * spacing), feet, 4);
                last = feet;
            }
        }
    }

    [Fact]
    public void CompressedSpacingUsesTheActualCurveAndRestoresTheUsualGap()
    {
        Vector2 leader = new(10, 10);
        Vector2[] trail = [new(10, 0), Vector2.Zero, Vector2.Zero];
        float spacing = FieldFollowerMotion.Spacing(leader, trail, 2, 24f, Vector2.Distance);
        Assert.Equal(10f, spacing);
        Assert.Equal(new Vector2(10, 0), Sample(leader, trail, spacing).Feet);
        Assert.Equal(Vector2.Zero, Sample(leader, trail, 2 * spacing).Feet);
        Assert.Equal(24f, FieldFollowerMotion.Spacing(new Vector2(72, 0), [Vector2.Zero], 3, 24f, Vector2.Distance));
        Assert.Equal(20f, FieldFollowerMotion.Spacing(leader, trail, 1, 24f, Vector2.Distance));
    }

    [Fact]
    public void EmptyOrCoincidentHistoryAndNoFollowersHaveZeroSpacing()
    {
        Assert.Equal(0f, FieldFollowerMotion.Spacing(Vector2.One, Array.Empty<Vector2>(), 3, 24f, Vector2.Distance));
        Assert.Equal(0f, FieldFollowerMotion.Spacing(Vector2.One, [Vector2.One, Vector2.One], 3, 24f, Vector2.Distance));
        Assert.Equal(0f, FieldFollowerMotion.Spacing(Vector2.One, [Vector2.Zero], 0, 24f, Vector2.Distance));
    }

    [Fact]
    public void CornerSamplingFollowsTheRecordedSegments()
    {
        Vector2[] trail = [new(8, 0), Vector2.Zero, new(0, -20)];
        var sample = Sample(new(12, 0), trail, 24f);
        Assert.Equal(new Vector2(0, -12), sample.Feet);
        Assert.Equal(2, sample.Index);
    }

    [Fact]
    public void ShortTrailClampsAndCoincidentPointsDoNotDivideByZero()
    {
        Vector2[] trail = [new(8, 0), new(8, 0), Vector2.Zero];
        Assert.Equal((Vector2.Zero, 2), Sample(new(8, 0), trail, 72f));
        Assert.Equal((new Vector2(4, 0), 2), Sample(new(8, 0), trail, 4f));
        Assert.Equal((Vector2.One, -1), Sample(Vector2.One, [], 24f));
    }

    [Fact]
    public void EachGaitUsesItsOwnDistanceAndStopsWithoutLosingPhase()
    {
        var first = new FieldFollowerMotion.Gait();
        var second = new FieldFollowerMotion.Gait();
        Assert.True(first.Update(7, 0, 0));
        Assert.True(second.Update(8, 0, 0));
        Assert.False(first.Moving);
        Assert.True(first.Update(7, 3, 4));
        Assert.True(first.Moving);
        Assert.Equal(5f, first.Phase);
        Assert.False(second.Update(8, 0, 0));
        Assert.False(second.Moving);
        Assert.Equal(0f, second.Phase);
        Assert.True(first.Update(7, 3, 4));
        Assert.False(first.Moving);
        Assert.Equal(5f, first.Phase);
        Assert.False(first.Update(7, 3, 4));
        Assert.True(first.Update(7, 22, 4));
        Assert.Equal(0f, first.Phase);
    }

    [Fact]
    public void ReplacedOrClearedSlotDoesNotInheritDistance()
    {
        var gait = new FieldFollowerMotion.Gait();
        gait.Update(1, 0, 0);
        gait.Update(1, 12, 0);
        Assert.True(gait.Update(2, 90, 0));
        Assert.False(gait.Moving);
        Assert.Equal(0f, gait.Phase);
        gait = default;
        Assert.True(gait.Update(2, 100, 0));
        Assert.False(gait.Moving);
        Assert.Equal(0f, gait.Phase);
    }

    private static void RecordManualStep(List<Vector2> trail, Vector2 from, Vector2 to,
        Func<Vector2, Vector2, bool>? canWalk = null)
    {
        Func<Vector2, Vector2, bool> walk = canWalk ?? (static (_, _) => true);
        FieldFollowerMotion.RecordManualStep(trail, from, to, Vector2.Distance, walk,
            static (check, a, b) => check(a, b));
    }

    [Fact]
    public void ManualTurnBelowBreadcrumbSpacingKeepsTheActualCorner()
    {
        var trail = new List<Vector2>();
        Vector2 corner = new(4, 0), leader = new(4, 4);
        RecordManualStep(trail, Vector2.Zero, corner);
        RecordManualStep(trail, corner, leader);
        Assert.Equal(new[] { corner, Vector2.Zero }, trail.ToArray());
        Assert.Equal(corner, Sample(leader, trail, 4f).Feet);
        Assert.Equal(8f, FieldFollowerMotion.Spacing(leader, trail, 1, 24f, Vector2.Distance));
    }

    [Fact]
    public void StraightManualStepsKeepOldSpacingWithoutExtraCollisionQueries()
    {
        var trail = new List<Vector2>();
        var expected = new List<Vector2> { Vector2.Zero };
        int queries = 0;
        for (int i = 1; i <= 120; i++)
        {
            Vector2 from = new((i - 1) * 0.5f, 0), to = new(i * 0.5f, 0);
            RecordManualStep(trail, from, to, (_, _) => { queries++; return true; });
            if (Vector2.Distance(expected[0], to) > 6f)
            {
                expected.Insert(0, to);
            }
            Assert.Equal(expected.ToArray(), trail.ToArray());
        }
        Assert.Equal(0, queries);
        Assert.Equal(new Vector2(36, 0), Sample(new Vector2(60, 0), trail, 24f).Feet);
    }

    [Fact]
    public void SmallManualCorrectionOnlyRetainsTheCornerIfShortcutIsBlocked()
    {
        Vector2 corner = new(0.5f, 0), leader = new(0.5f, 0.5f);
        var clear = new List<Vector2>();
        RecordManualStep(clear, Vector2.Zero, corner);
        RecordManualStep(clear, corner, leader);
        Assert.Equal(new[] { Vector2.Zero }, clear.ToArray());

        var blocked = new List<Vector2>();
        RecordManualStep(blocked, Vector2.Zero, corner);
        RecordManualStep(blocked, corner, leader, (a, b) => a != Vector2.Zero || b != leader);
        Assert.Equal(new[] { corner, Vector2.Zero }, blocked.ToArray());
        Assert.Equal(corner, Sample(leader, blocked, 0.5f).Feet);
    }

    [Fact]
    public void ShallowManualTurnRetainsBlockedShortcutButNotClearCorrection()
    {
        Vector2 corner = new(4, 0), leader = new(8, 1);
        var clear = new List<Vector2>();
        RecordManualStep(clear, Vector2.Zero, corner);
        RecordManualStep(clear, corner, leader);
        Assert.Equal(new[] { leader, Vector2.Zero }, clear.ToArray());

        var blocked = new List<Vector2>();
        RecordManualStep(blocked, Vector2.Zero, corner);
        RecordManualStep(blocked, corner, leader, (a, b) => a != Vector2.Zero || b != leader);
        Assert.Equal(new[] { corner, Vector2.Zero }, blocked.ToArray());
    }

    [Fact]
    public void ManualReversalsAndLongStaircaseKeepBoundedNonduplicateHistory()
    {
        var trail = new List<Vector2>();
        RecordManualStep(trail, Vector2.Zero, Vector2.Zero);
        Assert.Empty(trail);
        Vector2 point = new(4, 0);
        RecordManualStep(trail, Vector2.Zero, point);
        RecordManualStep(trail, point, Vector2.Zero);
        Assert.Equal(new[] { point, Vector2.Zero }, trail.ToArray());

        trail.Clear();
        point = Vector2.Zero;
        for (int i = 0; i < 100; i++)
        {
            Vector2 next = point + (i % 2 == 0 ? new Vector2(4, 0) : new Vector2(0, 4));
            RecordManualStep(trail, point, next);
            point = next;
        }
        Assert.Equal(40, trail.Count);
        Assert.All(trail.Zip(trail.Skip(1)), pair => Assert.Equal(4f, Vector2.Distance(pair.First, pair.Second)));
        Assert.Equal(new Vector2(188, 188), Sample(point, trail, 24f).Feet);
        Vector2[] before = trail.ToArray();
        RecordManualStep(trail, point, point);
        Assert.Equal(before, trail.ToArray());
    }

    [Fact]
    public void ManualTrailUsesAcceptedPositionAfterCollisionAndStaysLocal()
    {
        string field = File.ReadAllText(Path.Combine(RepoPaths.RepoRoot, "client", "src", "Campaign",
            "FieldView.cs")).Replace("\r\n", "\n");
        Assert.Contains("bool manualLocal = !travelling && _way < 0 && !_sea && move != Vector2.Zero;", field);
        Assert.Contains("Vector2 travelled = _hero - from;", field);
        Assert.Contains("AdvanceFieldStride(travelled.Length());\n        if (manualLocal)\n        {\n"
            + "            // Manual ground steps use the same bounded follower arc as click routes.\n"
            + "            _localRouteTravelled = travelled.Length();\n"
            + "            CrossMoonStone(from, _hero);\n"
            + "            FieldFollowerMotion.RecordManualStep(_trail, from, _hero,", field);
        Assert.Contains("this, static (view, a, b) => view.CanWalkStraight(a, b));\n            return;", field);
    }

    [Fact]
    public void FastRoadStepKeepsCornersAndPartialEndpoints()
    {
        Vector2[] road = [new(0, 0), new(10, 0), new(10, 10), new(30, 10)];
        var trail = new List<Vector2>();
        Vector2 from = new(5, 0), to = new(20, 10);
        FieldFollowerMotion.RecordRoadStep(trail, road, 0.5f, 2.5f, from, to, Vector2.Distance);
        Assert.Equal(new[] { to, road[2], road[1], from }, trail.ToArray());
        Assert.Equal(new Vector2(10, 6), Sample(to, trail, 14f).Feet);
        Assert.Equal(from, Sample(to, trail, 100f).Feet);
    }

    [Fact]
    public void ReverseRoadStepKeepsCornersInTravelOrder()
    {
        Vector2[] road = [new(0, 0), new(10, 0), new(10, 10), new(30, 10)];
        var trail = new List<Vector2>();
        Vector2 from = new(20, 10), to = new(5, 0);
        FieldFollowerMotion.RecordRoadStep(trail, road, 2.5f, 0.5f, from, to, Vector2.Distance);
        Assert.Equal(new[] { road[1], road[2], from }, trail.ToArray());
        Assert.Equal(new Vector2(10, 9), Sample(to, trail, 14f).Feet);
    }

    [Fact]
    public void RoadStepEndingAtACornerKeepsItEvenBelowBreadcrumbSpacing()
    {
        Vector2[] road = [new(0, 0), new(10, 0), new(10, 10)];
        var trail = new List<Vector2>();
        FieldFollowerMotion.RecordRoadStep(trail, road, 0.9f, 1f, new(9, 0), road[1], Vector2.Distance);
        FieldFollowerMotion.RecordRoadStep(trail, road, 1f, 1.2f, road[1], new(10, 2), Vector2.Distance);
        Assert.Equal(new[] { road[1], new Vector2(9, 0) }, trail.ToArray());
        Assert.Equal(new Vector2(9.5f, 0), Sample(new(10, 2), trail, 2.5f).Feet);
    }

    [Fact]
    public void StationaryFastRoadDoesNotStartAStackedParty()
    {
        Vector2[] road = [Vector2.Zero, new(10, 0)];
        var trail = new List<Vector2>();
        FieldFollowerMotion.RecordRoadStep(trail, road, 0f, 0f, road[0], road[0], Vector2.Distance);
        Assert.Empty(trail);
        FieldFollowerMotion.RecordRoadStep(trail, road, 0f, 0.1f, road[0], new(1, 0), Vector2.Distance);
        Assert.Single(trail);
        Assert.Equal(Vector2.Zero, trail[0]);
        Assert.Equal(0.5f, FieldFollowerMotion.Spacing(new Vector2(1, 0), trail, 2, 24f, Vector2.Distance));
    }

    [Fact]
    public void FastRoadStepRetainsOnlyLatestFortyPointsAndDoesNotGrowWhileStopped()
    {
        Vector2[] road = Enumerable.Range(0, 121).Select(i => new Vector2(i * 12, 0)).ToArray();
        var trail = new List<Vector2>();
        FieldFollowerMotion.RecordRoadStep(trail, road, 0f, 120f, road[0], road[^1], Vector2.Distance);
        Assert.Equal(40, trail.Count);
        Assert.Equal(road[^1], trail[0]);
        Assert.Equal(road[81], trail[^1]);
        FieldFollowerMotion.RecordRoadStep(trail, road, 120f, 120f, road[^1], road[^1], Vector2.Distance);
        Assert.Equal(40, trail.Count);
        Assert.Equal(road[114], Sample(road[^1], trail, 72f).Feet);
    }

    [Fact]
    public void GaitCountsCrossedCornersRatherThanTheChord()
    {
        Vector2[] trail = [new(20, 10), new(10, 10), new(10, 0), Vector2.Zero];
        Vector2 previous = new(5, 0);
        Vector2 feet = new(15, 10);
        float? distance = FieldFollowerMotion.TravelledOnTrail(feet, 1, previous, trail, Vector2.Distance);
        Assert.Equal(20f, distance);
        var gait = new FieldFollowerMotion.Gait();
        gait.Update(1, previous.X, previous.Y);
        Assert.True(gait.Update(1, feet.X, feet.Y, distance));
        Assert.Equal(20f, gait.Phase);
    }

    [Fact]
    public void LocalFollowerCrossesAnEarlierCornerWhileLeaderWalksStraight()
    {
        Vector2[] trail = [new(20, 10), new(10, 10), new(10, 0), Vector2.Zero];
        var previous = Sample(new(20, 10), trail, 24f);
        var current = Sample(new(40, 10), trail, 24f);
        Assert.Equal(new Vector2(6, 0), previous.Feet);
        Assert.Equal(new Vector2(16, 10), current.Feet);
        float? distance = FieldFollowerMotion.TravelledOnTrail(current.Feet, current.Index,
            previous.Feet, trail, Vector2.Distance, 20f);
        Assert.Equal(20f, distance);
        var gait = new FieldFollowerMotion.Gait();
        gait.Update(1, previous.Feet.X, previous.Feet.Y);
        Assert.True(gait.Update(1, current.Feet.X, current.Feet.Y, distance));
        Assert.Equal(20f, gait.Phase);
    }

    [Fact]
    public void ManualFollowerGaitCountsAnEarlierTurnWithinTheAcceptedStep()
    {
        var trail = new List<Vector2>();
        Vector2 leader = Vector2.Zero;
        foreach (Vector2 target in new Vector2[] { new(10, 0), new(10, 10), new(30, 10) })
        {
            while (leader != target)
            {
                Vector2 next = leader + Vector2.Normalize(target - leader) * 2f;
                RecordManualStep(trail, leader, next);
                leader = next;
            }
        }

        var previous = Sample(leader, trail, 24f);
        Vector2 currentLeader = new(36, 10);
        float acceptedDistance = Vector2.Distance(leader, currentLeader);
        RecordManualStep(trail, leader, currentLeader);
        var current = Sample(currentLeader, trail, 24f);
        Assert.Equal(10f, previous.Feet.X, 4);
        Assert.Equal(6f, previous.Feet.Y, 4);
        Assert.Equal(12f, current.Feet.X, 4);
        Assert.Equal(10f, current.Feet.Y, 4);
        Assert.True(Vector2.Distance(previous.Feet, current.Feet) < acceptedDistance);

        float? distance = FieldFollowerMotion.TravelledOnTrail(current.Feet, current.Index,
            previous.Feet, trail, Vector2.Distance, acceptedDistance);
        Assert.NotNull(distance);
        Assert.Equal(acceptedDistance, distance.Value, 4);
        Assert.Null(FieldFollowerMotion.TravelledOnTrail(current.Feet, current.Index,
            previous.Feet, trail, Vector2.Distance, acceptedDistance - 1f));

        var gait = new FieldFollowerMotion.Gait();
        gait.Update(1, previous.Feet.X, previous.Feet.Y);
        Assert.True(gait.Update(1, current.Feet.X, current.Feet.Y, distance));
        Assert.Equal(acceptedDistance, gait.Phase, 4);
        Assert.True(gait.Update(1, current.Feet.X, current.Feet.Y, null));
        Assert.False(gait.Moving);
        Assert.Equal(acceptedDistance, gait.Phase, 4);
    }

    [Fact]
    public void LocalArcBeyondAcceptedLeaderStepFallsBackToChord()
    {
        Vector2[] trail = [new(10, 0), new(10, 10), new(0, 10), Vector2.Zero];
        Vector2 feet = Vector2.Zero, previous = new(0, 1);
        Assert.Equal(39f, FieldFollowerMotion.TravelledOnTrail(feet, 0, previous, trail, Vector2.Distance));
        float? distance = FieldFollowerMotion.TravelledOnTrail(feet, 0, previous, trail, Vector2.Distance, 2f);
        Assert.Null(distance);
        var gait = new FieldFollowerMotion.Gait();
        gait.Update(1, previous.X, previous.Y);
        Assert.True(gait.Update(1, feet.X, feet.Y, distance));
        Assert.Equal(1f, gait.Phase);
    }

    [Fact]
    public void ReverseTrailCountsTheSameArcAndStopsAtTheCurrentSample()
    {
        Vector2[] trail = [Vector2.Zero, new(10, 0), new(10, 10), new(20, 10)];
        Vector2 feet = new(5, 0);
        Vector2 previous = new(15, 10);
        Assert.Equal(20f, FieldFollowerMotion.TravelledOnTrail(feet, 1, previous, trail, Vector2.Distance));
        Assert.Equal(0f, FieldFollowerMotion.TravelledOnTrail(feet, 1, feet, trail, Vector2.Distance));
        Assert.Null(FieldFollowerMotion.TravelledOnTrail(feet, 1, new Vector2(2, 0), trail, Vector2.Distance));
    }

    [Fact]
    public void MissingOrOffTrailHistoryFallsBackToDisplacement()
    {
        Vector2[] trail = [new(10, 0), Vector2.Zero];
        Vector2 feet = new(8, 0);
        Vector2 previous = new(-1, 1);
        float? distance = FieldFollowerMotion.TravelledOnTrail(feet, 1, previous, trail, Vector2.Distance);
        Assert.Null(distance);
        Assert.Null(FieldFollowerMotion.TravelledOnTrail(feet, 1, new Vector2(-1, 0), trail, Vector2.Distance));
        var gait = new FieldFollowerMotion.Gait();
        gait.Update(1, 0, 0);
        gait.Update(1, 3, 4, distance);
        Assert.Equal(5f, gait.Phase);
        gait.Update(1, 6, 8, float.NaN);
        Assert.Equal(10f, gait.Phase);
        gait.Update(1, 9, 12, 2f);
        Assert.Equal(15f, gait.Phase);
    }

    [Fact]
    public void PathDistanceDoesNotMoveAnIdleOrReplacedFollower()
    {
        var gait = new FieldFollowerMotion.Gait();
        gait.Update(1, 0, 0);
        gait.Update(1, 3, 4, 29f);
        Assert.Equal(5f, gait.Phase);
        Assert.True(gait.Update(1, 3, 4, 12f));
        Assert.False(gait.Moving);
        Assert.Equal(5f, gait.Phase);
        gait.Update(2, 50, 50, 30f);
        Assert.False(gait.Moving);
        Assert.Equal(0f, gait.Phase);
    }

    [Fact]
    public void LocalTrailDistanceIsFrameScopedAndClearedOnRegionReset()
    {
        string field = File.ReadAllText(Path.Combine(RepoPaths.RepoRoot, "client", "src", "Campaign",
            "FieldView.cs")).Replace("\r\n", "\n");
        Assert.Contains("public override void _Process(double delta)\n    {\n        _localRouteTravelled = 0f;", field);
        Assert.Contains("private void ResetFieldTrail()\n    {\n        _localRouteTravelled = 0f;", field);
        Assert.Contains("if (_moving)\n        {\n            _localRouteTravelled = travelled;", field);
        Assert.Equal(2, field.Split("_localRouteTravelled = travelled;", StringSplitOptions.None).Length);
        Assert.Equal(2, field.Split("_localRouteTravelled = travelled.Length();", StringSplitOptions.None).Length);
        Assert.Contains("if (!travelling && _way < 0)", field);
        Assert.Contains("if (AcceptsWorldInput && !InteractionOpen)", field);
    }

    [Fact]
    public void BothRenderersReadOneMotionSnapshotAndTrailResetClearsIt()
    {
        string root = Path.Combine(RepoPaths.RepoRoot, "client", "src", "Campaign");
        string field = File.ReadAllText(Path.Combine(root, "FieldView.cs"));
        string way = File.ReadAllText(Path.Combine(root, "FieldView.Way.cs"));
        string spatial = File.ReadAllText(Path.Combine(root, "FieldView.Spatial.cs"));
        Assert.Contains("changed |= UpdateFollowerMotion(world, hero);", field);
        Assert.Contains("Array.Clear(_followerMotion);", field);
        Assert.Contains("if (!_sea && _trail.Count > 0)", field);
        Assert.Contains("_trail.Add(from);", field);
        Assert.Contains("_trail.Add(previous);", way);
        Assert.Contains("FieldFollowerMotion.Spacing(_hero, _trail, followers.Count, 24f,", field);
        Assert.Contains("FieldFollowerMotion.Sample(_hero, _trail, slot * spacing,", field);
        Assert.Contains("(_fastRoadTrailRecorded || _localRouteTravelled > 0f)", field);
        Assert.Contains("&& motion.Gait.Person == person.Id", field);
        Assert.Contains("_fastRoadTrailRecorded ? float.PositiveInfinity : _localRouteTravelled", field);
        Assert.Contains("FieldFollowerMotion.TravelledOnTrail(sample.Feet, sample.Index, motion.Feet, _trail,", field);
        Assert.Contains("_fastRoadTrailRecorded = false;", way);
        Assert.Contains("_fastRoadTrailRecorded = fast && TryRecordFastRoadStep(previous, _hero);", way);
        foreach (string source in new[] { field, way, spatial })
        {
            Assert.Contains("motion.Gait.Person != person.Id", source);
            Assert.Contains("motion.Gait.Phase", source);
            Assert.Contains("motion.Gait.Moving", source);
            Assert.DoesNotContain("_walked + follower * 3", source);
        }
    }
}
