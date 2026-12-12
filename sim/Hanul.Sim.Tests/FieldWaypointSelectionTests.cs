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

    private sealed class Route
    {
        public Func<Vector2, float> Speed { get; init; } = _ => 52f;
        public Func<Vector2, Vector2, bool> CanWalk { get; init; } = (_, _) => true;
        public List<(Vector2 From, Vector2 To, bool Corner)> Legs { get; } = new();
    }

    private static FieldWaypointSelection.RouteResult Advance(Route route, ref Vector2 position,
        ref Vector2? target, Queue<Vector2> pending, float seconds, out float travelled) =>
        FieldWaypointSelection.Advance(ref position, ref target, pending, seconds, route,
            Vector2.DistanceSquared,
            static (a, b, distance) => a + (b - a) * (distance / Vector2.Distance(a, b)),
            static (r, at) => r.Speed(at), static (r, a, b) => r.CanWalk(a, b),
            static (r, a, b, corner) => r.Legs.Add((a, b, corner)), out travelled);

    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(120)]
    public void LocalRouteSpendsOneSecondOfWalkingAcrossCorners(int fps)
    {
        var route = new Route();
        Vector2 position = Vector2.Zero;
        Vector2? target = new Vector2(2f, 0f);
        var pending = new Queue<Vector2>(new[] { new Vector2(2f, 10f), new Vector2(100f, 10f) });
        float total = 0f;
        for (int i = 0; i < fps; i++)
        {
            Assert.Equal(FieldWaypointSelection.RouteResult.Pending,
                Advance(route, ref position, ref target, pending, 1f / fps, out float travelled));
            total += travelled;
        }

        Assert.InRange(total, 51.98f, 52.02f);
        Assert.InRange(position.X, 41.98f, 42.02f);
        Assert.Equal(10f, position.Y);
        Assert.Contains(route.Legs, leg => leg.Corner && leg.To == new Vector2(2f, 0f));
        Assert.Contains(route.Legs, leg => leg.Corner && leg.To == new Vector2(2f, 10f));
        Assert.All(route.Legs, leg => Assert.True(leg.From.X == leg.To.X || leg.From.Y == leg.To.Y));
    }

    [Fact]
    public void RemainingFrameTimeUsesTheNextLegsSpeed()
    {
        var route = new Route { Speed = at => at.X < 2f ? 20f : 10f };
        Vector2 position = Vector2.Zero;
        Vector2? target = new Vector2(2f, 0f);
        var pending = new Queue<Vector2>(new[] { new Vector2(2f, 10f) });

        Assert.Equal(FieldWaypointSelection.RouteResult.Pending,
            Advance(route, ref position, ref target, pending, 0.2f, out float travelled));
        Assert.Equal(2f, position.X);
        Assert.InRange(position.Y, 0.9999f, 1.0001f);
        Assert.InRange(travelled, 2.9999f, 3.0001f);
    }

    [Fact]
    public void BlockedSecondLegPreservesOnlyTheAcceptedMovement()
    {
        var route = new Route { CanWalk = (from, to) => from.Y == to.Y };
        Vector2 position = Vector2.Zero;
        Vector2? target = new Vector2(2f, 0f);
        var pending = new Queue<Vector2>(new[] { new Vector2(2f, 10f) });

        Assert.Equal(FieldWaypointSelection.RouteResult.Blocked,
            Advance(route, ref position, ref target, pending, 0.2f, out float travelled));
        Assert.Equal(new Vector2(2f, 0f), position);
        Assert.Equal(2f, travelled);
        Assert.True(Assert.Single(route.Legs).Corner);
        Assert.Equal<Vector2?>(new Vector2(2f, 10f), target);
    }

    [Fact]
    public void DuplicateCornersAndFinalArrivalNeverOvershootOrRepeat()
    {
        var route = new Route();
        Vector2 position = Vector2.Zero;
        Vector2? target = position;
        var corner = new Vector2(2f, 0f);
        var final = new Vector2(2f, 2f);
        var pending = new Queue<Vector2>(new[] { position, corner, corner, final, final });

        Assert.Equal(FieldWaypointSelection.RouteResult.Arrived,
            Advance(route, ref position, ref target, pending, 1f, out float travelled));
        Assert.Equal(final, position);
        Assert.Equal(4f, travelled);
        Assert.Null(target);
        Assert.Empty(pending);
        Assert.Equal(2, route.Legs.Count);
        Assert.Equal(FieldWaypointSelection.RouteResult.Pending,
            Advance(route, ref position, ref target, pending, 1f, out travelled));
        Assert.Equal(0f, travelled);
        Assert.Equal(2, route.Legs.Count);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-1f)]
    [InlineData(float.NaN)]
    public void InvalidOrEmptyFrameDoesNotMoveAnUnreachedRoute(float seconds)
    {
        var route = new Route();
        Vector2 position = Vector2.Zero;
        Vector2? target = Vector2.One;
        var pending = new Queue<Vector2>();
        Assert.Equal(FieldWaypointSelection.RouteResult.Pending,
            Advance(route, ref position, ref target, pending, seconds, out float travelled));
        Assert.Equal(Vector2.Zero, position);
        Assert.Equal<Vector2?>(Vector2.One, target);
        Assert.Equal(0f, travelled);
        Assert.Empty(route.Legs);
    }

    [Fact]
    public void LocalRouteWiringRetainsPerLegCollisionTrailAndSingleFrameStride()
    {
        string source = File.ReadAllText(Path.Combine(RepoPaths.RepoRoot, "client", "src", "Campaign",
            "FieldView.cs")).Replace("\r\n", "\n");
        Assert.Contains("if (!travelling && _way < 0)\n            {\n                WalkLocalFieldRoute(delta);\n                return;", source);
        string local = source.Split("private void WalkLocalFieldRoute(float delta)", StringSplitOptions.None)[1]
            .Split("private void AdvanceFieldStride", StringSplitOptions.None)[0];
        Assert.Contains("static (view, a, b) => view.CanWalkStraight(a, b)", local);
        Assert.Contains("view.NearRoad(at, 8)", local);
        Assert.Contains("view.Footing(at)", local);
        Assert.Contains("AdvanceFieldStride(travelled);", local);
        Assert.Equal(2, local.Split("AdvanceFieldStride(", StringSplitOptions.None).Length);
        Assert.Contains("RouteResult.Blocked)\n        {\n            CancelFieldWalk();", local);
        Assert.Contains("RouteResult.Arrived)", local);
        Assert.Contains("Arrived();", local);
        Assert.Contains("FaceTravel(movement);", local);
        Assert.Contains("corner && spacing > 0.000001f", local);
        Assert.Contains("_trail.Count > 40", local);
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
