using System.Numerics;
using Hanul.Shared.Presentation;
using Xunit;
using static Hanul.Sim.Tests.ClientSource;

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
    public void AFullTurningTrailFitsUnequalGapsWithoutStackingTheLastPair()
    {
        Vector2 leader = new(20, -20);
        Vector2[] trail = Enumerable.Range(1, 40)
            .Select(i => i <= 20 ? new Vector2(20 - i, -20) : new Vector2(0, i - 40)).ToArray();
        float[] gaps = [18f, 38f, 24f];
        float desired = gaps.Sum();
        float available = FieldFollowerMotion.Spacing(leader, trail, 1, desired, Vector2.Distance);
        Assert.Equal(40f, available);
        float behind = 0f;
        var feet = new List<Vector2>();
        foreach (float gap in gaps)
        {
            behind += gap * (available / desired);
            feet.Add(Sample(leader, trail, behind).Feet);
        }
        Assert.Equal(new[] { new Vector2(11, -20), new Vector2(0, -12), Vector2.Zero }, feet.ToArray());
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
        string move = CampaignMethod("FieldView.cs", "private void MoveHero(");
        InOrder(move, "bool manualLocal = !travelling && _way < 0 && !_sea && move != Vector2.Zero;",
            "InterruptFieldWalk();", "if (travelling || CanWalkStraight(_hero, next))",
            "Vector2 travelled = _hero - from;", "AdvanceFieldStride(travelled.Length());",
            "if (manualLocal)", "_localRouteTravelled = travelled.Length();", "CrossMoonStone(from, _hero);",
            "FieldFollowerMotion.RecordManualStep(_trail, from, _hero,",
            "this, static (view, a, b) => view.CanWalkStraight(a, b));", "return;", "_trail.Add(from);");
    }

    [Fact]
    public void CancellingAnEscortParksTheCartAndKeepsTheWalkedTrail()
    {
        string interrupt = CampaignMethod("FieldView.Navigation.cs", "private void InterruptFieldWalk(");
        Assert.Contains("if (_rallyWalk != null && _onTownRoad && _walkTo.HasValue) HaltRallyWalk();", interrupt);
        Assert.Contains("else CancelFieldWalk();", interrupt);
        Assert.Contains("RallyKey(key)", CampaignMethod("FieldView.cs", "public bool HandleKey("));
        string keys = CampaignMethod("FieldView.Rally.cs", "private bool RallyKey(");
        InOrder(keys, "Key.Escape", "if (!key.Echo) HaltRallyWalk();");
        string halt = CampaignMethod("FieldView.Rally.cs", "private void HaltRallyWalk(");
        InOrder(halt, "CaptureRallyTrail();", "_waitingCart = (offer, _hero);", "_rallyWalk = null;", "CancelFieldWalk();");
        string cancel = CampaignMethod("FieldView.Navigation.cs", "private void CancelFieldWalk(");
        Assert.Contains("_walkTo = null;", cancel);
        Assert.Contains("_exitSteps.Clear();", cancel);
        Assert.Contains("_fieldArrival = null;", cancel);
        foreach (string method in new[] { interrupt, halt, cancel })
        {
            Assert.DoesNotContain("ResetFieldTrail(", method);
            Assert.DoesNotContain("_trail.Clear(", method);
            Assert.DoesNotContain("_followerMotion", method);
        }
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
        string process = CampaignMethod("FieldView.cs", "public override void _Process(");
        string reset = CampaignMethod("FieldView.cs", "private void ResetFieldTrail(");
        string route = CampaignMethod("FieldView.cs", "private void WalkLocalFieldRoute(");
        Assert.StartsWith("public override void _Process(double delta)\n    {\n        _localRouteTravelled = 0f;", process);
        Assert.StartsWith("private void ResetFieldTrail()\n    {\n        _localRouteTravelled = 0f;", reset);
        Assert.Contains("if (_moving)\n        {\n            _localRouteTravelled = travelled;", route);
        string field = File.ReadAllText(Path.Combine(RepoPaths.RepoRoot, "client", "src", "Campaign", "FieldView.cs"));
        AssertOnce(field, "_localRouteTravelled = travelled;");
        AssertOnce(field, "_localRouteTravelled = travelled.Length();");
        Assert.Contains("if (!travelling && _way < 0)", CampaignMethod("FieldView.cs", "private void MoveHero("));
        InOrder(process, "if (AcceptsWorldInput && !InteractionOpen && !_voyage.HasValue)", "MoveHero((float)delta, travelling);");
    }

    [Fact]
    public void CompanySpacingAndArcUseTheCurrentOccupantAndTheAcceptedStep()
    {
        string companions = File.ReadAllText(Path.Combine(RepoPaths.RepoRoot, "client", "src", "Campaign", "FieldView.Companions.cs"));
        Assert.Contains("private const float FollowerGap = 24f;", companions);
        string gap = CampaignMethod("FieldView.Companions.cs", "private float SetFollowerGap(");
        InOrder(gap, "_followerMotion[slot].Gait.Person == person.Id", "if (!same)", "place = default;",
            "if (loss != null) return 0f;", "true => 18f, false => 38f, null => FollowerGap", "return place.Gap;");
        string motion = CampaignMethod("FieldView.cs", "private bool UpdateFollowerMotion(");
        InOrder(motion, "if (!_sea)", "VisualFollowers(world, hero);", "desired += SetFollowerGap(i, delta);",
            "FieldFollowerMotion.Spacing(_hero, _trail, 1, desired,", "_trail.Count >= SavedEscortPost.MaxTrail && desired > 0 ? available / desired : 1f",
            "var (slot, person, loss) = _companyFile[rank];", "occupied |= 1 << slot;", "ref var motion = ref _followerMotion[slot];",
            "float gap = _joiningFeet[slot].Gap * fit;", "behind += gap;", "_trail.Count < SavedEscortPost.MaxTrail && available < behind",
            "JoiningFollower(rank,", "FieldFollowerMotion.Sample(_hero, _trail, behind,", "JoinCompanyStep(slot, sample, delta);",
            "sample.Index >= 0 && (_fastRoadTrailRecorded || _localRouteTravelled > 0f)", "&& motion.Gait.Person == person.Id",
            "FieldFollowerMotion.TravelledOnTrail(sample.Feet, sample.Index, motion.Feet, _trail,",
            "_fastRoadTrailRecorded ? float.PositiveInfinity : _localRouteTravelled", "(motion.Feet, motion.Index) = sample;",
            "motion.Gait.Update(person.Id, motion.Feet.X, motion.Feet.Y, pathDistance);",
            "if ((occupied & (1 << i)) != 0) continue;", "_followerMotion[i] = default;");
        string way = CampaignMethod("FieldView.Way.cs", "private bool ProcessWay(");
        InOrder(way, "_fastRoadTrailRecorded = false;", "_fastRoadTrailRecorded = TryRecordFastRoadStep(_hero, at);",
            "_fastRoadTrailRecorded = fast && TryRecordFastRoadStep(previous, _hero);", "_trail.Add(previous);");
    }

    [Fact]
    public void BothRenderersReadOneMotionSnapshotAndTrailResetClearsIt()
    {
        string process = CampaignMethod("FieldView.cs", "public override void _Process(");
        InOrder(process, "ProcessWay((float)delta, hero)", "MoveHero((float)delta, travelling);",
            "changed |= UpdateFollowerMotion(world, hero, (float)delta);", "UpdateSpatial(world,", "QueueFieldFrame(");
        AssertOnce(process, "UpdateFollowerMotion(");
        InOrder(CampaignMethod("FieldView.cs", "internal void PresentLoadedRoad("),
            "UpdateFollowerMotion(world, hero, 0f);", "UpdateSpatial(world, 0f, visualStateChanged: true);");
        string reset = CampaignMethod("FieldView.cs", "private void ResetFieldTrail(");
        Assert.Contains("_trail.Clear();", reset);
        Assert.Contains("_visualFollowerWorld = null;", reset);
        Assert.Contains("_companyFile.Clear();", reset);
        Assert.Contains("Array.Clear(_joiningFeet);", reset);
        Assert.Contains("Array.Clear(_followerMotion);", reset);

        string field = CampaignMethod("FieldView.cs", "public override void _Draw(");
        string way = CampaignMethod("FieldView.Way.cs", "private void DrawWay(");
        string flat = CampaignMethod("FieldView.Companions.cs", "private void OrderFieldCompany(");
        string spatial = CampaignMethod("FieldView.Spatial.cs", "private void StageFieldActors(");
        Assert.Contains("StageFieldActors(_spatial, world, clock.ActorTint, delta);",
            CampaignMethod("FieldView.Spatial.cs", "private void UpdateSpatial("));
        Assert.Contains("if (!_sea) OrderFieldCompany(order, o, hero);", field);
        Assert.Contains("OrderFieldCompany(order, o, hero);", way);
        InOrder(flat, "VisualFollowers(_run!.World, hero)", "_followerMotion[++slot]", "motion.Gait.Person != person.Id) continue;",
            "Order(person, motion.Feet, facing.Left, facing.Rear, motion.Gait.Phase, motion.Gait.Moving);");
        InOrder(spatial, "VisualFollowers(world, hero)", "_followerMotion[++follower]", "motion.Gait.Person != person.Id",
            "continue;", "Vector2 feet = motion.Feet;", "AddActor(person, follower, feet, heading, motion.Gait.Phase, motion.Gait.Moving);");
        foreach (string source in new[] { field, way, flat, spatial })
        {
            Assert.DoesNotContain("UpdateFollowerMotion(", source);
            Assert.DoesNotContain("Gait.Update(", source);
        }
        foreach (string file in new[] { "FieldView.cs", "FieldView.Way.cs", "FieldView.Companions.cs", "FieldView.Spatial.cs" })
        {
            Assert.DoesNotContain("_walked + follower * 3", File.ReadAllText(Path.Combine(RepoPaths.RepoRoot, "client", "src", "Campaign", file)));
        }
    }
}
