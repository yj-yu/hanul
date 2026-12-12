using System.Numerics;
using Hanul.Shared.Presentation;
using Xunit;

namespace Hanul.Sim.Tests;

public sealed class FieldWaypointSelectionTests
{
    [Fact]
    public void ReachedCornersSelectTheNextSegmentInTheSameUpdate()
    {
        Vector2 position = new(10f, 20f);
        Vector2 next = new(10f, 26f);
        Vector2 final = new(16f, 26f);
        Vector2? target = position;
        var pending = new Queue<Vector2>(new[] { position, position + new Vector2(0.005f, 0f), next, final });

        Assert.False(FieldWaypointSelection.SkipReached(position, ref target, pending, Vector2.DistanceSquared));
        Assert.Equal<Vector2?>(next, target);
        Assert.Equal(final, Assert.Single(pending));
        Assert.False(FieldWaypointSelection.SkipReached(position, ref target, pending, Vector2.DistanceSquared));
        Assert.Equal<Vector2?>(next, target);
        Assert.Equal(final, Assert.Single(pending));
    }

    [Fact]
    public void FinalArrivalIsReportedOnlyOnceEvenWithDuplicatePoints()
    {
        Vector2 position = new(10f, 20f);
        Vector2? target = position;
        var pending = new Queue<Vector2>(new[] { position, position });

        Assert.True(FieldWaypointSelection.SkipReached(position, ref target, pending, Vector2.DistanceSquared));
        Assert.Null(target);
        Assert.Empty(pending);
        Assert.False(FieldWaypointSelection.SkipReached(position, ref target, pending, Vector2.DistanceSquared));
    }

    [Fact]
    public void SingleFinalTargetIsNotClearedUntilReached()
    {
        Vector2 position = Vector2.Zero;
        Vector2? target = new Vector2(0.02f, 0f);
        var pending = new Queue<Vector2>();

        Assert.False(FieldWaypointSelection.SkipReached(position, ref target, pending, Vector2.DistanceSquared));
        Assert.Equal<Vector2?>(new Vector2(0.02f, 0f), target);
        Assert.True(FieldWaypointSelection.SkipReached(new Vector2(0.02f, 0f), ref target, pending, Vector2.DistanceSquared));
        Assert.Null(target);
    }

    [Fact]
    public void MissingTargetDoesNotConsumeTheQueueOrReportArrival()
    {
        Vector2? target = null;
        var pending = new Queue<Vector2>(new[] { Vector2.One });

        Assert.False(FieldWaypointSelection.SkipReached(Vector2.Zero, ref target, pending, Vector2.DistanceSquared));
        Assert.Null(target);
        Assert.Equal(Vector2.One, Assert.Single(pending));
    }

    [Fact]
    public void FieldMovementRetainsManualCancellationCollisionAndMeasuredStride()
    {
        string root = Path.Combine(RepoPaths.RepoRoot, "client", "src", "Campaign");
        string source = File.ReadAllText(Path.Combine(root, "FieldView.cs")).Replace("\r\n", "\n");
        string move = source.Split("private void MoveHero(float delta, bool travelling)", StringSplitOptions.None)[1]
            .Split("private void AdvanceFieldStride", StringSplitOptions.None)[0];
        string manual = move.Split("else if (_walkTo.HasValue)", StringSplitOptions.None)[0];
        Assert.Contains("Vector2 move = travelling ? Vector2.Zero : ManualDirection();", manual);
        Assert.Contains("CancelFieldWalk();", manual);
        Assert.DoesNotContain("SkipReached", manual);
        Assert.Contains("if (FieldWaypointSelection.SkipReached(_hero, ref _walkTo, _exitSteps,", move);
        Assert.Contains("Arrived();\n            }\n            else if (_walkTo is { } target)\n            {\n                move = (target - _hero).Normalized();", move);
        Assert.Contains("if (travelling || CanWalkStraight(_hero, next))", move);
        Assert.Contains("else\n        {\n            CancelFieldWalk();\n            _moving = false;\n            return;\n        }", move);
        Assert.Contains("Vector2 travelled = _hero - from;\n        _moving = travelled.LengthSquared() > 0.000001f;", move);
        Assert.Contains("FaceTravel(travelled);\n        AdvanceFieldStride(travelled.Length());", move);
        string navigation = File.ReadAllText(Path.Combine(root, "FieldView.Navigation.cs")).Replace("\r\n", "\n");
        string cancel = navigation.Split("private void CancelFieldWalk()", StringSplitOptions.None)[1]
            .Split("private bool WalkToFieldPoint", StringSplitOptions.None)[0];
        Assert.Contains("_walkTo = null;", cancel);
        Assert.Contains("_exitSteps.Clear();", cancel);
        Assert.Contains("_fieldArrival = null;", cancel);
        Assert.Contains("_pendingBeast = null;", cancel);
        Assert.Contains("_pendingNode = null;", cancel);
    }
}
